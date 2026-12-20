using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Monte Carlo with the node bolt in the weakest link and the failure sequence.</summary>
public class RobustProgressiveTests
{
    static RobustSettings R(int n = 60) => new() { Samples = n, Seed = 7 };

    static Truss Driehoek()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("C", 0.2, 0.2);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["C"] = new Vec3(0, -0.2, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        return t;
    }

    static Truss Vierkant()
    {
        // square panel with both diagonals: one degree statically indeterminate
        var t = new Truss(2);
        // a tall panel: long, slender diagonals that buckle well before the tension diagonal fails
        t.AddNode("A", 0, 0); t.AddNode("B", 0.3, 0); t.AddNode("C", 0.3, 0.8); t.AddNode("D", 0, 0.8);
        foreach (var (a, b) in new[] { ("A", "B"), ("B", "C"), ("C", "D"), ("D", "A"), ("A", "C"), ("B", "D") }) t.AddMember(a, b);
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.AddLoad("C", 0.1, 0, 0);                   // shear on the panel: one diagonal in tension, the other in compression
        // a strong frame and light diagonals: the compression diagonal buckles first, then the tension diagonal carries the shear
        foreach (var m in t.Members) t.Profiles[m] = m.Has("A") && m.Has("C") || m.Has("B") && m.Has("D") ? "ST hoek 15x15x1" : "ST hoek 30x30x1.5";
        return t;
    }

    [Fact]
    public void A_determinate_truss_collapses_at_the_first_failure()
    {
        var res = Robustness.Run(Driehoek(), Optimizer.Steel, new AnalysisSettings(), new SheetSettings(), R());
        Assert.Equal(res.FailureKg.Count, res.CollapseKg.Count);
        for (int i = 0; i < res.FailureKg.Count; i++) Assert.Equal(res.FailureKg[i], res.CollapseKg[i], 9);
        Assert.NotEmpty(res.Sequences);
    }

    [Fact]
    public void An_indeterminate_truss_can_carry_more_after_the_first_member_fails()
    {
        // node bolts off here: this test is about the members (the node bolt would end the sequence)
        var rs = R(); rs.NodeBolts = false;
        var res = Robustness.Run(Vierkant(), Optimizer.Steel, new AnalysisSettings(), new SheetSettings(), rs);
        Assert.All(Enumerable.Range(0, res.FailureKg.Count), i => Assert.True(res.CollapseKg[i] >= res.FailureKg[i] - 1e-9));
        Assert.Contains(Enumerable.Range(0, res.FailureKg.Count), i => res.CollapseKg[i] > res.FailureKg[i] + 1e-6);
        Assert.True(res.CollapseP50 >= res.P50);
        Assert.Contains(res.Sequences.Keys, k => k.Contains(" > "));
        // off: no sequence
        var r = R(); r.Progressive = false; r.NodeBolts = false;
        Assert.Empty(Robustness.Run(Vierkant(), Optimizer.Steel, new AnalysisSettings(), new SheetSettings(), r).CollapseKg);
    }

    [Fact]
    public void The_node_bolt_counts_in_the_weakest_link()
    {
        var a = new AnalysisSettings();
        a.Connections.BoltFub = 150;                 // a very weak bolt: the node bolt (external force + members) governs somewhere
        var met = Robustness.Run(Driehoek(), Optimizer.Steel, a, new SheetSettings(), R());
        var r = R(); r.NodeBolts = false;
        var zonder = Robustness.Run(Driehoek(), Optimizer.Steel, a, new SheetSettings(), r);
        for (int i = 0; i < met.FailureKg.Count; i++) Assert.True(met.FailureKg[i] <= zonder.FailureKg[i] + 1e-9);
        Assert.Contains(met.WeakModes.Values, v => v == "node bolt");
        Assert.Contains(met.WeakSpots.Keys, k => k.StartsWith("node "));
    }

    [Fact]
    public void It_says_when_the_node_bolts_cannot_be_included()
    {
        var t = Driehoek();
        foreach (var m in t.Members) t.Profiles[m] = "ST 2L 15x15x1";          // double angles: no bolted model
        var res = Robustness.Run(t, Optimizer.Steel, new AnalysisSettings(), new SheetSettings(), R(10));
        Assert.Contains(res.Notes, n => n.StartsWith("Node bolts not included"));
        Assert.Empty(Robustness.Run(Driehoek(), Optimizer.Steel, new AnalysisSettings(), new SheetSettings(), R(10)).Notes);
    }
}

