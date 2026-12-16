using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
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
