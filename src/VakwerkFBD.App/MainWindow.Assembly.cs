using System.Globalization;
using System.Text;
using Microsoft.Win32;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>Assembly guide and measuring plan (HTML, print as PDF): parts, bolts to have ready, assembly order, node cards and the
/// check dimensions and load steps of the test, in the interface language.</summary>
public partial class MainWindow
{
    void Montagehandleiding()
    {
        if (_t.Members.Count == 0) { _status.Text = Lang.T("There is no model yet"); return; }
        AssemblyGuideResult g;
        try { g = AssemblyGuide.Run(_t, _mat, _as, _os.Sheets); }
        catch (InvalidOperationException ex) { Dlg.Show(this, ex.Message, Lang.T("Assembly guide"), System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning); return; }
        var dlg = new SaveFileDialog
        {
            Title = Lang.T("Save assembly guide"), Filter = Lang.T("Web page (*.html)|*.html"),
            FileName = MaakBestandsnaam(_t.Title) + " " + Lang.T("assembly guide") + ".html",
        };
        if (dlg.ShowDialog(this) != true) return;
        System.IO.File.WriteAllText(dlg.FileName, MontageHtml(g), new UTF8Encoding(false));
        _status.Text = Lang.T("Assembly guide saved") + ": " + dlg.FileName;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); }
        catch (Exception) { /* no default browser: not a problem */ }
    }

    string MontageHtml(AssemblyGuideResult g)
    {
        var c = CultureInfo.InvariantCulture;
        string L(string s) => H(Lang.T(s));
        string F(string fmt, params object[] a) => H(string.Format(c, Lang.T(fmt), a));
        string G(double v, string f = "0.0") => v.ToString(f, c);
        string D(double mm) => G(mm, Math.Abs(mm) < 10 ? "0.00" : "0.0");
        string Rol(string code) => Naming.RoleNames.TryGetValue(code, out var r) ? Lang.T(r) : code;
        var sb = new StringBuilder();
        sb.Append($"<!doctype html><html lang='{(Lang.Dutch ? "nl" : "en")}'><head><meta charset='utf-8'><title>").Append(H(_t.Title)).Append(" - ").Append(L("assembly guide")).Append("</title><style>")
          .Append("body{font-family:'Segoe UI',Arial,sans-serif;color:#1f2933;max-width:920px;margin:30px auto;padding:0 20px;line-height:1.45}")
          .Append("h1{color:#0f1f3d;margin-bottom:0}h2{color:#2563eb;border-bottom:2px solid #dbe7ff;padding-bottom:4px;margin-top:28px}h3{margin-bottom:4px}")
          .Append(".sub{color:#5f6b7a}table{border-collapse:collapse;width:100%;font-size:13px}th,td{padding:4px 8px;border-bottom:1px solid #e5e8ec;text-align:right;vertical-align:top}")
          .Append("th{background:#eef2f7}td:first-child,th:first-child,.l{text-align:left}.kaart{display:inline-block;border:1px solid #d9dee5;border-radius:8px;padding:8px 14px;margin:0 8px 8px 0}")
          .Append(".kaart b{display:block;font-size:20px}.stap{border:1px solid #d9dee5;border-radius:8px;padding:10px 14px;margin:10px 0;break-inside:avoid}")
          .Append(".stap h3{margin:0 0 4px}.vak{display:inline-block;width:13px;height:13px;border:1.5px solid #4d5a66;border-radius:2px;margin-right:8px;vertical-align:-2px}")
          .Append(".chip{display:inline-block;background:#eef2f7;border-radius:10px;padding:1px 8px;margin:2px 3px 2px 0;font-size:12px}")
          .Append(".leeg{border-bottom:1px solid #9aa5b1;min-width:60px;display:inline-block}.laag{display:inline-block;border:1px solid #9aa5b1;border-radius:3px;padding:0 5px;margin:1px;font-size:12px}")
          .Append(".vul{background:#fff4e0;border-color:#e0b060}@media print{body{margin:0}h2{break-after:avoid}}</style></head><body>");
        sb.Append($"<h1>{H(_t.Title)}</h1><div class='sub'>{L("Assembly guide and measuring plan")} {H(AppInfo.Naam)} {H(AppInfo.Versie)}  ·  " +
                  $"{DateTime.Now.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo(Lang.Dutch ? "nl-NL" : "en-GB"))}</div>");
        int hfd = 1;

        // ---- overview
        sb.Append($"<h2>{hfd++}. {L("Overview")}</h2>").Append(Svg());
        sb.Append($"<div class='kaart'>{L("Members")}<b>{g.Parts.Count}</b></div><div class='kaart'>{L("Pieces to cut")}<b>{g.Parts.Sum(p => p.Pieces.Count)}</b></div>");
        sb.Append($"<div class='kaart'>{L("Bolts")}<b>{g.Bolts}</b></div>");
        if (g.FillerWashers > 0) sb.Append($"<div class='kaart'>{L("Filler washers")}<b>{g.FillerWashers}</b></div>");
        sb.Append($"<p>{(g.NodeBolts ? L("One bolt in every node clamps all members that meet there, stacked flat in layers (see the node cards).") : F("Every member end has its own bolts: {0} per end.", _as.Connections.For(_t).BoltsPerEnd))} " +
                  $"{F("Holes Ø {0} mm, end distance {1} mm, pitch {2} mm.", G(g.HoleMm, "0.#"), G(g.EndMm, "0.#"), G(g.PitchMm, "0.#"))}</p>");

        // ---- have ready
        sb.Append($"<h2>{hfd++}. {L("Have ready")}</h2><table><tr><th>{L("Item")}</th><th>{L("Number")}</th></tr>");
        sb.Append($"<tr><td>{H(g.BoltName)}</td><td>{g.Bolts}</td></tr><tr><td>{H(g.NutName)}</td><td>{g.Bolts}</td></tr>");
        sb.Append($"<tr><td>{H(g.WasherName)} ({L("under head and nut")})</td><td>{g.Washers}</td></tr>");
        if (g.FillerWashers > 0) sb.Append($"<tr><td>{H(g.WasherName)} ({L("fillers in the stacks")})</td><td>{g.FillerWashers}</td></tr>");
        sb.Append($"<tr><td>{F("Two spanners {0} mm (or a spanner and a socket)", G(g.SpannerMm, "0.#"))}</td><td>2</td></tr>");
        sb.Append($"<tr><td>{L("Steel ruler or tape measure, square, marker; the drawing at scale 1:1 or the node coordinates below")}</td><td></td></tr>");
        sb.Append($"<tr><td>{L("A few spare bolts, nuts and washers (they get lost)")}</td><td>{Math.Max(2, (int)Math.Ceiling(0.1 * g.Bolts))}</td></tr></table>");

        // ---- parts
        sb.Append($"<h2>{hfd++}. {L("Parts")}</h2><table><tr><th>{L("Member")}</th><th class='l'>{L("Role")}</th><th class='l'>{L("Profile")}</th>" +
                  $"<th>{L("Length node to node [mm]")}</th><th class='l'>{L("Pieces")}</th><th class='l'>{L("Splice")}</th></tr>");
        foreach (var p in g.Parts)
        {
            string las = p.Splice is SplicePlan sp
                ? F("{0} parts; splice plate {1} × {2} mm, {3} bolts each side", sp.Parts, G(sp.PlateLength, "0"), G(sp.PlateWidth, "0.#"), sp.BoltsEachSide)
                : "-";
            sb.Append($"<tr><td>{H(p.Label)}</td><td class='l'>{H(Rol(p.Role))}</td><td class='l'>{H(p.Profile == "" ? "-" : Tr.Profile(p.Profile))}</td>" +
                      $"<td>{G(p.LengthMm)}</td><td class='l'>{H(string.Join(", ", p.Pieces))}</td><td class='l'>{las}</td></tr>");
        }
        sb.Append("</table>");

        // ---- assembly order
        sb.Append($"<h2>{hfd++}. {L("Assembly order")}</h2><p class='sub'>{L("Tick each step off when it is done. Keep the bolts hand-tight until the last step.")}</p>");
        foreach (var s in g.Steps)
        {
            string vlak = s.PlaneY is double y ? " " + F("(plane y = {0} mm)", G(y, "0")) : "";
            sb.Append($"<div class='stap'><h3><span class='vak'></span>{s.No}. {L(s.Title)}{vlak}</h3><div>{L(s.Text)}</div>");
            if (s.Members.Count > 0) sb.Append("<div>").Append(string.Concat(s.Members.Select(m => $"<span class='chip'>{H(m)}</span>"))).Append("</div>");
            sb.Append("</div>");
        }

        // ---- node cards
        sb.Append($"<h2>{hfd++}. {L("Node cards")}</h2>");
        sb.Append(g.NodeBolts
            ? $"<p class='sub'>{L("Layers on the bolt from bottom to top. Orange: filler washers in a gap between layers. Coordinates from the left support, in mm.")}</p>"
            : $"<p class='sub'>{L("Coordinates from the left support, in mm.")}</p>");
        sb.Append($"<table><tr><th>{L("Node")}</th><th>x</th><th>y</th>{(_t.Dim == 3 ? "<th>z</th>" : "")}<th class='l'>{L("Members")}</th><th>{L("Bolts")}</th>");
        if (g.NodeBolts) sb.Append($"<th class='l'>{L("Layers (bottom to top)")}</th><th>{L("Stack [mm]")}</th>");
        sb.Append($"<th class='l'>{L("Support / load")}</th></tr>");
        // origin at the left support (2D: also its height), so the coordinates can be marked out from there
        var o = g.Nodes.Where(n => n.Support != "").OrderBy(n => n.PositionMm.X).Select(n => n.PositionMm).FirstOrDefault();
        var x0 = new Vec3(o.X, _t.Dim == 2 ? o.Y : 0, _t.Dim == 3 ? o.Z : 0);
        foreach (var n in g.Nodes.OrderBy(n => n.PositionMm.X).ThenBy(n => n.PositionMm.Y).ThenBy(n => n.PositionMm.Z))
        {
            var q = n.PositionMm - x0;
            sb.Append($"<tr><td>{H(n.Node)}</td><td>{G(q.X)}</td><td>{G(q.Y)}</td>{(_t.Dim == 3 ? $"<td>{G(q.Z)}</td>" : "")}" +
                      $"<td class='l'>{H(string.Join(", ", n.Members))}</td><td>{n.Bolts}</td>");
            if (g.NodeBolts)
                sb.Append("<td class='l'>").Append(string.Concat(n.Layers.Select(l => l.Member is null
                        ? $"<span class='laag vul'>{F("washers {0} mm", G(l.Mm, "0.#"))}</span>"
                        : $"<span class='laag'>{H(l.Member)}</span>"))).Append($"</td><td>{G(n.StackMm, "0.#")}</td>");
            var wat = new List<string>();
            if (n.Support != "") wat.Add(Lang.T("support"));
            if (n.Loaded) wat.Add(Lang.T("load"));
            if (n.Node == g.MeasureNode) wat.Add(Lang.T("measuring point"));
            sb.Append($"<td class='l'>{H(string.Join(", ", wat))}</td></tr>");
        }
        sb.Append("</table>");

        // ---- measuring plan
        sb.Append($"<h2>{hfd++}. {L("Measuring plan")}</h2>");
        sb.Append($"<h3>{L("Check dimensions before the test")}</h3><p class='sub'>{F("Measure with all bolts hand-tight and again after tightening. Tolerance ± {0} mm.", G(g.ToleranceMm, "0.#"))}</p>");
        sb.Append($"<table><tr><th>{L("Dimension")}</th><th class='l'>{L("Between")}</th><th>{L("Nominal [mm]")}</th><th>{L("Measured [mm]")}</th><th>{L("Within tolerance")}</th></tr>");
        foreach (var (what, nodes, mm) in g.Dimensions)
            sb.Append($"<tr><td>{L(what)}</td><td class='l'>{H(nodes)}</td><td>{G(mm)}</td><td><span class='leeg'></span></td><td><span class='vak'></span></td></tr>");
        sb.Append("</table>");
        if (g.LoadSteps.Count > 0)
        {
            sb.Append($"<h3>{L("Load test")}</h3><p>{F("Measure the vertical deflection at node {0} against a fixed reference (a ruler on a separate stand, or a dial gauge).", g.MeasureNode)} ");
            if (g.SupportNodes.Count > 0) sb.Append(F("Measure the supports ({0}) as well and subtract their settlement.", string.Join(", ", g.SupportNodes))).Append(' ');
            sb.Append($"{L("Put on a small load first to settle the bolts, take it off and set the reading to zero. Then load in steps and read each step after the truss has stopped moving.")}</p>");
            sb.Append($"<table><tr><th>{L("Load [kg]")}</th><th>{L("Elastic [mm]")}</th><th>{L("Expected, bolts centred [mm]")}</th><th>{L("Upper value, all slip [mm]")}</th>" +
                      $"<th>{L("Measured [mm]")}</th><th class='l'>{L("Remarks")}</th></tr>");
            foreach (var st in g.LoadSteps)
                sb.Append($"<tr><td>{G(st.Kg, "0")}</td><td>{D(st.ElasticMm)}</td><td>{D(st.ExpectedMm)}</td><td>{D(st.UpperMm)}</td><td><span class='leeg'></span></td><td></td></tr>");
            sb.Append($"<tr><td class='l'>{L("after unloading")}</td><td>0.0</td><td></td><td></td><td><span class='leeg'></span></td><td class='l'>{L("remaining = slip and yielding")}</td></tr></table>");
            if (g.LimitMm > 0)
                sb.Append($"<p>{F("Deflection limit of the brief: {0} mm.", G(g.LimitMm, "0"))} {L("Much more than the upper value: stop and look for a loose bolt or a bent member before going on.")}</p>");
            sb.Append($"<p class='sub'>{L("After the test: enter the result and the tensile tests in Test day, so the prediction can be compared with what happened.")}</p>");
        }
        if (g.Notes.Count > 0) sb.Append("<h3>").Append(L("Notes")).Append("</h3><ul>").Append(string.Concat(g.Notes.Select(n => $"<li>{L(n)}</li>"))).Append("</ul>");
        sb.Append($"<p class='sub' style='margin-top:30px'>{F("Made with {0}. Print as PDF: Ctrl+P in the browser, choose 'Save as PDF'.", AppInfo.Naam)}</p></body></html>");
        return sb.ToString();
    }
}
