using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Design allowance for imperfect joints (AnalysisSettings.JointEccentricityMm).</summary>
public class JointEccentricityTests
{
    [Fact]
    public void Allowance_lowers_only_the_compression_capacity()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("C", 0.2, 0.2);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["C"] = new Vec3(0, -0.5, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        var d0 = DesignCheck.Run(t, Optimizer.Steel, new AnalysisSettings { JointEccentricityMm = 0 });
        var d1 = DesignCheck.Run(t, Optimizer.Steel, new AnalysisSettings { JointEccentricityMm = 1.0 });
        foreach (var m in t.Members)
        {
            var a = d0.Members.Single(x => x.Member == m).Check!;
            var b = d1.Members.Single(x => x.Member == m).Check!;
            if (a.Trek) Assert.Equal(a.Cap, b.Cap, 9);
            else Assert.True(b.Cap < a.Cap * 0.95, $"{m}: {b.Cap} vs {a.Cap}");
        }
    }

    [Fact]
    public void Mammoet_design_with_1_mm_allowance_holds_the_test_load_in_the_Monte_Carlo()
    {
        var e = Requirements.Default("Mammoet");
        var t = DesignGenerator.Layouts(e, 1, false)[0].Model;
        t.Eisen = e.Clone();
        double P5(double je)
        {
            var a = new AnalysisSettings { JointEccentricityMm = je };
            // every shape, as before the angles-only rule for direct bolting: this test is about the joint allowance, and with
            // angles only the foot of the crane needs more than one node bolt (see GeneratorTests)
            var o = new OptimizerSettings();
            var opt = Optimizer.Run(t, Optimizer.Steel, a, o, candidates: Optimizer.Candidates(o));
            Assert.True(opt.Valid);
            return Robustness.Run(opt.Model, Optimizer.Steel, a, new SheetSettings(), new RobustSettings { Samples = 200 }).P5;
        }
        double zonder = P5(0), met = P5(1.0);
        Assert.True(zonder < met, $"{zonder:0.0} vs {met:0.0}");   // the allowance makes the members ready for imperfect joints
        Assert.True(met >= 70);
    }
}
