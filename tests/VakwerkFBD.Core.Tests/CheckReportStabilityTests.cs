using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Solver;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>The check overview includes the stability of the whole truss: a design can pass every member check and still sway.</summary>
public class CheckReportStabilityTests
{
    static Model.Truss Design(string name, bool d3 = false)
    {
        var e = Requirements.Default(name);
        var t = DesignGenerator.Layouts(e, 1, d3)[0].Model;
        t.Eisen = e.Clone();
        return Optimizer.Run(t, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings()).Model;
    }

    [Fact]
    public void Octatube_passes_the_member_checks_but_not_stability()
    {
        var t = Design("Octatube");
        var r = CheckReport.Run(t, Optimizer.Steel, new AnalysisSettings());
        Assert.All(r.Group(CheckReport.Member), x => Assert.True(x.Ok));
        var whole = r.Group(CheckReport.StabilityGroup).Single(x => x.Item == "whole truss");
        Assert.InRange(whole.Capacity, 1.0, 3.0);                   // αcr: sensitive to sway
        Assert.Contains(r.Group(CheckReport.StabilityGroup), x => !x.Ok);
        Assert.False(r.Ok);
        Assert.NotNull(r.Stability);
        var td = TestDay.Run(t, Optimizer.Steel, new AnalysisSettings(), null, new RobustSettings { Samples = 20 });
        Assert.Equal(whole.Capacity, td.AlphaCr!.Value, 9);
        Assert.Contains(td.Notes, n => n.StartsWith("Stability: αcr"));
    }

    [Fact]
    public void KUBO_2D_is_stable_and_the_check_can_be_left_out()
    {
        var t = Design("KUBO");
        var r = CheckReport.Run(t, Optimizer.Steel, new AnalysisSettings());
        Assert.True(r.Group(CheckReport.StabilityGroup).Single(x => x.Item == "whole truss").Capacity > 10);
        var r0 = CheckReport.Run(t, Optimizer.Steel, new AnalysisSettings(), null, null);
        Assert.Empty(r0.Group(CheckReport.StabilityGroup));
        Assert.Null(r0.Stability);
    }

    [Fact]
    public void Large_models_get_a_note_instead_of_a_long_wait()
    {
        var t = Design("KUBO", true);
        Assert.True(t.Members.Count > CheckReport.StabilityMaxMembers);
        var r = CheckReport.Run(t, Optimizer.Steel, new AnalysisSettings());
        Assert.Empty(r.Group(CheckReport.StabilityGroup));
        Assert.Contains(r.Notes, n => n.StartsWith("Stability: not in this overview"));
    }
}
