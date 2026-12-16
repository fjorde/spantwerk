using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.IO;

/// <summary>Een staaf als volume: begin a, richting e, lokale assen p1/p2, lengte L [mm] (SolidWorks-assen, Y omhoog).</summary>
public record CadStaaf(Member Mem, string Naam, string Profiel, double H, double B, double T, Vec3 A, Vec3 E, Vec3 P1, Vec3 P2, double L,
                       string Vorm = "koker");

/// <summary>Export voor SolidWorks, gelijk aan vwp_cad.py van de Python-versie:
///  - STEP AP214 met per staaf een hol kokervolume (multibody-onderdeel, mm), te openen in SolidWorks, Inventor, Fusion, FreeCAD;
///  - SolidWorks-macro (.swb) die een 3D-schets van alle hartlijnen maakt (Weldments > Structural Member).
/// Assen: 2D-model (x, y) in het voorvlak; 3D-model (x, y, z omhoog) -> SolidWorks (X = x, Y = z, Z = -y).</summary>
public static class StepExport
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static Vec3 Sw(Vec3 v) => new(v.X, v.Z, -v.Y);

    static (Vec3 p1, Vec3 p2) Frame(Vec3 e, int dim)
    {
        Vec3 p2;
        if (dim == 2) p2 = new Vec3(0, 1, 0);
        else
        {
            var r = Math.Abs(e.Z) < 0.9 ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0);
            p2 = e.Cross(r).Normalized();
        }
        var p1 = p2.Cross(e).Normalized();
        return (p1, p2);
    }

    static string G(double v) => v.ToString("0.######", Inv);

    /// <summary>Geometrie per staaf. Zonder profiel: een standaardkoker van ca. 1% van de modelgrootte.</summary>
    public static List<CadStaaf> Staven(Truss t)
    {
        var W = t.Nodes.ToDictionary(kv => kv.Key, kv =>
            t.Dim == 2 ? new Vec3(kv.Value.X * 1000.0, 0.0, kv.Value.Y * 1000.0) : kv.Value * 1000.0);
        double ext = 1000.0;
        if (W.Count > 0)
        {
            var ps = W.Values.ToList();
            ext = Math.Max(Math.Max(ps.Max(p => p.X) - ps.Min(p => p.X), ps.Max(p => p.Y) - ps.Min(p => p.Y)), ps.Max(p => p.Z) - ps.Min(p => p.Z));
        }
        ext = Math.Max(ext, 1.0);
        double std = Math.Max(10.0, Templates.PyRound(0.01 * ext / 5, 0) * 5);
        double tw = Math.Max(1.0, Templates.PyRound(std / 10, 1));
        var uit = new List<CadStaaf>();
        foreach (var m in t.Members)
        {
            var a = W[m.A];
            var v = W[m.B] - a;
            double L = v.Length;
            if (L < 1e-6) continue;
            var e = v * (1.0 / L);
            var (p1, p2) = Frame(e, t.Dim);
            var pdb = t.Profiles.TryGetValue(m, out var pn) ? Profielen.Zoek(pn) : null;
            if (pdb is not null)
            {
                double bb = pdb.Vorm == "buis" ? pdb.H : pdb.B;
                uit.Add(new CadStaaf(m, $"{m.A}-{m.B} {pdb.Naam}", pdb.Naam, pdb.H, bb, pdb.T, Sw(a), Sw(e), Sw(p1), Sw(p2), L, pdb.Vorm));
                continue;
            }
            string prof = pn ?? $"koker {G(std)}x{G(std)}x{G(tw)} (geen profiel)";
            uit.Add(new CadStaaf(m, $"{m.A}-{m.B} {prof}", prof, std, std, tw, Sw(a), Sw(e), Sw(p1), Sw(p2), L));
        }
        return uit;
    }

    public static string Naam(string t)
    {
        var s = Regex.Replace(t, @"[^A-Za-z0-9 .,_+\-x()]", "_");
        return s.Length > 120 ? s[..120] : s;
    }

    /// <summary>STEP-reeel getal: altijd met decimale punt (0., 1.5, -21.2).</summary>
    public static string F(double x)
    {
        if (Math.Abs(x) < 5e-10) x = 0.0;
        return x.ToString("F6", Inv).TrimEnd('0');
    }

    sealed class Step
    {
        public readonly List<string> R = new();
        public string Add(string s) { R.Add(s); return $"#{R.Count}"; }
        public string Pt(Vec3 p) => Add($"CARTESIAN_POINT('',({F(p.X)},{F(p.Y)},{F(p.Z)}))");
        public string Dr(Vec3 d)
        {
            var n = d.Normalized();
            return Add($"DIRECTION('',({F(n.X)},{F(n.Y)},{F(n.Z)}))");
        }
        public string Ax2(Vec3 o, Vec3 z, Vec3 x)
        {
            string po = Pt(o), dz = Dr(z), dx = Dr(x);
            return Add($"AXIS2_PLACEMENT_3D('',{po},{dz},{dx})");
        }
        public string Vertex(Vec3 p)
        {
            string q = Pt(p);
            return Add($"VERTEX_POINT('',{q})");
        }
        public string LijnRand(string va, Vec3 pa, string vb, Vec3 pb)
        {
            string p = Pt(pa);
            string d = Dr(pb - pa);
            string vec = Add($"VECTOR('',{d},1.)");
            string lijn = Add($"LINE('',{p},{vec})");
            return Add($"EDGE_CURVE('',{va},{vb},{lijn},.T.)");
        }
        public string Oe(string edge, bool richting) => Add($"ORIENTED_EDGE('',*,*,{edge},{(richting ? ".T." : ".F.")})");
        public string Loop(IEnumerable<string> oes) => Add($"EDGE_LOOP('',({string.Join(",", oes)}))");
        public string Vlak(Vec3 o, Vec3 n, Vec3 x, string buiten, IEnumerable<string> gaten)
        {
            var bounds = new List<string> { Add($"FACE_OUTER_BOUND('',{buiten},.T.)") };
            foreach (var g in gaten) bounds.Add(Add($"FACE_BOUND('',{g},.T.)"));
            string ax = Ax2(o, n, x);
            string pl = Add($"PLANE('',{ax})");
            return Add($"ADVANCED_FACE('',({string.Join(",", bounds)}),{pl},.T.)");
        }
    }

    /// <summary>Doorsnede in lokale (u, w) [mm]: buitencontour (tegen de klok in) en gaten (zoals _doorsnede in Python).</summary>
    public static List<List<(double u, double w)>> Doorsnede(CadStaaf s)
    {
        double h = s.H, b = s.B, t = s.T;
        if (s.Vorm == "2L" || s.Vorm == "2U")
        {
            // back-to-back pair drawn as one solid (the gusset gap is filled): inverted T (2L) or I (2U); b = total width
            double g = Profielen.GapBackToBack, sw = 2 * t + g;
            List<(double x, double y)> pts = s.Vorm == "2L"
                ? new() { (-b / 2, 0), (b / 2, 0), (b / 2, t), (sw / 2, t), (sw / 2, h), (-sw / 2, h), (-sw / 2, t), (-b / 2, t) }
                : new() { (-b / 2, 0), (b / 2, 0), (b / 2, t), (sw / 2, t), (sw / 2, h - t), (b / 2, h - t), (b / 2, h), (-b / 2, h),
                          (-b / 2, h - t), (-sw / 2, h - t), (-sw / 2, t), (-b / 2, t) };
            var uw2 = pts.Select(q => (u: q.y - h / 2, w: q.x)).ToList();
            double o2 = 0;
            for (int i = 0; i < uw2.Count; i++) o2 += uw2[i].u * uw2[(i + 1) % uw2.Count].w - uw2[(i + 1) % uw2.Count].u * uw2[i].w;
            if (o2 < 0) uw2.Reverse();
            return new List<List<(double u, double w)>> { uw2 };
        }
        if (s.Vorm == "U" || s.Vorm == "hoek")
        {
            List<(double x, double y)> pts;
            double cx, cy;
            if (s.Vorm == "U")
            {
                pts = new() { (0, 0), (b, 0), (b, t), (t, t), (t, h - t), (b, h - t), (b, h), (0, h) };
                cx = b / 2; cy = h / 2;
            }
            else
            {
                pts = new() { (0, 0), (h, 0), (h, t), (t, t), (t, h), (0, h) };
                cx = h / 2; cy = h / 2;
            }
            var uw = pts.Select(q => (u: q.y - cy, w: q.x - cx)).ToList();
            double opp = 0;
            for (int i = 0; i < uw.Count; i++)
            {
                var (x1, y1) = uw[i];
                var (x2, y2) = uw[(i + 1) % uw.Count];
                opp += x1 * y2 - x2 * y1;
            }
            if (opp < 0) uw.Reverse();
            return new List<List<(double u, double w)>> { uw };
        }
        var lussen = new List<List<(double u, double w)>> { new() { (-h / 2, -b / 2), (h / 2, -b / 2), (h / 2, b / 2), (-h / 2, b / 2) } };
        if (h > 2 * t + 1e-6 && b > 2 * t + 1e-6)
            lussen.Add(new List<(double u, double w)> { (-h / 2 + t, -b / 2 + t), (-h / 2 + t, b / 2 - t), (h / 2 - t, b / 2 - t), (h / 2 - t, -b / 2 + t) });
        return lussen;
    }

    static string Buis(Step S, CadStaaf s)
    {
        var a = s.A;
        var e = s.E;
        var p1 = s.P1;
        double L = s.L, ro = s.H / 2.0, ri = Math.Max(ro - s.T, 0.0);
        var b_ = a + L * e;
        var vlakken = new List<string>();
        (string v, Vec3 p, string c) Cirkel(Vec3 o, double r)
        {
            var p = o + r * p1;
            string v = S.Vertex(p);
            string ax = S.Ax2(o, e, p1);
            string c = S.Add($"CIRCLE('',{ax},{F(r)})");
            return (v, p, S.Add($"EDGE_CURVE('',{v},{v},{c},.T.)"));
        }
        string Vlak(string lp, string cyl, bool richting)
        {
            string fob = S.Add($"FACE_OUTER_BOUND('',{lp},.T.)");
            return S.Add($"ADVANCED_FACE('',({fob}),{cyl},{(richting ? ".T." : ".F.")})");
        }
        var (vo0, po0, co0) = Cirkel(a, ro);
        var (vo1, po1, co1) = Cirkel(b_, ro);
        string naadO = S.LijnRand(vo0, po0, vo1, po1);
        string axo = S.Ax2(a, e, p1);
        string cylO = S.Add($"CYLINDRICAL_SURFACE('',{axo},{F(ro)})");
        string lp1 = S.Loop(new[] { S.Oe(co0, true), S.Oe(naadO, true), S.Oe(co1, false), S.Oe(naadO, false) });
        vlakken.Add(Vlak(lp1, cylO, true));
        var gat0 = new List<string>();
        var gat1 = new List<string>();
        if (ri > 1e-6)
        {
            var (vi0, pi0, ci0) = Cirkel(a, ri);
            var (vi1, pi1, ci1) = Cirkel(b_, ri);
            string naadI = S.LijnRand(vi0, pi0, vi1, pi1);
            string axi = S.Ax2(a, e, p1);
            string cylI = S.Add($"CYLINDRICAL_SURFACE('',{axi},{F(ri)})");
            string lp2 = S.Loop(new[] { S.Oe(naadI, true), S.Oe(ci1, true), S.Oe(naadI, false), S.Oe(ci0, false) });
            vlakken.Add(Vlak(lp2, cylI, false));
            gat0.Add(S.Loop(new[] { S.Oe(ci0, true) }));
            gat1.Add(S.Loop(new[] { S.Oe(ci1, false) }));
        }
        vlakken.Add(S.Vlak(a, -e, p1, S.Loop(new[] { S.Oe(co0, false) }), gat0));
        vlakken.Add(S.Vlak(b_, e, p1, S.Loop(new[] { S.Oe(co1, true) }), gat1));
        string schil = S.Add($"CLOSED_SHELL('',({string.Join(",", vlakken)}))");
        return S.Add($"MANIFOLD_SOLID_BREP('{Naam(s.Naam)}',{schil})");
    }

    static string Prisma(Step S, CadStaaf s)
    {
        var lussen = Doorsnede(s);
        Vec3 Wp(double u, double w, double z) => s.A + u * s.P1 + w * s.P2 + z * s.E;
        var vb = new List<List<Vec3>>();
        var eb = new List<List<string>>();
        var et = new List<List<string>>();
        var ev = new List<List<string>>();
        foreach (var poly in lussen)
        {
            int n = poly.Count;
            var P0 = poly.Select(q => Wp(q.u, q.w, 0.0)).ToList();
            var P1 = poly.Select(q => Wp(q.u, q.w, s.L)).ToList();
            var V0 = P0.Select(S.Vertex).ToList();
            var V1 = P1.Select(S.Vertex).ToList();
            var E0 = new List<string>();
            for (int i = 0; i < n; i++) E0.Add(S.LijnRand(V0[i], P0[i], V0[(i + 1) % n], P0[(i + 1) % n]));
            var E1 = new List<string>();
            for (int i = 0; i < n; i++) E1.Add(S.LijnRand(V1[i], P1[i], V1[(i + 1) % n], P1[(i + 1) % n]));
            var EV = new List<string>();
            for (int i = 0; i < n; i++) EV.Add(S.LijnRand(V0[i], P0[i], V1[i], P1[i]));
            vb.Add(P0);
            eb.Add(E0);
            et.Add(E1);
            ev.Add(EV);
        }
        var zij = new List<(Vec3 o, Vec3 d, Vec3 n, string lus)>();
        for (int k = 0; k < lussen.Count; k++)
        {
            int n = lussen[k].Count;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var d = vb[k][j] - vb[k][i];
                var nrm = d.Cross(s.E).Normalized();
                string o1 = S.Oe(eb[k][i], true), o2 = S.Oe(ev[k][j], true), o3 = S.Oe(et[k][i], false), o4 = S.Oe(ev[k][i], false);
                string lp = S.Loop(new[] { o1, o2, o3, o4 });
                zij.Add((vb[k][i], d, nrm, lp));
            }
        }
        var vlakken = new List<string>();
        foreach (var f in zij) vlakken.Add(S.Vlak(f.o, f.n, f.d, f.lus, Array.Empty<string>()));
        var top = new List<string>();
        for (int k = 0; k < lussen.Count; k++) top.Add(S.Loop(et[k].Select(x => S.Oe(x, true)).ToList()));
        var bot = new List<string>();
        for (int k = 0; k < lussen.Count; k++) bot.Add(S.Loop(Enumerable.Reverse(eb[k]).Select(x => S.Oe(x, false)).ToList()));
        vlakken.Add(S.Vlak(s.A + s.L * s.E, s.E, s.P1, top[0], top.Skip(1)));
        vlakken.Add(S.Vlak(s.A, -s.E, s.P1, bot[0], bot.Skip(1)));
        string schil = S.Add($"CLOSED_SHELL('',({string.Join(",", vlakken)}))");
        return S.Add($"MANIFOLD_SOLID_BREP('{Naam(s.Naam)}',{schil})");
    }

    /// <summary>STEP AP214 (ISO 10303-21) met een volumemodel per staaf (multibody-onderdeel, eenheid mm).</summary>
    public static string StepTekst(IReadOnlyList<CadStaaf> st, string naam = "Vakwerk", string auteur = "VakwerkFBD", DateTime? tijd = null)
    {
        var S = new Step();
        string apc = S.Add("APPLICATION_CONTEXT('core data for automotive mechanical design processes')");
        S.Add($"APPLICATION_PROTOCOL_DEFINITION('international standard','automotive_design',2000,{apc})");
        string pc = S.Add($"PRODUCT_CONTEXT('',{apc},'mechanical')");
        string prod = S.Add($"PRODUCT('{Naam(naam)}','{Naam(naam)}','',({pc}))");
        S.Add($"PRODUCT_RELATED_PRODUCT_CATEGORY('part',$,({prod}))");
        string pdf = S.Add($"PRODUCT_DEFINITION_FORMATION('','',{prod})");
        string pdc = S.Add($"PRODUCT_DEFINITION_CONTEXT('part definition',{apc},'design')");
        string pd = S.Add($"PRODUCT_DEFINITION('design','',{pdf},{pdc})");
        string pds = S.Add($"PRODUCT_DEFINITION_SHAPE('','',{pd})");
        string mm = S.Add("( LENGTH_UNIT() NAMED_UNIT(*) SI_UNIT(.MILLI.,.METRE.) )");
        string rad = S.Add("( NAMED_UNIT(*) PLANE_ANGLE_UNIT() SI_UNIT($,.RADIAN.) )");
        string sr = S.Add("( NAMED_UNIT(*) SI_UNIT($,.STERADIAN.) SOLID_ANGLE_UNIT() )");
        string unc = S.Add($"UNCERTAINTY_MEASURE_WITH_UNIT(LENGTH_MEASURE(1.E-04),{mm},'distance_accuracy_value','confusion accuracy')");
        string ctx = S.Add($"( GEOMETRIC_REPRESENTATION_CONTEXT(3) GLOBAL_UNCERTAINTY_ASSIGNED_CONTEXT(({unc})) " +
                           $"GLOBAL_UNIT_ASSIGNED_CONTEXT(({mm},{rad},{sr})) REPRESENTATION_CONTEXT('Context #1','3D Context with UNIT and UNCERTAINTY') )");
        string oorsprong = S.Ax2(Vec3.Zero, new Vec3(0, 0, 1), new Vec3(1, 0, 0));
        var lichamen = st.Select(s => s.Vorm == "buis" ? Buis(S, s) : Prisma(S, s)).ToList();
        string rep = S.Add($"ADVANCED_BREP_SHAPE_REPRESENTATION('{Naam(naam)}',({string.Join(",", new[] { oorsprong }.Concat(lichamen))}),{ctx})");
        S.Add($"SHAPE_DEFINITION_REPRESENTATION({pds},{rep})");
        string nu = (tijd ?? DateTime.Now).ToString("yyyy-MM-ddTHH:mm:ss", Inv);
        var sb = new StringBuilder();
        foreach (var r in new[]
                 {
                     "ISO-10303-21;", "HEADER;", "FILE_DESCRIPTION(('VakwerkFBD 3D export: staven als volumemodellen'),'2;1');",
                     $"FILE_NAME('{Naam(naam)}.step','{nu}',('{Naam(auteur)}'),(''),'VakwerkFBD','VakwerkFBD','');",
                     "FILE_SCHEMA(('AUTOMOTIVE_DESIGN { 1 0 10303 214 1 1 1 1 }'));", "ENDSEC;", "DATA;",
                 })
            sb.Append(r).Append('\n');
        for (int i = 0; i < S.R.Count; i++) sb.Append('#').Append(i + 1).Append('=').Append(S.R[i]).Append(";\n");
        sb.Append("ENDSEC;\nEND-ISO-10303-21;\n");
        return sb.ToString();
    }

    public static Dictionary<string, List<string>> Groepen(IEnumerable<CadStaaf> st)
    {
        var uit = new Dictionary<string, List<string>>();
        foreach (var s in st)
        {
            if (!uit.TryGetValue(s.Profiel, out var l)) uit[s.Profiel] = l = new List<string>();
            l.Add($"{s.Mem.A}-{s.Mem.B}");
        }
        return uit;
    }

    /// <summary>SolidWorks-macro (.swb): nieuw onderdeel met een 3D-schets van alle hartlijnen (in meters).</summary>
    public static string SwbMacro(IReadOnlyList<CadStaaf> st, string naam = "Vakwerk")
    {
        string g(double x) => x.ToString("F6", Inv);
        var L = new List<string>
        {
            "' VakwerkFBD - 3D-schets van de hartlijnen voor SolidWorks Weldments",
            $"' Model: {Naam(naam)}   ({st.Count} staven)",
            "' Uitvoeren: SolidWorks > Extra (Tools) > Macro > Uitvoeren (Run) > kies dit .swb-bestand.",
            "' Daarna: Weldments > Structural Member, kies per groep het profiel en selecteer de lijnen (zie de lijst hieronder).",
            "'",
        };
        foreach (var kv in Groepen(st))
        {
            var leden = string.Join(", ", kv.Value);
            L.Add($"' {kv.Key}: " + (leden.Length > 900 ? leden[..900] : leden));
        }
        L.AddRange(new[]
        {
            "", "Dim swApp As Object", "Dim Part As Object", "Dim sm As Object", "", "Sub main()",
            "    Set swApp = Application.SldWorks",
            "    Set Part = swApp.NewDocument(swApp.GetUserPreferenceStringValue(8), 0, 0, 0)   ' 8 = standaard onderdeelsjabloon",
            "    If Part Is Nothing Then",
            "        MsgBox \"Geen standaard onderdeelsjabloon gevonden (Extra > Opties > Standaardsjablonen).\"",
            "        Exit Sub",
            "    End If",
            "    Set sm = Part.SketchManager",
            "    sm.Insert3DSketch True",
            "    sm.AddToDB = True",
        });
        foreach (var s in st)
        {
            var a = s.A * (1 / 1000.0);
            var b = (s.A + s.L * s.E) * (1 / 1000.0);
            L.Add($"    sm.CreateLine {g(a.X)}, {g(a.Y)}, {g(a.Z)}, {g(b.X)}, {g(b.Y)}, {g(b.Z)}   ' {s.Mem.A}-{s.Mem.B}");
        }
        L.AddRange(new[]
        {
            "    sm.AddToDB = False", "    sm.Insert3DSketch True", "    Part.ViewZoomtofit2",
            $"    MsgBox \"3D-schets met {st.Count} hartlijnen gemaakt. Gebruik Weldments > Structural Member voor de profielen.\"",
            "End Sub", "",
        });
        return string.Join("\r\n", L);
    }

    /// <summary>Schrijft naam.step (volumes) en naam.swb (macro) en geeft een uitleg terug.</summary>
    public static string Schrijf(Truss t, string stepPad)
    {
        var st = Staven(t);
        File.WriteAllText(stepPad, StepTekst(st, t.Title), new UTF8Encoding(false));
        string swb = Path.ChangeExtension(stepPad, ".swb");
        File.WriteAllText(swb, SwbMacro(st, t.Title), new UTF8Encoding(false));
        return $"{st.Count} members written.\n\n" +
               $"1. {Path.GetFileName(stepPad)}: open in SolidWorks (File > Open, type STEP). Every member is a separate body " +
               "(multibody part), from node centre to node centre; they overlap at the nodes.\n" +
               $"2. {Path.GetFileName(swb)}: Tools > Macro > Run creates a 3D sketch of the centre lines; then use " +
               "Weldments > Structural Member for real profiles with clean joints.\n\n" +
               "Members without a chosen profile are exported as a default box section.";
    }
}
