using System.Text.Json.Nodes;
using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Solver;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Vergelijkt de C#-rekenkern met referentie-uitkomsten van de Python-versie (tools/maak_referentie.py).</summary>
public class ReferentieTests
{
    static string Map => Path.Combine(AppContext.BaseDirectory, "Referentie");

    public static IEnumerable<object[]> Rekenbestanden() =>
        Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Referentie"), "*.json")
                 .Where(f => File.ReadAllText(f).Contains("\"staafkrachten\""))
                 .Select(f => new object[] { Path.GetFileNameWithoutExtension(f) });

    public static IEnumerable<object[]> Eisenbestanden() =>
        Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Referentie"), "*.json")
                 .Where(f => Path.GetFileName(f).StartsWith("eisen_fout") || Path.GetFileName(f).StartsWith("project_"))
                 .Select(f => new object[] { Path.GetFileNameWithoutExtension(f) });

    static JsonObject Lees(string naam) => JsonNode.Parse(File.ReadAllText(Path.Combine(Map, naam + ".json")))!.AsObject();

    static void Gelijk(double verwacht, double echt, string wat)
    {
        double tol = 1e-6 * Math.Max(1.0, Math.Abs(verwacht));
        Assert.True(Math.Abs(verwacht - echt) <= tol, $"{wat}: verwacht {verwacht}, kreeg {echt}");
    }

    [Theory]
    [MemberData(nameof(Rekenbestanden))]
    public void Staafkrachten_en_reacties_gelijk_aan_Python(string naam)
    {
        var d = Lees(naam);
        var t = VwpFile.FromJson(d["model"]!.ToJsonString());
        Assert.Equal(d["bepaaldheid"]!.GetValue<int>(), t.GetDeterminacy().Degree);
        var r = d["methode"]!.GetValue<string>() == "fem" ? TrussSolver.SolveStiffness(t) : TrussSolver.SolveEquilibrium(t);
        foreach (var rij in d["staafkrachten"]!.AsArray())
        {
            var a = rij![0]!.GetValue<string>();
            var b = rij[1]!.GetValue<string>();
            var m = t.FindMember(a, b);
            Assert.True(m.HasValue, $"staaf {a}-{b} ontbreekt");
            Gelijk(rij[2]!.GetValue<double>(), r.Forces[m!.Value], $"{naam} staaf {a}-{b}");
        }
        var reacties = r.Reactions.ToDictionary(x => x.Label, x => x.Value);
        foreach (var rij in d["reacties"]!.AsArray())
            Gelijk(rij![1]!.GetValue<double>(), reacties[rij[0]!.GetValue<string>()], $"{naam} reactie {rij[0]}");
    }

    [Fact]
    public void Automatisch_kiest_de_juiste_methode()
    {
        var t = Templates.Warren();
        Assert.Contains("knopen", TrussSolver.SolveAuto(t).Method);
        var k = Templates.KuboPortaal(benen: 4);
        Assert.True(k.GetDeterminacy().Degree > 0);
        var r = TrussSolver.SolveAuto(k);
        Assert.Contains("stijfheid", r.Method);
        Assert.NotNull(r.Displacements);
        // evenwicht: som van de reacties = som van de lasten
        double ry = r.Reactions.Sum(x => x.Direction.Y * x.Value);
        double fy = k.Loads.Values.Sum(v => v.Y);
        Gelijk(-fy, ry, "som Fy");
    }

    [Fact]
    public void Mechanisme_geeft_een_nette_melding()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 1, 0); t.AddNode("C", 1, 1); t.AddNode("D", 0, 1);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("C", "D"); t.AddMember("D", "A");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.AddLoad("C", 1, 0);
        Assert.Throws<InvalidOperationException>(() => TrussSolver.SolveEquilibrium(t));
        Assert.Throws<InvalidOperationException>(() => TrussSolver.SolveStiffness(t));
    }

    [Theory]
    [MemberData(nameof(Eisenbestanden))]
    public void Eisencontrole_gelijk_aan_Python(string naam)
    {
        var d = Lees(naam);
        var t = VwpFile.FromJson(d["model"]!.ToJsonString());
        Assert.NotNull(t.Eisen);
        var c = t.Eisen!.Check(t);
        foreach (var rij in d["eisen_controle"]!.AsArray())
        {
            var n = rij![0]!.GetValue<string>();
            var x = c.Single(y => y.Name == n);
            Assert.True(rij[1]!.GetValue<bool>() == x.Ok, $"{naam} eis '{n}': verwacht {rij[1]}, kreeg {x.Ok} ({x.Text})");
        }
    }

    [Theory]
    [InlineData("KUBO")]
    [InlineData("Octatube")]
    [InlineData("Mammoet")]
    public void Projectsjabloon_gelijk_aan_Python(string project)
    {
        var d = Lees("project_" + project);
        var py = VwpFile.FromJson(d["model"]!.ToJsonString());
        // the requirements as the Python version had them (KUBO: tube hung under the truss; the C# default now has it inside)
        var t = Templates.Project(py.Eisen ?? Requirements.Default(project));
        Assert.Equal(py.NodeNames.OrderBy(x => x), t.NodeNames.OrderBy(x => x));
        foreach (var n in py.NodeNames)
        {
            Gelijk(py.P(n).X, t.P(n).X, $"{project} {n}.x");
            Gelijk(py.P(n).Y, t.P(n).Y, $"{project} {n}.y");
        }
        Assert.Equal(py.Members.Count, t.Members.Count);
        foreach (var m in py.Members) Assert.True(t.FindMember(m.A, m.B).HasValue, $"{project}: staaf {m} ontbreekt");
        Assert.Equal(py.SupportsByNode.OrderBy(x => x.Key), t.SupportsByNode.OrderBy(x => x.Key));
        Assert.True(t.Eisen!.GeometryOk(t));
    }

    [Fact]
    public void Bestand_heen_en_terug_bewaart_alles()
    {
        var t = Templates.Project("Octatube");
        t.Extra = new JsonObject { ["lastgevallen"] = new JsonObject { ["G"] = 1 }, ["staafnamen"] = true };
        t.Profiles[t.Members[0]] = "K 20x20x1.5";
        var json = VwpFile.ToJson(t);
        var u = VwpFile.FromJson(json);
        Assert.Equal(t.NodeNames, u.NodeNames);
        Assert.Equal(t.Members, u.Members);
        Assert.Equal(t.Loads, u.Loads);
        Assert.Equal("K 20x20x1.5", u.Profiles[u.Members[0]]);
        Assert.Equal(70.0, u.Eisen!.Massa);
        Assert.Equal(2, u.Eisen.VrijeRuimtes.Count);
        Assert.True(u.Extra!["staafnamen"]!.GetValue<bool>());
        Assert.NotNull(u.Extra["lastgevallen"]);
    }

    [Fact]
    public void Afronden_zoals_Python()
    {
        Assert.Equal(0.973, Templates.PyRound(0.91 + (1.16 - 0.91) * 1 / 4, 3));
        Assert.Equal(new[] { 0.91, 0.973, 1.035, 1.097, 1.16 }, Templates.Reeks(0.91, 1.16, 5));
    }
}
