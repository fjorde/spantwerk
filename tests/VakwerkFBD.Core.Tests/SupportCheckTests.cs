using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Supports and the M10 anchors on the base plate (EN 1993-1-8 table 3.4).</summary>
public class SupportCheckTests
{
    [Fact]
    public void A_symmetric_triangle_rests_on_its_supports_without_uplift()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("C", 0.2, 0.2);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["C"] = new Vec3(0, -1.0, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        var a = new AnalysisSettings { IncludeSelfWeight = false, DynamicFactor = 1.0 };
        var r = CheckReport.Run(t, Optimizer.Steel, a);
        Assert.Equal(2, r.Supports.Count);
        Assert.All(r.Supports, s => Assert.Equal(0.5 * a.SafetyFactor, s.Vertical, 6));    // half the load each, × safety factor
        Assert.All(r.Supports, s => Assert.False(s.Lifts));
        // M10 8.8: Fv,Rd = 0.6 · 800 · 58 / 1.25 = 22.3 kN, Ft,Rd = 0.9 · 800 · 58 / 1.25 = 33.4 kN
        Assert.Equal(22.272, r.Supports[0].ShearRd, 3);
        Assert.Equal(33.408, r.Supports[0].TensionRd, 3);
        Assert.Equal(2, r.Group(CheckReport.Support).Count());
    }

    [Fact]
    public void The_back_foot_of_the_Mammoet_crane_is_pulled_up()
    {
        // the cantilever over the water tips the crane: the foot away from the water carries tension
        var e = Requirements.Default("Mammoet");
        var t = DesignGenerator.Layouts(e, 1)[0].Model;
        t.Eisen = e.Clone();
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 20x20x1.5";
        var r = CheckReport.Run(t, Optimizer.Steel, new AnalysisSettings(), stability: null);
        Assert.Contains(r.Supports, s => s.Lifts);
        Assert.Contains(r.Notes, n => n.StartsWith("Supports:") && n.Contains("uplift"));
        var achter = r.Supports.Single(s => s.Lifts);
        Assert.Equal(achter.Shear / achter.ShearRd + achter.Uplift / (1.4 * achter.TensionRd), achter.Util, 9);
        Assert.True(achter.Util < 1);                               // one M10 easily holds 70 kg × 1.5
    }
}
