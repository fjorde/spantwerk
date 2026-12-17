using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Test-day summary: prediction as a range, deflection with slip and the brief's rules.</summary>
public class TestDayTests
{
    [Fact]
    public void A_KUBO_design_gets_a_range_a_deflection_and_the_requirements()
    {
        var e = Requirements.Default("KUBO");
        var t = DesignGenerator.Layouts(e, 1)[0].Model;
        t.Eisen = e.Clone();
        var a = new AnalysisSettings();
        var opt = Optimizer.Run(t, Optimizer.Steel, a, new OptimizerSettings());
        var r = TestDay.Run(opt.Model, Optimizer.Steel, a, null, new RobustSettings { Samples = 40 });
        Assert.Equal(80, r.LimitMm);
        Assert.Equal(70, r.RequiredKg);
        Assert.True(r.P5Kg > 0 && r.P5Kg <= r.P50Kg && r.P50Kg <= r.CollapseP50Kg + 1e-9);
        Assert.True(Math.Abs(r.WithSlipMm) >= Math.Abs(r.ElasticMm) - 1e-9);
        Assert.True(Math.Abs(r.WorstSlipMm) >= Math.Abs(r.WithSlipMm) - 1e-9);
        Assert.NotEmpty(r.Requirements);
        Assert.Contains(r.Requirements, q => q.Name == "Doorzakking");
        Assert.NotNull(r.Governing);
        Assert.NotEqual("", r.WeakSpot);
    }
}
