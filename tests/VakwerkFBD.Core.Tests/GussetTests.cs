using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Gusset plate check per member end, against hand calculations.</summary>
public class GussetTests
{
    static readonly Materiaal Staal = new() { Naam = "test", Fy = 200, Fu = 300, E = 210000, Alpha = 0.49, Lam0 = 0.2, Soort = "staal" };

    // M5 10.9 in a 5.5 mm hole, 1 bolt per end, e1 = 10 mm, 2 mm plate, a 15 mm member, 4 members at the node
    static ConnectionSettings C(int bolts = 1) => new() { BoltDiameter = 5, BoltFub = 1000, BoltsPerEnd = bolts, EndDistance = 10, GussetPlates = true, GussetThickness = 2 };

    [Fact]
    public void One_bolt_in_tension_hand_calculation()
    {
        var g = GussetCheck.End(C(), Staal, +1, 15, 4);
        double t = 2, d0 = 5.5, e1 = 10, hb = 7.5;                 // strip half width max(15/2, 10/2 + 2)
        // bearing, EN 1993-1-3 table 8.4 (t < 3): 2.5 alpha_b k_t fu d t / 1.25, alpha_b = min(1, 10/15), k_t = 1 (t > 1.25)
        Assert.Equal(2.5 * (10.0 / 15) * 1.0 * 300 * 5 * t / 1.25 / 1000, g.Bearing, 9);
        // tear-out: fy Anv / sqrt3, Anv = 2 t (e1 - 0.5 d0)
        Assert.Equal(200 * 2 * t * (e1 - 0.5 * d0) / Math.Sqrt(3) / 1000, g.TearOut, 9);
        // 1 bolt: the effective width is the strip, 15 mm
        Assert.Equal(15, g.Width, 9);
        Assert.Equal(15 * t * 200 / 1000.0, g.WhitmoreYield, 9);
        Assert.Equal(0.9 * (15 - d0) * t * 300 / 1.25 / 1000, g.WhitmoreNet, 9);
        // EN 1993-1-8 table 3.9: 2 t fy min(a - 2d0/3, c - d0/3), a = e1 - d0/2, c = hb - d0/2
        double a = e1 - d0 / 2, c = hb - d0 / 2;
        Assert.Equal(2 * t * 200 * Math.Min(a - 2 * d0 / 3, c - d0 / 3) / 1000, g.SingleHole, 9);
        Assert.True(double.IsPositiveInfinity(g.Buckling));
        double min = new[] { g.Bearing, g.TearOut, g.WhitmoreYield, g.WhitmoreNet, g.SingleHole }.Min();
        Assert.Equal(min, g.Capacity, 12);
        Assert.Equal(10, g.EndDistance, 9);
    }

    [Fact]
    public void Compression_buckles_the_free_plate_strip_and_has_no_tear_out()
    {
        var g = GussetCheck.End(C(), Staal, -1, 15, 4);
        Assert.True(double.IsPositiveInfinity(g.TearOut));
        Assert.True(double.IsPositiveInfinity(g.WhitmoreNet));
        // free length = node clearance (8 + 2.5 * 4 = 18) + e1 (10) = 28 mm; K = 0.65; i = t / sqrt12
        Assert.Equal(28, g.FreeLength, 9);
        double lamBar = 0.65 * 28 / (2 / Math.Sqrt(12)) / (Math.PI * Math.Sqrt(210000 / 200.0));
        double chi = StaafToets.BucklingChi(lamBar, 0.49, 0.2);
        Assert.Equal(chi * 15 * 2 * 200 / 1000.0, g.Buckling, 9);
        // the bolt pushes towards the node: plate end distance r0 + e1, so alpha_b = 1
        Assert.Equal(28, g.EndDistance, 9);
        Assert.Equal(2.5 * 1.0 * 300 * 5 * 2 / 1.25 / 1000, g.Bearing, 9);
    }

    [Fact]
    public void Two_bolts_use_the_Whitmore_width_but_not_more_than_the_strip()
    {
        // p1 = max(2.2 * 5.5, 3 * 5) = 15 mm: Whitmore 2 * 15 * tan 30 = 17.3 mm; a 40 mm member strip is wider, so 17.3 mm counts
        var wide = GussetCheck.End(C(2), Staal, +1, 40, 3);
        Assert.Equal(2 * 15 * Math.Tan(Math.PI / 6), wide.Width, 9);
        Assert.True(double.IsPositiveInfinity(wide.SingleHole));
        Assert.Equal(200 * 2 * 2 * (10 + 15 - 1.5 * 5.5) / Math.Sqrt(3) / 1000, wide.TearOut, 9);
        // a 15 mm member: the strip (15 mm) limits it
        Assert.Equal(15, GussetCheck.End(C(2), Staal, +1, 15, 3).Width, 9);
    }

    static Truss Triangle(bool gussets, out AnalysisSettings a)
    {
        // a triangle with a vertical in the middle: 3 members at the bottom middle node M and at the top C, 2 at the supports
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("M", 0.2, 0); t.AddNode("C", 0.2, 0.2);
        foreach (var (p, q) in new[] { ("A", "M"), ("M", "B"), ("A", "C"), ("C", "B"), ("M", "C") }) t.AddMember(p, q);
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["M"] = new Vec3(0, -0.5, 0);                     // 0.5 kN down on the bottom middle node
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        a = new AnalysisSettings { Connections = C() };
        a.Connections.GussetPlates = gussets;
        return t;
    }

    [Fact]
    public void Design_check_counts_the_gusset_only_with_gusset_plates_on()
    {
        var zonder = DesignCheck.Run(Triangle(false, out var a0), Optimizer.Steel, a0);
        Assert.All(zonder.Members, m => Assert.Null(m.Gusset));
        var met = DesignCheck.Run(Triangle(true, out var a1), Optimizer.Steel, a1);
        // A and B have 2 members: no plate; M has 3 and C has 3 -> every member has a plate at one end at least
        var am = met.Members.Single(m => m.Member.Has("A") && m.Member.Has("M"));
        Assert.NotNull(am.Gusset);
        Assert.True(am.UtilGusset > 0);
        Assert.True(met.Members.All(m => m.Util >= m.UtilGusset - 1e-12));
        Assert.True(met.LoadFactor <= zonder.LoadFactor + 1e-9);
    }

    [Fact]
    public void The_plate_thickness_follows_the_sheets_that_exist()
    {
        var c = C();                                                   // 2 mm wanted
        Assert.Equal(1.5, GussetCheck.Thickness(c, Optimizer.Steel));   // DC01: 1 and 1.5 mm
        Assert.Equal(2.0, GussetCheck.Thickness(c, Optimizer.Aluminium)); // 1050A: 1, 1.5 and 2 mm
        Assert.Equal(2.0, GussetCheck.Thickness(c, Staal));             // no list of thicknesses: as set
        c.GussetThickness = 0.5;
        Assert.Equal(1.0, GussetCheck.Thickness(c, Optimizer.Steel));   // thinner than every sheet: the thinnest
        // the check uses it and says so
        var g = GussetCheck.End(C(), Optimizer.Steel, +1, 15, 4);
        Assert.Equal(1.5, g.Thickness);
        Assert.Contains(g.Notes, n => n.Replace(',', '.').Contains("1.5 mm"));   // notes use the PC's decimal mark
        Assert.Equal(15 * 1.5 * Optimizer.Steel.Fy / 1000, g.WhitmoreYield, 9);
    }
}
