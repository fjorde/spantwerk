using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;
using Xunit;

namespace VakwerkFBD.Core.Tests;

public class StabilityTests
{
    static readonly FrameSection S100 = new(1e6, 100, 100, 100);   // EA 1e6 kN, EI 100 kNm2

    static void Near(double expected, double actual, double rel)
        => Assert.True(Math.Abs(actual - expected) <= rel * Math.Abs(expected), $"expected {expected:G6}, got {actual:G6}");

    /// <summary>Pinned column of 2 m: hinge at the bottom, roller sideways at the top, 1 kN down at the top.</summary>
    static Truss Column()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0, 2);
        t.AddMember("A", "B");
        t.AddSupport("A", "scharnier");
        t.AddSupport("B", "rol-verticaal");
        t.AddLoad("B", 0, -1);
        return t;
    }

    [Fact]
    public void The_symmetric_eigen_solver_finds_eigenvalues_and_vectors()
    {
        int n = 5;
        var a = new double[n * n];
        var rnd = new Random(3);
        for (int i = 0; i < n; i++)
            for (int j = i; j < n; j++) { double v = rnd.NextDouble() - 0.5; a[i * n + j] = v; a[j * n + i] = v; }
        var (d, V) = StabilitySolver.SymmetricEigen(a, n);
        for (int k = 0; k < n; k++)
            for (int i = 0; i < n; i++)
            {
                double av = 0;
                for (int j = 0; j < n; j++) av += a[i * n + j] * V[j * n + k];
                Assert.Equal(d[k] * V[i * n + k], av, 10);
            }
    }

    [Fact]
    public void An_Euler_column_buckles_at_pi2_EI_over_L2()
    {
        foreach (var j in new[] { JointType.Pinned, JointType.Rigid })
        {
            var b = StabilitySolver.Buckling(Column(), new FrameOptions { Joints = j, Section = _ => S100 });
            Near(Math.PI * Math.PI * 100 / 4, b.AlphaCr, 0.002);           // 246.7 kN for 1 kN
            Near(Math.PI * Math.PI * 100 / 4, b.Ncr[Column().Members[0]]!.Value, 0.002);
            Assert.False(b.Modes[0].Global);                                  // the member bows between its nodes
        }
    }

    [Fact]
    public void A_sway_portal_with_hinged_bases_buckles_at_the_textbook_load()
    {
        // columns h = 2 m, beam L = 4 m, EI equal: antisymmetric sway, kh·tan(kh) = c·h/EI with c = 6 EI_b / L
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0, 2); t.AddNode("C", 4, 2); t.AddNode("D", 4, 0);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("C", "D");
        t.AddSupport("A", "scharnier"); t.AddSupport("D", "scharnier");
        t.AddLoad("B", 0, -1); t.AddLoad("C", 0, -1);
        double lo = 0.01, hi = Math.PI / 2 - 1e-9;
        for (int i = 0; i < 200; i++) { double mid = (lo + hi) / 2; if (mid * Math.Tan(mid) < 6.0 * 100 / 4 * 2 / 100) lo = mid; else hi = mid; }
        double pcr = Math.Pow(lo / 2, 2) * 100;
        var b = StabilitySolver.Buckling(t, new FrameOptions { Joints = JointType.Rigid, Section = _ => S100 });
        Near(pcr, b.AlphaCr, 0.005);
        Assert.True(b.Modes[0].Global);
        Assert.True(b.Modes[0].Shape["B"].X * b.Modes[0].Shape["C"].X > 0);    // both tops sway the same way
    }

    [Fact]
    public void Second_order_amplifies_the_deflection_by_one_over_one_minus_P_over_Pcr()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("M", 0, 1); t.AddNode("B", 0, 2);
        t.AddMember("A", "M"); t.AddMember("M", "B");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-verticaal");
        double pcr = Math.PI * Math.PI * 100 / 4;
        t.AddLoad("B", 0, -0.5 * pcr);
        t.AddLoad("M", 0.1, 0);
        var o = new FrameOptions { Joints = JointType.Rigid, Section = _ => S100 };
        var r = StabilitySolver.SecondOrder(t, o, null, 0, "none");
        Assert.True(r.Converged);
        double d1 = r.FirstOrderDisplacements["M"].X, d2 = r.Displacements["M"].X;
        Near(0.1 * 8 / (48 * 100), d1, 1e-6);
        Near(2.0, d2 / d1, 0.03);                                            // 1/(1 − 0.5) (exact: 2.03 for a point load)
    }

    [Fact]
    public void Hinged_truss_members_get_buckling_length_factor_one_and_stiff_joints_raise_alpha_cr()
    {
        var t = new Truss(2);
        for (int i = 0; i <= 2; i++) { t.AddNode($"B{i}", i, 0); t.AddNode($"T{i}", i, 1); }
        for (int i = 0; i < 2; i++) { t.AddMember($"B{i}", $"B{i + 1}"); t.AddMember($"T{i}", $"T{i + 1}"); t.AddMember($"B{i}", $"T{i + 1}"); }
        for (int i = 0; i <= 2; i++) t.AddMember($"B{i}", $"T{i}");
        t.AddSupport("B0", "scharnier"); t.AddSupport("B2", "rol-horizontaal");
        foreach (var m in t.Members) t.Profiles[m] = Profielen.Maak("koker", 30, 30, 1.5, Optimizer.Steel).Naam;
        t.AddLoad("T1", 0, -2.0);
        var a = new AnalysisSettings { IncludeSelfWeight = false };
        var pin = StabilityCheck.Run(t, Optimizer.Steel, a, JointType.Pinned);
        var crit = pin.Members.Where(e => e.BetaModel is not null).OrderBy(e => e.Ncr).First();
        Near(1.0, crit.BetaModel!.Value, 0.01);
        Assert.True(pin.AlphaCr > 1 && pin.Stable);
        var rigid = StabilityCheck.Run(t, Optimizer.Steel, a, JointType.Rigid);
        Assert.True(rigid.AlphaCr > pin.AlphaCr * 1.2);
        // with hinges and no self-weight the first-order utilisation with β = 1 is the truss check
        var d = DesignCheck.Run(t, Optimizer.Steel, a);
        foreach (var e in pin.Members) Assert.Equal(d.Members.Single(x => x.Member == e.Member).UtilMember, e.UtilBeta1, 6);
    }
}
