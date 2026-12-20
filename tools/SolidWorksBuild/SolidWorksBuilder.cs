using System.Globalization;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Model;
using Member = VakwerkFBD.Core.Model.Member;

namespace VakwerkFBD.App;

/// <summary>Builds the bolted truss in SolidWorks through its API: one part per different angle (with the two bolt holes and the notched
/// standing leg), the bolt, nut and washer, an assembly with mates (every angle concentric on the bolts of its two nodes and lying on the
/// layer below, the bolt sets concentric with locked rotation) and the drawings. Needs SolidWorks on this computer; the interop types are
/// embedded, so Spantwerk itself ships no SolidWorks files. All API lengths are in metres.</summary>
public sealed class SolidWorksBuilder
{
    const double MM = 0.001;
    readonly SldWorks _sw;
    readonly BoltedModel _m;
    readonly string _map, _naam;
    readonly Action<string> _log;
    readonly Truss _t;
    public List<string> Warnings { get; } = new();
    public string AssemblyPath { get; private set; } = "";
    public List<string> DrawingPaths { get; } = new();
    public int MateErrors { get; private set; }
    public int Interferences { get; private set; } = -1;

    // part files and per-member placement
    readonly Dictionary<string, (string path, string nr, BoltedMember first, int count)> _delen = new();
    string _boutPad = "", _moerPad = "", _ringPad = "";
    int _volgNr;                                       // last piece number handed out
    // where each balloon goes: piece number, component, a point on one of its visible edges and the member direction [mm, assembly], member length
    readonly List<(string nr, string comp, Vec3 pick, Vec3 dir, double L)> _ballonnen = new();
    readonly Dictionary<double, string> _vulPaden = new();

    public static bool Available => Type.GetTypeFromProgID("SldWorks.Application") is not null;

    public static SldWorks Connect() =>
        (SldWorks)(Activator.CreateInstance(Type.GetTypeFromProgID("SldWorks.Application") ?? throw new InvalidOperationException("SolidWorks is not installed on this computer."))
                   ?? throw new InvalidOperationException("SolidWorks could not be started."));

    public SolidWorksBuilder(SldWorks sw, Truss t, BoltedModel m, string folder, string name, Action<string>? log = null)
    {
        _sw = sw; _t = t; _m = m; _map = folder; _naam = Bestandsnaam(name); _log = log ?? (_ => { });
        _code = Code(_naam);
    }

    readonly string _code;
    Dictionary<Member, string>? _labels;
    readonly List<string> _volgorde = new();              // piece IDs in parts list order: the angles, then the standard parts
    double _ballonR = 0.006;                                // balloon radius on the assembly drawing [m], for the checks after the layout

    /// <summary>The member label (BC1, D4 ...) as Naming gives it and the nesting uses; the node pair if a member has none.</summary>
    string Label(BoltedMember b) => (_labels ??= Naming.MemberLabels(_t)).TryGetValue(b.Mem, out var l) ? l : $"{b.Mem.A}-{b.Mem.B}";

    /// <summary>The labels of identical pieces, in natural order (BC2 before BC10).</summary>
    List<string> Labels(IEnumerable<BoltedMember> stuk) => stuk.Select(Label).OrderBy(x => x, Natuurlijk).ToList();
    /// <summary>Material and standard for the parts list from the profile's own material in Spantwerk (DC01 -> "DC01", EN 10130;
    /// 1050A -> EN 485; 6063 -> EN 755), short enough for one line; null when the profile has none (SOLIDWORKS' material name stays).</summary>
    static (string mat, string norm)? MateriaalTekst(string profiel)
    {
        var p = VakwerkFBD.Core.Sterkte.Profielen.Zoek(profiel);
        if (p?.MatKey is null || !VakwerkFBD.Core.Sterkte.Materialen.TryGet(p.MatKey, out var m)) return null;
        string n = m.Naam.Replace(" (project)", "");
        foreach (var w in new[] { "Aluminium ", "Staal ", "Steel ", "RVS " }) if (n.StartsWith(w, StringComparison.OrdinalIgnoreCase)) n = n[w.Length..];
        bool alu = m.Soort == "alu";
        string norm = alu ? (n.StartsWith("60") ? "EN 755" : "EN 485") : (n.StartsWith("DC0") ? "EN 10130" : "EN 10025");
        return (n.Trim(), norm);
    }

    /// <summary>Sort key of a piece in the parts list ("001" ...): its place in <see cref="_volgorde"/>.</summary>
    string Volgorde(string id) { int i = _volgorde.IndexOf(id); if (i < 0) { _volgorde.Add(id); i = _volgorde.Count - 1; } return (i + 1).ToString("000", CultureInfo.InvariantCulture); }
    string LabelLijst(string key) => string.Join(", ", Labels(_m.Members.Where(x => x.Key == key)));

    /// <summary>Natural order: letters, then the number as a number (BC2 &lt; BC10 &lt; D1); "S-BC1" sorts with its letters.</summary>
    static readonly IComparer<string> Natuurlijk = Naming.Natural;

    /// <summary>Short drawing-number code: the first word of the name (letters and digits, at most 8, upper case), e.g. "VLS".
    /// Drawing numbers are then VLS-00 (assembly) and VLS-P06 (part), short enough for one line in the title block.</summary>
    static string Code(string naam)
    {
        var w = (naam.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "");
        var c = new string(w.Where(char.IsLetterOrDigit).Take(8).ToArray()).ToUpperInvariant();
        return c.Length == 0 ? "SPANT" : c;
    }

