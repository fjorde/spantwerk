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
    readonly Dictionary<double, string> _vulPaden = new();

    public static bool Available => Type.GetTypeFromProgID("SldWorks.Application") is not null;

    public static SldWorks Connect() =>
        (SldWorks)(Activator.CreateInstance(Type.GetTypeFromProgID("SldWorks.Application") ?? throw new InvalidOperationException("SolidWorks is not installed on this computer."))
                   ?? throw new InvalidOperationException("SolidWorks could not be started."));

    public SolidWorksBuilder(SldWorks sw, Truss t, BoltedModel m, string folder, string name, Action<string>? log = null)
    {
        _sw = sw; _t = t; _m = m; _map = folder; _naam = Bestandsnaam(name); _log = log ?? (_ => { });
    }

    static string Bestandsnaam(string s)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return string.IsNullOrWhiteSpace(s) ? "Spant" : s.Trim();
    }

    static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ run
    public void Build(bool drawings = true)
    {
        Directory.CreateDirectory(_map);
        string tplPart = _sw.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
        string tplAsm = _sw.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplateAssembly);
        if (!File.Exists(tplPart) || !File.Exists(tplAsm)) throw new InvalidOperationException("SolidWorks has no default part or assembly template (Tools > Options > Default Templates).");
        bool dims = _sw.GetUserPreferenceToggle((int)swUserPreferenceToggle_e.swInputDimValOnCreate);
        _sw.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swInputDimValOnCreate, false);
        try
        {
            Hardware(tplPart);
            // piece numbers P01.. from long to short; one sheet metal part per profile with a configuration per piece
            int i = 0;
            var stukken = _m.Members.GroupBy(x => x.Key).OrderByDescending(g => g.First().Cut)
                            .Select(g => (cfg: $"P{++i:00}", b: g.First(), count: g.Count())).ToList();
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
            var zelfde = _m.Members.Where(x => x.Profile == b.Profile).GroupBy(x => x.Key).Select((g, j) => ($"P{j + 1:00}", g.First(), g.Count())).ToList();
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
        int e1 = 0, w1 = 0;
        doc.ForceRebuild3(false);
        if (!doc.Extension.SaveAs3(pad, (int)swSaveAsVersion_e.swSaveAsCurrentVersion, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, null, ref e1, ref w1))
            throw new IOException(Tag($"the part could not be saved (error {e1})."));
        string xlsx = Path.Combine(_map, $"{_naam} {Bestand(b.Profile)} design table.xlsx");
        var kop = new List<string> { "Length@BaseFlange", "Spacing@SketchHoles" };
        if (b.HasLeg) kop.AddRange(new[] { "W1@SketchNotch1", "$STATE@Notch 1", "X2@SketchNotch2", "W2@SketchNotch2", "$STATE@Notch 2" });
        kop.AddRange(new[] { "$PARTNUMBER", "$PRP@Description", "$PRP@Omschrijving", "$PRP@Onderdeelnummer / Part No.", "$PRP@Length", "$PRP@Members", "$PRP@Quantity" });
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
            v.AddRange(new object[] { cfg, oms, oms, cfg, F(p.Cut), string.Join(", ", _m.Members.Where(x => x.Key == p.Key).Select(x => $"{x.Mem.A}-{x.Mem.B}")), count.ToString(CultureInfo.InvariantCulture) });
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
    static void VulTekeningnummer(DrawingDoc drw, string nummer)
    {
        var blad = (View)drw.GetFirstView();
        for (var n = (Note)blad.GetFirstNote(); n is not null; n = (Note)n.GetNext())
            if ((n.GetText() ?? "").Replace(" ", "").Equals("[tekeningnr]", StringComparison.OrdinalIgnoreCase)) n.SetText(nummer);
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
    void Hardware(string tpl)
    {
        var B = _m.Bolt;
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
            _boutPad = Opslaan(doc, $"{_naam} Bolt M{B.D}x{F(B.Length)}.SLDPRT");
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
            _moerPad = Opslaan(doc, $"{_naam} Nut M{B.D}.SLDPRT");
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
        return Opslaan(doc, iso ? $"{_naam} Washer {B.D}.SLDPRT" : $"{_naam} Filler {F(h)}.SLDPRT");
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
            lagen.Add((st, bolt, rb, ro, mo, vul));
        }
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

    void Tekeningen(string tpl)
    {
        // ---- assembly drawing: front view (the truss plane), isometric view, parts list and balloons
        _log("Assembly drawing ...");
        {
            var (drw, doc, W, H) = NieuweTekening(tpl);
            var xs = _m.Stacks.Select(s => s.Centre.X).ToList();
            var ys = _m.Stacks.Select(s => s.Centre.Y).ToList();
            double bw = (xs.Max() - xs.Min() + 60) * MM, bh = (ys.Max() - ys.Min() + 60) * MM;
            double sc = Schaal(bw, bh, 0.58 * W, 0.62 * H);
            var v = Aanzicht(drw, AssemblyPath, "*Front", 0.33 * W, 0.58 * H, sc);
            var iso = Aanzicht(drw, AssemblyPath, "*Isometric", 0.80 * W, 0.80 * H, sc / 2);
            iso.SetDisplayMode4(false, (int)swDisplayMode_e.swSHADED_EDGES, true, true, false);
            string? bt = BomSjabloon(tpl);
            var bom = v.InsertBomTable4(true, 0.98 * W, 0.98 * H, (int)swBOMConfigurationAnchorType_e.swBOMConfigurationAnchor_TopRight,
                                        (int)swBomType_e.swBomType_TopLevelOnly, "", bt ?? "", false, (int)swNumberingType_e.swNumberingType_Flat, false);
            if (bom is null) Warnings.Add("The parts list could not be inserted.");
            else
            {
                var ta = (TableAnnotation)bom;
                var kol = Enumerable.Range(0, ta.ColumnCount).Select(i => $"{ta.GetColumnTitle2(i, true)}={bom.GetColumnCustomProperty(i)}");
                _log("Parts list columns: " + string.Join(" | ", kol));
            }
            doc.ClearSelection2(true);
            doc.Extension.SelectByID2(v.Name, "DRAWINGVIEW", 0, 0, 0, false, 0, null, 0);
            var opt = drw.CreateAutoBalloonOptions();
            opt.Layout = (int)swBalloonLayoutType_e.swDetailingBalloonLayout_Square;
            opt.IgnoreMultiple = true;
            opt.ItemNumberStart = 1;
            drw.AutoBalloon5(opt);
            doc.ClearSelection2(true);
            Eigenschappen(doc, ("Titel", _t.Title), ("Title", _t.Title), ("Tekeningnummer", _naam), ("Omschrijving", "Assembly"));
            OpslaanTekening(doc, $"{_naam}.SLDDRW");
        }
        // ---- one drawing per angle: plan view with the holes (front), elevation with the standing leg and notches, end view
        int i = 0;
        foreach (var (key, (pad, nr, b, count)) in _delen.OrderBy(kv => kv.Value.nr))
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
            string notes = $"{nr}: {b.Profile}, length {F(b.Cut)} mm, {count}x\n" +
                           $"2 holes {F(_m.Bolt.D + 0.5)} mm, {F(b.L)} mm apart, {F(b.Overhang)} mm from the ends\n" +
                           (b.HasLeg ? $"standing leg notched {F(b.CopeStart)} / {F(b.CopeEnd)} mm from the ends\n" : "") +
                           $"members: {string.Join(", ", _m.Members.Where(x => x.Key == key).Select(x => $"{x.Mem.A}-{x.Mem.B}"))}";
            doc.InsertNote(notes)?.SetTextPoint(0.03 * W, 0.20 * H, 0);
            Eigenschappen(doc, ("Titel", $"{b.Profile} L={F(b.Cut)}"), ("Title", $"{b.Profile} L={F(b.Cut)}"), ("Tekeningnummer", $"{_naam} {nr}"),
                          ("Aantal", count.ToString(CultureInfo.InvariantCulture)));
            VulTekeningnummer(drw, $"{_naam} {nr}");
            OpslaanTekening(doc, $"{_naam} {nr}.SLDDRW");
        }
    }
}
