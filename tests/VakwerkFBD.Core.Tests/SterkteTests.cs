using System.Text.Json.Nodes;
using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Profieldatabase, staaftoets en materiaaladvies vergeleken met de Python-versie.</summary>
public class SterkteTests
{
    static string Map => Path.Combine(AppContext.BaseDirectory, "Referentie");

    static void Gelijk(double verwacht, double echt, string wat, double rel = 1e-7)
    {
        Assert.True(Math.Abs(verwacht - echt) <= rel * Math.Max(1.0, Math.Abs(verwacht)), $"{wat}: verwacht {verwacht}, kreeg {echt}");
    }

    [Fact]
    public void Profielen_gelijk_aan_Python()
    {
        var d = JsonNode.Parse(File.ReadAllText(Path.Combine(Map, "profielen.json")))!.AsObject();
        var py = d["profielen"]!.AsArray();
        Assert.Equal(py.Count, Profielen.Alle.Count);
        Assert.Equal(py.Select(x => x!["naam"]!.GetValue<string>()), Profielen.Alle.Select(p => p.Naam));
        foreach (var x in py)
        {
            var n = x!["naam"]!.GetValue<string>();
            var p = Profielen.Zoek(n)!;
            Assert.Equal(x["fam"]!.GetValue<string>(), p.Fam);
            Gelijk(x["A"]!.GetValue<double>(), p.A, n + " A");
            Gelijk(x["Iy"]!.GetValue<double>(), p.Iy, n + " Iy");
            Gelijk(x["Iz"]!.GetValue<double>(), p.Iz, n + " Iz");
            Gelijk(x["Imin"]!.GetValue<double>(), p.Imin, n + " Imin");
            Gelijk(x["i"]!.GetValue<double>(), p.I, n + " i");
            if (x["Aeff"] is JsonNode ae) Gelijk(ae.GetValue<double>(), p.Aeff!.Value, n + " Aeff");
            Assert.Equal(x["ext"]!.GetValue<bool>(), p.Ext);
            Assert.Equal(x["project"]!.GetValue<bool>(), p.Project);
        }
        foreach (var kv in d["materialen"]!.AsObject())
        {
            var m = Materialen.Get(kv.Key);
            Gelijk(kv.Value!["fy"]!.GetValue<double>(), m.Fy, kv.Key + " fy");
            Gelijk(kv.Value!["E"]!.GetValue<double>(), m.E, kv.Key + " E");
            Gelijk(kv.Value!["rho"]!.GetValue<double>(), m.Rho, kv.Key + " rho");
            Gelijk(kv.Value!["alpha"]!.GetValue<double>(), m.Alpha, kv.Key + " alpha");
        }
    }

    public static IEnumerable<object[]> Gevallen()
    {
        var d = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Referentie", "materiaaladvies.json")))!.AsArray();
        for (int i = 0; i < d.Count; i++) yield return new object[] { i, d[i]!["naam"]!.GetValue<string>() + " / " + d[i]!["mat"]!.GetValue<string>() };
    }

    [Theory]
    [MemberData(nameof(Gevallen))]
    public void Materiaaladvies_gelijk_aan_Python(int nr, string omschrijving)
    {
        var c = JsonNode.Parse(File.ReadAllText(Path.Combine(Map, "materiaaladvies.json")))!.AsArray()[nr]!;
        var t = VwpFile.FromJson(c["model"]!.ToJsonString());
        t.Profiles.Clear();
        var r = TrussSolver.SolveEquilibrium(t);
        var fams = c["families"] is JsonArray fa ? fa.Select(x => x!.GetValue<string>()).ToArray() : null;
        var adv = MateriaalAdvies.Bereken(t, r.Forces, Materialen.Get(c["mat"]!.GetValue<string>()), fams, uitgebreid: c["uitgebreid"]!.GetValue<bool>());
        var rijen = c["rijen"]!.AsArray();
        Assert.Equal(rijen.Count, adv.Rijen.Count);
        foreach (var rij in rijen)
        {
            var a = rij!["a"]!.GetValue<string>();
            var b = rij["b"]!.GetValue<string>();
            var mijn = adv.Rijen.Single(x => x.Mem.A == a && x.Mem.B == b);
            var verwacht = rij["profiel"]?.GetValue<string>();
            Assert.True(verwacht == mijn.Res?.Prof.Naam, $"{omschrijving} {a}-{b}: verwacht {verwacht}, kreeg {mijn.Res?.Prof.Naam}");
            if (verwacht is not null)
            {
                Gelijk(rij["util"]!.GetValue<double>(), mijn.Res!.Util, $"{omschrijving} {a}-{b} benutting", 1e-6);
                Assert.Equal(rij["maatgevend"]!.GetValue<string>(), mijn.Res.Maatgevend);
            }
        }
        Gelijk(c["totaal"]!.GetValue<double>(), adv.Totaal, omschrijving + " totaal", 1e-6);
        Assert.Equal(c["uniform"]?.GetValue<string>(), adv.Uniform?.Naam);
    }
}
