using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Project;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Method of sections (Ritter) as a statics check on the solver.</summary>
public class RitterTests
{
    static Truss Pratt()
    {
        // 4 panels of 250 mm, height 250 mm; loads on the bottom chord
        var t = new Truss(2);
        for (int i = 0; i <= 4; i++) t.AddNode($"O{i}", 0.25 * i, 0);
        for (int i = 1; i <= 3; i++) t.AddNode($"B{i}", 0.25 * i, 0.25);
        for (int i = 0; i < 4; i++) t.AddMember($"O{i}", $"O{i + 1}");
        t.AddMember("B1", "B2"); t.AddMember("B2", "B3");
        t.AddMember("O0", "B1"); t.AddMember("B3", "O4");
        for (int i = 1; i <= 3; i++) t.AddMember($"O{i}", $"B{i}");
        t.AddMember("B1", "O2"); t.AddMember("O2", "B3");
        t.AddSupport("O0", "scharnier"); t.AddSupport("O4", "rol-horizontaal");
        t.Loads["O1"] = new Vec3(0, -1.0, 0);
        t.Loads["O2"] = new Vec3(0, -2.0, 0);
        t.Loads["O3"] = new Vec3(0.5, -1.0, 0);
        return t;
    }

    [Fact]
    public void Every_member_of_a_Pratt_truss_matches_the_solver()
    {
        var t = Pratt();
        var r = TrussSolver.SolveEquilibrium(t);
        var all = Ritter.CheckAll(t, r);
        Assert.True(all.Count == t.Members.Count, "missing: " + string.Join(", ", t.Members.Where(m => all.All(c => c.Member != m))));
        Assert.All(all, c => Assert.True(c.Difference < 1e-9, $"{c.Member}: Ritter {c.N:0.000} solver {c.SolverN:0.000}"));
    }

    [Fact]
    public void Bottom_chord_by_hand_moment_about_the_top_node()
    {
        // cut through O1-O2, B1-B2 and B1-O2: Ritter point for O1-O2 is B1 (0.25, 0.25)
        var t = Pratt();
        var r = TrussSolver.SolveEquilibrium(t);
        var c = Ritter.Cut(t, r, new Member("O1", "O2"))!;
        Assert.NotNull(c.Point);
        // left reaction: vertical RA with moments about O4: RA * 1.0 = 1 * 0.75 + 2 * 0.5 + 1 * 0.25 -> RA = 2.0 kN; horizontal -0.5 kN
        // part left of the cut (O0, O1): about B1, N * 0.25 = RA * 0.25 - 1 * 0 + 0.5 * 0.25 (the horizontal reaction acts at O0)
        // part O0, O1 about B1 (counter-clockwise positive): RA (0, 2) and HA (-0.5, 0) at O0, r = (-0.25, -0.25);
        // the 1 kN at O1 passes through B1. M = (-0.25)(2) - (-0.25)(-0.5) = -0.625 kNm; the chord force pulls O1 towards O2 with
        // arm 0.25 m: N = 0.625 / 0.25 = 2.5 kN (2.0 from the bending, 0.5 from the horizontal load going to the pin at O0)
        Assert.Equal(new Vec3(0.25, 0.25, 0), c.Point!.Value);
        Assert.Equal(2.5, c.N, 9);
        Assert.Equal(c.SolverN, c.N, 9);
    }

    [Fact]
    public void Three_dimensional_trusses_are_not_checked()
    {
        var t = new Truss(3);
        t.AddNode("A", 0, 0, 0); t.AddNode("B", 1, 0, 0);
        t.AddMember("A", "B");
        Assert.Null(Ritter.Cut(t, new TrussResult(), t.Members[0]));
    }

    [Fact]
    public void A_generated_KUBO_truss_is_checked_quickly_and_agrees()
    {
        var t = DesignGenerator.Layouts(Requirements.Default("KUBO"), 1)[0].Model;
        Assert.Equal(2, t.Dim);
        var r = TrussSolver.SolveAuto(t);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var all = Ritter.CheckAll(t, r);
        // generous: the test run is busy with other tests in parallel; about 1-2 s on its own
        Assert.True(sw.ElapsedMilliseconds < 30000, $"{sw.ElapsedMilliseconds} ms for {t.Members.Count} members");
        Assert.NotEmpty(all);
        Assert.All(all, c => Assert.True(c.Difference < 1e-6 * Math.Max(1, Math.Abs(c.SolverN)), $"{c.Member} ({c.Method}): {c.N} vs {c.SolverN}"));
    }
}
