using System.Globalization;
using System.Windows;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>To-scale picture of a cross-section (strip, L, U, box, 2L, 2U) with its main dimensions and section data.</summary>
public static class Doorsnedebeeld
{
    public static ImageSource? Maak(string vorm, double h, double b, double t, bool alu)
    {
        if (h <= 2 * t || t <= 0 || h > 1000 || b > 1000) return null;
        Profiel p;
        try { p = Profielen.MaakPlaat(vorm, h, vorm is "hoek" or "2L" or "strip" ? h : Math.Max(b, t * 2.5), t, alu ? Optimizer.Aluminium : Optimizer.Steel); }
        catch (Exception) { return null; }
        var kleur = Kleuren.MetalColor(alu ? Optimizer.Aluminium : Optimizer.Steel);
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            var vul = Kleuren.B(kleur);
            var rand = Kleuren.P(Kleuren.B(Kleuren.Darker(kleur, 0.5)), 0.4);
            double W = p.Vorm == "strip" ? p.H : p.B, Hh = p.Vorm == "strip" ? p.T : p.H;
            foreach (var (u0, u1, w0, w1) in View3D.Platen(p))
            {
                // strip: draw lying flat (width horizontal)
                var r = p.Vorm == "strip" ? new Rect(u0, -t / 2, u1 - u0, t) : new Rect(w0, -u1, w1 - w0, u1 - u0);
                dc.DrawRectangle(vul, rand, r);
            }
            var ft = new Typeface("Segoe UI");
            double fs = Math.Max(W, Hh) * 0.11;
            void T(string s, Point at)
            {
                var f = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, ft, fs, Kleuren.TekstZacht, 1.0);
                dc.DrawText(f, at);
            }
            double x1 = p.Vorm == "strip" ? p.H / 2 : W / 2, y0 = p.Vorm == "strip" ? -t / 2 : -Hh / 2;
            T($"{h:0.#}" + (vorm is "U" or "koker" or "2U" ? $" × {b:0.#}" : "") + $" × {t:0.#} mm", new Point(x1 + fs * 0.6, y0 - fs * 0.2));
            T($"A = {p.A:0} mm²   I min = {p.Imin:0} mm⁴", new Point(x1 + fs * 0.6, y0 + fs * 1.2));
            T($"{p.A * 1e-6 * (alu ? 2705 : 7850) * 1000:0.0} g/m   strip {p.Strook:0} mm{(p.Pieces > 1 ? " × 2" : "")}", new Point(x1 + fs * 0.6, y0 + fs * 2.6));
        }
        g.Freeze();
        var img = new DrawingImage(g);
        img.Freeze();
        return img;
    }
}
