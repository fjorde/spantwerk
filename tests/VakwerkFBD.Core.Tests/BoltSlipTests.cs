using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Deflection with bolt slip: imposed elongation ±2·fraction·clearance on every loaded member.</summary>
public class BoltSlipTests
{
    static Truss Driehoek()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("C", 0.2, 0.2);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.AddLoad("C", 0, -1.0, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        return t;
    }

    static AnalysisSettings S(double clearance) => new() { IncludeSelfWeight = false, DynamicFactor = 1.0, Connections = { HoleClearance = clearance } };

    [Fact]
    public void Determinate_truss_extra_deflection_is_sum_of_n_times_slip()
    {
        var t = Driehoek();
        var r = BoltSlip.Run(t, Optimizer.Steel, S(0.5), fraction: 0.5);
        Assert.Equal(0.5, r.SlipPerMemberMm, 12);                  // 2 holes x 0.5 x 0.5 mm
        // diagonals in compression get 0.5 mm shorter, the tie 0.5 mm longer; unit-load sum equals the stiffness result
        Assert.Equal(r.Members.Sum(m => m.DeltaMm), r.ExtraMm, 6);
        Assert.True(r.ExtraMm > 0.4);                               // slip adds deflection in the direction of the elastic one
        // forces stay the same in a statically determinate truss
        var el = TrussSolver.SolveStiffness(t, DesignCheck.EA(t, Optimizer.Steel));
        foreach (var p in r.Members) Assert.Equal(el.Forces[p.Member], p.N, 6);
    }

    [Fact]
    public void No_clearance_means_no_slip()
    {
        var r = BoltSlip.Run(Driehoek(), Optimizer.Steel, S(0), fraction: 1);
        Assert.Equal(r.ElasticMm, r.WithSlipMm, 9);
        Assert.Contains(r.Notes, n => n.Contains("clearance is 0"));
    }

    [Fact]
    public void Worst_case_is_twice_the_centred_case_when_no_member_changes_sign()
    {
        var a = BoltSlip.Run(Driehoek(), Optimizer.Steel, S(0.5), fraction: 0.5);
        var b = BoltSlip.Run(Driehoek(), Optimizer.Steel, S(0.5), fraction: 1.0);
        Assert.Equal(2 * a.ExtraMm, b.ExtraMm, 6);
    }

    [Fact]
    public void Indeterminate_truss_converges_and_satisfies_virtual_work()
    {
        // square panel with both diagonals: one degree indeterminate
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.3, 0); t.AddNode("C", 0.3, 0.3); t.AddNode("D", 0, 0.3);
        foreach (var (a, b) in new[] { ("A", "B"), ("B", "C"), ("C", "D"), ("D", "A"), ("A", "C"), ("B", "D") }) t.AddMember(a, b);
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.AddLoad("C", 1.0, -1.0, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        var r = BoltSlip.Run(t, Optimizer.Steel, S(0.5), fraction: 0.5);
        Assert.DoesNotContain(r.Notes, n => n.Contains("did not settle"));
        // δ = Σ n · (N L / EA + e) with the real forces after slip
        var ea = DesignCheck.EA(t, Optimizer.Steel);
        double vw = r.Members.Sum(p => p.n * (p.N * t.Length(p.Member) / ea(p.Member) + p.SlipMm / 1000.0)) * 1000;
        Assert.Equal(r.WithSlipMm, vw, 6);
        Assert.True(r.ExtraMm > 0);
    }
}

public class JointStiffnessTests
{
    [Fact]
    public void One_M5_end_follows_table_6_11_and_softens_the_member()
    {
        var c = new ConnectionSettings { BoltDiameter = 5, BoltFub = 1000, BoltsPerEnd = 1, EndDistance = 10 };
        var p = Profielen.Maak("hoek", 15, 15, 1.5, Optimizer.Steel);
        var mat = Optimizer.Steel;
        double ks = 16.0 * 25 * 1000 / 16;                                 // 25 000 N/mm
        double kb = Math.Min(1.25, 0.25 * 10 / 5 + 0.5);                 // 1.0
        double kt = 1.5 * 1.5 / 16;
        double kbear = 24 * kb * kt * 5 * mat.Fu;
        Assert.Equal(1 / (1 / ks + 2 / kbear), JointStiffness.EndStiffness(p, mat, c), 6);
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0);
        t.AddMember("A", "B");
        t.Profiles[t.Members[0]] = p.Naam;
        double ea = DesignCheck.EA(t, mat)(t.Members[0]), eaj = JointStiffness.EA(t, mat, c)(t.Members[0]);
        Assert.Equal(0.4 / (0.4 / ea + 2 / JointStiffness.EndStiffness(p, mat, c)), eaj, 9);
        Assert.True(eaj < ea);
    }

    [Fact]
    public void Joint_flexibility_adds_deflection()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("C", 0.2, 0.2);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["C"] = new Vec3(0, -0.5, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        var a = new AnalysisSettings();
        double zonder = Math.Abs(BoltSlip.Run(t, Optimizer.Steel, a).WithSlipMm);
        a.JointFlexibility = true;
        Assert.True(Math.Abs(BoltSlip.Run(t, Optimizer.Steel, a).WithSlipMm) > zonder);
    }
}

/// <summary>Regression: on the KUBO design with angles only, changing all slip states at once swung to and fro and stopped on
/// a mechanism (107 m of deflection in the worst case). One change per step settles.</summary>
public class SlipSettlesTests
{
    [Fact]
    public void KUBO_angles_only_settles_and_worst_case_is_about_twice_the_centred_case()
    {
        var e = Requirements.Default("KUBO");
        var t = DesignGenerator.Layouts(e, 1)[0].Model;
        t.Eisen = e.Clone();
        var a = new AnalysisSettings();
        var opt = Optimizer.Run(t, Optimizer.Steel, a, new OptimizerSettings { Shapes = new() { "strip", "hoek" } });
        var mid = BoltSlip.Run(opt.Model, Optimizer.Steel, a, 0.5);
        var worst = BoltSlip.Run(opt.Model, Optimizer.Steel, a, 1.0);
        Assert.DoesNotContain(mid.Notes, n => n.Contains("did not settle"));
        Assert.DoesNotContain(worst.Notes, n => n.Contains("did not settle"));
        Assert.True(Math.Abs(worst.WithSlipMm) < 100, $"worst {worst.WithSlipMm}");
        Assert.InRange(Math.Abs(worst.WithSlipMm) / Math.Abs(mid.WithSlipMm), 1.5, 2.5);
        // every slack member really floats: its gap is within the clearance
        double e1 = 2 * 1.0 * a.Connections.HoleClearance;
        Assert.All(worst.Members, p => Assert.True(Math.Abs(p.SlipMm) <= e1 + 1e-6, $"{p.Label} {p.SlipMm}"));
    }

    [Fact]
    public void Statically_determinate_3D_truss_with_slack_members_is_not_a_mechanism()
    {
        var e = Requirements.Default("Octatube");
        var t = DesignGenerator.Layouts(e, 1, true)[0].Model;
        t.Eisen = e.Clone();
        var a = new AnalysisSettings();
        var opt = Optimizer.Run(t, Optimizer.Steel, a, new OptimizerSettings());
        Assert.Equal(0, opt.Model.GetDeterminacy().Degree);
        var b = BoltSlip.Run(opt.Model, Optimizer.Steel, a, 0.5);      // threw "Mechanism" before
        Assert.True(Math.Abs(b.WithSlipMm) > Math.Abs(b.ElasticMm));
        Assert.True(Math.Abs(b.WithSlipMm) < 80);
    }
}
