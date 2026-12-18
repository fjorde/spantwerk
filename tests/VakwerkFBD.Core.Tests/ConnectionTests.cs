using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Sterkte;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Bolt check of one member end: shear factor alpha_v and bearing in thin sheet (EN 1993-1-3 table 8.4).</summary>
public class ConnectionTests
{
    static readonly Materiaal Staal = new() { Naam = "test", Fy = 235, Fu = 360, E = 210000 };
    static Profiel Wand(double t) => new() { Naam = $"test t={t}", T = t, A = 50 };

    [Fact]
    public void Bolt_10_9_uses_alpha_v_0_5()
    {
        var s = new ConnectionSettings { BoltDiameter = 5, BoltsPerEnd = 1, BoltFub = 1000, EndDistance = 100 };
        Assert.Equal(0.5, s.AlphaV);
        var c = Connections.EndCapacity(Wand(10), Staal, s);
        Assert.Equal(0.5 * 1000 * 14.2 / 1.25 / 1000.0, c.BoltShear, 9);      // 5.68 kN
        Assert.Equal(0.6, new ConnectionSettings { BoltFub = 800 }.AlphaV);
        Assert.Equal(0.5, new ConnectionSettings { BoltFub = 500, BoltAlphaV = 0.5 }.AlphaV);   // 5.8 set by hand
    }

    [Fact]
    public void Thin_sheet_bearing_follows_EN_1993_1_3()
    {
        var s = new ConnectionSettings { BoltDiameter = 5, BoltsPerEnd = 1, BoltFub = 1000, EndDistance = 10, HoleClearance = 0.5 };
        var c = Connections.EndCapacity(Wand(1.0), Staal, s);
        double ab = Math.Min(1.0, 10.0 / 15.0), kt = (0.8 * 1.0 + 1.5) / 2.5;
        Assert.Equal(2.5 * ab * kt * 360 * 5 * 1.0 / 1.25 / 1000.0, c.Bearing, 9);
        Assert.Equal("EN 1993-1-3", c.Rule);
        Assert.Equal("bearing", c.Mode);
        Assert.Contains(c.Notes, n => n.Contains("M5"));                       // M5 is below the M6 of table 8.4
        // k_t = 1 above 1.25 mm
        var c2 = Connections.EndCapacity(Wand(2.0), Staal, s);
        Assert.Equal(2.5 * ab * 1.0 * 360 * 5 * 2.0 / 1.25 / 1000.0, c2.Bearing, 9);
    }

    [Fact]
    public void Thick_wall_keeps_EN_1993_1_8_and_flags_short_end_distance()
    {
        var s = new ConnectionSettings { BoltDiameter = 8, BoltsPerEnd = 1, BoltFub = 800, EndDistance = 9, HoleClearance = 1 };
        var c = Connections.EndCapacity(Wand(4), Staal, s);
        Assert.Equal("EN 1993-1-8", c.Rule);
        double ab = Math.Min(Math.Min(9.0 / 27.0, 800.0 / 360.0), 1.0);
        Assert.Equal(2.5 * ab * 360 * 8 * 4 / 1.25 / 1000.0, c.Bearing, 9);
        Assert.Contains(c.Notes, n => n.Contains("end distance"));             // 9 mm < 1.2 * 9 mm
    }
}

public class M5DefaultTests
{
    [Fact]
    public void The_default_bolt_is_the_project_bolt_M5_10_9_in_a_5_5_mm_hole()
    {
        var c = new ConnectionSettings();
        Assert.Equal(5, c.BoltDiameter);
        Assert.Equal(1000, c.BoltFub);
        Assert.Equal(0.5, c.AlphaV);
        Assert.Equal(0.5, c.HoleClearance);
        // an M5 needs a flat face of 2 x 1.2 d0 = 13.2 mm; an angle leg gives H - t: 14 x 14 x 1 (13 mm) is too narrow, 15 x 15 x 1 fits
        Assert.Equal(13.2, Manufacture.MinBoltFace(c), 6);
        Assert.False(Manufacture.FaceOk(Profielen.Maak("hoek", 14, 14, 1, Optimizer.Steel), c));
        Assert.True(Manufacture.FaceOk(Profielen.Maak("hoek", 15, 15, 1, Optimizer.Steel), c));
    }

    [Fact]
    public void The_member_check_uses_the_hole_clearance_of_the_settings()
    {
        // tension in a 15 x 15 x 1.5 steel angle with 1 M5 bolt: the eccentric net section grows with a smaller hole
        var p = Profielen.Maak("hoek", 15, 15, 1.5, Optimizer.Steel);
        double? klein = StaafToets.AansluitingExcentrisch(p, 5, 1, Optimizer.Steel.Fu, 0.5);
        double? groot = StaafToets.AansluitingExcentrisch(p, 5, 1, Optimizer.Steel.Fu, 1.0);
        Assert.NotNull(klein);
        Assert.True(klein > groot);
        double e2 = (15 - 1.5) / 2;   // EN 1993-1-8 3.10.3, one bolt: 2 (e2 - d0/2) t fu / gM2
        Assert.Equal(2 * (e2 - 0.5 * 5.5) * 1.5 * Optimizer.Steel.Fu / 1.25 / 1000, klein!.Value, 9);
    }
}

public class ThinSheetDistanceTests
{
    [Fact]
    public void Thin_sheet_notes_an_edge_distance_below_1_5_d0_and_a_pitch_below_3_d0()
    {
        var c = new ConnectionSettings { BoltDiameter = 5, BoltFub = 1000, BoltsPerEnd = 2, EndDistance = 10 };   // d0 = 5.5
        // 15 x 15 x 1.5 angle: face 13.5 mm, e2 = 6.75 mm < 8.25 mm; pitch max(2.2 d0, 3 d) = 15 mm < 16.5 mm
        var smal = Connections.EndCapacity(Profielen.Maak("hoek", 15, 15, 1.5, Optimizer.Steel), Optimizer.Steel, c);
        Assert.Contains(smal.Notes, n => n.Replace(',', '.').StartsWith("edge distance e2 = 6.8 mm"));   // notes use the PC's decimal mark
        Assert.Contains(smal.Notes, n => n.StartsWith("pitch p1 = 15 mm"));
        // 20 x 20 x 1.5 angle: face 18.5 mm, e2 = 9.25 mm: fine; 1 bolt per end: no pitch
        c.BoltsPerEnd = 1;
        var breed = Connections.EndCapacity(Profielen.Maak("hoek", 20, 20, 1.5, Optimizer.Steel), Optimizer.Steel, c);
        Assert.DoesNotContain(breed.Notes, n => n.StartsWith("edge distance") || n.StartsWith("pitch"));
    }
}
