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
