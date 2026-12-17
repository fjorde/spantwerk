using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>One bolt per node clamping all members (the bolted SolidWorks model): plane shear, packing factor and bearing.</summary>
public class NodeBoltTests
{
    static Truss Driehoek()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("C", 0.2, 0.2);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["C"] = new Vec3(0, -1.0, 0);                     // 1 kN down
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        return t;
    }

    [Fact]
    public void Packing_factor_follows_EN_1993_1_8()
    {
        Assert.Equal(1.0, NodeBoltCheck.BetaP(5, 1.5));          // 1.5 mm < d/3
        Assert.Equal(45.0 / 49.0, NodeBoltCheck.BetaP(5, 3.0), 12);
        Assert.True(NodeBoltCheck.BetaP(5, 100) > 0);
    }

    [Fact]
    public void Node_with_two_members_shears_the_bolt_with_the_external_force()
    {
        var t = Driehoek();
        var r = TrussSolver.SolveAuto(t);
        var c = new ConnectionSettings { BoltDiameter = 5, BoltFub = 1000, EndDistance = 10 };
        var model = BoltedAssembly.Plan(t, new BoltSpec(), c);
        Assert.Empty(model.Problems);
        var res = NodeBoltCheck.Run(t, model, r.Forces, c, Optimizer.Steel);
        var top = res.Single(x => x.Node == "C");
        // members AC and BC carry 1/√2 kN each; their sum balances the 1 kN load; the worst plane carries 1 kN
        Assert.Equal(1.0, top.MaxShearKN, 6);
        Assert.Equal(0.5 * 1000 * 14.2 / 1.25 / 1000.0 * top.BetaP, top.ShearCapacityKN, 9);
        Assert.All(top.Bearings, b => Assert.Equal(Math.Sqrt(0.5), b.ForceKN, 6));
        Assert.True(top.Util < 1);
        Assert.Equal(3, res.Count);
    }
}
