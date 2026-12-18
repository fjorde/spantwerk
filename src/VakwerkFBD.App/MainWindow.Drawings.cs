using System.Globalization;
using System.Text;
using Microsoft.Win32;
using VakwerkFBD.Core.Design;

namespace VakwerkFBD.App;

/// <summary>Workshop drawings A3 without SolidWorks: one landscape A3 sheet per kind of piece with the flat strip to cut, fold lines,
/// holes and notches, dimensioned and to scale (print at 100 %), plus a cover sheet with the list. Web page, print as PDF.</summary>
public partial class MainWindow
{
    void Werktekeningen()
    {
        if (_t.Members.Count == 0) { _status.Text = Lang.T("There is no model yet"); return; }
        var tek = WorkshopDrawings.Run(_t, _mat, _as.Connections, _os.Sheets);
        if (tek.Count == 0)
        {
            Dlg.Show(this, Lang.T("There are no sheet profiles yet (Optimize, F6)."), Lang.T("Workshop drawings"), System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            return;
        }
        var dlg = new SaveFileDialog
        {
            Title = Lang.T("Save workshop drawings"), Filter = Lang.T("Web page (*.html)|*.html"),
            FileName = MaakBestandsnaam(_t.Title) + " " + Lang.T("workshop drawings") + ".html",
        };
        if (dlg.ShowDialog(this) != true) return;
        System.IO.File.WriteAllText(dlg.FileName, TekeningenHtml(tek), new UTF8Encoding(false));
        _status.Text = Lang.T("Workshop drawings saved") + ": " + dlg.FileName;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); }
        catch (Exception) { /* no default browser: not a problem */ }
    }

    string TekeningenHtml(List<PartDrawing> tek)
    {
        var c = CultureInfo.InvariantCulture;
        string L(string s) => H(Lang.T(s));
        string F(string fmt, params object[] a) => H(string.Format(c, Lang.T(fmt), a));
        string G(double v, string f = "0.#") => v.ToString(f, c);
        string datum = DateTime.Now.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo(Lang.Dutch ? "nl-NL" : "en-GB"));
        string Metaal(PartDrawing d) => Lang.T(d.Alu ? "aluminium" : "steel");
        string Naam(PartDrawing d) => d.Kind == "splice" ? Lang.T("splice plate") : Tr.Profile(d.Profile);
        int bladen = tek.Count + 1;

        var sb = new StringBuilder();
        sb.Append($"<!doctype html><html lang='{(Lang.Dutch ? "nl" : "en")}'><head><meta charset='utf-8'><title>").Append(H(_t.Title)).Append(" - ").Append(L("workshop drawings")).Append("</title><style>")
          .Append("@page{size:A3 landscape;margin:0}body{margin:0;background:#e9edf2;font-family:'Segoe UI',Arial,sans-serif;color:#1f2933}")
          .Append(".blad{width:420mm;height:297mm;background:#fff;margin:10mm auto;box-shadow:0 2px 8px rgba(0,0,0,.15);position:relative;page-break-after:always;overflow:hidden}")
          .Append(".blad svg{position:absolute;left:0;top:0;width:420mm;height:297mm}.lijst{position:absolute;left:20mm;top:18mm;width:380mm;font-size:12px}")
          .Append(".lijst table{border-collapse:collapse;width:100%}.lijst th,.lijst td{border-bottom:1px solid #d5dbe2;padding:3px 6px;text-align:right}.lijst th{background:#eef2f7}")
          .Append(".lijst td:first-child,.lijst th:first-child,.lijst .l{text-align:left}")
          .Append("@media print{body{background:#fff}.blad{margin:0;box-shadow:none}}</style></head><body>");

        // ---- cover sheet: the list
        sb.Append("<div class='blad'>").Append(Kader(1, bladen, Lang.T("List of pieces"), "", "", "-", datum));
        sb.Append("<div class='lijst'>");
        sb.Append($"<h1 style='margin:0 0 4px;font-size:22px'>{H(_t.Title)}: {L("workshop drawings")}</h1>");
        sb.Append($"<p>{L("Print at 100 % (actual size, not 'fit to page') on A3 landscape; then the drawings at scale 1:1 can be used as a template. Check the 100 mm scale bar on each sheet.")}</p>");
        sb.Append($"<table><tr><th>{L("Sheet")}</th><th class='l'>{L("Piece")}</th><th>{L("Number")}</th><th class='l'>{L("Profile")}</th><th class='l'>{L("Material")}</th>" +
                  $"<th>t [mm]</th><th>{L("Width × length [mm]")}</th><th>{L("Folds")}</th><th>{L("Holes")}</th><th>{L("Scale")}</th></tr>");
        for (int i = 0; i < tek.Count; i++)
        {
            var d = tek[i];
            sb.Append($"<tr><td>{i + 2}</td><td class='l'>{H(string.Join(", ", d.Members))}</td><td>{d.Count}</td><td class='l'>{H(Naam(d))}</td><td class='l'>{H(Metaal(d))}</td>" +
                      $"<td>{G(d.Thickness)}</td><td>{G(d.Width)} × {G(d.Length)}</td><td>{d.Folds.Count}</td><td>{d.Holes.Count}</td><td>1:{G(1 / Schaal(d), "0")}</td></tr>");
        }
        sb.Append($"</table><p>{F("In total {0} pieces to cut.", tek.Sum(d => d.Count))} {L("Folds: all 90° to the same side, inner bend radius = thickness. Holes: drill the size given on the sheet; deburr.")}</p></div></div>");

        // ---- one sheet per piece
        for (int i = 0; i < tek.Count; i++)
        {
            var d = tek[i];
            double s = Schaal(d);
            sb.Append("<div class='blad'>").Append(Kader(i + 2, bladen, string.Join(", ", d.Members), Naam(d) + ", " + Metaal(d) + " " + G(d.Thickness) + " mm",
                                                         d.Count.ToString(c), "1:" + G(1 / s, "0"), datum, open: true));
            sb.Append(Strook(d, s));
            sb.Append("</svg></div>");
        }
        sb.Append("</body></html>");
        return sb.ToString();
    }

    /// <summary>Scale of a drawing: 1:1 when the strip fits the drawing area, otherwise 1:2, 1:5 or 1:10.</summary>
    static double Schaal(PartDrawing d)
    {
        foreach (double s in new[] { 1.0, 0.5, 0.2, 0.1 })
            if (d.Length * s <= 310 && d.Width * s <= 120) return s;
        return 0.05;
    }

    /// <summary>Sheet frame with the title block; returns the opening svg (closed by the caller when open is true).</summary>
    string Kader(int blad, int bladen, string stuk, string materiaal, string aantal, string schaal, string datum, bool open = false)
    {
        var c = CultureInfo.InvariantCulture;
        string L(string s) => H(Lang.T(s));
        var sb = new StringBuilder("<svg viewBox='0 0 420 297' xmlns='http://www.w3.org/2000/svg' font-family='Segoe UI,Arial,sans-serif'>");
        sb.Append("<rect x='10' y='10' width='400' height='277' fill='none' stroke='#1f2933' stroke-width='0.5'/>");
        // title block 170 x 40 at the bottom right
        double x = 240, y = 247;
        sb.Append($"<rect x='{x}' y='{y}' width='170' height='40' fill='#fff' stroke='#1f2933' stroke-width='0.5'/>");
        foreach (double yy in new[] { 10.0, 20, 30 }) sb.Append($"<line x1='{x}' y1='{y + yy}' x2='{x + 170}' y2='{y + yy}' stroke='#1f2933' stroke-width='0.25'/>");
        sb.Append($"<line x1='{x + 120}' y1='{y + 20}' x2='{x + 120}' y2='{y + 40}' stroke='#1f2933' stroke-width='0.25'/>");
        string T(double tx, double ty, string label, string val, double fs = 3.6) =>
            $"<text x='{(tx + 2).ToString(c)}' y='{(ty + 3.2).ToString(c)}' font-size='2.2' fill='#5f6b7a'>{label}</text>" +
            $"<text x='{(tx + 2).ToString(c)}' y='{(ty + 8.2).ToString(c)}' font-size='{fs.ToString(c)}' fill='#1f2933'>{H(val)}</text>";
        sb.Append(T(x, y, L("Project"), _t.Title, 4));
        sb.Append(T(x, y + 10, L("Piece"), stuk.Length > 60 ? stuk[..57] + "..." : stuk));
        sb.Append(T(x, y + 20, L("Material"), materiaal == "" ? "-" : materiaal, 3.2));
        sb.Append(T(x + 120, y + 20, L("Number"), aantal == "" ? "-" : aantal));
        sb.Append(T(x, y + 30, $"{AppInfo.Naam}  ·  {datum}", "", 3));
        sb.Append($"<text x='{x + 2}' y='{y + 38}' font-size='3.4'>{L("Scale")} {H(schaal)}</text>");
        sb.Append(T(x + 120, y + 30, L("Sheet"), $"{blad} / {bladen}"));
        if (!open) sb.Append("</svg>");
        return sb.ToString();
    }

    /// <summary>The flat strip at scale s: outline with notches, fold lines, holes, dimensions, section sketch and scale bar.</summary>
    string Strook(PartDrawing d, double s)
    {
        var c = CultureInfo.InvariantCulture;
        string N(double v) => v.ToString("0.###", c);
        string G(double v) => v.ToString("0.#", c);
        string L(string t) => H(Lang.T(t));
        string F(string fmt, params object[] a) => H(string.Format(c, Lang.T(fmt), a));
        string R(string fmt, params object[] a) => string.Format(c, Lang.T(fmt), a);
        var sb = new StringBuilder();
        double ox = 45, oy = 62;                                  // top left corner of the strip on the sheet [mm]
        double w = d.Length * s, h = d.Width * s;
        double X(double x) => ox + x * s;
        double Y(double y) => oy + y * s;

        sb.Append($"<text x='20' y='24' font-size='7' font-weight='600'>{H(string.Join(", ", d.Members))}</text>");
        sb.Append($"<text x='20' y='32' font-size='4'>{H(d.Kind == "splice" ? Lang.T("splice plate") : Tr.Profile(d.Profile))}  ·  {F("flat strip {0} × {1} mm", G(d.Width), G(d.Length))}  ·  {F("make {0}", d.Count)}</text>");

        // outline and notches
        sb.Append($"<rect x='{N(ox)}' y='{N(oy)}' width='{N(w)}' height='{N(h)}' fill='#f1f4f8' stroke='#1f2933' stroke-width='0.5'/>");
        foreach (var cu in d.Cutouts)
            sb.Append($"<rect x='{N(X(cu.X0))}' y='{N(Y(cu.Y0))}' width='{N((cu.X1 - cu.X0) * s)}' height='{N((cu.Y1 - cu.Y0) * s)}' fill='#fff' stroke='#1f2933' stroke-width='0.5'/>");
        // fold lines (dash-dot) across the length
        foreach (double f in d.Folds)
            sb.Append($"<line x1='{N(ox - 4)}' y1='{N(Y(f))}' x2='{N(ox + w + 4)}' y2='{N(Y(f))}' stroke='#2563eb' stroke-width='0.35' stroke-dasharray='6 1.5 1 1.5'/>");
        // holes with centre marks
        double r = d.HoleDiameter / 2 * s;
        foreach (var (hx, hy) in d.Holes)
        {
            sb.Append($"<circle cx='{N(X(hx))}' cy='{N(Y(hy))}' r='{N(r)}' fill='#fff' stroke='#1f2933' stroke-width='0.35'/>");
            sb.Append($"<line x1='{N(X(hx) - r - 1.5)}' y1='{N(Y(hy))}' x2='{N(X(hx) + r + 1.5)}' y2='{N(Y(hy))}' stroke='#c0392b' stroke-width='0.18'/>");
            sb.Append($"<line x1='{N(X(hx))}' y1='{N(Y(hy) - r - 1.5)}' x2='{N(X(hx))}' y2='{N(Y(hy) + r + 1.5)}' stroke='#c0392b' stroke-width='0.18'/>");
        }

        // dimensions: total length below, width left, folds right, hole positions above (from the left end)
        string Maat(double x1, double y1, double x2, double y2, string tekst, bool verticaal = false)
        {
            var m = new StringBuilder($"<line x1='{N(x1)}' y1='{N(y1)}' x2='{N(x2)}' y2='{N(y2)}' stroke='#1f2933' stroke-width='0.25' marker-start='url(#p)' marker-end='url(#p)'/>");
            double tx = (x1 + x2) / 2, ty = (y1 + y2) / 2;
            m.Append(verticaal
                ? $"<text x='{N(tx - 1.5)}' y='{N(ty)}' font-size='3.2' text-anchor='middle' transform='rotate(-90 {N(tx - 1.5)} {N(ty)})'>{H(tekst)}</text>"
                : $"<text x='{N(tx)}' y='{N(ty - 1.2)}' font-size='3.2' text-anchor='middle'>{H(tekst)}</text>");
            return m.ToString();
        }
        sb.Append("<defs><marker id='p' viewBox='0 0 10 10' refX='5' refY='5' markerWidth='3' markerHeight='3' orient='auto-start-reverse'><path d='M0,2 L10,5 L0,8 z' fill='#1f2933'/></marker></defs>");
        double yb = oy + h + 10;
        sb.Append($"<line x1='{N(ox)}' y1='{N(oy + h + 1)}' x2='{N(ox)}' y2='{N(yb + 2)}' stroke='#1f2933' stroke-width='0.18'/><line x1='{N(ox + w)}' y1='{N(oy + h + 1)}' x2='{N(ox + w)}' y2='{N(yb + 2)}' stroke='#1f2933' stroke-width='0.18'/>");
        sb.Append(Maat(ox, yb, ox + w, yb, G(d.Length)));
        double xl = ox - 10;
        sb.Append($"<line x1='{N(ox - 1)}' y1='{N(oy)}' x2='{N(xl - 2)}' y2='{N(oy)}' stroke='#1f2933' stroke-width='0.18'/><line x1='{N(ox - 1)}' y1='{N(oy + h)}' x2='{N(xl - 2)}' y2='{N(oy + h)}' stroke='#1f2933' stroke-width='0.18'/>");
        sb.Append(Maat(xl, oy, xl, oy + h, G(d.Width), verticaal: true));
        if (d.Faces.Count > 1)
        {
            double xr = ox + w + 12, y0 = 0;
            foreach (double f in d.Faces)
            {
                sb.Append(Maat(xr, Y(y0), xr, Y(y0 + f), G(f), verticaal: true));
                y0 += f;
            }
            sb.Append($"<text x='{N(ox + w + 18)}' y='{N(oy + h / 2)}' font-size='3.2' fill='#2563eb'>{L("fold 90°")}</text>");
        }
        // hole x positions as ordinates from the left end, above the strip
        double ya = oy - 6;
        var xs = d.Holes.Select(q => q.X).Distinct().OrderBy(x => x).ToList();
        if (xs.Count > 0)
        {
            sb.Append($"<line x1='{N(ox)}' y1='{N(oy - 1)}' x2='{N(ox)}' y2='{N(ya - 12)}' stroke='#1f2933' stroke-width='0.18'/><text x='{N(ox)}' y='{N(ya - 13)}' font-size='3' text-anchor='middle'>0</text>");
            double vorige = double.NegativeInfinity;
            foreach (double hx in xs)
            {
                double px = X(hx);
                double lift = px - vorige < 7 ? 6 : 0;              // keep close labels apart
                sb.Append($"<line x1='{N(px)}' y1='{N(oy - 1)}' x2='{N(px)}' y2='{N(ya - lift)}' stroke='#1f2933' stroke-width='0.18'/>");
                sb.Append($"<text x='{N(px)}' y='{N(ya - lift - 1)}' font-size='3' text-anchor='end' transform='rotate(-60 {N(px)} {N(ya - lift - 1)})'>{G(hx)}</text>");
                vorige = lift > 0 ? double.NegativeInfinity : px;
            }
        }

        // notes under the drawing
        double yt = Math.Max(yb + 16, oy + h + 26);
        var regels = new List<string>();
        if (d.Holes.Count > 0)
            regels.Add(R("{0} holes Ø {1} mm; x from the left end (dimensions above), y = {2} mm from the top edge.", d.Holes.Count, G(d.HoleDiameter), string.Join(" / ", d.Holes.Select(q => G(q.Y)).Distinct())));
        if (d.Folds.Count > 0) regels.Add(R("Fold {0}× 90°, all to the same side, on the blue lines; inner bend radius = thickness (faces on the right from fold line to fold line).", d.Folds.Count));
        foreach (var cu in d.Cutouts)
            regels.Add(R("Notch: cut the standing leg away from x = {0} to {1} mm.", G(cu.X0), G(cu.X1)));
        regels.AddRange(d.Notes.Select(Lang.T));
        regels.Add(Lang.T("Dimensions in mm. Sharp edges deburred."));
        foreach (var rg in regels) { sb.Append($"<text x='20' y='{N(yt)}' font-size='3.4'>{H(rg)}</text>"); yt += 5.5; }

        // section sketch: faces turned 90° each (angle L, channel U, box)
        if (d.Faces.Count > 1)
        {
            double k = 22 / Math.Max(d.Faces.Max(), 1), px = 300, py = 195, dx = 1, dy = 0;
            var pts = new List<string>();
            if (d.Faces.Count == 2)
            {
                pts.Add($"{N(300)},{N(195)}"); pts.Add($"{N(300)},{N(195 + d.Faces[0] * k)}"); pts.Add($"{N(300 + d.Faces[1] * k)},{N(195 + d.Faces[0] * k)}");
            }
            else
            {
                // channel: flange down, web across, flange up; box: the same and closed
                px = 300; py = 195; dx = 0; dy = 1;
                pts.Add($"{N(px)},{N(py)}");
                foreach (double f in d.Faces)
                {
                    px += dx * f * k; py += dy * f * k;
                    pts.Add($"{N(px)},{N(py)}");
                    (dx, dy) = (dy, -dx);                                 // turn 90°
                }
            }
            sb.Append($"<polyline points='{string.Join(" ", pts)}' fill='none' stroke='#1f2933' stroke-width='1.2' stroke-linejoin='round'/>");
            sb.Append($"<text x='290' y='188' font-size='3.2' fill='#5f6b7a'>{L("Section after folding (not to scale)")}</text>");
        }

        // scale bar: 100 mm at the drawing scale
        double sb0 = 20, sbY = 280, len = 100 * s;
        sb.Append($"<line x1='{N(sb0)}' y1='{N(sbY)}' x2='{N(sb0 + len)}' y2='{N(sbY)}' stroke='#1f2933' stroke-width='0.8'/>");
        sb.Append($"<line x1='{N(sb0)}' y1='{N(sbY - 2)}' x2='{N(sb0)}' y2='{N(sbY + 2)}' stroke='#1f2933' stroke-width='0.4'/><line x1='{N(sb0 + len)}' y1='{N(sbY - 2)}' x2='{N(sb0 + len)}' y2='{N(sbY + 2)}' stroke='#1f2933' stroke-width='0.4'/>");
        sb.Append($"<text x='{N(sb0)}' y='{N(sbY - 3)}' font-size='3'>{F("100 mm at scale 1:{0}: measure this after printing", (1 / s).ToString("0", c))}</text>");
        return sb.ToString();
    }
}
