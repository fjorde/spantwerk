using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Model;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>2D naar 3D (spanten) en de STEP-export, vergeleken met de Python-versie.</summary>
public class ExportTests
{
    static string Map => Path.Combine(AppContext.BaseDirectory, "Referentie");

    [Theory]
    [InlineData("spanten_warren", false)]
    [InlineData("spanten_kubo", true)]
    [InlineData("spanten_pratt_4", false)]
    public void Spanten_naar_3D_gelijk_aan_Python(string naam, bool pythonBraceBug)
    {
        var d = JsonNode.Parse(File.ReadAllText(Path.Combine(Map, naam + ".json")))!.AsObject();
        var t2 = VwpFile.FromJson(d["bron"]!.ToJsonString());
        var py = VwpFile.FromJson(d["model"]!.ToJsonString());
        var stappen = d["stappen"]!.AsArray().Select(x => x!.GetValue<double>()).ToList();
        var (t3, info) = Spanten3D.Maak(t2, d["aantal"]!.GetValue<int>(), stappen);
        Assert.Equal(py.NodeNames.OrderBy(x => x, StringComparer.Ordinal), t3.NodeNames.OrderBy(x => x, StringComparer.Ordinal));
        foreach (var n in py.NodeNames)
            Assert.True((py.P(n) - t3.P(n)).Length < 1e-9, $"{naam}: knoop {n} {py.P(n)} <> {t3.P(n)}");
        var verwacht = py.Members.Select(m => string.CompareOrdinal(m.A, m.B) < 0 ? $"{m.A}|{m.B}" : $"{m.B}|{m.A}").OrderBy(x => x).ToList();
        var echt = t3.Members.Select(m => string.CompareOrdinal(m.A, m.B) < 0 ? $"{m.A}|{m.B}" : $"{m.B}|{m.A}").OrderBy(x => x).ToList();
        Assert.Equal(py.SupportsByNode.OrderBy(x => x.Key), t3.SupportsByNode.OrderBy(x => x.Key));
        if (pythonBraceBug)
        {
            // The Python version braced consecutive outline nodes by x even where no member joins them (KUBO: V1-B1_1,
            // B2-V2_1, ...: a brace straight across the structure). Spantwerk only braces along members or level gaps (two
            // supports on the floor) now, so only the trusses themselves still match Python exactly.
            static bool Binnen(Model.Member m) => m.A.EndsWith("_1") == m.B.EndsWith("_1");
            static string Sleutel(Model.Member m) => string.CompareOrdinal(m.A, m.B) < 0 ? $"{m.A}|{m.B}" : $"{m.B}|{m.A}";
            Assert.Equal(py.Members.Where(Binnen).Select(Sleutel).OrderBy(x => x), t3.Members.Where(Binnen).Select(Sleutel).OrderBy(x => x));
            static string Basis(string n) => n.EndsWith("_1") ? n[..^2] : n;
            var paren = new HashSet<(string, string)>(t2.Members.SelectMany(m => new[] { (m.A, m.B), (m.B, m.A) }));
            foreach (var m in t3.Members.Where(m => !Binnen(m)))
                Assert.True(Basis(m.A) == Basis(m.B) || paren.Contains((Basis(m.A), Basis(m.B))) || Math.Abs(t2.P(Basis(m.A)).Y - t2.P(Basis(m.B)).Y) < 1e-6,
                            $"{naam}: brace {m.A}-{m.B}");
            Assert.True(info.Stabiel || !d["stabiel"]!.GetValue<bool>(), info.Tekst);
            return;
        }
        Assert.Equal(verwacht, echt);
        Assert.Equal(d["gordingen"]!.GetValue<int>(), info.Gordingen);
        Assert.Equal(d["verband"]!.GetValue<int>(), info.Verband);
        Assert.Equal(d["stabiel"]!.GetValue<bool>(), info.Stabiel);
        if (info.Stabiel) Assert.NotEmpty(Solver.TrussSolver.SolveAuto(t3).Forces);
    }

    [Fact]
    public void Afstanden_lezen()
    {
        Assert.Equal(new[] { 4.0, 4.0 }, Spanten3D.ParseStappen("4", 3));
        Assert.Equal(new[] { 4.0, 4.5, 4.0 }, Spanten3D.ParseStappen("4; 4,5; 4", 4));
        Assert.Equal(new[] { 0.25 }, Spanten3D.ParseStappen("0,25", 2));
        Assert.Throws<ArgumentException>(() => Spanten3D.ParseStappen("4; 5", 4));
        Assert.Throws<ArgumentException>(() => Spanten3D.ParseStappen("-1", 2));
    }

    static readonly Regex Getal = new(@"-?\d+\.\d*(E[-+]?\d+)?", RegexOptions.Compiled);

    [Theory]
    [InlineData("step_warren")]
    [InlineData("step_3d")]
    public void Step_gelijk_aan_Python(string naam)
    {
        var t = VwpFile.Load(Path.Combine(Map, naam + ".vwp"));
        var mijn = StepExport.StepTekst(StepExport.Staven(t), t.Title).Split('\n');
        var py = File.ReadAllText(Path.Combine(Map, naam + ".step")).Replace("\r", "").Split('\n');
        Assert.Equal(py.Length, mijn.Length);
        for (int i = 0; i < py.Length; i++)
        {
            if (py[i].StartsWith("FILE_NAME")) continue;
            Assert.Equal(Getal.Replace(py[i], "#"), Getal.Replace(mijn[i], "#"));
            var a = Getal.Matches(py[i]).Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
            var b = Getal.Matches(mijn[i]).Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
            for (int k = 0; k < a.Count; k++)
                Assert.True(Math.Abs(a[k] - b[k]) < 1e-4, $"regel {i + 1}: {py[i]}  <>  {mijn[i]}");
        }
    }

    [Fact]
    public void Step_volumes_zijn_gesloten()
    {
        var t = Project.Templates.Project("KUBO");
        var tekst = StepExport.StepTekst(StepExport.Staven(t), t.Title);
        var oe = Regex.Matches(tekst, @"ORIENTED_EDGE\('',\*,\*,(#\d+),\.(T|F)\.\)");
        var tel = new Dictionary<string, (int t, int f)>();
        foreach (Match m in oe)
        {
            var k = m.Groups[1].Value;
            tel.TryGetValue(k, out var v);
            tel[k] = m.Groups[2].Value == "T" ? (v.t + 1, v.f) : (v.t, v.f + 1);
        }
        Assert.NotEmpty(tel);
        Assert.All(tel, kv => Assert.True(kv.Value.t == 1 && kv.Value.f == 1, $"rand {kv.Key}: {kv.Value}"));
        Assert.Equal(t.Members.Count, Regex.Matches(tekst, "MANIFOLD_SOLID_BREP").Count);
        var swb = StepExport.SwbMacro(StepExport.Staven(t), t.Title);
        Assert.Equal(t.Members.Count, Regex.Matches(swb, "sm.CreateLine").Count);
    }
}
