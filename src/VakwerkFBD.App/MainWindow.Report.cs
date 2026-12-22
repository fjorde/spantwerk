using System.Globalization;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>Calculation report (HTML, print as PDF), bill of materials and cutting list (CSV).</summary>
public partial class MainWindow
{
    record StukRegel(string Profiel, string Materiaal, int Aantal, double Lengte, double Massa);

    List<StukRegel> StukRegels()
    {
        var uit = new List<StukRegel>();
        foreach (var g in _t.Members.GroupBy(m => _t.Profiles.TryGetValue(m, out var p) ? p : "(no profile)").OrderBy(g => g.Key))
        {
            double L = g.Sum(m => _t.Length(m));
            var p = Profielen.Zoek(g.Key);
            var mat = DesignCheck.MaterialOf(p, _mat);
            uit.Add(new StukRegel(p is null ? g.Key : Tr.Profile(p.Naam), p is null ? "-" : Tr.Material(mat), g.Count(), L, p is null ? 0.0 : p.MassaPerM(mat) * L));
        }
        return uit;
    }

    /// <summary>Cost estimate of the open design (CostEstimate): the prices can be changed and are kept in the settings.</summary>
    void Kosten()
    {
        if (_t.Members.Count == 0 || _t.Members.Any(m => !_t.Profiles.ContainsKey(m))) { Dlg.Show(this, Lang.T("Give every member a profile first (Optimize, F6)."), Lang.T("Cost estimate"), MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var p = AppSettings.Current.Costs;
        static string G(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        var r = InvoerVenster.Vraag(this, "Cost estimate", new[]
        {
            new Veld("st", "Steel DC01 [€/kg]", G(p.SteelPerKg)), new Veld("al", "Aluminium 1050A [€/kg]", G(p.AluPerKg)),
            new Veld("cut", "Per cut [€]", G(p.PerCut)), new Veld("fold", "Per fold [€]", G(p.PerFold)),
            new Veld("hole", "Per hole [€]", G(p.PerHole)), new Veld("notch", "Per notch [€]", G(p.PerNotch)),
            new Veld("bolt", "Per bolt set, bought [€]", G(p.PerBolt)), new Veld("asm", "Assembly per bolt [€]", G(p.AssemblyPerBolt)),
        }, Lang.T("Rough prices to compare designs, not a quote. The counts come from the workshop drawings and the assembly guide."));
        if (r is null) return;
        try
        {
            p.SteelPerKg = InvoerVenster.Getal(r["st"]); p.AluPerKg = InvoerVenster.Getal(r["al"]);
            p.PerCut = InvoerVenster.Getal(r["cut"]); p.PerFold = InvoerVenster.Getal(r["fold"]);
            p.PerHole = InvoerVenster.Getal(r["hole"]); p.PerNotch = InvoerVenster.Getal(r["notch"]);
            p.PerBolt = InvoerVenster.Getal(r["bolt"]); p.AssemblyPerBolt = InvoerVenster.Getal(r["asm"]);
            AppSettings.Current.Save();
        }
        catch (FormatException) { Dlg.Show(this, Lang.T("Enter valid numbers."), Lang.T("Cost estimate"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        CostResult k;
        try { k = CostEstimate.Run(_t, _mat, _as, p, _os.Sheets); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { Dlg.Show(this, ex.Message, Lang.T("Cost estimate"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        var ci = CultureInfo.CurrentCulture;
        string E(double v) => "€\u00A0" + v.ToString("0.00", ci);            // never a line break between € and the amount
        string tekst = string.Join("\n", new[]
        {
            // the amount first: a long description then wraps without losing its amount
            E(k.Material) + "    " + string.Format(ci, Lang.T("Material: steel {0:0} g, aluminium {1:0} g"), k.Steel * 1000, k.Aluminium * 1000),
            E(k.Workshop) + "    " + string.Format(ci, Lang.T("Workshop: {0} cuts, {1} folds, {2} holes, {3} notches"), k.Cuts, k.Folds, k.Holes, k.Notches),
            E(k.BoltsCost) + "    " + string.Format(ci, Lang.T("Bolts: {0} sets"), k.Bolts),
            E(k.Assembly) + "    " + string.Format(ci, Lang.T("Assembly: {0} bolts"), k.Bolts),
            "",
            E(k.Total) + "    " + Lang.T("Total"),
        });
        Dlg.Show(this, tekst, Lang.T("Cost estimate"), MessageBoxButton.OK, MessageBoxImage.Information);
        _status.Text = Lang.T("Cost estimate") + ": " + E(k.Total);
    }

    void Stuklijst()
    {
        if (_t.Members.Count == 0) { _status.Text = "There are no members yet"; return; }
        var dlg = new SaveFileDialog { Title = "Save bill of materials", Filter = "CSV for Excel (*.csv)|*.csv", FileName = MaakBestandsnaam(_t.Title) + " bill of materials.csv" };
        if (dlg.ShowDialog(this) != true) return;
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("sep=;\r\nProfile;Material;Number of members;Total length [m];Mass [kg]\r\n");
        foreach (var s in StukRegels())
            sb.Append($"{s.Profiel};{s.Materiaal};{s.Aantal};{s.Lengte.ToString("0.000", c)};{s.Massa.ToString("0.000", c)}\r\n");
        sb.Append("\r\nMember;Nodes;Profile;Length [mm];N [kN];Utilisation [%]\r\n");
        foreach (var m in _t.Members)
        {
            var ev = _design?.Members.FirstOrDefault(x => x.Member == m);
            sb.Append($"{(_labels.TryGetValue(m, out var l) ? l : "")};{m.A}-{m.B};{(_t.Profiles.TryGetValue(m, out var p) ? Tr.Profile(p) : "")};{(_t.Length(m) * 1000).ToString("0.0", c)};" +
                      $"{(_r is not null && _r.Forces.TryGetValue(m, out var n) ? n.ToString("0.000", c) : "")};{(ev is { HasProfile: true } ? (ev.Util * 100).ToString("0", c) : "")}\r\n");
        }
        System.IO.File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
        _status.Text = $"Bill of materials saved: {dlg.FileName}";
    }

    void Snijlijst()
    {
        var stukken = Nesting.Pieces(_t, _mat, _labels, _os.Sheets, _as.Connections);
        if (stukken.Count == 0) { Dlg.Show(this, "There are no sheet profiles yet (Optimize, F6).", "Cutting list", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var dlg = new SaveFileDialog { Title = "Save cutting list", Filter = "CSV for Excel (*.csv)|*.csv", FileName = MaakBestandsnaam(_t.Title) + " cutting list.csv" };
        if (dlg.ShowDialog(this) != true) return;
        System.IO.File.WriteAllText(dlg.FileName, NestingWindow.CuttingListCsv(stukken, _os.Thickness), new UTF8Encoding(true));
        _status.Text = $"Cutting list saved: {dlg.FileName}";
    }

    static string H(string s) => System.Net.WebUtility.HtmlEncode(s);

    /// <summary>Name of a check; the member check gives its governing failure mode, named as in the profile table.</summary>
    static string Toetsnaam(CheckRow r) => r.Group == CheckReport.Member ? Tr.Governing(r.Check) : r.Check;

    string Svg()
    {
        if (_t.NodeCount == 0) return "";
        Func<Vec3, (double x, double y)> proj = _t.Dim == 2 ? p => (p.X, p.Y) : p => (p.X + 0.35 * p.Y, p.Z + 0.25 * p.Y);
        var pts = _t.Nodes.ToDictionary(kv => kv.Key, kv => proj(kv.Value));
        double x0 = pts.Values.Min(p => p.x), x1 = pts.Values.Max(p => p.x), y0 = pts.Values.Min(p => p.y), y1 = pts.Values.Max(p => p.y);
        double w = 760, hh = 380, s = Math.Min((w - 80) / Math.Max(x1 - x0, 1e-6), (hh - 80) / Math.Max(y1 - y0, 1e-6));
        (double, double) S((double x, double y) p) => (40 + (p.x - x0) * s, hh - 40 - (p.y - y0) * s);
        var inv = CultureInfo.InvariantCulture;
        string F(double v) => v.ToString("0.#", inv);
        string Hex(System.Windows.Media.Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";
        var sb = new StringBuilder($"<svg viewBox='0 0 {F(w)} {F(hh)}' xmlns='http://www.w3.org/2000/svg' style='width:100%;max-width:760px;background:#fbfcfe;border:1px solid #d9dee5;border-radius:8px'>");
        double fmax = Math.Max(_r?.MaxAbsForce ?? 1, 1e-9);
        foreach (var m in _t.Members)
        {
            var (ax, ay) = S(pts[m.A]);
            var (bx, by) = S(pts[m.B]);
            string kl = "#34495e";
            double dk = 2.4;
            var ev = _design?.Members.FirstOrDefault(x => x.Member == m);
            if (ev is { HasProfile: true }) kl = Hex(Kleuren.Sample(Kleuren.UtilScale, ev.Util));
            else if (_r is not null && _r.Forces.TryGetValue(m, out var n)) { kl = Hex(Kleuren.Sample(Kleuren.ForceScale, n / fmax)); dk = 1.4 + 4 * Math.Abs(n) / fmax; }
            sb.Append($"<line x1='{F(ax)}' y1='{F(ay)}' x2='{F(bx)}' y2='{F(by)}' stroke='{kl}' stroke-width='{F(dk)}' stroke-linecap='round'/>");
            if (_t.Members.Count <= 60 && _labels.TryGetValue(m, out var lab))
                sb.Append($"<text x='{F((ax + bx) / 2)}' y='{F((ay + by) / 2 - 4)}' font-size='9' fill='#5f6b7a' text-anchor='middle'>{H(lab)}</text>");
        }
        foreach (var kv in pts)
        {
            var (x, y) = S(kv.Value);
            if (_t.SupportsByNode.ContainsKey(kv.Key))
                sb.Append($"<polygon points='{F(x)},{F(y)} {F(x - 8)},{F(y + 13)} {F(x + 8)},{F(y + 13)}' fill='#9aa5b1' stroke='#4d5a66'/>");
            if (_t.Loads.ContainsKey(kv.Key))
                sb.Append($"<line x1='{F(x)}' y1='{F(y - 40)}' x2='{F(x)}' y2='{F(y - 8)}' stroke='#e67e22' stroke-width='2.5'/><polygon points='{F(x - 5)},{F(y - 12)} {F(x + 5)},{F(y - 12)} {F(x)},{F(y - 4)}' fill='#e67e22'/>");
            sb.Append($"<circle cx='{F(x)}' cy='{F(y)}' r='3.5' fill='#fff' stroke='#2c3e50' stroke-width='1.3'/>");
            if (_t.NodeCount <= 60) sb.Append($"<text x='{F(x + 5)}' y='{F(y - 6)}' font-size='10' fill='#2c3e50'>{H(kv.Key)}</text>");
        }
        sb.Append("</svg>");
        return sb.ToString();
    }

    void Rekenverslag()
    {
        if (_t.Members.Count == 0) { _status.Text = "There is no model yet"; return; }
        if (_r is null) { Oplossen(); if (_r is null) return; }
        var dlg = new SaveFileDialog { Title = "Save calculation report", Filter = "Web page (*.html)|*.html", FileName = MaakBestandsnaam(_t.Title) + " calculation report.html" };
        if (dlg.ShowDialog(this) != true) return;
        var c = CultureInfo.InvariantCulture;
        string G(double v, string f = "0.000") => v.ToString(f, c);
        var det = _t.GetDeterminacy();
        var d = _design;
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang='en'><head><meta charset='utf-8'><title>").Append(H(_t.Title)).Append(" - calculation report</title><style>")
          .Append("body{font-family:'Segoe UI',Arial,sans-serif;color:#1f2933;max-width:920px;margin:30px auto;padding:0 20px;line-height:1.45}")
          .Append("h1{color:#0f1f3d;margin-bottom:0}h2{color:#2563eb;border-bottom:2px solid #dbe7ff;padding-bottom:4px;margin-top:28px}")
          .Append(".sub{color:#5f6b7a}table{border-collapse:collapse;width:100%;font-size:13px}th,td{padding:4px 8px;border-bottom:1px solid #e5e8ec;text-align:right}")
          .Append("th{background:#eef2f7}td:first-child,th:first-child{text-align:left}.trek{color:#c0392b}.druk{color:#1565c0}")
          .Append(".ok{color:#1e8449;font-weight:600}.nok{color:#c0392b;font-weight:600}.let{color:#b9770e}.kaart{display:inline-block;border:1px solid #d9dee5;border-radius:8px;padding:8px 14px;margin:0 8px 8px 0}")
          .Append(".kaart b{display:block;font-size:20px}@media print{body{margin:0}h2{break-after:avoid}}</style></head><body>");
        sb.Append($"<h1>{H(_t.Title)}</h1><div class='sub'>Calculation report {H(AppInfo.Naam)} {H(AppInfo.Versie)}  ·  {DateTime.Now.ToString("d MMMM yyyy HH:mm", CultureInfo.GetCultureInfo("en-GB"))}</div>");
        int hfd = 1;
        if (d is not null && d.AllProfiles)
        {
            sb.Append($"<h2>{hfd++}. Summary</h2>");
            sb.Append($"<div class='kaart'>Structure mass<b>{Gram(d.TotalMass)}</b></div><div class='kaart'>Predicted failure load<b>{G(d.FailureLoadKg, "0")} kg</b></div>");
            sb.Append($"<div class='kaart'>Efficiency<b>{G(d.Efficiency, "0")}×</b></div><div class='kaart'>Highest utilisation<b>{G(d.MaxUtil * 100, "0")} %</b></div>");
            sb.Append($"<div class='kaart'>Deflection at the load<b>{G(d.LoadPointDeflectionMm, "0.00")} mm</b></div>");
            sb.Append($"<p class='sub'>Safety factor {G(_as.SafetyFactor, "0.##")}, dynamic factor {G(_as.DynamicFactor, "0.##")}, self-weight {(_as.IncludeSelfWeight ? "included" : "not included")}, " +
                      $"bolts {_as.Connections.For(_t).BoltsPerEnd} × M{_as.Connections.BoltDiameter} per member end. The failure load is calculated without safety factor; " +
                      $"working load = {G(d.WorkingLoadKg, "0")} kg. First to fail: {H(d.FirstToFail?.Label ?? "-")} ({H(Tr.Governing(d.FirstToFail?.Governing))}).</p>");
        }
        sb.Append($"<h2>{hfd++}. Model</h2>").Append(Svg());
        sb.Append($"<p>{(_t.Dim == 2 ? "2D" : "3D")} truss with {det.Nodes} nodes, {det.Members} members and {det.Reactions} support reactions. " +
                  $"m + r - {_t.Dim}n = {det.Members} + {det.Reactions} - {det.Equations} = {det.Degree}: <b>{H(det.Text)}</b>. " +
                  $"Solved with the {H(Tr.Method(_r.Method))}.</p>");
        if (_t.Loads.Count > 0)
        {
            sb.Append("<table><tr><th>Node</th><th>Fx [kN]</th><th>Fy [kN]</th>").Append(_t.Dim == 3 ? "<th>Fz [kN]</th>" : "").Append("</tr>");
            foreach (var kv in _t.Loads)
                sb.Append($"<tr><td>{H(kv.Key)}</td><td>{G(kv.Value.X)}</td><td>{G(kv.Value.Y)}</td>{(_t.Dim == 3 ? $"<td>{G(kv.Value.Z)}</td>" : "")}</tr>");
            sb.Append("</table>");
        }
        sb.Append($"<h2>{hfd++}. Support reactions</h2><table><tr><th>Reaction</th><th>Node</th><th>Value [kN]</th></tr>");
        foreach (var x in _r.Reactions) sb.Append($"<tr><td>{H(x.Label)}</td><td>{H(x.Node)}</td><td>{G(x.Value)}</td></tr>");
        sb.Append("</table>");
        sb.Append($"<h2>{hfd++}. Member forces</h2><table><tr><th>Member</th><th>Nodes</th><th>Length [mm]</th><th>N [kN]</th><th>Type</th></tr>");
        foreach (var m in _t.Members.OrderBy(m => _labels.TryGetValue(m, out var l) ? l : "", StringComparer.Ordinal))
        {
            double n = _r.Forces.TryGetValue(m, out var v) ? v : 0;
            string soort = n > 1e-9 ? "trek" : n < -1e-9 ? "druk" : "nul";
            string tekst = n > 1e-9 ? "tension" : n < -1e-9 ? "compression" : "zero";
            sb.Append($"<tr><td>{H(_labels.TryGetValue(m, out var l) ? l : "")}</td><td>{H(m.A)}-{H(m.B)}</td><td>{G(_t.Length(m) * 1000, "0.0")}</td><td class='{soort}'>{G(n)}</td><td class='{soort}'>{tekst}</td></tr>");
        }
        sb.Append("</table>");
        if (d is not null && d.Members.Any(x => x.HasProfile))
        {
            sb.Append($"<h2>{hfd++}. Profiles and strength</h2>");
            sb.Append("<p class='sub'>Tension: yielding A fy and net section 0.9 Anet fu / 1.25 (eccentric end connection of open sections). Compression: buckling χ A fy with χ from " +
                      "λ = Lcr / i, local plate buckling (effective area), torsional-flexural buckling of open sections, joint eccentricity; slenderness max. 180 (compression) / 250 (tension). " +
                      "Bolts: shear 0.6 fub As / 1.25 and bearing 2.5 αb fu d t / 1.25.</p>");
            sb.Append("<table><tr><th>Member</th><th>Profile</th><th>Metal</th><th>N [kN]</th><th>λ</th><th>χ</th><th>Capacity [kN]</th><th>Bolts [kN]</th><th>Utilisation</th><th>Governing</th><th>Mass [g]</th></tr>");
            foreach (var x in d.Members.OrderBy(x => x.Label, StringComparer.Ordinal))
            {
                if (!x.HasProfile) { sb.Append($"<tr><td>{H(x.Label)}</td><td colspan='10' class='nok'>no profile</td></tr>"); continue; }
                string kl = !x.Ok ? "nok" : x.Util > 0.85 ? "let" : "ok";
                var r = x.Check!;
                sb.Append($"<tr><td>{H(x.Label)}</td><td>{H(Tr.ProfileShort(x.Profile!))}</td><td>{H(Tr.MaterialShort(x.Material))}</td><td>{G(x.N)}</td><td>{G(r.Lam, "0")}</td>" +
                          $"<td>{G(r.Chi, "0.000")}</td><td>{G(r.Cap, "0.00")}</td><td>{(x.Connection is null ? "-" : G(x.Connection.Capacity, "0.00"))}</td>" +
                          $"<td class='{kl}'>{G(x.Util * 100, "0")} %</td><td>{H(Tr.Governing(x.Governing))}</td><td>{G(x.Mass * 1000, "0.0")}</td></tr>");
            }
            sb.Append("</table><h3>Bill of materials</h3><table><tr><th>Profile</th><th>Material</th><th>Number</th><th>Length [m]</th><th>Mass [kg]</th></tr>");
            foreach (var s in StukRegels())
                sb.Append($"<tr><td>{H(s.Profiel)}</td><td>{H(s.Materiaal)}</td><td>{s.Aantal}</td><td>{G(s.Lengte)}</td><td>{G(s.Massa)}</td></tr>");
            sb.Append("</table>");
            var stukken = Nesting.Pieces(_t, _mat, _labels, _os.Sheets, _as.Connections);
            if (stukken.Count > 0)
            {
                var n = Nesting.Nest(stukken, _os.Sheets);
                sb.Append($"<h3>Sheets</h3><p>{(n.Fits ? "<span class='ok'>Fits on the available sheets.</span>" : "<span class='nok'>Does not fit on the available sheets.</span>")} " +
                          $"Steel strips {G(n.Area(false) / 1e4, "0")} cm², aluminium strips {G(n.Area(true) / 1e4, "0")} cm².</p>");
            }
        }
        if (d is { AllProfiles: true })
        {
            // every check in one overview, as in the Checks window (stability only when the stability analysis was run)
            CheckReportResult? cr = null;
            try { cr = CheckReport.Run(_t, _mat, _as, _os.Sheets, _stabJoints); } catch (InvalidOperationException) { }
            if (cr is not null && cr.Rows.Count > 0)
            {
                int fout = cr.Rows.Count(x => !x.Ok);
                sb.Append($"<h2>{hfd++}. Check overview</h2>");
                sb.Append($"<p>{(fout == 0 ? $"<span class='ok'>All {cr.Rows.Count} checks pass.</span>" : $"<span class='nok'>{fout} of {cr.Rows.Count} checks do not pass.</span>")} " +
                          "Design value = member force × safety factor (load × dynamic factor + self-weight); use = design value / resistance.</p>");
                sb.Append("<table><tr><th>Group</th><th>Checks</th><th>Not OK</th><th>Highest use</th><th>Governing</th></tr>");
                foreach (var g in CheckReport.Groups)
                {
                    var rijen = cr.Group(g).ToList();
                    if (rijen.Count == 0) continue;
                    var m = rijen[0];
                    string kl = !m.Ok ? "nok" : m.Util > 0.85 ? "let" : "ok";
                    sb.Append($"<tr><td>{H(g)}</td><td>{rijen.Count}</td><td>{rijen.Count(x => !x.Ok)}</td><td class='{kl}'>{G(Math.Min(m.Util, 9.99) * 100, "0")} %</td>" +
                              $"<td style='text-align:left'>{H(m.Item)}: {H(Toetsnaam(m))} ({G(Math.Abs(m.Demand), "0.00")} / {G(m.Capacity, "0.00")} {H(m.Unit)}, {H(m.Rule)})</td></tr>");
                }
                sb.Append("</table>");
                var zwaar = cr.Rows.Where(x => x.Util > 0.85).OrderByDescending(x => x.Util).Take(25).ToList();
                if (zwaar.Count > 0)
                {
                    sb.Append("<h3>Checks above 85 %</h3><table><tr><th>Group</th><th>Item</th><th>Check</th><th>Design value</th><th>Resistance</th><th>Use</th><th>Rule</th></tr>");
                    foreach (var x in zwaar)
                        sb.Append($"<tr><td>{H(x.Group)}</td><td>{H(x.Item)}</td><td style='text-align:left'>{H(Toetsnaam(x))}</td><td>{G(Math.Abs(x.Demand), "0.00")} {H(x.Unit)}</td>" +
                                  $"<td>{G(x.Capacity, "0.00")} {H(x.Unit)}</td><td class='{(x.Ok ? "let" : "nok")}'>{G(Math.Min(x.Util, 9.99) * 100, "0")} %</td><td style='text-align:left'>{H(x.Rule)}</td></tr>");
                    sb.Append("</table>");
                }
                if (cr.Notes.Count > 0) sb.Append("<p class='sub'>Not checked or simplified: " + string.Join(" ", cr.Notes.Select(H)) + "</p>");
            }
        }
        if (d is { AllProfiles: true })
        {
            // hand calculation of the most used members (the same numbers as the program)
            var zwaarst = d.Members.Where(x => x.HasProfile).OrderByDescending(x => x.Util).Take(3).ToList();
            if (zwaarst.Count > 0)
            {
                sb.Append($"<h2>{hfd++}. Hand calculation</h2><p class='sub'>The member check of the {zwaarst.Count} most used members written out with the real numbers " +
                          "(Analysis > Hand calculation shows any member).</p>");
                foreach (var x in zwaarst)
                {
                    sb.Append($"<h3>{H(x.Label)} ({H(x.Member.A)}-{H(x.Member.B)}), use {G(x.Util * 100, "0")} %</h3><table><tr><th>Step</th><th style='text-align:left'>Formula</th><th style='text-align:left'>Result</th></tr>");
                    foreach (var st in HandCalc.Member(x, _as, _t))
                        sb.Append($"<tr><td>{H(st.Title)}</td><td style='text-align:left;font-family:Consolas,monospace'>{H(st.Formula)}</td><td style='text-align:left'>{H(st.Result)}</td></tr>");
                    sb.Append("</table>");
                }
            }
        }
        if (_t.Dim == 2 && _r is not null)
        {
            // statics check with the method of sections: every member force that a cut can give, against the solver
            List<RitterCut>? cuts = null;
            try { cuts = Ritter.CheckAll(_t, _r); } catch (InvalidOperationException) { }
            if (cuts is { Count: > 0 })
            {
                int gelijk = cuts.Count(x => x.Difference <= 1e-6 + 1e-6 * Math.Abs(x.SolverN));
                sb.Append($"<h2>{hfd++}. Statics check (method of sections, Ritter)</h2><p>{cuts.Count} of {_t.Members.Count} members checked with a cut through three members " +
                          $"(moment equilibrium of one part about the point where the other two meet: N = ΣM / a); " +
                          (gelijk == cuts.Count ? "<span class='ok'>all agree with the stiffness method.</span>" : $"<span class='nok'>{cuts.Count - gelijk} differ from the solver.</span>") + "</p>");
                sb.Append("<table><tr><th>Member</th><th style='text-align:left'>Cut</th><th>Method</th><th>Arm [mm]</th><th>ΣM [kNm]</th><th>N cut [kN]</th><th>N solver [kN]</th></tr>");
                foreach (var x in cuts.OrderBy(x => _labels.TryGetValue(x.Member, out var l) ? l : "", StringComparer.Ordinal))
                {
                    string Lb(Member m) => _labels.TryGetValue(m, out var l) ? l : m.ToString();
                    sb.Append($"<tr><td>{H(Lb(x.Member))}</td><td style='text-align:left'>{H(string.Join(", ", x.Cut.Select(Lb)))}</td><td>{H(x.Method)}</td><td>{G(x.Arm * 1000, "0.0")}</td>" +
                              $"<td>{G(x.MomentExt, "0.0000")}</td><td>{G(x.N)}</td><td>{G(x.SolverN)}</td></tr>");
                }
                sb.Append("</table>");
            }
        }
        if (_t.Members.Count > 0)
        {
            ModalResult? mr = null;
            try { mr = Modal.Run(_t, _mat, _as, 4, true); } catch (InvalidOperationException) { }
            if (mr is { Modes.Count: > 0 })
            {
                sb.Append($"<h2>{hfd++}. Natural frequencies</h2><p class='sub'>Pin-jointed truss with lumped masses (half of each member at its nodes, bolts and plates, the test load at its node), " +
                          $"vibrating mass {G(mr.MassKg, "0.000")} kg. A low first frequency means a swinging or bumped load can make the structure vibrate.</p><table><tr><th>Mode</th><th>f [Hz]</th><th>Moves most at</th></tr>");
                foreach (var m in mr.Modes) sb.Append($"<tr><td>{m.Number}</td><td>{G(m.FrequencyHz, "0.00")}</td><td>{H(m.MaxNode)}</td></tr>");
                sb.Append("</table>");
            }
        }
        if (_frame is not null && d is { AllProfiles: true })
        {
            // the frame analysis the user ran last, redone on the current model
            FrameDesignResult? fr = null;
            try { fr = FrameCheck.Run(_t, _mat, _as, _frameJoints, _labels, _os.Sheets); } catch (InvalidOperationException) { }
            if (fr is not null)
            {
                string jt = fr.Joints switch { Core.Solver.JointType.Pinned => "hinged", Core.Solver.JointType.Rigid => "rigid", _ => "semi-rigid (bolt groups)" };
                sb.Append($"<h2>{hfd++}. Frame analysis (bending)</h2>");
                sb.Append($"<p>Members as Euler-Bernoulli beams, joints {jt}" +
                          (fr.Joints == Core.Solver.JointType.SemiRigid ? $", rotational stiffness per member end {G(FrameCheck.EndSpring(_as.Connections.For(_t)), "0.00")} kNm/rad (k_b·Σr², EN 1993-1-8 table 6.11)" : "") +
                          ". Self-weight acts along the members. Check: N·SF/N_Rd + k·My·SF/My,Rd + k·Mz·SF/Mz,Rd ≤ 1 with M_Rd = W_el·fy and k = 1/(1 − N·SF/Ncr) in compression; " +
                          "bolts: N/n together with M·r/Σr² on the outer bolt. Linear elastic (no second-order effects).</p>");
                sb.Append($"<div class='kaart'>Highest utilisation N + M<b>{G(fr.MaxUtil * 100, "0")} %</b></div><div class='kaart'>Truss analysis<b>{G(fr.Truss.MaxUtil * 100, "0")} %</b></div>");
                sb.Append($"<div class='kaart'>Largest moment<b>{G(fr.MaxMomentKNm * 1000, "0.00")} Nm</b></div><div class='kaart'>Deflection at the load<b>{G(fr.LoadPointDeflectionMm, "0.00")} mm</b></div>");
                sb.Append("<table><tr><th>Member</th><th>N [kN]</th><th>My [Nm]</th><th>Mz [Nm]</th><th>M end [Nm]</th><th>N</th><th>M</th><th>Bolts</th><th>Utilisation</th><th>Governing</th></tr>");
                foreach (var x in fr.Members.OrderBy(x => x.Label, StringComparer.Ordinal))
                {
                    string kl = !x.Ok ? "nok" : x.Util > 0.85 ? "let" : "ok";
                    sb.Append($"<tr><td>{H(x.Label)}</td><td>{G(x.N)}</td><td>{G(x.MyMax * 1000, "0.00")}</td><td>{G(x.MzMax * 1000, "0.00")}</td><td>{G(x.MEnd * 1000, "0.00")}</td>" +
                              $"<td>{G(x.UtilN * 100, "0")} %</td><td>{G(x.UtilM * 100, "0")} %</td><td>{(x.UtilBolt > 0 ? G(x.UtilBolt * 100, "0") + " %" : "-")}</td>" +
                              $"<td class='{kl}'>{G(x.Util * 100, "0")} %</td><td>{H(Tr.Governing(x.Governing))}</td></tr>");
                }
                sb.Append("</table>");
            }
        }
        if (_stabJoints is Core.Solver.JointType sj && d is { AllProfiles: true })
        {
            StabilityResult? st = null;
            try { st = StabilityCheck.RunWorst(_t, _mat, _as, sj, _labels); } catch (InvalidOperationException) { }
            if (st is not null)
            {
                sb.Append($"<h2>{hfd++}. Stability (buckling and second order)</h2>");
                sb.Append($"<p>Every member split into {st.Buckling.Subdivisions} beam parts ({st.Buckling.Dofs} unknowns), joints {H(sj.ToString())}. {(st.Combination == "" ? $"Design load = (load × dynamic factor + self-weight) × {G(st.LoadFactor, "0.##")}" : "Worst load combination: " + H(st.Combination))}. " +
                          "Linear buckling analysis K·φ = λ·(−K_G)·φ; buckling length per compressed member from N_cr = λ·N_Ed of the lowest mode it takes part in. " +
                          "Second-order (P-Δ) analysis with the imperfection in the shape of the lowest mode, members checked for N + M with β = 1 (EN 1993-1-1 5.2.2(7)b).</p>");
                sb.Append($"<div class='kaart'>αcr<b>{G(st.AlphaCr, "0.00")}</b></div>");
                if (!double.IsPositiveInfinity(st.AlphaCrGlobal)) sb.Append($"<div class='kaart'>αcr, global<b>{G(st.AlphaCrGlobal, "0.00")}</b></div>");
                sb.Append($"<div class='kaart'>Highest utilisation<b>{G(st.MaxUtil * 100, "0")} %</b></div>");
                sb.Append($"<p>{H(st.Classification)}</p>");
                if (st.SecondOrder is Core.Solver.SecondOrderResult so) sb.Append($"<p class='sub'>Imperfection: {H(so.ImperfectionText)}. Displacements second order / first order: {G(so.Amplification, "0.00")}.</p>");
                else sb.Append($"<p class='nok'>{H(st.SecondOrderError ?? "")}</p>");
                sb.Append("<table><tr><th>Member</th><th>N_Ed [kN]</th><th>N_cr [kN]</th><th>β model</th><th>β = 1</th><th>β model</th><th>2nd order N + M</th><th>Governing</th></tr>");
                foreach (var x in st.Members.OrderBy(x => x.Label, StringComparer.Ordinal))
                {
                    string kl = !x.Ok ? "nok" : x.Util > 0.85 ? "let" : "ok";
                    sb.Append($"<tr><td>{H(x.Label)}</td><td>{G(x.NEd)}</td><td>{(x.Ncr is double n ? G(n, "0.00") : "-")}</td><td>{(x.BetaModel is double b ? G(b, "0.00") : "-")}</td>" +
                              $"<td>{G(x.UtilBeta1 * 100, "0")} %</td><td>{G(x.UtilModel * 100, "0")} %</td><td class='{kl}'>{(x.UtilSecondOrder is double u ? G(u * 100, "0") + " %" : "-")}</td><td>{H(Tr.Governing(x.Governing))}</td></tr>");
                }
                sb.Append("</table>");
            }
        }
        if (_t.Eisen is Requirements e)
        {
            double? kg = d is { AllProfiles: true } && !double.IsInfinity(d.FailureLoadKg) ? d.FailureLoadKg : null;
            sb.Append($"<h2>{hfd++}. Project requirements {H(e.Project)}</h2><p>{H(e.Opdracht)}</p><table><tr><th>Requirement</th><th>Outcome</th><th>Details</th></tr>");
            foreach (var x in e.Check(_t, kg, d?.AllProfiles == true ? d.LoadPointDeflectionMm : null))
                sb.Append($"<tr><td>{H(Tr.Requirement(x.Name))}</td><td class='{(x.Ok ? "ok" : x.IsWarning ? "let" : "nok")}'>{(x.Ok ? "meets" : x.IsWarning ? "attention" : "does not meet")}</td><td style='text-align:left'>{H(x.Text)}</td></tr>");
            sb.Append("</table>");
            if (e.Aannames.Count > 0) sb.Append("<p class='sub'><b>Assumptions:</b> ").Append(H(string.Join(" ", e.Aannames))).Append("</p>");
        }
        sb.Append($"<p class='sub' style='margin-top:30px'>Made with {H(AppInfo.Naam)}. Print as PDF: Ctrl+P in the browser, choose 'Save as PDF'.</p></body></html>");
        System.IO.File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(false));
        _status.Text = $"Calculation report saved: {dlg.FileName}";
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); }
        catch (Exception) { /* no default browser: not a problem */ }
    }
}