/// <summary>The Monte Carlo is capped at the elastic buckling load of the whole truss.</summary>
public class RobustGlobalBucklingTests
{
    [Fact]
    public void Octatube_3D_buckles_as_a_whole_far_below_what_the_members_carry()
    {
        var t = SmalleOctatube.Maak(true);
        var a = new AnalysisSettings();
        var m = Optimizer.Run(t, Optimizer.Steel, a, new OptimizerSettings()).Model;
        double ag = VakwerkFBD.Core.Design.StabilityCheck.AlphaCrGlobal(m, Optimizer.Steel, a, VakwerkFBD.Core.Solver.JointType.SemiRigid);
        Assert.True(ag < 1);
        var off = Robustness.Run(m, Optimizer.Steel, a, new SheetSettings(), new RobustSettings { Samples = 100, GlobalBuckling = false });
        var on = Robustness.Run(m, Optimizer.Steel, a, new SheetSettings(), new RobustSettings { Samples = 100, KnownAlphaCrGlobal = ag });
        Assert.True(off.P5 > 70);
        Assert.True(on.P50 < 0.5 * off.P50);
        Assert.Equal(1.0, on.WeakSpots[Robustness.WholeTruss], 9);
        Assert.InRange(on.P50 / (ag * a.SafetyFactor * on.AppliedKg), 0.9, 1.1);   // λ_cr ≈ αcr · γ, spread by E
        Assert.All(on.CollapseKg, c => Assert.True(c <= ag * a.SafetyFactor * on.AppliedKg * 1.2));
    }

    [Fact]
    public void A_truss_whose_global_mode_is_far_above_its_strength_is_not_changed()
    {
        var e = VakwerkFBD.Core.Project.Requirements.Default("Mammoet");
        var t = DesignGenerator.Layouts(e, 1, false)[0].Model;
        t.Eisen = e.Clone();
        var a = new AnalysisSettings();
        var m = Optimizer.Run(t, Optimizer.Steel, a, new OptimizerSettings()).Model;
        var off = Robustness.Run(m, Optimizer.Steel, a, new SheetSettings(), new RobustSettings { Samples = 100, GlobalBuckling = false });
        var on = Robustness.Run(m, Optimizer.Steel, a, new SheetSettings(), new RobustSettings { Samples = 100 });
        Assert.True(on.AlphaCrGlobal is null or > 5);
        Assert.Equal(off.FailureKg, on.FailureKg);
    }

    [Fact]
    public void Quick_global_alpha_is_close_to_the_full_analysis()
    {
        var t = SmalleOctatube.Maak(false);
        var a = new AnalysisSettings();
        var m = Optimizer.Run(t, Optimizer.Steel, a, new OptimizerSettings()).Model;
        var jt = VakwerkFBD.Core.Solver.JointType.SemiRigid;
        double quick = VakwerkFBD.Core.Design.StabilityCheck.AlphaCrGlobal(m, Optimizer.Steel, a, jt);
        double full = VakwerkFBD.Core.Design.StabilityCheck.AlphaCrGlobal(m, Optimizer.Steel, a, jt, 0);
        Assert.InRange(quick / full, 1.0 - 1e-6, 1.10);         // fewer elements: a little stiffer, within 10 %
    }
}

/// <summary>The first Octatube layout as the generator built it before the left legs were spread over the base plate: the feet
/// 30 mm apart, so the roof sways as a whole (αcr far below 1 in 3D). The tests of the global buckling use it on purpose.</summary>
static class SmalleOctatube
{
    public static Model.Truss Maak(bool d3)
    {
        var e = VakwerkFBD.Core.Project.Requirements.Default("Octatube");
        var t = DesignGenerator.Layouts(e, 1, false)[0].Model;
        t.Eisen = e.Clone();
        t.MoveNode("V1", new Model.Vec3(t.P("B0").X, 0, 0));
        if (!d3) return t;
        var t3 = DesignGenerator.To3D(t, DesignGenerator.PlaneSpacings(1)[0]);
        t3.Eisen = e.Clone();
        return t3;
    }
}

/// <summary>The generated (wide) Octatube does not sway: αcr well above 1 in 3D and above 3 in 2D, and it holds the test load.</summary>
public class OctatubeLegTests
{
    [Xunit.Fact]
    public void The_wide_left_legs_keep_the_Octatube_roof_from_swaying()
    {
        var e = VakwerkFBD.Core.Project.Requirements.Default("Octatube");
        var a = new AnalysisSettings();
        var jt = VakwerkFBD.Core.Solver.JointType.SemiRigid;
        foreach (bool d3 in new[] { false, true })
        {
            var t = DesignGenerator.Layouts(e, 1, d3)[0].Model;
            t.Eisen = e.Clone();
            Xunit.Assert.True(t.P("V1").X - t.P("V3").X > 0.1);                       // the feet use the base plate
            var m = Optimizer.Run(t, Optimizer.Steel, a, new OptimizerSettings()).Model;
            double ag = VakwerkFBD.Core.Design.StabilityCheck.AlphaCrGlobal(m, Optimizer.Steel, a, jt);
            Xunit.Assert.True(ag > (d3 ? 2 : 3), $"{(d3 ? "3D" : "2D")}: αcr {ag:0.00}");
            double ag0 = VakwerkFBD.Core.Design.StabilityCheck.AlphaCrGlobal(Optimizer.Run(SmalleOctatube.Maak(d3), Optimizer.Steel, a, new OptimizerSettings()).Model, Optimizer.Steel, a, jt);
            Xunit.Assert.True(ag > 2 * ag0, $"{ag:0.00} vs narrow {ag0:0.00}");
            Xunit.Assert.True(Robustness.Run(m, Optimizer.Steel, a, new SheetSettings(), new RobustSettings { Samples = 100 }).P5 >= 70);
        }
    }
}
