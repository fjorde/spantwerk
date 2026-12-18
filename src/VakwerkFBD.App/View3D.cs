using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>3D view with HelixToolkit (WPF 3D, drawn by the graphics card / Direct3D).
/// Members with a profile are drawn in their real shape (tube, box, U, L, strip, 2L, 2U) at true size;
/// the test rig (pallet, base plates, bolts, keep-clear volume, load shape) is shown around the model.
/// A 2D model is shown in the x-z plane (z = up). Parts with the same colour are merged into one mesh (fast).</summary>
public partial class View3D
{
    public HelixViewport3D Viewport { get; }
    /// <summary>Viewport with the legend on top: put this in the window.</summary>
    public Grid Root { get; } = new();
    public bool ToonProfielen { get; set; } = true;
    public bool ShowEnvironment { get; set; } = true;
    public bool ShowDeformed { get; set; }
    public double DeformScale { get; set; }
    public double DeformPhase { get; set; } = 1.0;
    public ColorMode ColorBy { get; set; } = ColorMode.Utilisation;
    public Backdrop Backdrop { get; set; } = Backdrop.Workshop;
    public DesignResult? Design { get; set; }
    public Materiaal? StandaardMateriaal { get; set; }
    /// <summary>Draw the joints: gusset plate, bolts with cheese head, washers and nuts at every member end.</summary>
    public bool ShowJoints { get; set; } = true;
    /// <summary>Bolt size, number of bolts per member end, end distance and gusset thickness used for the joints.</summary>
    public ConnectionSettings Joints { get; set; } = new();
    readonly ModelVisual3D _model = new();
    readonly Border _legend = new()
    {
        // bottom left, next to the axis cross (the view cube is bottom right)
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(88, 12, 12, 12),
        Background = Kleuren.B("#ffffff", 0.93), BorderBrush = Kleuren.B("#d9dee5"), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 8), IsHitTestVisible = false,
    };
    bool _eersteKeer = true;

    public View3D()
    {
        Viewport = new HelixViewport3D
        {
            ShowCoordinateSystem = true,
            ShowViewCube = true,
            ZoomExtentsWhenLoaded = true,
            IsHeadLightEnabled = true,
            Background = Kleuren.Achtergrond,
            // zoom and rotate around the point under the mouse (as in CAD), so a joint can be inspected up close
            ZoomAroundMouseDownPoint = true,
            RotateAroundMouseDownPoint = true,
            // left button = select / draw / drag (handled here); right = rotate, middle or Shift+right = pan, wheel = zoom
            RotateGesture = new MouseGesture(MouseAction.RightClick),
            RotateGesture2 = null,
            PanGesture = new MouseGesture(MouseAction.MiddleClick),
            PanGesture2 = new MouseGesture(MouseAction.RightClick, ModifierKeys.Shift),
            ChangeLookAtGesture = new MouseGesture(MouseAction.RightDoubleClick),
            ViewCubeHeight = 90,
            ViewCubeWidth = 90,
            CoordinateSystemHeight = 70,
            CoordinateSystemWidth = 70,
        };
        Viewport.Children.Add(Lichten());
        Viewport.Children.Add(_vloer);
        Viewport.Children.Add(_model);
        Viewport.Children.Add(_overlay);
        Root.Children.Add(Viewport);
        Root.Children.Add(_teken2D);
        Root.Children.Add(_legend);
        Root.Children.Add(Werkbalk());
        KoppelMuis();
    }

    /// <summary>Soft studio lighting: ambient plus a key light from the front-top, a fill light from the back and a
    /// head light that follows the camera, so every side stays readable while rotating.</summary>
    ModelVisual3D Lichten()
    {
        var g = new Model3DGroup();
        g.Children.Add(new AmbientLight(K("#5a5f66")));
        g.Children.Add(new DirectionalLight(K("#b8b8b8"), new Vector3D(-0.6, 0.8, -1.4)));
        g.Children.Add(new DirectionalLight(K("#5c5c5c"), new Vector3D(0.8, -0.6, -0.4)));
        Viewport.IsHeadLightEnabled = true;
        return new ModelVisual3D { Content = g };
    }

    static Color K(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    /// <summary>Local axes of a member (as in the STEP export): e along the member, p1 = profile height h, p2 = width b.</summary>
    static (Vector3D p1, Vector3D p2) Frame(Vector3D e, int dim)
    {
        Vector3D p2;
        if (dim == 2) p2 = new Vector3D(0, 1, 0);
        else
        {
            var r = Math.Abs(e.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
            p2 = Vector3D.CrossProduct(e, r);
            p2.Normalize();
        }
        var p1 = Vector3D.CrossProduct(p2, e);
        p1.Normalize();
        return (p1, p2);
    }

    /// <summary>Plates (u0, u1, w0, w1) in mm that make up a sheet profile; u along h, w along b, centred on 0.</summary>
    internal static List<(double u0, double u1, double w0, double w1)> Platen(Profiel p)
    {
        double h = p.H, b = p.B, t = p.T, g = Profielen.GapBackToBack;
        var uit = new List<(double, double, double, double)>();
        switch (p.Vorm)
        {
            case "koker":
                uit.Add((-h / 2, -h / 2 + t, -b / 2, b / 2));
                uit.Add((h / 2 - t, h / 2, -b / 2, b / 2));
                uit.Add((-h / 2 + t, h / 2 - t, -b / 2, -b / 2 + t));
                uit.Add((-h / 2 + t, h / 2 - t, b / 2 - t, b / 2));
                break;
            case "U":
            {
                double cx = b / 2, cy = h / 2;
                foreach (var (x0, x1, y0, y1) in new[] { (0.0, t, 0.0, h), (t, b, 0.0, t), (t, b, h - t, h) })
                    uit.Add((y0 - cy, y1 - cy, x0 - cx, x1 - cx));
                break;
            }
            case "hoek":
            {
                double c = h / 2;
                foreach (var (x0, x1, y0, y1) in new[] { (0.0, h, 0.0, t), (0.0, t, t, h) })
                    uit.Add((y0 - c, y1 - c, x0 - c, x1 - c));
                break;
            }
            case "strip":
                uit.Add((-h / 2, h / 2, -t / 2, t / 2));
                break;
            case "2L":
            {
                double a = h, c = a / 2;
                // vertical legs back to back (in w), horizontal legs outward at the bottom
                uit.Add((-c, c, -g / 2 - t, -g / 2));
                uit.Add((-c, -c + t, -g / 2 - a, -g / 2 - t));
                uit.Add((-c, c, g / 2, g / 2 + t));
                uit.Add((-c, -c + t, g / 2 + t, g / 2 + a));
                break;
            }
            case "2U":
            {
                double bf = (b - g) / 2, c = h / 2;
                uit.Add((-c, c, -g / 2 - t, -g / 2));
                uit.Add((-c, -c + t, -g / 2 - bf, -g / 2 - t));
                uit.Add((c - t, c, -g / 2 - bf, -g / 2 - t));
                uit.Add((-c, c, g / 2, g / 2 + t));
                uit.Add((-c, -c + t, g / 2 + t, g / 2 + bf));
                uit.Add((c - t, c, g / 2 + t, g / 2 + bf));
                break;
            }
        }
        return uit;
    }

    static void Blok(MeshBuilder mb, Point3D a, Vector3D e, Vector3D p1, Vector3D p2, double L, double u0, double u1, double w0, double w1)
    {
        Point3D Q(double u, double w, double z) => a + p1 * u + p2 * w + e * z;
        var c = new[]
        {
            Q(u0, w0, 0), Q(u1, w0, 0), Q(u1, w1, 0), Q(u0, w1, 0),
            Q(u0, w0, L), Q(u1, w0, L), Q(u1, w1, L), Q(u0, w1, L),
        };
        mb.AddQuad(c[0], c[3], c[2], c[1]);
        mb.AddQuad(c[4], c[5], c[6], c[7]);
        mb.AddQuad(c[0], c[1], c[5], c[4]);
        mb.AddQuad(c[1], c[2], c[6], c[5]);
        mb.AddQuad(c[2], c[3], c[7], c[6]);
        mb.AddQuad(c[3], c[0], c[4], c[7]);
    }

    static void Doos(MeshBuilder mb, double x0, double x1, double y0, double y1, double z0, double z1) =>
        mb.AddBox(new Point3D((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), Math.Abs(x1 - x0), Math.Abs(y1 - y0), Math.Abs(z1 - z0));

    Brush Achtergrond() => Backdrop switch
    {
        Backdrop.Sky or Backdrop.Quay => new LinearGradientBrush(K("#7fb5e8"), K("#eef6ff"), 90),
        Backdrop.Greenhouse => new LinearGradientBrush(K("#cfe6fb"), K("#eef8f0"), 90),
        Backdrop.Workshop => new LinearGradientBrush(K("#f4f1ec"), K("#dcd5ca"), 90),
        Backdrop.Blueprint => new SolidColorBrush(K("#0d3b66")),
        _ => new LinearGradientBrush(K("#fbfcfe"), K("#e3e9f1"), 90),
    };

    public void Toon(Truss t, TrussResult? r, bool zoom = false)
    {
        Viewport.Background = Achtergrond();
        var groep = new Model3DGroup();
        var doorzichtig = new Model3DGroup();
        double size = t.ModelSize();
        // member radius without a profile: visible at any size, thin enough to keep the joints readable
        double d = Math.Clamp(size * 0.0045, 0.004, 0.009);
        _t = t;
        _straal = d;
        var bouwers = new Dictionary<Color, MeshBuilder>();
        MeshBuilder Bouwer(Color c)
        {
            if (!bouwers.TryGetValue(c, out var mb)) { mb = new MeshBuilder(false, false); bouwers[c] = mb; }
            return mb;
        }
        // deformation
        double factor = 0;
        if (ShowDeformed && r?.Displacements is { Count: > 0 } disp)
        {
            double max = disp.Values.Max(v => v.Length);
            factor = max < 1e-15 ? 0 : (DeformScale > 0 ? DeformScale : 0.06 * size / max) * DeformPhase;
        }
        Point3D Pt(string n)
        {
            var p = t.P(n);
            if (factor > 0 && r?.Displacements is { } u && u.TryGetValue(n, out var dv)) p += dv * factor;
            return t.Dim == 3 ? new Point3D(p.X, p.Y, p.Z) : new Point3D(p.X, 0, p.Y);
        }
        Point3D P0(string n) { var p = t.P(n); return t.Dim == 3 ? new Point3D(p.X, p.Y, p.Z) : new Point3D(p.X, 0, p.Y); }
        _pt = Pt;

        double fmax = Math.Max(r?.MaxAbsForce ?? 1, 1e-9);
        var fallback = StandaardMateriaal ?? Materialen.Alle[0];
        foreach (var m in t.Members)
        {
            var prof = t.Profiles.TryGetValue(m, out var pn) ? Profielen.Zoek(pn) : null;
            Color c = Backdrop == Backdrop.Blueprint ? K("#e8f1ff") : K("#56708c");
            double? N = r is not null && r.Forces.TryGetValue(m, out var nn) ? nn : null;
            switch (ColorBy)
            {
                case ColorMode.Force when N is double f: c = Kleuren.Sample(Kleuren.ForceScale, f / fmax); break;
                case ColorMode.Utilisation:
                    var ev = Design?.Members.FirstOrDefault(x => x.Member == m);
                    if (ev is not null && ev.HasProfile) c = Kleuren.Sample(Kleuren.UtilScale, ev.Util);
                    else if (N is double f2) c = Kleuren.Sample(Kleuren.UtilScale, Math.Abs(f2) / fmax);
                    break;
                case ColorMode.Material: c = prof is null ? K("#8a96a3") : Kleuren.MetalColor(DesignCheck.MaterialOf(prof, fallback)); break;
            }
            var a = Pt(m.A);
            var b = Pt(m.B);
            if (factor > 0) Bouwer(K("#b0b8c2")).AddCylinder(P0(m.A), P0(m.B), d * 0.35, 6);
            var p = ToonProfielen ? prof : null;
            if (p is null)
            {
                Bouwer(c).AddCylinder(a, b, d, 14);
                continue;
            }
            var v = b - a;
            double L = v.Length;
            if (L < 1e-9) continue;
            var e = v / L;
            var (p1, p2) = Frame(e, t.Dim);
            var mb = Bouwer(c);
            if (p.Vorm == "buis")
                mb.AddPipe(a, b, Math.Max(p.H - 2 * p.T, 0) / 1000.0, p.H / 1000.0, 20);
            else
                foreach (var (u0, u1, w0, w1) in Platen(p))
                    Blok(mb, a, e, p1, p2, L, u0 / 1000.0, u1 / 1000.0, w0 / 1000.0, w1 / 1000.0);
        }
        bool profielen = ToonProfielen && t.Profiles.Count > 0;
        if (profielen && ShowJoints) Verbindingen(t, Pt, Bouwer, fallback);
        double knoopR = profielen ? Math.Max(d * 0.9, 0.003) : d * 1.7;
        _knoopStraal = knoopR;
        var knoop = Bouwer(K("#f3f6f9"));
        foreach (var n in t.NodeNames) knoop.AddSphere(Pt(n), knoopR, 16, 12);
        var opl = Bouwer(K("#e5484d"));
        var voet = Bouwer(K("#9aa6b2"));
        foreach (var kv in t.SupportsByNode)
        {
            if (!t.HasNode(kv.Key)) continue;
            var p = Pt(kv.Key);
            double cs = Math.Clamp(size * 0.014, 0.012, 0.025);
            // red cone under the node on a small grey foot plate
            opl.AddCone(p - new Vector3D(0, 0, cs * 2), new Vector3D(0, 0, 1), cs, 0, cs * 2, true, false, 16);
            Doos(voet, p.X - cs * 1.4, p.X + cs * 1.4, p.Y - cs * 1.4, p.Y + cs * 1.4, p.Z - cs * 2 - cs * 0.35, p.Z - cs * 2);
        }
        if (t.Loads.Count > 0)
        {
            double lmax = t.Loads.Values.Max(x => x.Length);
            var last = Bouwer(K("#ef6c00"));
            foreach (var kv in t.Loads)
            {
                if (!t.HasNode(kv.Key) || kv.Value.Length < 1e-12) continue;
                var p = Pt(kv.Key);
                var lv = kv.Value;
                var vv = (t.Dim == 3 ? new Vector3D(lv.X, lv.Y, lv.Z) : new Vector3D(lv.X, 0, lv.Y)) * (Math.Min(size * 0.15, 0.18) / Math.Max(lmax, 1e-12));
                last.AddArrow(p - vv, p, Math.Max(d * 1.6, 0.006), 4, 12);
            }
        }
        if (ShowEnvironment && t.Eisen is Requirements eis) Omgeving(t, eis, Bouwer, doorzichtig);
        foreach (var kv in bouwers)
        {
            var mat = MaterialHelper.CreateMaterial(kv.Key);
            var gm = new GeometryModel3D(kv.Value.ToMesh(true), mat) { BackMaterial = mat };
            groep.Children.Add(gm);
        }
        groep.Children.Add(doorzichtig);
        if (groep.CanFreeze) groep.Freeze();
        _model.Content = groep;
        Vloer(t);
        TekenMarkering();
        Legenda(r);
        if (zoom || _eersteKeer)
        {
            _eersteKeer = false;
            // a new model opens at a clear three-quarter view from the front left, slightly from above
            Aanzicht(new Vector3D(0.9, 1.3, -0.8), new Vector3D(0, 0, 1));
        }
    }

    // ------------------------------------------------------------------ joints: gusset plates, bolts, washers, nuts
    /// <summary>Metric bolt with slotted cheese head (DIN 84, as in the booklet), nut DIN 934 and washer DIN 125:
    /// (head diameter, head height, nut across flats, nut height, washer outer diameter, washer thickness) in mm.</summary>
    static (double dk, double k, double s, double m, double dw, double hw) Boutmaten(int d) => d switch
    {
        3 => (5.5, 2.0, 5.5, 2.4, 7, 0.5),
        4 => (7.0, 2.6, 7.0, 3.2, 9, 0.8),
        5 => (8.5, 3.3, 8.0, 4.0, 10, 1.0),
        6 => (10, 3.9, 10, 5.0, 12, 1.6),
        _ => (1.6 * d, 0.65 * d, 1.6 * d, 0.8 * d, 2 * d, 0.16 * d),
    };

    /// <summary>Every joint as it is built: the members are bolted directly onto each other (default) or to a gusset plate in the truss plane. Bolts sit on the member
    /// axis at the ideal place: end distance e1 from the member end, pitch p1 = max(2.2 d0, 3 d) (EN 1993-1-8), the member end
    /// kept clear of the node so the members do not touch. Head and washer on one side, washer and nut on the other.</summary>
    void Verbindingen(Truss t, Func<string, Point3D> pt, Func<Color, MeshBuilder> bouwer, Materiaal fallback)
    {
        var c = Joints.For(t);                                  // the bolt count of this design
        int d = Math.Max(3, c.BoltDiameter);
        var (dk, k, s, m, dw, hw) = Boutmaten(d);
        double d0 = d + c.HoleClearance;
        double pitch = Math.Max(2.2 * d0, 3.0 * d);
        double e1 = Math.Max(c.EndDistance, 1.2 * d0);
        bool platen = c.GussetPlates;                           // false: members bolted directly onto each other
        double tPlaat = platen ? GussetCheck.Thickness(c, GussetCheck.PlateMaterial(t, fallback)) : 0;   // as in the gusset check (sheet thicknesses)
        double tg = platen ? Math.Max(tPlaat, 0.5) / 1000.0 : 0;
        var boutKleur = bouwer(K("#8c949c"));                   // zinc-plated steel bolt (8.8 or 10.9)
        var moerKleur = bouwer(K("#6f777f"));
        var ringKleur = bouwer(K("#b3bac1"));
        var mats = t.Members.Select(x => DesignCheck.MaterialOf(DesignCheck.ProfileOf(t, x), fallback)).ToList();
        var plaatMat = mats.GroupBy(x => x.IsAlu).OrderByDescending(g => g.Count()).FirstOrDefault()?.First() ?? fallback;
        var plaat = bouwer(Kleuren.Darker(Kleuren.MetalColor(plaatMat), 0.85));
        var hoofdVlakken = t.Dim == 2 ? new HashSet<double> { 0.0 } : new HashSet<double>(t.Nodes.Select(kv => Math.Round(kv.Value.Y, 6)));

        foreach (var n in t.NodeNames)
        {
            var o = pt(n);
            var eind = t.Members.Where(x => x.Has(n)).ToList();
            if (eind.Count == 0) continue;
            // clear distance from the node centre to the member end: wider when many members meet
            double r0 = (8 + 2.5 * eind.Count) / 1000.0;
            var plaatPunten = new List<Point3D>();
            Vector3D? normaal = null;
            foreach (var mb in eind)
            {
                var p = DesignCheck.ProfileOf(t, mb);
                if (p is null) continue;
                var u = pt(mb.Other(n)) - o;
                double L = u.Length;
                if (L < 1e-6) continue;
                u /= L;
                var (p1, p2) = Frame(u, t.Dim);
                bool inVlak = t.Dim == 2 || Math.Abs(u.Y) < 1e-6;
                var as_ = inVlak ? new Vector3D(0, 1, 0) : p2;           // bolt axis: through the gusset (truss plane) or the bracing flange
                as_.Normalize();
                var dwars = Vector3D.CrossProduct(as_, u);
                dwars.Normalize();
                double breedte = (p.Vorm == "strip" ? p.T : p.B) / 1000.0;   // material the bolt passes through, across the bolt axis
                double hoogte = (p.Vorm == "strip" ? p.H : p.H) / 1000.0;    // profile size in the gusset plane
                int nb = Math.Max(1, c.BoltsPerEnd);
                double nodig = r0 + (e1 + (nb - 1) * pitch) / 1000.0;
                double ruimte = L / 2 - 0.004;
                double schaal = nodig > ruimte ? Math.Max(0.3, ruimte / nodig) : 1.0;   // very short members: squeeze the bolts
                double half = breedte / 2 + tg / 2;
                for (int i = 0; i < nb; i++)
                {
                    double afst = (r0 + (e1 + i * pitch) / 1000.0) * schaal;
                    var cpt = o + u * afst;
                    var kop = cpt + as_ * half;
                    var voet = cpt - as_ * half;
                    // shank through everything, with a few mm sticking out past the nut
                    boutKleur.AddCylinder(kop, voet - as_ * ((hw + m + 1.5) / 1000.0), d / 1000.0, 10);
                    // cheese head on top, washer under the head
                    ringKleur.AddCylinder(kop, kop + as_ * (hw / 1000.0), dw / 1000.0, 14);
                    boutKleur.AddCylinder(kop + as_ * (hw / 1000.0), kop + as_ * ((hw + k) / 1000.0), dk / 1000.0, 14);
                    // washer and hexagon nut at the other side
                    ringKleur.AddCylinder(voet, voet - as_ * (hw / 1000.0), dw / 1000.0, 14);
                    moerKleur.AddCylinder(voet - as_ * (hw / 1000.0), voet - as_ * ((hw + m) / 1000.0), s / Math.Cos(Math.PI / 6) / 1000.0, 6);
                }
                if (!inVlak && platen)
                {
                    // member leaves the truss plane: a bent tab from the node to under the bolts
                    var (tabB, tabL) = Manufacture.TabSize(c, tPlaat);
                    double lt = Math.Min(tabL / 1000.0 + r0 * 0.5, L / 2);
                    Blok(plaat, o + u * (r0 * 0.3), u, dwars, as_, lt, -tabB / 2000.0, tabB / 2000.0, -half - tg, -half);
                }
                if (platen && inVlak && hoofdVlakken.Contains(Math.Round(t.Dim == 2 ? 0 : t.P(n).Y, 6)))
                {
                    // gusset outline around this member end
                    double tot = (r0 + (e1 + (nb - 1) * pitch + e1) / 1000.0) * schaal;
                    double hb = Math.Max(hoogte / 2, (dw / 2 + 2) / 1000.0);
                    var dw2 = Vector3D.CrossProduct(new Vector3D(0, 1, 0), u);
                    dw2.Normalize();
                    plaatPunten.Add(o + dw2 * hb);
                    plaatPunten.Add(o - dw2 * hb);
                    plaatPunten.Add(o + u * tot + dw2 * hb);
                    plaatPunten.Add(o + u * tot - dw2 * hb);
                    normaal = new Vector3D(0, 1, 0);
                }
            }
            int inVlakEinden = eind.Count(x => t.Dim == 2 || Math.Abs(t.P(x.A).Y - t.P(x.B).Y) < 1e-6);
            if (normaal is Vector3D nrm && inVlakEinden >= 2 && plaatPunten.Count >= 6) Knoopplaat(plaat, plaatPunten, o, nrm, tg);
        }

        // splices of long members: a splice plate on the face over the joint, bolts on both sides of the joint
        if (Design is null) return;
        foreach (var ev in Design.Members)
        {
            if (ev.Splice is not SplicePlan sp || ev.Profile is not Profiel p || !t.HasNode(ev.Member.A) || !t.HasNode(ev.Member.B)) continue;
            var a = pt(ev.Member.A);
            var u = pt(ev.Member.B) - a;
            double L = u.Length;
            if (L < 1e-6) continue;
            u /= L;
            var (_, p2) = Frame(u, t.Dim);
            bool inVlak = t.Dim == 2 || Math.Abs(u.Y) < 1e-6;
            var as_ = inVlak ? new Vector3D(0, 1, 0) : p2;
            as_.Normalize();
            var dwars = Vector3D.CrossProduct(as_, u);
            dwars.Normalize();
            double half = (p.Vorm == "strip" ? p.T : p.B) / 2000.0, tp = sp.PlateThickness / 1000.0, W = sp.PlateWidth / 1000.0, PL = sp.PlateLength / 1000.0;
            double schaal = L / Math.Max(ev.L, 1e-9);                   // deformed length / real length
            var lasKleur = bouwer(Kleuren.Darker(Kleuren.MetalColor(ev.Material), 0.8));
            foreach (var pos in sp.Positions)
            {
                var c0 = a + u * (pos / 1000.0 * schaal);
                foreach (int zijde in p.Pieces > 1 ? new[] { 1, -1 } : new[] { 1 })
                    Blok(lasKleur, c0 - u * (PL / 2), u, dwars, as_ * zijde, PL, -W / 2, W / 2, half, half + tp);
                double boven = half + tp, onder = p.Pieces > 1 ? half + tp : half;
                for (int i = 0; i < sp.BoltsEachSide; i++)
                    foreach (int kant in new[] { 1, -1 })
                    {
                        var cpt = c0 + u * kant * ((sp.EndDistance + i * sp.Pitch) / 1000.0);
                        var kop = cpt + as_ * boven;
                        var voet = cpt - as_ * onder;
                        boutKleur.AddCylinder(kop, voet - as_ * ((hw + m + 1.5) / 1000.0), d / 1000.0, 10);
                        ringKleur.AddCylinder(kop, kop + as_ * (hw / 1000.0), dw / 1000.0, 14);
                        boutKleur.AddCylinder(kop + as_ * (hw / 1000.0), kop + as_ * ((hw + k) / 1000.0), dk / 1000.0, 14);
                        ringKleur.AddCylinder(voet, voet - as_ * (hw / 1000.0), dw / 1000.0, 14);
                        moerKleur.AddCylinder(voet - as_ * (hw / 1000.0), voet - as_ * ((hw + m) / 1000.0), s / Math.Cos(Math.PI / 6) / 1000.0, 6);
                    }
            }
        }
    }

    /// <summary>Gusset plate: convex hull of the member-end outlines in the truss plane, extruded to the plate thickness.</summary>
    static void Knoopplaat(MeshBuilder mb, List<Point3D> pts, Point3D o, Vector3D n, double t)
    {
        // plane coordinates: a = x direction, b = z direction (the truss plane is x-z)
        var a = new Vector3D(1, 0, 0);
        var b = Vector3D.CrossProduct(n, a);
        b.Normalize();
        var p2 = pts.Select(p => (x: Vector3D.DotProduct(p - o, a), y: Vector3D.DotProduct(p - o, b))).Distinct().OrderBy(p => p.x).ThenBy(p => p.y).ToList();
        if (p2.Count < 3) return;
        static double Kruis((double x, double y) o, (double x, double y) a, (double x, double y) b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
        var romp = new List<(double x, double y)>();
        foreach (var p in p2) { while (romp.Count >= 2 && Kruis(romp[^2], romp[^1], p) <= 0) romp.RemoveAt(romp.Count - 1); romp.Add(p); }
        int onder = romp.Count + 1;
        for (int i = p2.Count - 2; i >= 0; i--) { var p = p2[i]; while (romp.Count >= onder && Kruis(romp[^2], romp[^1], p) <= 0) romp.RemoveAt(romp.Count - 1); romp.Add(p); }
        romp.RemoveAt(romp.Count - 1);
        if (romp.Count < 3) return;
        Point3D P((double x, double y) q, double z) => o + a * q.x + b * q.y + n * z;
        var boven = romp.Select(q => P(q, t / 2)).ToList();
        var bodem = romp.Select(q => P(q, -t / 2)).ToList();
        for (int i = 1; i + 1 < romp.Count; i++)
        {
            mb.AddTriangle(boven[0], boven[i], boven[i + 1]);
            mb.AddTriangle(bodem[0], bodem[i + 1], bodem[i]);
        }
        for (int i = 0; i < romp.Count; i++)
        {
            int j = (i + 1) % romp.Count;
            mb.AddQuad(bodem[i], bodem[j], boven[j], boven[i]);
        }
    }

    /// <summary>Test rig: pallet, base plates with bolts, keep-clear volumes and the load shape.</summary>
    static void Omgeving(Truss t, Requirements e, Func<Color, MeshBuilder> bouwer, Model3DGroup doorzichtig)
    {
        double y0 = 0, y1 = 0;
        if (t.Dim == 3 && t.NodeCount > 0) { var bb = t.BBox(); y0 = bb.y0; y1 = bb.y1; }
        double yc = (y0 + y1) / 2, D = e.Pallet.Diepte, W = e.Pallet.Breedte;
        var hout = bouwer(K("#d8b26e"));
        // top deck boards
        for (int i = 0; i < 7; i++)
        {
            double yy = yc - D / 2 + i * (D - 0.1) / 6;
            Doos(hout, 0, W, yy, yy + 0.1, -0.034, -0.012);
        }
        var donker = bouwer(K("#b48a45"));
        foreach (double yy in new[] { yc - D / 2, yc - 0.05, yc + D / 2 - 0.1 })
            Doos(donker, 0, W, yy, yy + 0.1, -0.12, -0.034);
        var plaat = bouwer(K("#8e9aa6"));
        var bout = bouwer(K("#3a434c"));
        foreach (var g in e.Grondplaten)
        {
            double py0 = Math.Min(yc - 0.125, y0 - 0.04), py1 = Math.Max(yc + 0.125, y1 + 0.04);
            if (g.X1 - g.X0 <= 0.02 + 1e-9)
            {
                // single outer bolts: a strip under the supports with a bolt under each truss plane
                double bx = Requirements.Mid(g);
                Doos(plaat, bx - 0.02, bx + 0.02, py0, py1, -0.012, -0.004);
                var ys = t.Dim == 3 ? t.SupportsByNode.Keys.Select(n => t.P(n)).Where(p => Math.Abs(p.X - bx) < 0.01).Select(p => p.Y).Distinct().ToList()
                                    : new List<double>();
                if (ys.Count == 0) ys.Add(yc);
                foreach (double by in ys)
                {
                    bout.AddCylinder(new Point3D(bx, by, -0.004), new Point3D(bx, by, 0.004), 0.009, 6);
                    bout.AddCylinder(new Point3D(bx, by, 0.004), new Point3D(bx, by, 0.012), 0.0045, 10);
                }
                continue;
            }
            Doos(plaat, g.X0, g.X1, py0, py1, -0.012, -0.004);
            if (g.X1 - g.X0 < 0.05) continue;
            foreach (double bx in new[] { g.X0 + 0.025, g.X1 - 0.025 })
                foreach (double by in new[] { py0 + 0.025, py1 - 0.025 })
                {
                    bout.AddCylinder(new Point3D(bx, by, -0.004), new Point3D(bx, by, 0.004), 0.009, 6);
                    bout.AddCylinder(new Point3D(bx, by, 0.004), new Point3D(bx, by, 0.012), 0.0045, 10);
                }
        }
        double yv0 = Math.Min(yc - D / 2, y0), yv1 = Math.Max(yc + D / 2, y1);
        foreach (var r in e.PlacedFreeSpaces(t))
        {
            bool water = r.Y1 <= 1e-9;
            var mb = new MeshBuilder(false, false);
            Doos(mb, r.X0, r.X1, yv0, yv1, water ? -0.14 : Math.Max(r.Y0, 0), water ? -0.125 : r.Y1);
            var kleur = water ? Color.FromArgb(150, 63, 136, 197) : Color.FromArgb(55, 46, 134, 222);
            var mat = MaterialHelper.CreateMaterial(kleur);
            doorzichtig.Children.Add(new GeometryModel3D(mb.ToMesh(true), mat) { BackMaterial = mat });
            if (!water)
            {
                var rand = new MeshBuilder(false, false);
                foreach (var (ax, az, bx, bz) in new[] { (r.X0, r.Y0, r.X0, r.Y1), (r.X1, r.Y0, r.X1, r.Y1), (r.X0, r.Y1, r.X1, r.Y1) })
                    foreach (double yy in new[] { yv0, yv1 })
                        rand.AddCylinder(new Point3D(ax, yy, az), new Point3D(bx, yy, bz), 0.002, 6);
                doorzichtig.Children.Add(new GeometryModel3D(rand.ToMesh(true), MaterialHelper.CreateMaterial(K("#2e86de"))));
            }
        }
        foreach (var c in e.Cirkels)
        {
            var mb = new MeshBuilder(false, false);
            mb.AddCylinder(new Point3D(c.X, yc - 0.125, c.Y), new Point3D(c.X, yc + 0.125, c.Y), c.D, 36);
            var mat = MaterialHelper.CreateMaterial(Color.FromArgb(120, 230, 126, 34));
            doorzichtig.Children.Add(new GeometryModel3D(mb.ToMesh(true), mat) { BackMaterial = mat });
        }
    }

    void Legenda(TrussResult? r)
    {
        if (r is null && ColorBy != ColorMode.Material) { _legend.Visibility = Visibility.Collapsed; return; }
        var sp = new StackPanel();
        string titel;
        Kleuren.Stop[]? schaal = null;
        string links = "", rechts = "";
        bool uitDesign = Design is not null && Design.Members.Any(x => x.HasProfile);
        switch (ColorBy)
        {
            case ColorMode.Utilisation:
                titel = uitDesign ? $"Utilisation (× safety factor {Design!.Settings.SafetyFactor:0.##})" : "Relative load |N| / |N|max";
                schaal = Kleuren.UtilScale; links = "0 %"; rechts = "100 %   >";
                break;
            case ColorMode.Force:
                titel = "Axial force: blue = compression, red = tension";
                schaal = Kleuren.ForceScale; links = $"-{r?.MaxAbsForce:0.00} kN"; rechts = $"+{r?.MaxAbsForce:0.00} kN";
                break;
            case ColorMode.Material:
                titel = "Material";
                break;
            default:
                _legend.Visibility = Visibility.Collapsed;
                return;
        }
        sp.Children.Add(new TextBlock { Text = titel, FontWeight = FontWeights.SemiBold, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 4) });
        if (schaal is not null)
        {
            sp.Children.Add(new Border { Width = 240, Height = 12, CornerRadius = new CornerRadius(3), Background = Kleuren.Gradient(schaal), BorderBrush = Kleuren.B("#9aa5b1"), BorderThickness = new Thickness(0.8) });
            var g = new Grid();
            g.Children.Add(new TextBlock { Text = links, FontSize = 10, Foreground = Kleuren.TekstZacht });
            g.Children.Add(new TextBlock { Text = rechts, FontSize = 10, Foreground = Kleuren.TekstZacht, HorizontalAlignment = HorizontalAlignment.Right });
            sp.Children.Add(g);
        }
        else
        {
            var rij = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (hex, t) in new[] { (Kleuren.SteelHex, "Steel"), (Kleuren.AluHex, "Aluminium"), ("#8a96a3", "No profile") })
            {
                rij.Children.Add(new Border { Width = 22, Height = 11, Background = Kleuren.B(hex), Margin = new Thickness(0, 0, 5, 0), CornerRadius = new CornerRadius(2) });
                rij.Children.Add(new TextBlock { Text = t, FontSize = 11, Margin = new Thickness(0, 0, 12, 0) });
            }
            sp.Children.Add(rij);
        }
        if (ShowDeformed && r?.Displacements is { Count: > 0 } u)
            sp.Children.Add(new TextBlock { Text = $"Deformed shape shown (max. {u.Values.Max(v => v.Length) * 1000:0.00} mm, grey = undeformed)", FontSize = 10.5, Foreground = Kleuren.TekstZacht, Margin = new Thickness(0, 4, 0, 0) });
        _legend.Child = sp;
        _legend.Visibility = Visibility.Visible;
    }

    public void ZoomPassend() => Viewport.ZoomExtents(200);
}
