using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Solver;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>The check overview includes the stability of the whole truss: a design can pass every member check and still sway.</summary>
public class CheckReportStabilityTests
{
    // the designs as found before the 1 mm joint allowance became the default
    static AnalysisSettings A => new() { JointEccentricityMm = 0 };

    static Model.Truss Design(string name, bool d3 = false)
    {
        var e = Requirements.Default(name);
        var t = DesignGenerator.Layouts(e, 1, d3)[0].Model;
        t.Eisen = e.Clone();
        return Optimizer.Run(t, Optimizer.Steel, A, new OptimizerSettings()).Model;
    }

    [Fact]
    public void Octatube_passes_the_member_checks_but_not_stability()
    {
        // the narrow left legs of the old generator (see SmalleOctatube): the generated layouts no longer sway
        var t = Optimizer.Run(SmalleOctatube.Maak(false), Optimizer.Steel, A, new OptimizerSettings()).Model;
        var r = CheckReport.Run(t, Optimizer.Steel, A);
        Assert.All(r.Group(CheckReport.Member), x => Assert.True(x.Ok));
        var whole = r.Group(CheckReport.StabilityGroup).Single(x => x.Item == "whole truss");
        Assert.InRange(whole.Capacity, 1.0, 3.0);                   // αcr: sensitive to sway
        Assert.Contains(r.Group(CheckReport.StabilityGroup), x => !x.Ok);
        Assert.False(r.Ok);
        Assert.NotNull(r.Stability);
        var td = TestDay.Run(t, Optimizer.Steel, A, null, new RobustSettings { Samples = 20 });
        Assert.Equal(whole.Capacity, td.AlphaCr!.Value, 9);
        Assert.Contains(td.Notes, n => n.StartsWith("Stability: αcr"));
    }

    [Fact]
    public void KUBO_2D_is_stable_and_the_check_can_be_left_out()
    {
        var t = Design("KUBO");
        var r = CheckReport.Run(t, Optimizer.Steel, A);
        Assert.True(r.Group(CheckReport.StabilityGroup).Single(x => x.Item == "whole truss").Capacity > 10);
        var r0 = CheckReport.Run(t, Optimizer.Steel, A, null, null);
        Assert.Empty(r0.Group(CheckReport.StabilityGroup));
        Assert.Null(r0.Stability);
    }

    [Fact]
    public void KUBO_3D_is_checked_quickly_and_sways()
    {
        var t = Design("KUBO", true);
        Assert.True(t.Members.Count > 100);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = CheckReport.Run(t, Optimizer.Steel, A);
        Assert.True(sw.Elapsed.TotalSeconds < 60, $"{sw.Elapsed.TotalSeconds} s");   // was about 2 minutes with the dense eigen solver
        var whole = r.Group(CheckReport.StabilityGroup).Single(x => x.Item == "whole truss");
        Assert.InRange(whole.Capacity, 1.0, 3.0);
        Assert.False(r.Ok);
    }

    [Fact]
    public void Subspace_iteration_gives_the_same_buckling_modes_as_the_dense_solver()
    {
        // KUBO 2D with 4 elements per member: about 600 unknowns, so the default is subspace iteration
        var t = Design("KUBO");
        var c = FrameCheck.Loaded(t, Optimizer.Steel, A, Solver.JointType.SemiRigid, 1.5, out var o);
        var sub = Solver.StabilitySolver.Buckling(c, o, 12, 0, dense: false);
        var full = Solver.StabilitySolver.Buckling(c, o, 12, 0, dense: true);
        Assert.True(sub.Dofs > Solver.StabilitySolver.DenseEigenMax);
        Assert.Equal(12, sub.Modes.Count);
        for (int k = 0; k < 12; k++)
        {
            Assert.Equal(full.Modes[k].Lambda, sub.Modes[k].Lambda, 1e-6 * full.Modes[k].Lambda);
            Assert.Equal(full.Modes[k].Global, sub.Modes[k].Global);
        }
        foreach (var (m, ncr) in full.Ncr)
            if (ncr is double v) Assert.Equal(v, sub.Ncr[m]!.Value, 1e-6 * v);
    }
}
