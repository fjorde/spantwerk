using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using Xunit;

namespace VakwerkFBD.Core.Tests;

public class SkewLoadTests
{
    /// <summary>Triangle on two supports with a load on both bottom nodes beside the middle.</summary>
    static Truss Paar()
    {
        var t = new Truss(2);
        foreach (var (n, x, y) in new[] { ("A", 0.0, 0.0), ("P", 0.4, 0), ("Q", 0.6, 0), ("B", 1.0, 0), ("T", 0.4, 0.3), ("U", 0.6, 0.3) }) t.AddNode(n, x, y);
        foreach (var (a, b) in new[] { ("A", "P"), ("P", "Q"), ("Q", "B"), ("A", "T"), ("T", "U"), ("U", "B"), ("P", "T"), ("Q", "U"), ("P", "U") }) t.AddMember(a, b);
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.AddLoad("P", 0, -0.3); t.AddLoad("Q", 0, -0.3);
        return t;
    }

    [Fact]
    public void Shift_moves_the_share_and_a_slanting_pull_adds_F_tan_phi()
    {
        var t = Paar();
        Assert.Empty(SkewLoad.Positions(t, new AnalysisSettings()));
        var s = SkewLoad.Positions(t, new AnalysisSettings { SkewMm = 20, SkewDegrees = 2 });
        Assert.Equal(4, s.Count);
        Assert.Equal(-0.24, s[0].Model.Loads["P"].Y, 9);                       // 0.3 - 0.6 x 20/200
        Assert.Equal(-0.36, s[0].Model.Loads["Q"].Y, 9);
        Assert.Equal(-0.36, s[1].Model.Loads["P"].Y, 9);
        Assert.Equal(0.6 * Math.Tan(2 * Math.PI / 180), s[2].Model.Loads.Values.Sum(v => v.X), 9);
        Assert.All(s, x => Assert.Equal(-0.6, x.Model.Loads.Values.Sum(v => v.Y), 9));
        // never outside the two nodes
        var ver = SkewLoad.Positions(t, new AnalysisSettings { SkewMm = 400 });
        Assert.Equal(0, ver[0].Model.Loads["P"].Y, 9);
        Assert.Equal(-0.6, ver[0].Model.Loads["Q"].Y, 9);
        // opposite positions: the changes cancel (used by the optimizer)
        for (int i = 0; i < s.Count; i += 2)
            foreach (var n in t.Loads.Keys)
                Assert.Equal(0, (s[i].Model.Loads[n] + s[i + 1].Model.Loads[n] - t.Loads[n] * 2).Length, 12);
    }

    [Fact]
    public void In_3D_the_load_also_shifts_between_the_planes_and_pulls_sideways()
    {
        var t = DesignGenerator.Layouts(Requirements.Default("Octatube"), 1, true)[0].Model;
        var s = SkewLoad.Positions(t, new AnalysisSettings { SkewMm = 10, SkewDegrees = 2 });
        Assert.Equal(6, s.Count);                                              // planes ±, x ±, y ±
        Assert.Contains(s, x => x.Name.Contains("back plane"));
        Assert.Contains(s, x => Math.Abs(x.Model.Loads.Values.Sum(v => v.Y)) > 1e-3);
    }

    [Theory]
    [InlineData("KUBO", false)]
    [InlineData("KUBO", true)]
    [InlineData("Octatube", true)]
    public void Optimizer_sizes_for_the_skewed_load(string project, bool drieD)
    {
        var model = DesignGenerator.Layouts(Requirements.Default(project), 1, drieD)[0].Model;
        var o = new OptimizerSettings { RespectSheets = false };
        var scheef = new AnalysisSettings { SkewMm = 10, SkewDegrees = 4 };
        var recht = Optimizer.Run(model, Optimizer.Steel, new AnalysisSettings(), o);
        Assert.True(recht.Valid);
        Assert.Null(recht.SkewUtil);
        Assert.True(SkewLoad.MaxUtil(recht.Model, Optimizer.Steel, scheef, o.Sheets) > 1);   // the centred design fails askew
        var met = Optimizer.Run(model, Optimizer.Steel, scheef, o);
        Assert.True(met.Valid);
        Assert.InRange(met.SkewUtil!.Value, 0.5, 1 + 1e-6);
        var rijen = CheckReport.Run(met.Model, Optimizer.Steel, scheef, o.Sheets, null).Group(CheckReport.Skew).ToList();
        Assert.NotEmpty(rijen);
        Assert.All(rijen, r => Assert.True(r.Ok, $"{r.Item} {r.Check} {r.Util:0.00}"));
    }

    [Fact]
    public void Built_copies_get_a_random_skew_that_keeps_the_vertical_load()
    {
        var t = Paar();
        var a = new AnalysisSettings { SkewMm = 20, SkewDegrees = 2 };
        var ch = SkewLoad.Changes(t, a);
        Assert.Equal(2, ch.Count);
        var rng = new Random(1);
        double max = 0.6 * Math.Tan(2 * Math.PI / 180);
        for (int i = 0; i < 200; i++)
        {
            var l = SkewLoad.Draw(t, ch, rng);
            Assert.Equal(-0.6, l.Values.Sum(v => v.Y), 9);
            Assert.InRange(l["P"].Y, -0.36 - 1e-9, -0.24 + 1e-9);
            Assert.InRange(l.Values.Sum(v => v.X), -max - 1e-9, max + 1e-9);
        }
    }

    [Fact]
    public void Robustness_is_lower_with_a_skewed_load_in_3D()
    {
        var o = new OptimizerSettings { RespectSheets = false };
        var m = Optimizer.Run(DesignGenerator.Layouts(Requirements.Default("KUBO"), 1, true)[0].Model, Optimizer.Steel, new AnalysisSettings(), o).Model;
        var r = new RobustSettings { Samples = 100, GlobalBuckling = false };
        var recht = Robustness.Run(m, Optimizer.Steel, new AnalysisSettings(), o.Sheets, r);
        var scheef = Robustness.Run(m, Optimizer.Steel, new AnalysisSettings { SkewMm = 10, SkewDegrees = 2 }, o.Sheets, r);
        Assert.Equal(recht.NominalKg, scheef.NominalKg, 6);
        Assert.True(scheef.P5 < recht.P5);
    }
}