    static string Bestandsnaam(string s)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return string.IsNullOrWhiteSpace(s) ? "Spant" : s.Trim();
    }

    static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ run
    /// <summary>False: only the assembly drawing (quicker, for testing the parts list).</summary>
    public bool PartDrawings { get; set; } = true;

    public void Build(bool drawings = true)
    {
        Directory.CreateDirectory(_map);
        string tplPart = _sw.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
        string tplAsm = _sw.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplateAssembly);
        if (!File.Exists(tplPart) || !File.Exists(tplAsm)) throw new InvalidOperationException("SolidWorks has no default part or assembly template (Tools > Options > Default Templates).");
        // SolidWorks keeps one document per file name: a part or assembly of an earlier build with the same name that is still open
        // gets reused instead of the new one (wrong configurations, mates in error). Stop before anything is made.
        var open = ((object[]?)_sw.GetDocuments() ?? Array.Empty<object>()).OfType<ModelDoc2>()
                   .Select(d => d.GetPathName() is { Length: > 0 } p ? p : d.GetTitle())
                   .Where(p => Path.GetFileName(p).StartsWith(_naam + " ", StringComparison.OrdinalIgnoreCase) ||
                               Path.GetFileNameWithoutExtension(p).Equals(_naam, StringComparison.OrdinalIgnoreCase))
                   .ToList();
        if (open.Count > 0)
            throw new InvalidOperationException($"SolidWorks still has {open.Count} file(s) of an earlier build of \"{_naam}\" open (for example {open[0]}). " +
                                                "Close them in SolidWorks (Window > Close All) and build again.");
        bool dims = _sw.GetUserPreferenceToggle((int)swUserPreferenceToggle_e.swInputDimValOnCreate);
        _sw.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swInputDimValOnCreate, false);
        // dimensions driven by the design table are drawn magenta, also in the PDF: black while the drawings are made, the user's colour back after
        int dtKleur = _sw.GetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swSystemColorsDTDim);
        int raakKleur = _sw.GetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swSystemColorsDrawingsModelTangentEdges);
        _log($"colours: design table dimensions 0x{dtKleur:X6}, tangent edges in drawings 0x{raakKleur:X6}");
        if (drawings)
        {
            _sw.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swSystemColorsDTDim, 0);
            _sw.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swSystemColorsDrawingsModelTangentEdges, 0);
        }
        try
        {
            Hardware(tplPart);
            // piece IDs are the member labels (BC1, D4 ... as in the nesting and the cutting list); identical pieces share one configuration,
            // named after their first label, and one parts list row that lists all their labels
            var stukken = _m.Members.GroupBy(x => x.Key)
                            .Select(g => (cfg: Labels(g).First(), b: g.First(), count: g.Count()))
                            .OrderBy(s => s.cfg, Natuurlijk).ToList();
            _volgorde.Clear();
            foreach (var s in stukken) _volgorde.Add(s.cfg);
            int k = 0;
            foreach (var prof in stukken.GroupBy(s => s.b.Profile).OrderBy(g => g.Key))
            {
                _log($"Sheet metal part {prof.Key}: {prof.Count()} configuration(s) ({++k}/{stukken.Select(s => s.b.Profile).Distinct().Count()}) ...");
                string pad = Profieldeel(tplPart, prof.ToList());
                foreach (var s in prof) _delen[s.b.Key] = (pad, s.cfg, s.b, s.count);
            }
            _log("Assembly and mates ...");
            Samenstelling(tplAsm);
            if (drawings)
            {
                string tplDrw = _sw.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplateDrawing);
                if (!File.Exists(tplDrw)) Warnings.Add("No default drawing template: drawings skipped.");
                else Tekeningen(tplDrw);
            }
        }
        finally
        {
            _sw.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swInputDimValOnCreate, dims);
            _sw.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swSystemColorsDTDim, dtKleur);
            _sw.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swSystemColorsDrawingsModelTangentEdges, raakKleur);
        }
    }

    /// <summary>Builds one angle part on its own (for testing).</summary>
    public string BuildOnePart(BoltedMember b, string nr = "T01")
    {
        Directory.CreateDirectory(_map);
        bool dims = _sw.GetUserPreferenceToggle((int)swUserPreferenceToggle_e.swInputDimValOnCreate);
        _sw.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swInputDimValOnCreate, false);
        try
        {
            var zelfde = _m.Members.Where(x => x.Profile == b.Profile).GroupBy(x => x.Key).Select(g => (Labels(g).First(), g.First(), g.Count())).ToList();
            return Profieldeel(_sw.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart), zelfde);
        }
        finally { _sw.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swInputDimValOnCreate, dims); }
    }

    // ------------------------------------------------------------------ part helpers
    ModelDoc2 Nieuw(string tpl)
    {
        var doc = (ModelDoc2)_sw.NewDocument(tpl, 0, 0, 0) ?? throw new InvalidOperationException("SolidWorks could not make a new document.");
        doc.SketchManager.AddToDB = true;
        Verberg(doc);
        return doc;
    }

    static Feature? Vlak(ModelDoc2 doc, int nr)
    {
        var f = (Feature)doc.FirstFeature();
        int k = 0;
        while (f is not null)
        {
            if (f.GetTypeName2() == "RefPlane" && k++ == nr) return f;
            f = (Feature)f.GetNextFeature();
        }
        return null;
    }

    /// <summary>Opens a sketch on the Front plane (part XY).</summary>
    static void Schets(ModelDoc2 doc)
    {
        doc.ClearSelection2(true);
        Vlak(doc, 0)!.Select2(false, 0);
        doc.SketchManager.InsertSketch(true);
    }

    /// <summary>Closes the sketch and extrudes it blind [mm]; reverse = into -Z.</summary>
    static Feature Extrudeer(ModelDoc2 doc, double depth, bool reverse = false, bool merge = true)
    {
        doc.SketchManager.InsertSketch(true);
        var f = doc.FeatureManager.FeatureExtrusion3(true, false, reverse, (int)swEndConditions_e.swEndCondBlind, 0, depth * MM, 0, false, false, false, false,
                                                     0, 0, false, false, false, false, merge, true, true, (int)swStartConditions_e.swStartSketchPlane, 0, false);
        return f ?? throw new InvalidOperationException("SolidWorks could not make an extrusion.");
    }

    static SketchSegment Lijn(ModelDoc2 doc, double x0, double y0, double x1, double y1) =>
        doc.SketchManager.CreateLine(x0 * MM, y0 * MM, 0, x1 * MM, y1 * MM, 0);

    /// <summary>Rectangle from four lines (returned bottom, right, top, left).</summary>
    static SketchSegment[] Rechthoek(ModelDoc2 doc, double x0, double y0, double x1, double y1) => new[]
    {
        Lijn(doc, x0, y0, x1, y0), Lijn(doc, x1, y0, x1, y1), Lijn(doc, x1, y1, x0, y1), Lijn(doc, x0, y1, x0, y0),
    };

    static SketchSegment Cirkel(ModelDoc2 doc, double x, double y, double d) =>
        doc.SketchManager.CreateCircleByRadius(x * MM, y * MM, 0, d / 2 * MM);

    static void Maat(ModelDoc2 doc, object a, object? b, double x, double y)
    {
        doc.ClearSelection2(true);
        ((SketchSegment)a).Select4(false, null);
        if (b is SketchSegment sb) sb.Select4(true, null);
        else if (b is SketchPoint pb) pb.Select4(true, null);
        doc.AddDimension2(x * MM, y * MM, 0);
        doc.ClearSelection2(true);
    }

    static void Eigenschappen(ModelDoc2 doc, params (string k, string v)[] props)
    {
        var cpm = doc.Extension.CustomPropertyManager[""];
        foreach (var (k, v) in props) cpm.Add3(k, (int)swCustomInfoType_e.swCustomInfoText, v, (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
    }

    void Materiaal(ModelDoc2 doc, bool alu, bool bolt = false)
    {
        var part = (PartDoc)doc;
        var namen = alu ? new[] { "6063-T6", "6060 Alloy", "1060 Alloy" } : bolt ? new[] { "Alloy Steel", "AISI 4340 Steel, normalized" } : new[] { "Plain Carbon Steel", "AISI 1020" };
        foreach (var n in namen)
        {
            part.SetMaterialPropertyName2("", "SOLIDWORKS Materials", n);
            if (!string.IsNullOrEmpty(part.GetMaterialPropertyName2("", out _))) return;
        }
        Warnings.Add($"Material {namen[0]} not found in the SolidWorks library.");
    }

    /// <summary>Names the faces the mates use: cylinders by their axis position, planes by their normal and height.</summary>
    static void NoemVlakken(ModelDoc2 doc, Func<Face2, Surface, string?> naam)
    {
        var part = (PartDoc)doc;
        foreach (Body2 b in (object[])part.GetBodies2((int)swBodyType_e.swSolidBody, true))
            foreach (Face2 f in (object[])b.GetFaces())
                if (naam(f, (Surface)f.GetSurface()) is string n) part.SetEntityName(f, n);
    }

    string Opslaan(ModelDoc2 doc, string bestand)
    {
        string pad = Path.Combine(_map, bestand);
        int e = 0, w = 0;
        doc.ForceRebuild3(false);
        if (!doc.Extension.SaveAs3(pad, (int)swSaveAsVersion_e.swSaveAsCurrentVersion, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, null, ref e, ref w))
            throw new IOException($"SolidWorks could not save {bestand} (error {e}).");
        _sw.CloseDoc(doc.GetTitle());
        return pad;
    }

    // ------------------------------------------------------------------ sketch in model coordinates
    /// <summary>Opens a sketch on reference plane nr (0 Front, 1 Top, 2 Right) and returns a converter from model [mm] to sketch [m].</summary>
    Func<double, double, double, (double x, double y)> SchetsOp(ModelDoc2 doc, int vlak) => SchetsOp(doc, Vlak(doc, vlak)!);

    Func<double, double, double, (double x, double y)> SchetsOp(ModelDoc2 doc, Feature vlak)
    {
        doc.ClearSelection2(true);
        vlak.Select2(false, 0);
        doc.SketchManager.InsertSketch(true);
        var xf = doc.SketchManager.ActiveSketch.ModelToSketchTransform;
        var mu = (MathUtility)_sw.GetMathUtility();
        return (x, y, z) =>
        {
            var p = (MathPoint)mu.CreatePoint(new[] { x * MM, y * MM, z * MM });
            var q = (double[])((MathPoint)p.MultiplyTransform(xf)).ArrayData;
            return (q[0], q[1]);
        };
    }

    static SketchSegment LijnM(ModelDoc2 doc, Func<double, double, double, (double x, double y)> s, Vec3 a, Vec3 b)
    {
        var (x0, y0) = s(a.X, a.Y, a.Z);
        var (x1, y1) = s(b.X, b.Y, b.Z);
        return doc.SketchManager.CreateLine(x0, y0, 0, x1, y1, 0);
    }

    static void MaatM(ModelDoc2 doc, Func<double, double, double, (double x, double y)> s, object a, object? b, Vec3 at)
    {
        var (x, y) = s(at.X, at.Y, at.Z);
        doc.ClearSelection2(true);
        ((SketchSegment)a).Select4(false, null);
        if (b is SketchSegment sb) sb.Select4(true, null);
        doc.AddDimension2(x, y, 0);
        doc.ClearSelection2(true);
    }

    /// <summary>Reference plane "End" parallel to the Right plane at x = -e [mm] (the end of the piece at hole 1).</summary>
    Feature? Eindvlak(ModelDoc2 doc, double e)
    {
        foreach (int flip in new[] { 0, (int)swRefPlaneReferenceConstraints_e.swRefPlaneReferenceConstraint_OptionFlip })
        {
            doc.ClearSelection2(true);
            Vlak(doc, 2)!.Select2(false, 0);
            var f = (Feature)doc.FeatureManager.InsertRefPlane((int)swRefPlaneReferenceConstraints_e.swRefPlaneReferenceConstraint_Distance | flip, e * MM, 0, 0, 0, 0);
            doc.ClearSelection2(true);
            if (f is null) continue;
            var tf = (MathTransform)((RefPlane)f.GetSpecificFeature2()).Transform;
            double x = ((double[])tf.ArrayData)[9] / MM;
            if (Math.Abs(x + e) < 1e-6) { f.Name = "End"; return f; }
            f.Select2(false, 0); doc.EditDelete();
        }
        return null;
    }

    static double[] Doos(ModelDoc2 doc)
    {
        var bs = (object[])((PartDoc)doc).GetBodies2((int)swBodyType_e.swSolidBody, true);
        if (bs is null || bs.Length == 0) return new double[6];
        return (double[])((Body2)bs[0]).GetBodyBox();
    }

    /// <summary>Cut through everything (both directions) with the open sketch; normal to the sheet so the flat pattern stays valid.</summary>
    static Feature? Snij(ModelDoc2 doc)
    {
        // in a sheet metal part the last feature is the Flat-Pattern, so select the sketch itself
        var schets = (Feature)doc.SketchManager.ActiveSketch;
        doc.SketchManager.InsertSketch(true);
        foreach (var (sd, eind, normaal) in new[] { (true, swEndConditions_e.swEndCondThroughAllBoth, true), (false, swEndConditions_e.swEndCondThroughAll, true),
                                                    (true, swEndConditions_e.swEndCondThroughAllBoth, false) })
        {
            doc.ClearSelection2(true);
            schets.Select2(false, 0);
            var f = doc.FeatureManager.FeatureCut4(sd, false, false, (int)eind, (int)eind,
                                                   0, 0, false, false, false, false, 0, 0, false, false, false, false, normaal, true, true, true, true, false,
                                                   (int)swStartConditions_e.swStartSketchPlane, 0, false, false);
            if (f is not null) return f;
        }
        return null;
    }

    // ------------------------------------------------------------------ angle: sheet metal, one part per profile, a configuration per piece
    /// <summary>Selects sketch entities (points, segments) and adds a sketch relation (sgFIXED, sgCOINCIDENT, sgHORIZONTALPOINTS2D, ...).</summary>
    static void Relatie(ModelDoc2 doc, string rel, params object[] items)
    {
        doc.ClearSelection2(true);
        bool eerst = true;
        foreach (var it in items)
        {
            if (it is SketchPoint p) p.Select4(!eerst, null);
            else if (it is SketchSegment s) s.Select4(!eerst, null);
            eerst = false;
        }
        doc.SketchAddConstraints(rel);
        doc.ClearSelection2(true);
    }

    /// <summary>Dimension between the selected items, named <paramref name="naam"/>; at = place of the text (model mm).</summary>
    static Dimension? Maat(ModelDoc2 doc, Func<double, double, double, (double x, double y)> s, string naam, Vec3 at, params object[] items)
    {
        doc.ClearSelection2(true);
        bool eerst = true;
        foreach (var it in items)
        {
            if (it is SketchPoint p) p.Select4(!eerst, null);
            else if (it is SketchSegment sg) sg.Select4(!eerst, null);
            eerst = false;
        }
        var (x, y) = s(at.X, at.Y, at.Z);
        var dd = doc.AddDimension2(x, y, 0) as DisplayDimension;
        doc.ClearSelection2(true);
        bool teken = !naam.StartsWith("~");
        naam = naam.TrimStart('~');
        if (dd is not null) dd.MarkedForDrawing = teken;
        var d = dd?.GetDimension2(0) as Dimension;
        if (d is not null && naam.Length > 0) d.Name = naam;
        return d;
    }

    static SketchPoint Oorsprong(ModelDoc2 doc, Func<double, double, double, (double x, double y)> s)
    {
        var (x, y) = s(0, 0, 0);
        var p = doc.SketchManager.CreatePoint(x, y, 0);
        Relatie(doc, "sgFIXED", p);
        return p;
    }

    static void NoemSchets(ModelDoc2 doc, string naam)
    {
        if (doc.SketchManager.ActiveSketch is Feature f) f.Name = naam;
    }

    /// <summary>The line of a rectangle whose end points are the sketch points of model points a and b.</summary>
    static SketchSegment Zijde(object[] lijnen, (double x, double y) a, (double x, double y) b)
    {
        static bool Bij(SketchPoint p, (double x, double y) q) => Math.Abs(p.X - q.x) < 1e-7 && Math.Abs(p.Y - q.y) < 1e-7;
        foreach (SketchSegment sg in lijnen)
        {
            var l = (SketchLine)sg;
            var p0 = (SketchPoint)l.GetStartPoint2(); var p1 = (SketchPoint)l.GetEndPoint2();
            if ((Bij(p0, a) && Bij(p1, b)) || (Bij(p0, b) && Bij(p1, a))) return sg;
        }
        throw new InvalidOperationException("A rectangle side was not found.");
    }

    static string Bestand(string s) => new string(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());

    /// <summary>One sheet metal part for all pieces of one profile: a strip of thickness T folded to an L (inner bend radius = T, as Spantwerk
    /// assumes), the two bolt holes and the notches in the standing leg as normal cuts, so SolidWorks can unfold it to the strip that is cut
    /// from the sheet. Every different piece is a configuration, driven by an Excel design table: length, hole spacing, notches, description.
    /// All sketches are fully defined, so the table moves nothing it should not; every configuration is checked after the table is in.</summary>
    string Profieldeel(string tpl, List<(string cfg, BoltedMember b, int count)> stukken)
    {
        var b = stukken[0].b;
        var doc = Nieuw(tpl);
        double L = b.L, e = b.Overhang, T = b.T, H = b.H, d0 = _m.Bolt.D + 0.5, R = T;
        var (y0, y1) = b.FlatY;
        const double Ext = 0;                        // the notch sketches end on the end faces, so their width is the notch length
        string Tag(string w) => $"{b.Profile}: {w}";

        // ---- base flange: the L profile (outer faces) on a plane at the end (x = -e), extruded over the whole length to x = L + e,
        //      so its one dimension is the length of the piece. Hole 1 stays on the origin (the assembly places the parts by it).
        Feature? flens = null;
        foreach (var (dikteOm, richtingOm) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            var eind = Eindvlak(doc, e) ?? throw new InvalidOperationException(Tag("the end plane could not be made."));
            // its offset (= hole 1 from the end) is drawn in the plan view, from the end edge to the hole centre, not as a plane offset
            if (eind.GetFirstDisplayDimension() is DisplayDimension ddEind) ddEind.MarkedForDrawing = false;
            var s = SchetsOp(doc, eind);
            NoemSchets(doc, "SketchProfile");
            var o = Oorsprong(doc, s);
            var l1 = LijnM(doc, s, new Vec3(-e, y1, 0), new Vec3(-e, y0, 0));
            SketchSegment? l2 = b.HasLeg ? LijnM(doc, s, new Vec3(-e, y0, 0), new Vec3(-e, y0, H)) : null;


            Maat(doc, s, "Width", new Vec3(-e, (y0 + y1) / 2, -6), l1);
            if (l2 is not null) Maat(doc, s, "Height", new Vec3(-e, y0 - 6, H / 2), l2);
            var profiel = (Feature)doc.SketchManager.ActiveSketch;
            doc.SketchManager.InsertSketch(true);
            doc.ClearSelection2(true);
            profiel.Select2(false, 0);
            // DirToUse 1 = one direction; explicit rectangular relief (the default-relief call returns nothing)
            var f = doc.FeatureManager.InsertSheetMetalBaseFlange2(T * MM, dikteOm, R * MM, (L + 2 * e) * MM, 0, richtingOm,
                                                                    (int)swEndConditions_e.swEndCondBlind, (int)swEndConditions_e.swEndCondBlind,
                                                                    1, null, false, 1, 0.0001, 0.0001, 0.5, true, false, true, true);
            doc.ForceRebuild3(false);
            var bx = Doos(doc);      // xmin ymin zmin xmax ymax zmax [m]
            double zTop = b.HasLeg ? H : T;
            bool ok = f is not null && Math.Abs(bx[0] / MM + e) < 0.01 && Math.Abs(bx[3] / MM - (L + e)) < 0.01 && Math.Abs(bx[1] / MM - y0) < 0.01 &&
                      Math.Abs(bx[4] / MM - y1) < 0.01 && Math.Abs(bx[2] / MM) < 0.01 && Math.Abs(bx[5] / MM - zTop) < 0.01;
            _log($"  base flange try ({dikteOm}, {richtingOm}): {(f is null ? "no feature" : "box " + string.Join(" ", bx.Select(v => F(v / MM))))}");
            if (ok) { flens = f; break; }
            // wrong side: start this part again with the other thickness / extrusion direction
            _sw.CloseDoc(doc.GetTitle());
            doc = Nieuw(tpl);
        }
        if (flens is null) throw new InvalidOperationException(Tag("SolidWorks did not make the sheet metal angle with the right size."));
        flens.Name = "BaseFlange";
        // the extrusion length (the length of the piece) is the one dimension of the flange that changes per piece
        bool lengteGevonden = false;
        for (var dd = (DisplayDimension)flens.GetFirstDisplayDimension(); dd is not null; dd = (DisplayDimension)flens.GetNextDisplayDimension(dd))
        {
            var d = (Dimension)dd.GetDimension2(0);
            if (Math.Abs(d.SystemValue - (L + 2 * e) * MM) < 1e-7) { d.Name = "Length"; dd.MarkedForDrawing = true; lengteGevonden = true; break; }
        }
        if (!lengteGevonden) throw new InvalidOperationException(Tag("the length dimension of the base flange was not found."));

        // ---- the two bolt holes in the flat leg: hole 1 on the origin, hole 2 level with it at the hole spacing
        {
            var s = SchetsOp(doc, 0);
            NoemSchets(doc, "SketchHoles");
            var o = Oorsprong(doc, s);
            var (ax, ay) = s(0, 0, 0); var (bx2, by2) = s(L, 0, 0);
            var g1 = doc.SketchManager.CreateCircleByRadius(ax, ay, 0, d0 / 2 * MM);
            var g2 = doc.SketchManager.CreateCircleByRadius(bx2, by2, 0, d0 / 2 * MM);
            var c1 = (SketchPoint)((SketchArc)g1).GetCenterPoint2();
            var c2 = (SketchPoint)((SketchArc)g2).GetCenterPoint2();
            Relatie(doc, "sgCOINCIDENT", c1, o);
            Relatie(doc, "sgHORIZONTALPOINTS2D", c1, c2);
            Maat(doc, s, "Hole", new Vec3(-6, 6, 0), g1);
            Maat(doc, s, "~Hole2", new Vec3(L + 6, 6, 0), g2);
            Maat(doc, s, "Spacing", new Vec3(L / 2, y1 + 8, 0), c1, c2);
            (Snij(doc) ?? throw new InvalidOperationException(Tag("the bolt holes could not be cut."))).Name = "Bolt holes";
        }
        // ---- notches: the standing leg (and the upper half of the bend) cut away near the node, down to the top of the flat leg.
        //      Both are always modelled (at least 2 mm in the base piece); the design table sets the size or suppresses them.
        if (b.HasLeg)
        {
            double k1 = Math.Max(b.CopeStart, 2), k2 = Math.Max(b.CopeEnd, 2);
            foreach (var (xa, xb, schets, naam, maatX, maatB, vastX) in new[]
                     {
                         (-e - Ext, -e + k1, "SketchNotch1", "Notch 1", "~", "W1", true),
                         (L + e - k2, L + e + Ext, "SketchNotch2", "Notch 2", "~X2", "W2", false),
                     })
            {
                var s = SchetsOp(doc, 1);
                NoemSchets(doc, schets);
                var o = Oorsprong(doc, s);
                var A = s(xa, 0, T); var B = s(xb, 0, H + 1);
                var lijnen = (object[])doc.SketchManager.CreateCornerRectangle(A.x, A.y, 0, B.x, B.y, 0);
                var onderL = Zijde(lijnen, s(xa, 0, T), s(xb, 0, T));
                var linksL = Zijde(lijnen, s(xa, 0, T), s(xa, 0, H + 1));
                Maat(doc, s, "~", new Vec3((xa + xb) / 2, 0, T / 2), onderL, o);                     // bottom on the top of the flat leg
                Maat(doc, s, "~", new Vec3(xa - 3, 0, (T + H) / 2), linksL);                         // height (through the leg)
                Maat(doc, s, maatX, new Vec3(xa / 2, 0, H + 4), linksL, o);                          // position of the inner/left side
                Maat(doc, s, maatB, new Vec3((xa + xb) / 2, 0, H + 8), onderL);                     // width
                (Snij(doc) ?? throw new InvalidOperationException(Tag($"{naam} could not be cut."))).Name = naam;
            }
        }

        // ---- names for the mates: the hole walls and the largest faces at z = 0 and z = T
        Noem(doc, L, T, d0, Tag);
        Materiaal(doc, b.Alu);
        Eigenschappen(doc, ("Profile", b.Profile), ("Thickness", F(T)), ("Productiemethode / Production Method", "Plaatwerk: knippen, boren, zetten (R = t)"), ("Norm / Standard", "EN 755 / EN 485"));

        // ---- design table: a row per piece
        string pad = Path.Combine(_map, $"{_naam} {Bestand(b.Profile)}.SLDPRT");
        Eigenschappen(doc, ("Materiaal / Material", $"\"SW-Material@{Path.GetFileName(pad)}\""));   // weight in whole grams: "22 gram" fits the title block
        int e1 = 0, w1 = 0;
        doc.ForceRebuild3(false);
        if (!doc.Extension.SaveAs3(pad, (int)swSaveAsVersion_e.swSaveAsCurrentVersion, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, null, ref e1, ref w1))
            throw new IOException(Tag($"the part could not be saved (error {e1})."));
        string xlsx = Path.Combine(_map, $"{_naam} {Bestand(b.Profile)} design table.xlsx");
        var kop = new List<string> { "Length@BaseFlange", "Spacing@SketchHoles" };
        if (b.HasLeg) kop.AddRange(new[] { "W1@SketchNotch1", "$STATE@Notch 1", "X2@SketchNotch2", "W2@SketchNotch2", "$STATE@Notch 2" });
        kop.AddRange(new[] { "$PARTNUMBER", "$PRP@Description", "$PRP@Omschrijving", "$PRP@Onderdeelnummer / Part No.", "$PRP@Length", "$PRP@Members", "$PRP@Quantity",
                             "$PRP@Stuknummer", "$PRP@Opmerkingen / Remarks", "$PRP@Aantal", "$PRP@Norm / Standard", "$PRP@Volgorde" });
        var mt = MateriaalTekst(b.Profile);                 // one profile per part: the same material for every configuration
        if (mt is not null) kop.Add("$PRP@Materiaal / Material");
        var rijen = new List<(string cfg, object[] waarden)>();
        foreach (var (cfg, p, count) in stukken)
        {
            var v = new List<object> { p.L + 2 * p.Overhang, p.L };
            if (b.HasLeg)
            {
                double c1 = Math.Max(p.CopeStart, 2), c2 = Math.Max(p.CopeEnd, 2);
                v.AddRange(new object[] { c1 + Ext, p.CopeStart > 0 ? "U" : "S", p.L + p.Overhang - c2, c2 + Ext, p.CopeEnd > 0 ? "U" : "S" });
            }
            string oms = $"{p.Profile} L = {F(p.Cut)} mm";
            string ids = LabelLijst(p.Key);                 // all members of this kind: "BC1, D1, D2"
            v.AddRange(new object[] { ids, oms, oms, ids, F(p.Cut), string.Join(", ", _m.Members.Where(x => x.Key == p.Key).OrderBy(Label, Natuurlijk).Select(x => $"{Label(x)} ({x.Mem.A}-{x.Mem.B})")), count.ToString(CultureInfo.InvariantCulture),
                                      ids, $"{_code}-{cfg}", count.ToString(CultureInfo.InvariantCulture), mt?.norm ?? "EN 755 / EN 485", Volgorde(cfg) });
            if (mt is { } mm) v.Add(mm.mat);
            rijen.Add((cfg, v.ToArray()));
        }
        // The table (also written to Excel next to the part) drives the configurations. SolidWorks 2026 reads an inserted table as
        // empty through the API, so the configurations are made from the same rows through the API: same columns, same meaning.
        OntwerpTabel(xlsx, Path.GetFileNameWithoutExtension(pad), kop, rijen);
        if (TabelInSolidWorks(doc, Path.GetFileNameWithoutExtension(pad), kop, rijen))
            _log($"  design table drives {rijen.Count} configuration(s)");
        else
        {
        Warnings.Add(Tag("the design table did not make the configurations; they were made through the API from the same table."));
        var cm = doc.ConfigurationManager;
        foreach (var (cfg, waarden) in rijen)
        {
            var c = cm.AddConfiguration2(cfg, "", "", 0, "", "", false) ?? throw new InvalidOperationException(Tag($"configuration {cfg} could not be made."));
            doc.ShowConfiguration2(cfg);
            for (int j = 0; j < kop.Count; j++)
            {
                string k = kop[j]; object v = waarden[j];
                if (k == "$PARTNUMBER") c.BOMPartNoSource = (int)swBOMPartNumberSource_e.swBOMPartNumber_ConfigurationName;
                else if (k.StartsWith("$PRP@")) doc.Extension.CustomPropertyManager[cfg].Add3(k[5..], (int)swCustomInfoType_e.swCustomInfoText, (string)v, (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
                else if (k.StartsWith("$STATE@"))
                {
                    var f = (Feature)((PartDoc)doc).FeatureByName(k[7..]) ?? throw new InvalidOperationException(Tag($"feature {k[7..]} not found."));
                    f.SetSuppression2((string)v == "S" ? (int)swFeatureSuppressionAction_e.swSuppressFeature : (int)swFeatureSuppressionAction_e.swUnSuppressFeature,
                                      (int)swInConfigurationOpts_e.swThisConfiguration, null);
                }
                else
                {
                    var d = (Dimension)doc.Parameter(k) ?? throw new InvalidOperationException(Tag($"dimension {k} not found."));
                    d.SetSystemValue3(Convert.ToDouble(v, CultureInfo.InvariantCulture) * MM, (int)swSetValueInConfiguration_e.swSetValue_InThisConfiguration, null);
                }
            }
            doc.ForceRebuild3(false);
        }
        bool getoond = doc.ShowConfiguration2(rijen[0].cfg);
        _log($"  configurations: {string.Join(", ", (string[])doc.GetConfigurationNames())} (show {rijen[0].cfg}: {getoond}, active {((Configuration)doc.GetActiveConfiguration()).Name})");
        foreach (var n in (string[])doc.GetConfigurationNames())
            if (!rijen.Any(r => r.cfg == n)) doc.DeleteConfiguration2(n);
        }

        // ---- check every configuration against the plan: size, holes, notches, and the named faces still there
        var part = (PartDoc)doc;
        foreach (var (cfg, p, _) in stukken)
        {
            doc.ShowConfiguration2(cfg); if (((Configuration)doc.GetActiveConfiguration()).Name != cfg) throw new InvalidOperationException(Tag($"configuration {cfg} could not be activated."));
            // the parts list shows all labels of this kind of piece ("BC1, D1, D2"), not only the configuration name
            var conf = (Configuration)doc.GetActiveConfiguration();
            conf.BOMPartNoSource = (int)swBOMPartNumberSource_e.swBOMPartNumber_UserSpecified;
            conf.AlternateName = LabelLijst(p.Key);
            conf.UseAlternateNameInBOM = true;
            // material and standard from Spantwerk on the configuration itself (the template's own material property would win otherwise)
            if (MateriaalTekst(b.Profile) is { } mtx)
            {
                var cpm = doc.Extension.CustomPropertyManager[cfg];
                cpm.Add3("Materiaal / Material", (int)swCustomInfoType_e.swCustomInfoText, mtx.mat, (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
                cpm.Add3("Norm / Standard", (int)swCustomInfoType_e.swCustomInfoText, mtx.norm, (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
            }
            doc.ForceRebuild3(false);
            var bx = Doos(doc);
            double zTop = b.HasLeg ? H : T;
            if (Math.Abs(bx[0] / MM + p.Overhang) > 0.01 || Math.Abs(bx[3] / MM - (p.L + p.Overhang)) > 0.01 || Math.Abs(bx[5] / MM - zTop) > 0.01)
                throw new InvalidOperationException(Tag($"{cfg} has the wrong size ({F(bx[0] / MM)}..{F(bx[3] / MM)} mm, expected {F(-p.Overhang)}..{F(p.L + p.Overhang)})."));
            foreach (var (gat, x) in new[] { ("Hole1", 0.0), ("Hole2", p.L) })
            {
                var g = part.GetEntityByName(gat, (int)swSelectType_e.swSelFACES) as Face2 ?? throw new InvalidOperationException(Tag($"{cfg}: face {gat} lost."));
                var cp = (double[])((Surface)g.GetSurface()).CylinderParams;
                if (Math.Abs(cp[0] / MM - x) > 0.01 || Math.Abs(cp[1] / MM) > 0.01) throw new InvalidOperationException(Tag($"{cfg}: {gat} is at x = {F(cp[0] / MM)} mm, expected {F(x)}."));
            }
            foreach (var n in new[] { "Top", "Bottom" })
                if (part.GetEntityByName(n, (int)swSelectType_e.swSelFACES) is null) throw new InvalidOperationException(Tag($"{cfg}: face {n} lost."));
            if (b.HasLeg)
                foreach (var (cope, xEdge) in new[] { (p.CopeStart, -p.Overhang + p.CopeStart), (p.CopeEnd, p.L + p.Overhang - p.CopeEnd) })
                    if (cope > 0 && !HeeftDwarsvlak(part, xEdge, T, H))
                        throw new InvalidOperationException(Tag($"{cfg}: the notch edge at x = {F(xEdge)} mm is missing."));
            // the weight in the parts list, live from this configuration's mass; checked against the mass SolidWorks computes
            var cpc = doc.Extension.CustomPropertyManager[cfg];
            cpc.Add3("Gewicht / Weight", (int)swCustomInfoType_e.swCustomInfoText, $"\"SW-Mass@@{cfg}@{Path.GetFileName(pad)}\"", (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
            cpc.Get6("Gewicht / Weight", false, out _, out string gew, out bool opgelost, out _);
            double kg = doc.Extension.CreateMassProperty().Mass;
            if (!double.TryParse(gew, NumberStyles.Float, CultureInfo.InvariantCulture, out double gram) && !double.TryParse(gew, NumberStyles.Float, CultureInfo.CurrentCulture, out gram))
                Warnings.Add(Tag($"{cfg}: the weight property reads '{gew}' (resolved {opgelost}), not a number."));
            else if (Math.Abs(gram - kg * 1000) > Math.Max(0.6, 0.01 * kg * 1000))
                Warnings.Add(Tag($"{cfg}: the weight property reads {gew}, the mass is {F(kg * 1000)} g (other mass unit?)."));
            if (cfg == stukken[0].cfg) _log($"  weight {cfg}: '{gew}' (mass {kg * 1000:0.0} g)");
        }
        doc.ShowConfiguration2(stukken[0].cfg);
        doc.ForceRebuild3(false);
        if (!doc.Extension.SaveAs3(pad, (int)swSaveAsVersion_e.swSaveAsCurrentVersion, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, null, ref e1, ref w1))
            throw new IOException(Tag($"the part could not be saved (error {e1})."));
        _sw.CloseDoc(doc.GetTitle());
        return pad;
    }

    /// <summary>Inserts a SolidWorks design table in the part and fills its embedded sheet: A1 title, row 2 the parameters from column B,
    /// a row per configuration. SolidWorks then makes the configurations from the table. True when every configuration is there.</summary>
    bool TabelInSolidWorks(ModelDoc2 doc, string titel, List<string> kop, List<(string cfg, object[] waarden)> rijen)
    {
        try
        {
            doc.InsertFamilyTableNew();
            if (doc.GetDesignTable() is not DesignTable dt) return false;
            dt.EditTable2(false);
            dynamic ws = dt.Worksheet;
            ws.Cells.Clear();
            ws.Cells[1, 1].Value = "Design Table for: " + titel;
            for (int j = 0; j < kop.Count; j++) ws.Cells[2, j + 2].Value = kop[j];
            for (int i = 0; i < rijen.Count; i++)
            {
                ws.Cells[i + 3, 1].Value = rijen[i].cfg;
                for (int j = 0; j < rijen[i].waarden.Length; j++)
                {
                    var v = rijen[i].waarden[j];
                    if (v is string sv) { ws.Cells[i + 3, j + 2].NumberFormat = "@"; ws.Cells[i + 3, j + 2].Value = sv; }
                    else ws.Cells[i + 3, j + 2].Value = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                }
            }
            dt.UpdateModel();
            doc.CloseFamilyTable();
            doc.ForceRebuild3(false);
            var namen = (string[])doc.GetConfigurationNames();
            _log($"  design table: configurations {string.Join(", ", namen)}");
            if (!rijen.All(r => namen.Contains(r.cfg))) return false;
            doc.ShowConfiguration2(rijen[0].cfg);
            foreach (var n in namen) if (!rijen.Any(r => r.cfg == n)) doc.DeleteConfiguration2(n);
            return true;
        }
        catch (Exception ex)
        {
            _log("  design table failed: " + ex.Message);
            try { doc.CloseFamilyTable(); } catch { }
            return false;
        }
    }

    /// <summary>The HHS title block has the drawing number as plain text "[ tekeningnr ]": put the number in.</summary>
    void VulTekeningnummer(DrawingDoc drw, string nummer)
    {
        var blad = (View)drw.GetFirstView();
        Note? waarde = null, eenheid = null;
        for (var n = (Note)blad.GetFirstNote(); n is not null; n = (Note)n.GetNext())
        {
            if ((n.GetText() ?? "").Replace(" ", "").Equals("[tekeningnr]", StringComparison.OrdinalIgnoreCase)) n.SetText(nummer);
            if ((n.PropertyLinkedText ?? "").Contains("Gewicht / Weight")) waarde = n;
            if ((n.GetText() ?? "").Trim() == "gram") eenheid = n;
        }
        // HHS template: the weight is right-aligned so that it ends 2 mm INTO the word "gram" ("22gram");
        // end it 1.2 mm before "gram" instead
        if (waarde is null || eenheid is null) return;
        var g = (double[])eenheid.GetExtent();
        var p = (double[])waarde.GetTextPoint2();
        ((Annotation)waarde.GetAnnotation()).SetPosition2(g[0] - 0.0012, p[1], 0);
        // right-aligned: the text point is the right end of the text (the extent of a note on a new sheet can still be stale here)
        var q = (double[])waarde.GetTextPoint2();
        if (q[0] > g[0] - 0.0005) Warnings.Add($"{nummer}: the weight in the title block still touches \"gram\" ({F(q[0] * 1000)} / {F(g[0] * 1000)} mm).");
    }

    /// <summary>A plane across the member (normal along X) at x [mm] in the standing leg: the end of a notch.</summary>
    static bool HeeftDwarsvlak(PartDoc part, double x, double T, double H)
    {
        foreach (Body2 body in (object[])part.GetBodies2((int)swBodyType_e.swSolidBody, true))
            foreach (Face2 f in (object[])body.GetFaces())
            {
                var sf = (Surface)f.GetSurface();
                if (!sf.IsPlane()) continue;
                var p = (double[])sf.PlaneParams;
                if (Math.Abs(Math.Abs(p[0]) - 1) > 1e-9 || Math.Abs(p[3] / MM - x) > 0.01) continue;
                var bx = (double[])f.GetBox();
                if (bx[5] / MM > T + 0.5 * (H - T)) return true;       // reaches up into the leg
            }
        return false;
    }

    /// <summary>Names the hole walls (Hole1 at x = 0, Hole2 at x = L) and the largest faces at z = 0 (Bottom) and z = T (Top).</summary>
    static void Noem(ModelDoc2 doc, double L, double T, double d0, Func<string, string> tag)
    {
        var part = (PartDoc)doc;
        Face2? onder = null, boven = null; double aO = 0, aB = 0;
        foreach (Body2 body in (object[])part.GetBodies2((int)swBodyType_e.swSolidBody, true))
            foreach (Face2 f in (object[])body.GetFaces())
            {
                var sf = (Surface)f.GetSurface();
                if (sf.IsCylinder())
                {
                    var p = (double[])sf.CylinderParams;
                    if (Math.Abs(p[6] - d0 / 2 * MM) > 1e-6) continue;
                    if (Math.Abs(p[0]) < 1e-6 && Math.Abs(p[1]) < 1e-6) part.SetEntityName(f, "Hole1");
                    else if (Math.Abs(p[0] - L * MM) < 1e-6 && Math.Abs(p[1]) < 1e-6) part.SetEntityName(f, "Hole2");
                }
                else if (sf.IsPlane())
                {
                    var p = (double[])sf.PlaneParams;
                    if (Math.Abs(Math.Abs(p[2]) - 1) > 1e-9) continue;
                    double z = p[5] / MM, A = f.GetArea();
                    if (Math.Abs(z) < 1e-6 && A > aO) { aO = A; onder = f; }
                    if (Math.Abs(z - T) < 1e-6 && A > aB) { aB = A; boven = f; }
                }
            }
        if (onder is null || boven is null || part.GetEntityByName("Hole1", (int)swSelectType_e.swSelFACES) is null || part.GetEntityByName("Hole2", (int)swSelectType_e.swSelFACES) is null)
            throw new InvalidOperationException(tag("the faces for the mates were not found."));
        part.SetEntityName(onder, "Bottom");
        part.SetEntityName(boven, "Top");
    }

    /// <summary>Writes the design table as an Excel workbook in the SolidWorks layout: A1 title, row 2 the parameters, from row 3 a row
    /// per configuration (name in column A). Uses Excel through COM (SolidWorks design tables need Excel anyway).</summary>
    static void OntwerpTabel(string xlsx, string titel, List<string> kop, List<(string cfg, object[] waarden)> rijen)
    {
        var t = Type.GetTypeFromProgID("Excel.Application") ?? throw new InvalidOperationException("Excel is needed for the SolidWorks design table and is not installed.");
        dynamic xl = Activator.CreateInstance(t)!;
        try
        {
            xl.DisplayAlerts = false;
            dynamic wb = xl.Workbooks.Add();
            dynamic ws = wb.Worksheets[1];
            ws.Name = "Sheet1";             // a Dutch Excel calls it Blad1
            ws.Cells[1, 1].Value = "Design Table for: " + titel;
            for (int j = 0; j < kop.Count; j++) ws.Cells[2, j + 2].Value = kop[j];
            for (int i = 0; i < rijen.Count; i++)
            {
                ws.Cells[i + 3, 1].Value = rijen[i].cfg;
                for (int j = 0; j < rijen[i].waarden.Length; j++)
                {
                    var v = rijen[i].waarden[j];
                    if (v is string sv) { ws.Cells[i + 3, j + 2].NumberFormat = "@"; ws.Cells[i + 3, j + 2].Value = sv; }
                    else ws.Cells[i + 3, j + 2].Value = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                }
            }
            if (File.Exists(xlsx)) File.Delete(xlsx);
            wb.SaveAs(xlsx, 51);
            wb.Close(false);
        }
        finally
        {
            xl.Quit();
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(xl);
        }
    }


    // ------------------------------------------------------------------ bolt, nut, washer, filler
    /// <summary>Piece ID of a standard part (HW1 bolt, HW2 nut, HW3 washer, HW4.. fillers; "HW" = hardware: the member labels use H for a tube holder).
    /// In the parts list they follow the angles: their sort key is 9xx.</summary>
    static string Stuknummer(int i) => $"HW{i}";
    static string HardwareVolgorde(int i) => (900 + i).ToString(CultureInfo.InvariantCulture);

    /// <summary>What the HHS parts list (Stuk Nr. | Benaming | Materiaal | Gewicht | Norm | Opmerkingen) and title block read from a part:
    /// its piece number (also the part number in the BOM, so the list can be sorted on it), material, weight (live from the mass), standard, remarks.</summary>
    static void Stukgegevens(ModelDoc2 doc, string bestand, string nr, string materiaal, string norm, string opmerking, string volgorde)
    {
        string f = Path.GetFileName(bestand);
        var c = (Configuration)doc.GetActiveConfiguration();
        var props = new[] { ("Onderdeelnummer / Part No.", nr), ("Stuknummer", nr), ("Materiaal / Material", materiaal), ("Norm / Standard", norm),
                            ("Gewicht / Weight", $"\"SW-Mass@{f}\""), ("Opmerkingen / Remarks", opmerking), ("Volgorde", volgorde) };
        Eigenschappen(doc, props);
        // the HHS part template also has these as configuration properties (material from SOLIDWORKS): those win in the parts list
        var cpc = doc.Extension.CustomPropertyManager[c.Name];
        foreach (var (k, v) in props) cpc.Add3(k, (int)swCustomInfoType_e.swCustomInfoText, v, (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
        Gewichtdecimaal(doc);
        c.BOMPartNoSource = (int)swBOMPartNumberSource_e.swBOMPartNumber_UserSpecified;
        c.AlternateName = nr;
        c.UseAlternateNameInBOM = true;
    }

    /// <summary>Weights in grams with one decimal (a washer is 0.4 g, not 0).</summary>
    static void Gewichtdecimaal(ModelDoc2 doc) =>
        doc.Extension.SetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swUnitsMassPropDecimalPlaces, 0, 1);

    void Hardware(string tpl)
    {
        var B = _m.Bolt;
        _volgNr = 0;                                                    // HW1 bolt, HW2 nut, HW3 washer, HW4.. fillers
        var (s, k) = B.Head;
        // bolt: hexagon head z = 0..k, shank z = -L..0
        {
            var doc = Nieuw(tpl);
            Schets(doc);
            doc.SketchManager.CreatePolygon(0, 0, 0, s / 2 * MM, 0, 0, 6, true);      // inscribed circle = across flats s
            Extrudeer(doc, k).Name = "Head";
            Schets(doc);
            Cirkel(doc, 0, 0, B.D);
            Extrudeer(doc, B.Length, true).Name = "Shank";
            NoemVlakken(doc, (f, sf) =>
            {
                if (sf.IsCylinder() && Math.Abs(((double[])sf.CylinderParams)[6] - B.D / 2.0 * MM) < 1e-7) return "Shank";
                if (sf.IsPlane()) { var p = (double[])sf.PlaneParams; if (Math.Abs(p[2]) > 0.999 && Math.Abs(p[5]) < 1e-9) return "HeadBottom"; }   // the underside of the head (the plane normal has no sense)
                return null;
            });
            Materiaal(doc, false, true);
            Eigenschappen(doc, ("Description", B.BoltName), ("Omschrijving", B.BoltName), ("PartNo", $"ISO 4017 M{B.D}x{F(B.Length)}"), ("Artikelnummer", $"ISO 4017 M{B.D}x{F(B.Length)}"));
            string f = $"{_naam} Bolt M{B.D}x{F(B.Length)}.SLDPRT";
            Stukgegevens(doc, f, Stuknummer(++_volgNr), $"Staal kl. {B.Grade}", "ISO 4017", "inkoop", HardwareVolgorde(_volgNr));
            _boutPad = Opslaan(doc, f);
        }
        // nut: z = 0..m
        {
            var (sn, mn) = B.Nut;
            var doc = Nieuw(tpl);
            Schets(doc);
            doc.SketchManager.CreatePolygon(0, 0, 0, sn / 2 * MM, 0, 0, 6, true);
            Cirkel(doc, 0, 0, B.D);
            Extrudeer(doc, mn).Name = "Nut";
            NoemVlakken(doc, (f, sf) =>
            {
                if (sf.IsCylinder()) return "Bore";
                if (sf.IsPlane()) { var p = (double[])sf.PlaneParams; if (Math.Abs(p[2]) > 0.999) return Math.Abs(p[5]) < 1e-9 ? "Bottom" : "Top"; }
                return null;
            });
            Materiaal(doc, false, true);
            Eigenschappen(doc, ("Description", B.NutName), ("Omschrijving", B.NutName), ("PartNo", $"ISO 4032 M{B.D}"), ("Artikelnummer", $"ISO 4032 M{B.D}"));
            string f = $"{_naam} Nut M{B.D}.SLDPRT";
            Stukgegevens(doc, f, Stuknummer(++_volgNr), "Staal kl. 10", "ISO 4032", "inkoop", HardwareVolgorde(_volgNr));
            _moerPad = Opslaan(doc, f);
        }
        _ringPad = Ring(tpl, B.Washer.h, true);
        foreach (var h in _m.Stacks.SelectMany(st => st.Layers).Where(l => l.Member is null).Select(l => Math.Round(l.z1 - l.z0, 3)).Distinct())
            if (Math.Abs(h - B.Washer.h) > 1e-6) _vulPaden[h] = Ring(tpl, h, false);
    }

    string Ring(string tpl, double h, bool iso)
    {
        var B = _m.Bolt;
        var (d1, d2, _) = B.Washer;
        var doc = Nieuw(tpl);
        Schets(doc);
        Cirkel(doc, 0, 0, d2);
        Cirkel(doc, 0, 0, d1);
        Extrudeer(doc, h).Name = iso ? "Washer" : "Filler";
        NoemVlakken(doc, (f, sf) =>
        {
            if (sf.IsCylinder() && Math.Abs(((double[])sf.CylinderParams)[6] - d1 / 2 * MM) < 1e-7) return "Bore";
            if (sf.IsPlane()) { var p = (double[])sf.PlaneParams; if (Math.Abs(p[2]) > 0.999) return Math.Abs(p[5]) < 1e-9 ? "Bottom" : "Top"; }
            return null;
        });
        Materiaal(doc, false);
        string oms = iso ? B.WasherName : $"Filler ring {F(d1)}/{F(d2)} x {F(h)} mm";
        Eigenschappen(doc, ("Description", oms), ("Omschrijving", oms), ("PartNo", iso ? $"ISO 7089-{B.D}" : $"Filler {F(h)}"), ("Artikelnummer", iso ? $"ISO 7089-{B.D}" : $"Filler {F(h)}"));
        string f = iso ? $"{_naam} Washer {B.D}.SLDPRT" : $"{_naam} Filler {F(h)}.SLDPRT";
        Stukgegevens(doc, f, Stuknummer(++_volgNr), iso ? "Staal 200 HV" : "Staal", iso ? "ISO 7089" : "-",
                     iso ? "inkoop" : "zelf maken", HardwareVolgorde(_volgNr));
        return Opslaan(doc, f);
    }

    // ------------------------------------------------------------------ assembly
    MathTransform Plaats(Vec3 o, Vec3 x, Vec3 y, Vec3 z)
    {
        var mu = (MathUtility)_sw.GetMathUtility();
        var a = new double[] { x.X, x.Y, x.Z, y.X, y.Y, y.Z, z.X, z.Y, z.Z, o.X * MM, o.Y * MM, o.Z * MM, 1, 0, 0, 0 };
        return (MathTransform)mu.CreateTransform(a);
    }

    readonly HashSet<string> _open = new(StringComparer.OrdinalIgnoreCase);
    readonly List<(Component2 c, Vec3 o, Vec3 x, Vec3 z)> _verwacht = new();

    /// <summary>After solving the mates: the largest distance [mm] and axis angle [deg] between where a component is and where the
    /// plan puts it, and the component that is farthest off.</summary>
    public (double mm, double deg, string worst) Verify()
    {
        double dmax = 0, amax = 0; string worst = "";
        foreach (var (c, o, x, z) in _verwacht)
        {
            var a = (double[])((MathTransform)c.Transform2).ArrayData;
            var t = new Vec3(a[9] / MM, a[10] / MM, a[11] / MM);
            var cx = new Vec3(a[0], a[1], a[2]); var cz = new Vec3(a[6], a[7], a[8]);
            double d = (t - o).Length;
            double ang = Math.Acos(Math.Clamp(cz.Dot(z), -1, 1)) * 180 / Math.PI;
            // the bolt set may turn about its own axis: only the members' X axis counts
            if (!c.GetPathName().Contains(" Bolt ") && !c.GetPathName().Contains(" Nut ") && !c.GetPathName().Contains(" Washer ") && !c.GetPathName().Contains(" Filler "))
                ang = Math.Max(ang, Math.Acos(Math.Clamp(cx.Dot(x), -1, 1)) * 180 / Math.PI);
            if (d > dmax) { dmax = d; worst = c.Name2; }
            amax = Math.Max(amax, ang);
        }
        return (dmax, amax, worst);
    }

    Component2 Voeg(AssemblyDoc asm, string pad, Vec3 o, Vec3 x, Vec3 y, Vec3 z, string cfg = "")
    {
        if (_open.Add(pad))
        {
            // a part must be open (in memory) before it can be inserted
            int oe = 0, ow = 0;
            _sw.OpenDoc6(pad, (int)swDocumentTypes_e.swDocPART, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref oe, ref ow);
            _sw.ActivateDoc3(((ModelDoc2)asm).GetTitle(), false, (int)swRebuildOnActivation_e.swDontRebuildActiveDoc, ref oe);
        }
        var c = (Component2)asm.AddComponent5(pad, (int)swAddComponentConfigOptions_e.swAddComponentConfigOptions_CurrentSelectedConfig, "", cfg.Length > 0, cfg, o.X * MM, o.Y * MM, o.Z * MM)
                ?? throw new InvalidOperationException($"SolidWorks could not insert {Path.GetFileName(pad)}.");
        c.Transform2 = Plaats(o, x, y, z);
        _verwacht.Add((c, o, x, z));
        return c;
    }

    Entity Vlak(Component2 c, string naam)
    {
        // the named face of the part, in the configuration this component uses, then mapped into the assembly
        var md = (ModelDoc2)c.GetModelDoc2();
        string cfg = c.ReferencedConfiguration;
        if (((Configuration)md.GetActiveConfiguration()).Name != cfg) md.ShowConfiguration2(cfg);
        Entity? ent = null;
        var f = ((PartDoc)md).GetEntityByName(naam, (int)swSelectType_e.swSelFACES);
        if (f is not null) ent = (Entity)c.GetCorrespondingEntity(f);
        if (ent is null) throw new InvalidOperationException($"Face {naam} not found in {c.Name2}.");
        _wie[ent] = c.Name2 + "." + naam;
        return ent;
    }

    readonly Dictionary<Entity, string> _wie = new();
    string Wie(Entity e) => _wie.TryGetValue(e, out var n) ? n : "?";

    Feature? Mate(ModelDoc2 doc, swMateType_e type, Entity a, Entity b, bool lockRotation = false, double distance = 0, bool flip = false)
    {
        doc.ClearSelection2(true);
        a.Select4(false, null);
        b.Select4(true, null);
        int err = 0;
        var m = ((AssemblyDoc)doc).AddMate5((int)type, (int)swMateAlign_e.swMateAlignCLOSEST, flip, distance * MM, 0, 0, 0, 0, 0, 0, 0, false, lockRotation, 0, out err);
        if (m is null || err != (int)swAddMateError_e.swAddMateError_NoError)
        {
            MateErrors++;
            Warnings.Add($"{type} mate {Wie(a)} / {Wie(b)}: {(swAddMateError_e)err}");
        }
        doc.ClearSelection2(true);
        return m as Feature;
    }

    void Samenstelling(string tpl)
    {
        var doc = (ModelDoc2)_sw.NewDocument(tpl, 0, 0, 0) ?? throw new InvalidOperationException("SolidWorks could not make an assembly.");
        Verberg(doc);
        var asm = (AssemblyDoc)doc;
        var Z = new Vec3(0, 0, 1);
        var X = new Vec3(1, 0, 0);
        var Y = new Vec3(0, 1, 0);
        double p = _m.LayerPitch;
        var comp = new Dictionary<Member, Component2>();
        // members, in layer order, the first one fixed
        foreach (var b in _m.Members.OrderBy(x => x.Level))
        {
            var c = Voeg(asm, _delen[b.Key].path, b.Origin, b.AxisX, b.AxisY, b.AxisZ, _delen[b.Key].nr);   // the piece is a configuration of the profile part
            if (c.ReferencedConfiguration != _delen[b.Key].nr) throw new InvalidOperationException($"{b.Mem.A}-{b.Mem.B}: inserted as configuration {c.ReferencedConfiguration}, not {_delen[b.Key].nr}.");
            comp[b.Mem] = c;
            c.ComponentReference = Label(b);                  // the member label on the component: the balloons show it
            // one balloon per placed member, with its own label (BC1, D4 ...): on the free edge of the flat leg, halfway along it
            if (!_ballonnen.Any(x => x.comp == c.Name2))
                _ballonnen.Add((Label(b), c.Name2, b.Origin + b.AxisX * (b.L / 2) + b.AxisY * b.FlatY.y1, b.AxisX, b.L));
        }
        var w = _m.Bolt.Washer;
        var (_, nutM) = _m.Bolt.Nut;
        var bouten = new Dictionary<string, Component2>();
        var lagen = new List<(BoltStack st, Component2 bolt, Component2 ringBoven, Component2 ringOnder, Component2 moer, List<(Component2 c, double z0)> vul)>();
        foreach (var st in _m.Stacks)
        {
            var c = st.Centre;
            var bolt = Voeg(asm, _boutPad, new Vec3(c.X, c.Y, st.Top + w.h), X, Y, Z);
            var rb = Voeg(asm, _ringPad, new Vec3(c.X, c.Y, st.Top), X, Y, Z);
            var ro = Voeg(asm, _ringPad, new Vec3(c.X, c.Y, st.Bottom - w.h), X, Y, Z);
            var mo = Voeg(asm, _moerPad, new Vec3(c.X, c.Y, st.Bottom - w.h - nutM), X, Y, Z);
            var vul = new List<(Component2, double)>();
            foreach (var l in st.Layers.Where(l => l.Member is null))
            {
                double h = Math.Round(l.z1 - l.z0, 3);
                string pad = Math.Abs(h - w.h) < 1e-6 ? _ringPad : _vulPaden[h];
                vul.Add((Voeg(asm, pad, new Vec3(c.X, c.Y, l.z0), X, Y, Z), l.z0));
            }
            bouten[st.Node] = bolt;
            if (st.Node == _m.Stacks.OrderByDescending(s => s.Centre.Y).ThenBy(s => s.Centre.X).First().Node) bolt.ComponentReference = Stuknummer(1);
            lagen.Add((st, bolt, rb, ro, mo, vul));
        }
        // the bolt balloon on the head of the highest bolt (on a flat of the hexagon); nut and washers are under it, named in a note
        var hoog = _m.Stacks.OrderByDescending(s => s.Centre.Y).ThenBy(s => s.Centre.X).First();
        _ballonnen.Add((Stuknummer(1), bouten[hoog.Node].Name2,
                        hoog.Centre + new Vec3(_m.Bolt.Head.Item1 / 2.0, 0, 0), X, 0));
        doc.ForceRebuild3(false);
        // ground the first member
        var eerste = comp[_m.Members.OrderBy(x => x.Level).First().Mem];
        doc.ClearSelection2(true);
        eerste.Select4(false, null, false);
        asm.FixComponent();
        doc.ClearSelection2(true);

        // faces of a member in assembly terms: bottom/top as they lie in Z (a member with the leg down is turned over)
        Entity Onder(BoltedMember b) => Vlak(comp[b.Mem], b.AxisZ.Z > 0 ? "Bottom" : "Top");
        Entity Boven(BoltedMember b) => Vlak(comp[b.Mem], b.AxisZ.Z > 0 ? "Top" : "Bottom");
        Entity Gat(BoltedMember b, string node) => Vlak(comp[b.Mem], node == b.Start ? "Hole1" : "Hole2");

        // members: concentric on the bolts of both nodes, lying on the element below it in one of its stacks
        var geplaatst = new HashSet<Member>();
        foreach (var (st, bolt, rb, ro, mo, vul) in lagen)
        {
            var shank = Vlak(bolt, "Shank");
            BoltedMember? onder = null;
            (Component2 c, double z0)? vulOnder = null;
            foreach (var l in st.Layers)
            {
                if (l.Member is BoltedMember b)
                {
                    Mate(doc, swMateType_e.swMateCONCENTRIC, Gat(b, st.Node), shank, lockRotation: ReferenceEquals(b, st.Layers[0].Member));   // the bottom member also stops the bolt turning
                    if (!geplaatst.Contains(b.Mem) && comp[b.Mem] != eerste)
                    {
                        // on the filler or member below; the bottom of this stack is placed by its other stack (or the front plane)
                        if (vulOnder is { } v) { Mate(doc, swMateType_e.swMateCOINCIDENT, Onder(b), Vlak(v.c, "Top")); geplaatst.Add(b.Mem); }
                        else if (onder is not null) { Mate(doc, swMateType_e.swMateCOINCIDENT, Onder(b), Boven(onder)); geplaatst.Add(b.Mem); }
                    }
                    onder = b; vulOnder = null;
                }
                else
                {
                    var v = vul.First(x => Math.Abs(x.z0 - l.z0) < 1e-6);
                    Mate(doc, swMateType_e.swMateCONCENTRIC, Vlak(v.c, "Bore"), shank, lockRotation: true);
                    Mate(doc, swMateType_e.swMateCOINCIDENT, Vlak(v.c, "Bottom"), Boven(onder!));
                    vulOnder = v;
                }
            }
            // bolt set: head on the top washer, washers on the outer members, nut under the bottom washer
            var top = st.Layers.Last(l => l.Member is not null).Member!;
            var bot = st.Layers.First(l => l.Member is not null).Member!;
            Mate(doc, swMateType_e.swMateCONCENTRIC, Vlak(rb, "Bore"), shank, lockRotation: true);
            Mate(doc, swMateType_e.swMateCOINCIDENT, Vlak(rb, "Bottom"), Boven(top));
            Mate(doc, swMateType_e.swMateCOINCIDENT, Vlak(bolt, "HeadBottom"), Vlak(rb, "Top"));
            Mate(doc, swMateType_e.swMateCONCENTRIC, Vlak(ro, "Bore"), shank, lockRotation: true);
            Mate(doc, swMateType_e.swMateCOINCIDENT, Vlak(ro, "Top"), Onder(bot));
            Mate(doc, swMateType_e.swMateCONCENTRIC, Vlak(mo, "Bore"), shank, lockRotation: true);
            Mate(doc, swMateType_e.swMateCOINCIDENT, Vlak(mo, "Top"), Vlak(ro, "Bottom"));
        }
        // members that are the lowest element in both their stacks: a distance to the assembly front plane
        // (as a distance between its underside and the underside of the fixed member, both flat faces)
        var basis = _m.Members.OrderBy(x => x.Level).First();
        foreach (var b in _m.Members.Where(b => !geplaatst.Contains(b.Mem) && comp[b.Mem] != eerste))
        {
            double z = (b.Level - basis.Level) * p;
            var a1 = Onder(b);
            var a2 = Onder(basis);
            if (z < 1e-9) { Mate(doc, swMateType_e.swMateCOINCIDENT, a1, a2); continue; }
            // a distance mate can land on either side: try both and keep the one that leaves the member where it is
            int voor = MateErrors, wv = Warnings.Count;
            var mf = Mate(doc, swMateType_e.swMateDISTANCE, a1, a2, distance: z);
            doc.ForceRebuild3(false);
            var tz = ((double[])((MathTransform)comp[b.Mem].Transform2).ArrayData)[11] / MM;
            if (mf is not null && MateErrors == voor && Math.Abs(tz - b.Origin.Z) < 1e-4) continue;
            if (mf is not null) { doc.ClearSelection2(true); mf.Select2(false, 0); doc.EditDelete(); }
            MateErrors = voor;
            if (Warnings.Count > wv) Warnings.RemoveRange(wv, Warnings.Count - wv);
            comp[b.Mem].Transform2 = Plaats(b.Origin, b.AxisX, b.AxisY, b.AxisZ);        // back in place before trying the other side
            Mate(doc, swMateType_e.swMateDISTANCE, a1, a2, distance: z, flip: true);
        }


        doc.ForceRebuild3(false);
        doc.ShowNamedView2("*Isometric", (int)swStandardViews_e.swIsometricView);
        doc.ViewZoomtofit2();
        Eigenschappen(doc, ("Description", _t.Title), ("Omschrijving", _t.Title));
        AssemblyPath = Path.Combine(_map, $"{_naam}.SLDASM");
        int e = 0, ww = 0;
        if (!doc.Extension.SaveAs3(AssemblyPath, (int)swSaveAsVersion_e.swSaveAsCurrentVersion, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, null, ref e, ref ww))
            throw new IOException($"SolidWorks could not save the assembly (error {e}).");
    }

    /// <summary>Hides planes, axes, origins and sketches in a document (the HHS templates show them).</summary>
    static void Verberg(ModelDoc2 doc) =>
        doc.Extension.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swViewDisplayHideAllTypes, (int)swUserPreferenceOption_e.swDetailingNoOptionSpecified, true);

    /// <summary>Standard scale 1:n (or n:1) so that a w x h [m] view fits in the box.</summary>
    static double Schaal(double w, double h, double boxW, double boxH)
    {
        double s = Math.Min(boxW / Math.Max(w, 1e-6), boxH / Math.Max(h, 1e-6));
        foreach (var k in new[] { 5.0, 2, 1, 0.5, 0.2, 0.1, 0.05, 0.02, 0.01 }) if (k <= s) return k;
        return 0.01;
    }

    string? BomSjabloon(string drwTpl)
    {
        var mappen = new[] { Path.GetDirectoryName(drwTpl), Path.GetDirectoryName(Path.GetDirectoryName(drwTpl) ?? "") }
            .Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)).ToList();
        foreach (var d in mappen)
            if (Directory.GetFiles(d!, "*.sldbomtbt").FirstOrDefault() is string f) return f;
        string std = Path.Combine(Path.GetDirectoryName(_sw.GetExecutablePath()) ?? "", "lang", "english", "bom-standard.sldbomtbt");
        return File.Exists(std) ? std : null;
    }

    (DrawingDoc drw, ModelDoc2 doc, double W, double H) NieuweTekening(string tpl)
    {
        var doc = (ModelDoc2)_sw.NewDocument(tpl, 0, 0, 0) ?? throw new InvalidOperationException("SolidWorks could not make a drawing.");
        var drw = (DrawingDoc)doc;
        var pr = (double[])((Sheet)drw.GetCurrentSheet()).GetProperties2();
        return (drw, doc, pr[5], pr[6]);
    }

    static View Aanzicht(DrawingDoc drw, string pad, string naam, double x, double y, double schaal)
    {
        var v = drw.CreateDrawViewFromModelView3(pad, naam, x, y, 0) ?? throw new InvalidOperationException($"SolidWorks could not make the view {naam}.");
        v.UseSheetScale = 0;
        v.ScaleDecimal = schaal;
        return v;
    }

    string OpslaanTekening(ModelDoc2 doc, string bestand)
    {
        string pad = Path.Combine(_map, bestand);
        int e = 0, w = 0;
        doc.ForceRebuild3(false);
        if (!doc.Extension.SaveAs3(pad, (int)swSaveAsVersion_e.swSaveAsCurrentVersion, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, null, ref e, ref w))
            throw new IOException($"SolidWorks could not save {bestand} (error {e}).");
        // a PDF next to it, for printing and handing in
        doc.Extension.SaveAs3(Path.ChangeExtension(pad, ".pdf"), (int)swSaveAsVersion_e.swSaveAsCurrentVersion, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, null, ref e, ref w);
        DrawingPaths.Add(pad);
        _sw.CloseDoc(doc.GetTitle());
        return pad;
    }

    /// <summary>Sheet 2 "Stuklijst" of the assembly drawing: the parts list (BOM) on the title block, as on a workshop drawing:
    /// header at the bottom, item 1 at the bottom, continued in a column left of the title block, an isometric view above that.
    /// Columns: item number, quantity, piece number, description, material, weight, standard, remarks (drawing number).
    /// Sorted on the piece number, so item n is piece Pn. Checked: one row per piece, item n = Pn, every cell filled,
    /// the quantities add up to the components, everything on the sheet. Returns the list and the title block rectangle [m].</summary>
    (BomTableAnnotation? bom, double x0, double x1, double y0, double y1) Stuklijst(DrawingDoc drw, string tpl, Sheet blad1, double W, double H)
    {
        var doc = (ModelDoc2)drw;
        var pr = (double[])blad1.GetProperties2();
        if (!drw.NewSheet3("Stuklijst", (int)pr[0], (int)pr[1], pr[2], pr[3], pr[4] != 0, blad1.GetTemplateName(), W, H, "Default"))
        { Warnings.Add("Assembly drawing: the parts list sheet could not be added."); return (null, 0, 0, 0, 0); }
        drw.ActivateSheet("Stuklijst");
        VulTekeningnummer(drw, $"{_code}-00 blad 2");
        Gewichtdecimaal(doc);                                                    // the parts list shows the weights with the drawing's mass precision
        var vb = Aanzicht(drw, AssemblyPath, "*Isometric", 0.25 * W, 0.85 * H, 0.05);
        vb.SetDisplayMode4(false, (int)swDisplayMode_e.swSHADED_EDGES, true, true, false);
        string cfg = vb.ReferencedConfiguration;
        var bom = vb.InsertBomTable4(true, W, 0, (int)swBOMConfigurationAnchorType_e.swBOMConfigurationAnchor_BottomRight,
                                     (int)swBomType_e.swBomType_TopLevelOnly, cfg, BomSjabloon(tpl) ?? "", false, (int)swNumberingType_e.swNumberingType_Flat, false);
        if (bom is null) { Warnings.Add("Assembly drawing: the parts list could not be inserted."); return (null, 0, 0, 0, 0); }
        var ta = (TableAnnotation)bom;
        ta.SetHeader((int)swTableHeaderPosition_e.swTableHeader_Bottom, 1);
        string Kol(int i) => $"{ta.GetColumnTitle2(i, true)}[{(swTableColumnTypes_e)ta.GetColumnType2(i, false)}{(bom.GetColumnCustomProperty(i) is string p && p.Length > 0 ? ":" + p : "")}]";
        _log($"Parts list (configuration {cfg}), template columns: " + string.Join(" | ", Enumerable.Range(0, ta.ColumnCount).Select(Kol)));
        double breedte = Enumerable.Range(0, ta.ColumnCount).Sum(i => ta.GetColumnWidth(i));

        int Zoek(swTableColumnTypes_e t) => Enumerable.Range(0, ta.ColumnCount).FirstOrDefault(i => ta.GetColumnType2(i, false) == (int)t, -1);
        int Titel(string begin) => Enumerable.Range(0, ta.ColumnCount).FirstOrDefault(i => (ta.GetColumnTitle2(i, true) ?? "").Replace("\n", " ").StartsWith(begin, StringComparison.OrdinalIgnoreCase), -1);
        int item = Zoek(swTableColumnTypes_e.swBomTableColumnType_ItemNumber);
        if (item < 0) { Warnings.Add("Assembly drawing: the parts list template has no item number column."); item = 0; }
        if (Zoek(swTableColumnTypes_e.swBomTableColumnType_Quantity) < 0)
        {
            ta.InsertColumn2((int)swTableItemInsertPosition_e.swTableItemInsertPosition_After, item, "Aantal", (int)swInsertTableColumnWidthStyle_e.swInsertColumn_DefaultWidth);
            ta.SetColumnType2(item + 1, (int)swTableColumnTypes_e.swBomTableColumnType_Quantity, false);
            ta.SetColumnWidth(item + 1, 0.011, 0);
        }
        // the HHS template's "Benaming" column is the part number: that becomes the piece number "Stuknr.", a new "Benaming" shows the Description
        int pn = Zoek(swTableColumnTypes_e.swBomTableColumnType_PartNumber);
        int ben = Titel("Benaming");
        if (pn < 0)
        {
            int na = Zoek(swTableColumnTypes_e.swBomTableColumnType_Quantity);
            ta.InsertColumn2((int)swTableItemInsertPosition_e.swTableItemInsertPosition_After, na, "Stuknr.", (int)swInsertTableColumnWidthStyle_e.swInsertColumn_DefaultWidth);
            pn = na + 1;
            ta.SetColumnType2(pn, (int)swTableColumnTypes_e.swBomTableColumnType_PartNumber, false);
            ta.SetColumnWidth(pn, 0.013, 0);
            if (ben >= pn) ben++;
        }
        else if (pn == ben)
        {
            double wb = ta.GetColumnWidth(pn);
            ta.SetColumnTitle2(pn, "Stuknr.", true);
            ta.InsertColumn2((int)swTableItemInsertPosition_e.swTableItemInsertPosition_After, pn, "Benaming", (int)swInsertTableColumnWidthStyle_e.swInsertColumn_DefaultWidth);
            ben = pn + 1;
            ta.SetColumnWidth(pn, 0.013, 0);
            ta.SetColumnWidth(ben, Math.Max(wb - 0.013, 0.02), 0);
        }
        if (ben < 0)
        {
            ta.InsertColumn2((int)swTableItemInsertPosition_e.swTableItemInsertPosition_After, pn, "Benaming", (int)swInsertTableColumnWidthStyle_e.swInsertColumn_DefaultWidth);
            ben = pn + 1;
        }
        if (bom.GetColumnCustomProperty(ben) != "Description")
        {
            bom.SetColumnCustomProperty(ben, "Description");
            if (bom.GetColumnCustomProperty(ben) != "Description") ta.SetColumnType3(ben, (int)swTableColumnTypes_e.swBomTableColumnType_CustomProperty, false, "Description");
        }
        // keep the width of the title block. Piece IDs ("TC12, TC13"), material, standard and remarks get the width of their longest text
        // (about 0.62 x the text height per character plus the cell margins), the weight a fixed 16 mm; the description gets the rest,
        // so no row wraps (a wrapped row is higher, and then the list no longer fits in two columns)
        double tch = ((TextFormat)ta.GetTextFormat()).CharHeight;
        int Langst(int c) => Enumerable.Range(0, ta.RowCount).Select(r => (ta.get_DisplayedText2(r, c, true) ?? "").Trim())
                                       .Where(t => t != (ta.GetColumnTitle2(c, true) ?? "").Trim()).Select(t => t.Length).DefaultIfEmpty(3).Max();
        double Breed(int c) => Math.Min(Math.Max(0.62 * tch * Langst(c) + 0.004, 0.012), 0.040);
        if (Titel("Gewicht") is int kg and >= 0 && kg != ben) ta.SetColumnWidth(kg, 0.016, 0);
        foreach (int k in new[] { pn, Titel("Materiaal"), Titel("Norm"), Titel("Opmerkingen") }.Where(k => k >= 0 && k != ben).Distinct())
            ta.SetColumnWidth(k, k == Titel("Opmerkingen") ? Math.Max(Breed(k), 0.024) : Breed(k), 0);   // narrower: its header takes 3 lines
        double extra = Enumerable.Range(0, ta.ColumnCount).Sum(i => ta.GetColumnWidth(i)) - breedte;
        ta.SetColumnWidth(ben, Math.Max(ta.GetColumnWidth(ben) - extra, 0.02), 0);
        if (ta.GetColumnWidth(ben) < 0.64 * tch * Langst(ben) + 0.004)
            Warnings.Add($"Parts list: the description column ({ta.GetColumnWidth(ben) * 1000:0.#} mm) may be too narrow for '{Langst(ben)}' characters.");
        _log("Parts list widths [mm]: " + string.Join(" | ", Enumerable.Range(0, ta.ColumnCount).Select(i => $"{ta.GetColumnTitle2(i, true)?.Replace("\n", " ")} {ta.GetColumnWidth(i) * 1000:0.#}")));
        // sort and renumber: the angles in natural label order (BC2 before BC10), then the standard parts. A text sort on the piece IDs
        // would put BC10 before BC2, so the sort runs on a temporary column with the order key ("001" ... "9xx"), deleted afterwards.
        ta.InsertColumn2((int)swTableItemInsertPosition_e.swTableItemInsertPosition_After, ta.ColumnCount - 1, "Volgorde", (int)swInsertTableColumnWidthStyle_e.swInsertColumn_DefaultWidth);
        int vk = ta.ColumnCount - 1;
        bom.SetColumnCustomProperty(vk, "Volgorde");
        if (bom.GetColumnCustomProperty(vk) != "Volgorde") ta.SetColumnType3(vk, (int)swTableColumnTypes_e.swBomTableColumnType_CustomProperty, false, "Volgorde");
        var sd = (BomTableSortData)bom.GetBomTableSortData();
        sd.set_ColumnIndex(0, vk);
        sd.set_Ascending(0, true);
        sd.SortMethod = (int)swBomTableSortMethod_e.swBomTableSortMethod_Literal;
        sd.DoNotChangeItemNumber = false;
        if (!bom.Sort(sd)) Warnings.Add("Assembly drawing: the parts list could not be sorted.");
        if (!ta.DeleteColumn2(vk, true)) Warnings.Add("Assembly drawing: the sort column could not be removed from the parts list.");
        _log("Parts list columns: " + string.Join(" | ", Enumerable.Range(0, ta.ColumnCount).Select(Kol)));

        // rows of 1.9 x the text height (the template's 9 mm does not fit 58 rows on A3)
        int Kop() => Enumerable.Range(0, ta.RowCount).First(r => !int.TryParse((ta.get_DisplayedText2(r, item, true) ?? "").Trim(), out _));
        double ch = ((TextFormat)ta.GetTextFormat()).CharHeight;
        double rh = Math.Max(Math.Round(2.5 * ch * 2000) / 2000, 0.005);          // the template's cell margins need about 2.5 x the text height
        for (int r = 0; r < ta.RowCount; r++) if (r != Kop()) ta.SetRowHeight(r, rh, 0);
        double hh = ta.GetRowHeight(Kop());
        double rhMax = Enumerable.Range(0, ta.RowCount).Where(r => r != Kop()).Max(r => ta.GetRowHeight(r));
        if (rhMax > rh + 0.0005) Warnings.Add($"Parts list: a row is {rhMax * 1000:0.#} mm high instead of {rh * 1000:0.#} mm (text wraps).");
        rh = rhMax;

        // check the rows: item n is Pn, every piece once, all cells filled, the quantities add up to the number of components
        int qty = Zoek(swTableColumnTypes_e.swBomTableColumnType_Quantity);
        int mat = Titel("Materiaal"), gew = Titel("Gewicht");
        var rijen = new List<(int item, string pnr, int n, string oms, string mat, string gew)>();
        for (int r = 0; r < ta.RowCount; r++)
        {
            string Cel(int c) => c < 0 ? "" : (ta.get_DisplayedText2(r, c, true) ?? "").Trim();
            if (!int.TryParse(Cel(item), out int it)) continue;                                   // the header
            rijen.Add((it, Cel(pn), int.TryParse(Cel(qty), out int q) ? q : -1, Cel(ben), Cel(mat), Cel(gew)));
        }
        rijen = rijen.OrderBy(x => x.item).ToList();
        // expected: one row per kind of angle (all its labels), in label order, then H1 bolt, H2 nut, H3 washer, H4.. fillers
        var lijst = _delen.Values.OrderBy(d => _volgorde.IndexOf(d.nr)).Select(d => LabelLijst(d.first.Key))
                          .Concat(Enumerable.Range(1, _volgNr).Select(Stuknummer)).ToList();
        int verwacht = lijst.Count;
        int comps = _sw.GetOpenDocumentByName(AssemblyPath) is AssemblyDoc ad ? ((object[])ad.GetComponents(true)).Length : -1;
        _log($"Parts list: {rijen.Count} rows (pieces {lijst.FirstOrDefault()} .. {lijst.LastOrDefault()}), quantities {rijen.Sum(x => x.n)} (components {comps}), text {ch * 1000:0.##} mm, rows {rh * 1000:0.##} mm");
        foreach (var x in rijen.Take(3).Concat(rijen.Skip(Math.Max(3, rijen.Count - 5))))
            _log($"  {x.item} | {x.n}x | {x.pnr} | {x.oms} | {x.mat} | {x.gew}");
        if (rijen.Count != verwacht) Warnings.Add($"Parts list: {rijen.Count} rows, expected {verwacht} pieces.");
        foreach (var x in rijen)
        {
            string moet = x.item >= 1 && x.item <= lijst.Count ? lijst[x.item - 1] : "?";
            if (x.pnr != moet) { Warnings.Add($"Parts list: item {x.item} is '{x.pnr}', expected '{moet}'."); break; }
            if (x.n <= 0 || x.oms.Length == 0 || x.mat.Length == 0 || !double.TryParse(x.gew.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double g) || g <= 0)
            { Warnings.Add($"Parts list: item {x.item} ({x.pnr}) is incomplete: '{x.n}' '{x.oms}' '{x.mat}' '{x.gew}'."); break; }
        }
        if (rijen.Sum(x => x.n) != comps) Warnings.Add($"Parts list: quantities add up to {rijen.Sum(x => x.n)}, the assembly has {comps} components.");

        // the descriptions left-aligned (the template centres them: names of different length then do not line up); the header stays centred
        string benTitel = ta.GetColumnTitle2(ben, true) ?? "";
        int links0 = 0;
        for (int r = 0; r < ta.RowCount; r++)
        {
            if ((ta.get_Text2(r, ben, true) ?? "") == benTitel) continue;
            ta.set_CellTextHorizontalJustification(r, ben, (int)swTextJustification_e.swTextJustificationLeft);
            links0++;
        }
        _log($"Parts list: {links0} descriptions left-aligned");

        // longer than the space above the title block: one more column left of the title block, from the bottom of the frame up
        var pos = (double[])((Annotation)ta.GetAnnotation()).GetPosition();
        double rand = Math.Max(W - pos[0], 0.005);
        double tw = Enumerable.Range(0, ta.ColumnCount).Sum(i => ta.GetColumnWidth(i));
        int boven = (int)Math.Floor((H - rand - pos[1] - hh) / rh);
        // the column left of the title block may reach up to 30 mm under the frame (the isometric view takes what is left above it)
        int links = (int)Math.Floor((H - rand - 0.030 - rand - hh) / rh);
        _log($"Parts list: anchor {pos[0] * 1000:0.#}, {pos[1] * 1000:0.#} mm, width {tw * 1000:0.#} mm, header {hh * 1000:0.##} mm; {boven} rows above the title block, {links} in the column left of it");
        double isoX0 = rand, isoX1 = pos[0] - tw - 0.005, isoY0 = rand, isoY1 = H - rand;
        if (rijen.Count > boven)
        {
            if (rijen.Count - boven > links) Warnings.Add($"Parts list: {rijen.Count} rows do not fit in two columns ({boven} + {links}).");
            // two parts: items 1..boven stay on the title block, the rest goes in one column left of it. An automatic split makes parts of
            // equal size (a third column once there are more than 2 x boven rows), so split once, between item boven and boven + 1.
            int Rij(int it) => Enumerable.Range(0, ta.RowCount).FirstOrDefault(r => (ta.get_DisplayedText2(r, item, true) ?? "").Trim() == it.ToString(CultureInfo.InvariantCulture), -1);
            int ra = Rij(boven), rb = Rij(boven + 1);
            bool gesplitst = false;
            if (rijen.Count - boven <= links && ra >= 0 && rb >= 0 && Math.Abs(ra - rb) == 1)
                gesplitst = ta.Split((int)swTableSplitDirection_e.swTableSplit_Horizontal, Math.Min(ra, rb)) is not null;
            _log($"Parts list: split between item {boven} (row {ra}) and {boven + 1} (row {rb}): {(gesplitst ? "done" : "automatic split instead")}");
            if (!gesplitst)
                ta.HorizontalAutoSplit(boven, (int)swHorizontalAutoSplitApply_e.swHorizontalAutoSplitApply_ThisTimeOnly,
                                       (int)swHorizontalAutoSplitPlacementOfSplitTable_e.swHorizontalAutoSplitPlacementOfSplitTable_NextToLastSplit);
            var delen = ((object[])bom.BomFeature.GetTableAnnotations()).Cast<TableAnnotation>()
                        .Select(t => { int idx = 0, nn = 0, r0 = 0, r1 = 0; t.GetSplitInformation(ref idx, ref nn, ref r0, ref r1); return (t, idx, r0, r1); })
                        .ToList();
            // the anchored part holds item 1; the others go left of it, nearest items first
            var vast = delen.FirstOrDefault(d => d.t.Anchored);
            if (vast.t is null) vast = delen.OrderByDescending(d => d.idx).First();
            var rest = delen.Where(d => d.t != vast.t).OrderByDescending(d => d.idx).ToList();
            for (int k = 0; k < rest.Count; k++)
            {
                rest[k].t.AnchorType = (int)swBOMConfigurationAnchorType_e.swBOMConfigurationAnchor_BottomRight;
                ((Annotation)rest[k].t.GetAnnotation()).SetPosition2(pos[0] - (k + 1) * tw, rand, 0);
            }
            _log("Parts list split: " + string.Join("; ", delen.Select(d =>
            {
                var p = (double[])((Annotation)d.t.GetAnnotation()).GetPosition();
                return $"part {d.idx} rows {d.r0}..{d.r1}{(d.t == vast.t ? " (on the title block)" : "")} at {p[0] * 1000:0.#}, {p[1] * 1000:0.#} mm";
            })));
            if (pos[0] - (rest.Count + 1) * tw < rand - 1e-4) Warnings.Add($"Parts list: {rest.Count + 1} columns do not fit next to each other on the sheet.");
            int hoogste = rest.Count == 0 ? 0 : rest.Max(d => d.r1 - d.r0 + 1);       // RowCount of a split part is the whole table
            isoY0 = rand + hh + hoogste * rh + 0.008;
        }
        // the isometric view in the free corner, as large as fits
        vb.Position = new[] { (isoX0 + isoX1) / 2, (isoY0 + isoY1) / 2 };
        // the largest standard scale that fits (NEN-EN-ISO 5455 steps and the usual in-between ones)
        foreach (var s in new[] { 1 / 5.0, 1 / 10.0, 1 / 15.0, 1 / 20.0, 1 / 25.0, 1 / 30.0, 1 / 40.0, 1 / 50.0, 1 / 75.0, 1 / 100.0 })
        {
            vb.ScaleDecimal = s;
            var ol = (double[])vb.GetOutline();
            if (ol[2] - ol[0] <= isoX1 - isoX0 && ol[3] - ol[1] <= isoY1 - isoY0) break;
        }
        vb.Position = new[] { (isoX0 + isoX1) / 2, (isoY0 + isoY1) / 2 };
        var io = (double[])vb.GetOutline();
        _log($"Isometric view on the parts list sheet: 1:{1 / vb.ScaleDecimal:0}, {io[0] * 1000:0},{io[1] * 1000:0} .. {io[2] * 1000:0},{io[3] * 1000:0} mm (box {isoX0 * 1000:0},{isoY0 * 1000:0} .. {isoX1 * 1000:0},{isoY1 * 1000:0})");
        if (io[2] - io[0] > isoX1 - isoX0 + 1e-4 || io[3] - io[1] > isoY1 - isoY0 + 1e-4) Warnings.Add("Parts list sheet: the isometric view does not fit in the free corner.");
        doc.ClearSelection2(true);
        return (bom, pos[0] - tw, pos[0], rand, pos[1]);
    }

    /// <summary>Debug: opens an assembly drawing and reports, for the first members, where the balloon pick point lands and what it selects.</summary>
    /// <summary>Debug: the title-block notes of a drawing (raw text, shown text, place, alignment, extent) near "Gewicht".</summary>
    public void ProbeTitel(string drwPad)
    {
        int e = 0, w = 0;
        var doc = (ModelDoc2)_sw.OpenDoc6(drwPad, (int)swDocumentTypes_e.swDocDRAWING, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w)
                  ?? throw new IOException($"cannot open {drwPad} ({e})");
        var drw = (DrawingDoc)doc;
        foreach (string blad in (string[])drw.GetSheetNames())
        {
            drw.ActivateSheet(blad);
            var v = (View)drw.GetFirstView();
            for (var n = (Note)v.GetFirstNote(); n != null; n = (Note)n.GetNext())
            {
                string raw = n.PropertyLinkedText ?? "", txt = n.GetText() ?? "";
                if (!raw.Contains("Gewicht") && txt.Trim() != "gram") continue;
                var p = (double[])n.GetTextPoint2();
                var ext = (double[]?)n.GetExtent();
                _log($"[{blad}] raw '{raw}' shown '{txt}' at {F(p[0] * 1000)},{F(p[1] * 1000)} just {n.GetTextJustification()} " +
                     $"extent {(ext is null ? "-" : string.Join(",", ext.Select(q => F(q * 1000))))}");
            }
        }
        foreach (var naam in new[] { "Gewicht / Weight", "Weight", "Gewicht" })
        {
            var cpm = doc.Extension.get_CustomPropertyManager("");
            cpm.Get6(naam, false, out string val, out string res, out bool _, out bool _);
            _log($"drawing property '{naam}': '{val}' -> '{res}'");
        }
    }

    public void ProbeBalloons(string drwPad)
    {
        int e = 0, w = 0;
        var doc = (ModelDoc2)_sw.OpenDoc6(drwPad, (int)swDocumentTypes_e.swDocDRAWING, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w)
                  ?? throw new IOException($"cannot open {drwPad} ({e})");
        var drw = (DrawingDoc)doc;
        drw.ActivateSheet(((string[])drw.GetSheetNames())[0]);
        View? v = null;
        for (var x = (View)((View)drw.GetFirstView()).GetNextView(); x != null; x = (View)x.GetNextView()) { v ??= x; _log($"view {x.Name} pos {string.Join(",", ((double[])x.Position).Select(p => F(p * 1000)))} outline {string.Join(",", ((double[])x.GetOutline()).Select(p => F(p * 1000)))} scale {x.ScaleDecimal}"); }
        if (v is null) return;
        var mu = (MathUtility)_sw.GetMathUtility();
        var xf = v.ModelToViewTransform;
        var sm = (SelectionMgr)doc.SelectionManager;
        foreach (var b in _m.Members.Take(4))
        {
            var pick = b.Origin + b.AxisX * (b.L / 2) + b.AxisY * b.FlatY.y1;
            var a = (double[])((MathPoint)((MathPoint)mu.CreatePoint(new[] { pick.X * MM, pick.Y * MM, pick.Z * MM })).MultiplyTransform(xf)).ArrayData;
            foreach (var typ in new[] { "EDGE", "FACE", "" })
            {
                doc.ClearSelection2(true);
                bool ok = doc.Extension.SelectByID2("", typ, a[0], a[1], 0, false, 0, null, 0);
                var c = sm.GetSelectedObjectsComponent4(1, -1) as Component2;
                _log($"{b.Mem.A}-{b.Mem.B}: model {F(pick.X)},{F(pick.Y)},{F(pick.Z)} mm -> sheet {F(a[0] * 1000)},{F(a[1] * 1000)} mm; {typ}: {ok}, type {(ok ? sm.GetSelectedObjectType3(1, -1) : -1)}, component {c?.Name2 ?? "-"}");
            }
        }
        doc.ClearSelection2(true);
        var comps = ((object[])v.GetVisibleComponents()).Cast<Component2>().ToList();
        _log($"visible components: {comps.Count}, e.g. {string.Join(" | ", comps.Take(3).Select(c => c.Name2))}");
        foreach (var c in comps.Where(c => c.Name2.Contains("hoek")).Take(3).Concat(comps.Where(c => c.Name2.Contains("Bolt")).Take(1)))
        {
            var rand = LangsteRand(v, c);
            bool sel = rand is not null && v.SelectEntity(rand, false);
            var bo = (BalloonOptions)doc.Extension.CreateBalloonOptions();
            bo.Style = (int)swBalloonStyle_e.swBS_Circular;
            bo.Size = (int)swBalloonFit_e.swBF_2Chars;
            bo.UpperTextContent = (int)swBalloonTextContent_e.swBalloonTextItemNumber;
            var note = sel ? doc.Extension.InsertBOMBalloon2(bo) : null;
            var ann = note?.GetAnnotation() as Annotation;
            _log($"{c.Name2}: edges {((object[])v.GetVisibleEntities2(c, (int)swViewEntityType_e.swViewEntityType_Edge))?.Length ?? 0}, selected {sel}, balloon '{note?.GetText()}' at {(ann is null ? "-" : string.Join(",", ((double[])ann.GetPosition()).Select(p => F(p * 1000))))}");
            doc.ClearSelection2(true);
        }
    }

    /// <summary>The longest edge of a component that the view shows (for a member: one of its long edges).</summary>
    static Entity? LangsteRand(View v, Component2 c)
    {
        Entity? best = null; double lang = -1;
        foreach (var o in (object[]?)v.GetVisibleEntities2(c, (int)swViewEntityType_e.swViewEntityType_Edge) ?? Array.Empty<object>())
        {
            if (o is not Edge ed) continue;
            var cp = (CurveParamData)ed.GetCurveParams3();
            double l = ((Curve)ed.GetCurve()).GetLength3(cp.UMinValue, cp.UMaxValue);
            if (l > lang) { lang = l; best = (Entity)ed; }
        }
        return best;
    }

    static double AfstandTotLijn((double x, double y) p, (double x, double y) a, (double x, double y) b)
    {
        double dx = b.x - a.x, dy = b.y - a.y, l2 = dx * dx + dy * dy;
        double t = l2 < 1e-18 ? 0 : Math.Clamp(((p.x - a.x) * dx + (p.y - a.y) * dy) / l2, 0, 1);
        double ex = a.x + t * dx - p.x, ey = a.y + t * dy - p.y;
        return Math.Sqrt(ex * ex + ey * ey);
    }

    /// <summary>A balloon with the item number on every piece in the front view, the leader on an edge of that piece (checked by selecting it),
    /// the balloon beside the member, clear of the other balloons, the members and the title block. Returns the number of balloons placed.</summary>
    int Ballonnen(ModelDoc2 doc, View v, double W, double H, double rand, (double x0, double x1, double y0, double y1) tb)
    {
        var mu = (MathUtility)_sw.GetMathUtility();
        var xf = v.ModelToViewTransform;
        (double x, double y) Blad(Vec3 p)
        {
            var a = (double[])((MathPoint)((MathPoint)mu.CreatePoint(new[] { p.X * MM, p.Y * MM, p.Z * MM })).MultiplyTransform(xf)).ArrayData;
            return (a[0], a[1]);
        }
        var knoop = _m.Stacks.ToDictionary(s => s.Node, s => s.Centre);
        var lijnen = _m.Members.Where(b => knoop.ContainsKey(b.Start) && knoop.ContainsKey(b.End)).Select(b => (a: Blad(knoop[b.Start]), b: Blad(knoop[b.End]))).ToList();
        var vp = (double[])v.Position;
        // balloon radius on the sheet: 4.5 mm holds 2 characters; the member labels need up to 4 (TC12), measured again after inserting
        int tekens = Math.Clamp(_ballonnen.Select(x => x.nr.Length).DefaultIfEmpty(2).Max(), 2, 5);
        double r = 0.0045 + 0.0013 * (tekens - 2);
        _ballonR = r;
        var geplaatst = new List<(double x, double y)>();
        var zichtbaar = ((object[]?)v.GetVisibleComponents() ?? Array.Empty<object>()).Cast<Component2>().ToList();
        bool Vrij((double x, double y) c, double marge) =>
            c.x > rand + r + 0.002 && c.x < W - rand - r - 0.002 && c.y > rand + r + 0.002 && c.y < H - rand - r - 0.002 &&
            !(c.x > tb.x0 - r - 0.003 && c.x < tb.x1 + r && c.y < tb.y1 + r + 0.030) &&                 // title block and the note above it
            geplaatst.All(g => Math.Sqrt((g.x - c.x) * (g.x - c.x) + (g.y - c.y) * (g.y - c.y)) > 2 * r + 0.0015 * marge) &&
            lijnen.All(l => AfstandTotLijn(c, l.a, l.b) > r + 0.001 * marge);
        int n = 0, mis = 0;
        var ballon = new List<(Note note, string nr, (double x, double y) at)>();
        int aanhechtFout = 0, opMidden = 0;
        foreach (var (nr, comp, pick, dir, L) in _ballonnen)
        {
            var p0 = Blad(pick); var p1 = Blad(pick + dir * 10);
            double dx = p1.x - p0.x, dy = p1.y - p0.y, dl = Math.Sqrt(dx * dx + dy * dy);
            if (dl < 1e-12) { dx = 1; dy = 0; } else { dx /= dl; dy /= dl; }
            // select the longest edge this view shows of this piece (selecting by sheet coordinates only hits the view when SOLIDWORKS is hidden)
            var at = p0;
            var vc = zichtbaar.FirstOrDefault(c => c.Name2 == comp || c.Name2.EndsWith("/" + comp));
            var rnd = vc is null ? null : LangsteRand(v, vc);
            doc.ClearSelection2(true);
            if (rnd is null || !v.SelectEntity(rnd, false))
            { mis++; Warnings.Add($"Assembly drawing: {nr} ({comp}) has no visible edge in the front view for its balloon."); continue; }
            // pick point = the middle of the piece on the sheet: the balloon's leader is attached where the edge was picked
            // (without it SOLIDWORKS takes an end of the edge, at a joint, where many leaders would meet)
            ((SelectionMgr)doc.SelectionManager).SetSelectionPoint2(1, -1, at.x, at.y, 0);
            var bo = (BalloonOptions)doc.Extension.CreateBalloonOptions();
            bo.Style = (int)swBalloonStyle_e.swBS_Circular;
            // the member's own label (BC1, D4 ...), so the assembly can be followed member by member; the parts list row lists it too
            bo.Size = tekens switch { 2 => (int)swBalloonFit_e.swBF_2Chars, 3 => (int)swBalloonFit_e.swBF_3Chars, 4 => (int)swBalloonFit_e.swBF_4Chars, _ => (int)swBalloonFit_e.swBF_5Chars };
            // the balloon shows the component reference: the member label set on each placed member (H1 on the bolt). Custom text showed "?",
            // and text set after inserting went back to the item number at the rebuild.
            bo.UpperTextContent = (int)swBalloonTextContent_e.swBalloonTextComponentReference;
            var note = doc.Extension.InsertBOMBalloon2(bo);
            doc.ClearSelection2(true);
            if (note is null) { mis++; Warnings.Add($"Assembly drawing: the balloon for {nr} could not be inserted."); continue; }
            // sort by the point where SOLIDWORKS really attached the leader (on the selected edge); moving that point would unlink the balloon
            // from its component (it then shows "?")
            var lpt = ((Annotation)note.GetAnnotation()).GetLeaderPointsAtIndex(0) as double[];
            if (lpt is { Length: >= 3 })
            {
                int best = 0; double bd = double.MaxValue;
                for (int q = 0; q < lpt.Length / 3; q++)
                {
                    double dd = Math.Pow(lpt[3 * q] - at.x, 2) + Math.Pow(lpt[3 * q + 1] - at.y, 2);
                    if (dd < bd) { bd = dd; best = q; }
                }
                at = (lpt[3 * best], lpt[3 * best + 1]);
                if (Math.Sqrt(bd) < 0.0015) opMidden++;
            }
            else aanhechtFout++;
            ballon.Add((note, nr, at));
            n++;
        }

        // Layout as on a workshop drawing: the balloons stand in straight columns left and right of the view and in rows above and below it,
        // each on the side nearest to its piece, in the order of the pieces along that side (so leaders do not cross), at a fixed pitch.
        // A side that is full gets a second, staggered row.
        var ol = (double[])v.GetOutline();
        double afst = 0.012, pitch = 2 * r + 0.002, rij2 = Math.Max(0.010, Math.Sqrt(Math.Pow(2 * r + 0.0025, 2) - Math.Pow(r + 0.001, 2)));   // staggered rows: circles 2.5 mm apart
        double bx0 = ol[0], by0 = ol[1], bx1 = ol[2], by1 = ol[3];
        var zijden = new List<(int i, double t)>[4];                               // 0 left, 1 right, 2 bottom, 3 top
        for (int z = 0; z < 4; z++) zijden[z] = new();
        for (int i = 0; i < ballon.Count; i++)
        {
            var a = ballon[i].at;
            var d = new[] { a.x - bx0, bx1 - a.x, a.y - by0, by1 - a.y };
            int z = Array.IndexOf(d, d.Min());
            zijden[z].Add((i, z < 2 ? a.y : a.x));
        }
        // too many for one side: move the pieces nearest to a corner to the neighbouring side with room
        // columns reach 30 mm past the view at top and bottom; rows stay between the columns
        (double lo, double hi) Bereik(int z) => z < 2
            ? (Math.Max(by0 - 0.045, rand + r + 0.002), Math.Min(by1 + 0.045, H - rand - r - 0.002))
            : (bx0 + r, bx1 - r);
        // how far the sheet reaches beyond the view on that side: no room for one row = no balloons there, room for one row = no second row
        double Diepte(int z) => z switch { 0 => bx0 - rand, 1 => W - rand - bx1, 2 => by0 - rand, _ => H - rand - by1 };
        int Rijen(int z) => Diepte(z) >= afst + 2 * r + rij2 + 0.002 ? 2 : Diepte(z) >= afst + 2 * r + 0.002 ? 1 : 0;
        int Cap(int z) { var (lo, hi) = Bereik(z); return Rijen(z) == 0 ? 0 : (int)Math.Floor((hi - lo) / pitch) + 1; }
        int Ruimte(int z) => Rijen(z) * Cap(z);
        for (int ronde = 0; ronde < 4; ronde++)
            for (int z = 0; z < 4; z++)
                while (zijden[z].Count > Ruimte(z))
                {
                    var buren = z < 2 ? new[] { 2, 3 } : new[] { 0, 1 };
                    int doel = buren.OrderBy(q => zijden[q].Count - Ruimte(q)).First();
                    var weg = zijden[z].OrderBy(e => Math.Abs((z < 2 ? (doel == 2 ? by0 : by1) : (doel == 0 ? bx0 : bx1)) - e.t)).First();
                    zijden[z].Remove(weg);
                    var a = ballon[weg.i].at;
                    zijden[doel].Add((weg.i, doel < 2 ? a.y : a.x));
                }
        int dubbel = 0;
        var botsing = new List<string>();
        string Waarom((double x, double y) c) =>
            !(c.x > rand + r + 0.002 && c.x < W - rand - r - 0.002 && c.y > rand + r + 0.002 && c.y < H - rand - r - 0.002) ? "sheet edge" :
            c.x > tb.x0 - r - 0.003 && c.x < tb.x1 + r && c.y < tb.y1 + r + 0.030 ? "title block" :
            !geplaatst.All(g => Math.Sqrt((g.x - c.x) * (g.x - c.x) + (g.y - c.y) * (g.y - c.y)) > 2 * r) ? "other balloon" : "member";
        for (int z = 0; z < 4; z++)
        {
            var lijst = zijden[z].OrderBy(e => e.t).ToList();
            if (lijst.Count == 0) continue;
            var (lo, hi) = Bereik(z);
            bool twee = lijst.Count > Cap(z) && Rijen(z) == 2;
            if (twee) dubbel++;
            double s = twee ? pitch / 2 : pitch;
            // wanted place: opposite the piece; then spread to the pitch, keeping the order, inside lo..hi
            var t = lijst.Select(e => Math.Clamp(e.t, lo, hi)).ToArray();
            for (int k = 1; k < t.Length; k++) t[k] = Math.Max(t[k], t[k - 1] + s);
            if (t[^1] > hi) { t[^1] = hi; for (int k = t.Length - 2; k >= 0; k--) t[k] = Math.Min(t[k], t[k + 1] - s); }
            if (t[0] < lo) { double sh = lo - t[0]; for (int k = 0; k < t.Length; k++) t[k] += sh; }
            for (int k = 0; k < lijst.Count; k++)
            {
                double uit = afst + r + (twee && k % 2 == 1 ? rij2 : 0);
                var plek = z switch
                {
                    0 => (x: bx0 - uit, y: t[k]),
                    1 => (x: bx1 + uit, y: t[k]),
                    2 => (x: t[k], y: by0 - uit),
                    _ => (x: t[k], y: by1 + uit),
                };
                if (!Vrij(plek, 0)) botsing.Add($"{ballon[lijst[k].i].nr} ({Waarom(plek)})");
                var an = (Annotation)ballon[lijst[k].i].note.GetAnnotation();
                an.SetPosition2(plek.x, plek.y, 0);
                geplaatst.Add(plek);
            }
        }
        _log($"Balloons placed: {n}, not placed {mis}; left {zijden[0].Count}, right {zijden[1].Count}, below {zijden[2].Count}, above {zijden[3].Count}" +
             (dubbel > 0 ? $", {dubbel} side(s) with two staggered rows" : "") + $"; leaders on the middle of their piece: {opMidden}/{ballon.Count}; " +
             $"radius {r * 1000:0.#} mm, room beside the view L/R/B/T {Diepte(0) * 1000:0}/{Diepte(1) * 1000:0}/{Diepte(2) * 1000:0}/{Diepte(3) * 1000:0} mm");
        if (botsing.Count > 0)
            Warnings.Add($"Assembly drawing: {botsing.Count} balloon(s) outside the free area or touching: {string.Join(", ", botsing.Take(12))}{(botsing.Count > 12 ? " ..." : "")}.");
        if (aanhechtFout > 0) Warnings.Add($"Assembly drawing: the leader point of {aanhechtFout} balloon(s) could not be read; their order may cross.");
        return n;
    }

    /// <summary>Part drawing, plan view: the distance from the end edge to the centre of hole 1 (= the overhang), as a reference dimension
    /// above the piece. Checked against the plan; a warning when it cannot be made.</summary>
    void GatAfstand(ModelDoc2 doc, View plan, BoltedMember b)
    {
        Edge? gat = null, eind = null; double eindLang = 0;
        foreach (var o in (object[]?)plan.GetVisibleEntities2(null, (int)swViewEntityType_e.swViewEntityType_Edge) ?? Array.Empty<object>())
        {
            if (o is not Edge ed) continue;
            var c = (Curve)ed.GetCurve();
            if (c.IsCircle())
            {
                var cp = (double[])c.CircleParams;
                if (Math.Abs(cp[0]) < 1e-6 && Math.Abs(cp[1]) < 1e-6 && (gat is null || Math.Abs(cp[6] - (_m.Bolt.D + 0.5) / 2 * MM) < 1e-7)) gat = ed;
            }
            else if (c.IsLine())
            {
                var s = (double[])((Vertex)ed.GetStartVertex())?.GetPoint() ?? new double[3];
                var t = (double[])((Vertex)ed.GetEndVertex())?.GetPoint() ?? new double[3];
                double l = Math.Sqrt(Math.Pow(t[1] - s[1], 2) + Math.Pow(t[2] - s[2], 2));
                if (Math.Abs(s[0] / MM + b.Overhang) < 1e-4 && Math.Abs(t[0] / MM + b.Overhang) < 1e-4 && l > eindLang) { eind = ed; eindLang = l; }
            }
        }
        string nr = b.Mem.A + "-" + b.Mem.B;
        if (gat is null || eind is null) { Warnings.Add($"Drawing of {nr}: hole 1 or the end edge is not visible in the plan view; no hole distance."); return; }
        var mu = (MathUtility)_sw.GetMathUtility();
        var p = (double[])((MathPoint)((MathPoint)mu.CreatePoint(new[] { -b.Overhang / 2 * MM, (b.FlatY.y1 + 8) * MM, b.T * MM })).MultiplyTransform(plan.ModelToViewTransform)).ArrayData;
        doc.ClearSelection2(true);
        plan.SelectEntity(eind, false);
        plan.SelectEntity(gat, true);
        var dd = doc.AddDimension2(p[0], p[1], 0) as DisplayDimension;
        doc.ClearSelection2(true);
        double v = dd is null ? double.NaN : ((Dimension)dd.GetDimension2(0)).SystemValue / MM;
        if (dd is null || Math.Abs(v - b.Overhang) > 0.01) Warnings.Add($"Drawing of {nr}: the hole distance reads {F(v)} mm, expected {F(b.Overhang)} mm.");
    }

    void Tekeningen(string tpl)
    {
        // ---- assembly drawing. Sheet 1: the front view (the truss plane) as large as fits, a balloon with the item number on every piece.
        //      Sheet 2 "Stuklijst": the parts list on the title block and an isometric view.
        _log("Assembly drawing ...");
        {
            var (drw, doc, W, H) = NieuweTekening(tpl);
            var blad1 = (Sheet)drw.GetCurrentSheet();
            VulTekeningnummer(drw, $"{_code}-00 blad 1");
            var xs = _m.Stacks.Select(s => s.Centre.X).ToList();
            var ys = _m.Stacks.Select(s => s.Centre.Y).ToList();
            double ex = (xs.Max() - xs.Min() + 40) * MM, ey = (ys.Max() - ys.Min() + 40) * MM;
            var (bom, tx0, tx1, ty0, ty1) = Stuklijst(drw, tpl, blad1, W, H);
            drw.ActivateSheet(blad1.GetName());
            double rand = bom is null ? 0.01 : W - tx1;
            if (bom is null) { tx0 = 0.55 * W; tx1 = W - rand; ty0 = rand; ty1 = 0.29 * H; }
            // left of the title block, or above it: the larger scale wins; room for the balloons around the view
            const double m = 0.032;                                               // balloon columns: 12 mm out + radius + a possible second row
            var gebieden = new[] { (x0: rand + m, x1: tx0 - m, y0: rand + m, y1: H - rand - m), (x0: rand + m, x1: W - rand - m, y0: ty1 + m, y1: H - rand - m) };
            var g = gebieden.OrderByDescending(a => Schaal(ex, ey, a.x1 - a.x0, a.y1 - a.y0)).First();
            double sc = Schaal(ex, ey, g.x1 - g.x0, g.y1 - g.y0);
            var v = Aanzicht(drw, AssemblyPath, "*Front", (g.x0 + g.x1) / 2, (g.y0 + g.y1) / 2, sc);
            _log($"Front view 1:{1 / sc:0} in {(g == gebieden[0] ? "the space left of" : "the space above")} the title block");
            if (bom is not null) v.SetKeepLinkedToBOM(true, bom.BomFeature.Name);
            int geplaatst = Ballonnen(doc, v, W, H, rand, (tx0, tx1, ty0, ty1));
            // every balloon must show an item number of the list ("*" = a part that is not in the list, "?" = no longer attached), each piece once;
            // after a rebuild, so the check sees what the PDF will show
            doc.ForceRebuild3(false);
            // every balloon shows a member label (or H1 for the bolt), each label once, and all expected labels are there
            var teksten = new List<string>();
            for (var n = (Note)v.GetFirstNote(); n is not null; n = (Note)n.GetNext())
                if (n.IsBomBalloon()) teksten.Add((n.GetText() ?? "").Trim());
            _log($"Balloon texts (first 6): {string.Join(" | ", teksten.Take(6))}");
            var moet = _ballonnen.Select(x => x.nr).ToHashSet();
            int vreemd = teksten.Count(t => !moet.Contains(t));
            int uniek = teksten.Where(moet.Contains).Distinct().Count();
            var ontbreekt = moet.Except(teksten).OrderBy(x => x, Natuurlijk).ToList();
            _log($"Balloons: {teksten.Count}, distinct labels {uniek}, other text {vreemd} (expected {_ballonnen.Count}: one per member and the bolt)");
            if (vreemd > 0 || uniek != _ballonnen.Count || teksten.Count != uniek)
                Warnings.Add($"Assembly drawing: {teksten.Count} balloons, {uniek} distinct labels, {vreemd} with other text, expected {_ballonnen.Count}" +
                             (ontbreekt.Count > 0 ? $"; missing {string.Join(", ", ontbreekt.Take(8))}." : "."));
            // what is hidden under the bolt head: nut, washers and fillers, by piece ID
            string bout = Stuknummer(1), moer = Stuknummer(2), ring = Stuknummer(3);
            string vul = _vulPaden.Count == 0 ? $"vulringen {ring}" : "vulringen " + string.Join(", ", Enumerable.Range(4, _vulPaden.Count).Select(Stuknummer)) + $" en {ring}";
            doc.ClearSelection2(true);                                               // nothing selected: a note without a leader
            var noot = doc.InsertNote($"Per knoop ({_m.Stacks.Count}x): bout {bout}, moer {moer},\n" +
                                      $"ring {ring} onder de kop en onder de moer;\n" +
                                      $"{vul} waar de lagen niet aansluiten.\n" +
                                      $"Alles gebout, M{_m.Bolt.D} {_m.Bolt.Grade}. Tekeningnr. stuk = {_code}-stuknr. (bv. {_code}-{_volgorde.FirstOrDefault() ?? "BC1"}).");
            noot?.SetTextPoint(tx0 + 0.003, ty1 + 0.026, 0);                        // in the strip above the title block, kept free of balloons
            // the note's real rectangle (after a rebuild) must keep clear of every balloon and of the sheet edge
            doc.ForceRebuild3(false);
            if (noot?.GetExtent() is double[] { Length: >= 6 } nx && nx[3] - nx[0] > 0.001)
            {
                double br = _ballonR;
                var raak = new List<string>();
                for (var bn = (Note)v.GetFirstNote(); bn is not null; bn = (Note)bn.GetNext())
                {
                    if (!bn.IsBomBalloon()) continue;
                    var bp = (double[])((Annotation)bn.GetAnnotation()).GetPosition();
                    if (bp[0] > nx[0] - br - 0.001 && bp[0] < nx[3] + br + 0.001 && bp[1] > nx[1] - br - 0.001 && bp[1] < nx[4] + br + 0.001)
                        raak.Add((bn.GetText() ?? "").Trim());
                }
                _log($"Note: {nx[0] * 1000:0}..{nx[3] * 1000:0} x {nx[1] * 1000:0}..{nx[4] * 1000:0} mm, balloons touching it: {raak.Count}");
                if (raak.Count > 0) Warnings.Add($"Assembly drawing: the note above the title block touches balloon(s) {string.Join(", ", raak)}.");
                if (nx[3] > W - rand || nx[4] > H - rand) Warnings.Add("Assembly drawing: the note above the title block runs past the frame.");
            }
            else _log("Note: its size could not be read");
            Eigenschappen(doc, ("Titel", _t.Title), ("Title", _t.Title), ("Tekeningnummer", $"{_code}-00"), ("Omschrijving", "Samenstelling / Assembly"));
            OpslaanTekening(doc, $"{_naam}.SLDDRW");
        }
        if (!PartDrawings) return;
        // ---- one drawing per angle: plan view with the holes (front), elevation with the standing leg and notches, end view
        int i = 0;
        foreach (var (key, (pad, nr, b, count)) in _delen.OrderBy(kv => kv.Value.nr, Natuurlijk))
        {
            _log($"Drawing {nr} ({++i}/{_delen.Count}) ...");
            // the piece is a configuration: make it the active one so the views show it
            int oe = 0, ow = 0;
            var pd = (ModelDoc2)_sw.OpenDoc6(pad, (int)swDocumentTypes_e.swDocPART, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, nr, ref oe, ref ow);
            pd?.ShowConfiguration2(nr);
            var (drw, doc, W, H) = NieuweTekening(tpl);
            // left half of the sheet, above the title block: plan view (holes), elevation (standing leg, notches), flat pattern
            double sc = Schaal(b.Cut * MM, b.H * MM * 9, 0.50 * W, 0.50 * H);
            double xm = 0.30 * W;
            var plan = Aanzicht(drw, pad, "*Front", xm, 0.80 * H, sc);
            plan.ReferencedConfiguration = nr;
            doc.ClearSelection2(true);
            doc.Extension.SelectByID2(plan.Name, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
            drw.CreateUnfoldedViewAt3(xm, 0.62 * H, 0, false);                                           // elevation: standing leg and notches
            doc.ClearSelection2(true);
            doc.Extension.SelectByID2(plan.Name, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
            drw.CreateUnfoldedViewAt3(xm + (b.Cut / 2 + 25) * MM * sc, 0.80 * H, 0, false);              // end view: the L
            doc.ClearSelection2(true);
            // the dimensions marked for drawing (length, hole spacing and diameter, notch lengths, legs), once, before the flat pattern
            drw.InsertModelAnnotations3((int)swImportModelItemsSource_e.swImportModelItemsFromEntireModel,
                                        (int)swInsertAnnotation_e.swInsertDimensionsMarkedForDrawing, true, true, false, false);
            GatAfstand(doc, plan, b);
            // the unfolded strip as it is cut from the sheet, lengthwise like the other views
            var flat = drw.CreateFlatPatternViewFromModelView3(pad, nr, xm, 0.44 * H, 0, false, false);
            if (flat is not null)
            {
                flat.UseSheetScale = 0; flat.ScaleDecimal = sc;
                var ol = (double[])flat.GetOutline();
                if (ol[3] - ol[1] > ol[2] - ol[0]) flat.Angle = Math.PI / 2;
                flat.Position = new[] { xm, 0.44 * H };
            }
            else Warnings.Add($"{nr}: no flat pattern view.");
            var iso = Aanzicht(drw, pad, "*Isometric", 0.84 * W, 0.76 * H, Math.Max(sc / 2, 0.2));
            iso.ReferencedConfiguration = nr;
            iso.SetDisplayMode4(false, (int)swDisplayMode_e.swSHADED_EDGES, true, true, false);
            string notes = $"{LabelLijst(key)}: {b.Profile}, length {F(b.Cut)} mm, {count}x\n" +
                           $"2 holes {F(_m.Bolt.D + 0.5)} mm, {F(b.L)} mm apart, {F(b.Overhang)} mm from the ends\n" +
                           (b.HasLeg ? $"standing leg notched {F(b.CopeStart)} / {F(b.CopeEnd)} mm from the ends\n" : "") +
                           $"members: {string.Join(", ", _m.Members.Where(x => x.Key == key).OrderBy(Label, Natuurlijk).Select(x => $"{Label(x)} ({x.Mem.A}-{x.Mem.B})"))}";
            doc.InsertNote(notes)?.SetTextPoint(0.03 * W, 0.20 * H, 0);
            Eigenschappen(doc, ("Titel", $"{b.Profile} L={F(b.Cut)}"), ("Title", $"{b.Profile} L={F(b.Cut)}"), ("Tekeningnummer", $"{_code}-{nr}"),
                          ("Aantal", count.ToString(CultureInfo.InvariantCulture)));
            VulTekeningnummer(drw, $"{_code}-{nr}");
            OpslaanTekening(doc, $"{_naam} {nr}.SLDDRW");
        }
    }
}
