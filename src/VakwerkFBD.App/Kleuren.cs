using System.Windows.Media;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>Frozen brushes and pens (frozen objects draw fastest in WPF) and the colour scales of the legends.</summary>
public static class Kleuren
{
    public static SolidColorBrush B(string hex, double alpha = 1.0)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        c.A = (byte)Math.Round(255 * alpha);
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static SolidColorBrush B(Color c, double alpha = 1.0)
    {
        c.A = (byte)Math.Round(255 * alpha);
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static Pen P(Brush b, double dikte, params double[] streep)
    {
        var p = new Pen(b, dikte) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (streep.Length > 0) p.DashStyle = new DashStyle(streep, 0);
        p.Freeze();
        return p;
    }

    public static readonly Brush Achtergrond = B("#f7f9fc");
    public static readonly Brush Trek = B("#c62828");
    public static readonly Brush Druk = B("#1565c0");
    public static readonly Brush Nul = B("#8a96a3");
    public static readonly Brush Staaf = B("#34495e");
    public static readonly Brush Knoop = B("#22313f");
    public static readonly Brush Wit = B("#ffffff");
    public static readonly Brush WitDoor = B("#ffffff", 0.85);
    public static readonly Brush Last = B("#ef6c00");
    public static readonly Brush Reactie = B("#2e7d32");
    public static readonly Brush Oplegging = B("#6b7785");
    public static readonly Brush Selectie = B("#ff8f00");
    public static readonly Brush Raster = B("#1f3b5c", 0.06);
    public static readonly Brush RasterHoofd = B("#1f3b5c", 0.13);
    public static readonly Brush As = B("#1f3b5c", 0.35);
    public static readonly Brush Tekst = B("#1f2d3d");
    public static readonly Brush TekstZacht = B("#6b7785");
    public static readonly Brush Vrij = B("#cfe3f7", 0.55);
    public static readonly Brush VrijRand = B("#2e86de");
    public static readonly Brush VrijTekst = B("#1b4f8a");
    public static readonly Brush Water = B("#7cc4ef", 0.6);
    public static readonly Brush Pallet = B("#e2bb6f");
    public static readonly Brush PalletRand = B("#9a7b3c");
    public static readonly Brush Plaat = B("#9aa5b1");
    public static readonly Brush Cirkel = B("#f5d0c5", 0.85);
    public static readonly Brush Eis = B("#c0392b");
    public static readonly Brush Symmetrie = B("#7b1fa2");
    public static readonly Brush Gids = B("#00897b");

    public static readonly Pen RasterPen = P(Raster, 1);
    public static readonly Pen RasterHoofdPen = P(RasterHoofd, 1);
    public static readonly Pen AsPen = P(As, 1);
    public static readonly Pen KnoopPen = P(Knoop, 1.4);
    public static readonly Pen SelectiePen = P(Selectie, 2.2);
    public static readonly Pen RubberPen = P(Last, 1.4, 4, 3);
    public static readonly Pen OplegPen = P(Oplegging, 1.3);
    public static readonly Pen VrijPen = P(VrijRand, 1);
    public static readonly Pen EisPen = P(Eis, 1, 6, 4);
    public static readonly Pen PalletPen = P(PalletRand, 0.8);
    public static readonly Pen CirkelPen = P(Eis, 1.2);
    public static readonly Pen SymmetriePen = P(Symmetrie, 1.4, 10, 4, 2, 4);
    public static readonly Pen GidsPen = P(Gids, 1, 3, 3);
    public static readonly Pen OrigineelPen = P(B("#8a96a3", 0.8), 1.2, 4, 3);

    // ------------------------------------------------------------------ metals
    public const string SteelHex = "#2f6db5", AluHex = "#aab6c3";
    public static readonly Brush SteelBrush = B(SteelHex);
    public static readonly Brush AluBrush = B(AluHex);
    public static readonly Brush AluRand = B("#5d6b7a");

    /// <summary>Colour per metal: steel = blue, aluminium = silver; hot-rolled / high-grade steel slightly darker.</summary>
    public static Color MetalColor(Materiaal? m)
    {
        if (m is null) return C("#34495e");
        if (m.IsAlu) return m.Project ? C(AluHex) : C("#c3ccd6");
        return m.Naam.StartsWith("S355") ? C("#1f4e8c") : C(SteelHex);
    }

    // ------------------------------------------------------------------ colour scales
    public record Stop(double At, Color Color);

    /// <summary>Utilisation: green (low) - yellow - orange - red (100%) - dark red (overloaded).</summary>
    public static readonly Stop[] UtilScale =
    {
        new(0.0, C("#1a9850")), new(0.5, C("#91cf60")), new(0.7, C("#fee08b")), new(0.85, C("#fdae61")),
        new(1.0, C("#d73027")), new(1.25, C("#67001f")),
    };

    /// <summary>Axial force: compression blue - zero grey - tension red (symmetric around 0, value in -1..1).</summary>
    public static readonly Stop[] ForceScale =
    {
        new(-1.0, C("#08306b")), new(-0.5, C("#4292c6")), new(0.0, C("#cfd5dc")), new(0.5, C("#ef6548")), new(1.0, C("#7f0000")),
    };

    public static Color Sample(Stop[] scale, double v)
    {
        if (double.IsNaN(v)) return C("#34495e");
        if (v <= scale[0].At) return scale[0].Color;
        for (int i = 1; i < scale.Length; i++)
            if (v <= scale[i].At)
            {
                var a = scale[i - 1];
                var b = scale[i];
                double f = (v - a.At) / Math.Max(b.At - a.At, 1e-12);
                return Color.FromRgb((byte)(a.Color.R + (b.Color.R - a.Color.R) * f), (byte)(a.Color.G + (b.Color.G - a.Color.G) * f),
                                     (byte)(a.Color.B + (b.Color.B - a.Color.B) * f));
            }
        return scale[^1].Color;
    }

    public static LinearGradientBrush Gradient(Stop[] scale, bool horizontal = true)
    {
        double lo = scale[0].At, hi = scale[^1].At;
        var g = new LinearGradientBrush { StartPoint = new System.Windows.Point(0, horizontal ? 0.5 : 1), EndPoint = new System.Windows.Point(horizontal ? 1 : 0, horizontal ? 0.5 : 0) };
        foreach (var s in scale) g.GradientStops.Add(new GradientStop(s.Color, (s.At - lo) / (hi - lo)));
        g.Freeze();
        return g;
    }

    public static Color Darker(Color c, double f = 0.65) => Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));
}
