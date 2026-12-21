using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using Xunit;

namespace VakwerkFBD.Core.Tests;

public class CostEstimateTests
{
    [Fact]
    public void A_bolted_triangle_costs_its_metal_its_workshop_steps_and_its_bolts()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("C", 0.2, 0.2);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["C"] = new Vec3(0, -0.5, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        var p = new CostSettings();
        var r = CostEstimate.Run(t, Optimizer.Steel, new AnalysisSettings(), p);
        Assert.Equal(0, r.Aluminium);
        Assert.True(r.Steel > 0);
        Assert.Equal(3, r.Cuts);                     // three angles
        Assert.Equal(3, r.Folds);                    // one fold each
        Assert.Equal(3, r.Bolts);                    // one node bolt per node
        Assert.True(r.Holes >= 6);
        Assert.Equal(r.Steel * p.SteelPerKg, r.Material, 9);
        Assert.Equal(r.Cuts * p.PerCut + r.Folds * p.PerFold + r.Holes * p.PerHole + r.Notches * p.PerNotch, r.Workshop, 9);
        Assert.Equal(3 * (p.PerBolt + p.AssemblyPerBolt), r.BoltsCost + r.Assembly, 9);
        Assert.Equal(r.Material + r.Workshop + r.BoltsCost + r.Assembly, r.Total, 9);
        // aluminium is dearer per kg but lighter: the same shape costs less in metal here
        foreach (var m in t.Members) t.Profiles[m] = "AL hoek 15x15x1.5";
        var al = CostEstimate.Run(t, Optimizer.Steel, new AnalysisSettings(), p);
        Assert.True(al.Aluminium > 0 && al.Steel == 0);
    }
}
