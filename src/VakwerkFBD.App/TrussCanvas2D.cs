using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

public enum EditMode { Select, Node, Member, Support, Load, Delete }
public enum ColorMode { Plain, Force, Utilisation, Material }
public enum Backdrop { Grid, Workshop, Greenhouse, Quay, Sky, Blueprint, Image }

/// <summary>2D drawing area (WPF DrawingContext, drawn by the graphics card). Wheel = zoom around the mouse,
/// right or middle button = pan. Drawing aids: grid snap, snap to nodes, alignment guides, 15° angle snap (Shift),
/// a symmetry axis that mirrors every node and member, and auto-connect of new nodes.</summary>
public class TrussCanvas2D : FrameworkElement
{
    public Truss Truss { get; set; } = new(2);
    public TrussResult? Result { get; set; }
    public DesignResult? Design { get; set; }
    public IReadOnlyDictionary<Member, string>? Labels { get; set; }
    public Materiaal? DefaultMaterial { get; set; }
    public EditMode Mode { get; set; } = EditMode.Select;
    public ColorMode ColorBy { get; set; } = ColorMode.Utilisation;
    public Backdrop Backdrop { get; set; } = Backdrop.Workshop;
    public ImageSource? BackdropImage { get; set; }
    public Rect BackdropRect { get; set; } = new(0, -0.1, 1.2, 1.4);
    public bool ToonLabels { get; set; } = true;
    public bool ToonKrachten { get; set; } = true;
    public bool ToonEisen { get; set; } = true;
    public bool ShowMemberNames { get; set; } = true;
    public bool ShowProfiles { get; set; } = true;
    public bool ShowDeformed { get; set; }
    /// <summary>Deformation scale; 0 = automatic (largest displacement drawn as 6% of the model size).</summary>
    public double DeformScale { get; set; }
    /// <summary>0..1, for the deflection animation.</summary>
    public double DeformPhase { get; set; } = 1.0;
    public bool Symmetry { get; set; }
    public double? SymmetryX { get; set; }
    public bool AutoConnect { get; set; }
    /// <summary>Grid snap step [m]; null = automatic (1/5 of the grid).</summary>
    public double? SnapStep { get; set; }
    public bool ReadOnly { get; set; }
    public string? SelectedNode { get; private set; }
    public Member? SelectedMember { get; private set; }
    /// <summary>Multi-selection from the selection box or Ctrl+click (empty when one or nothing is selected).</summary>
    readonly HashSet<string> _selN = new();
    readonly HashSet<Member> _selM = new();
    public IReadOnlyCollection<string> SelectedNodes => _selN;
    public IReadOnlyCollection<Member> SelectedMembers => _selM;
    public bool HasMultiSelection => _selN.Count + _selM.Count > 0;
    Point? _boxStart;                    // screen position where the selection box started
    Point _boxEnd;
    bool _boxAdd;                        // Ctrl held: add to the selection
    bool _groupDrag;
    string? _groupAnchor;
    Dictionary<string, Vec3>? _groupStart;
    Dictionary<string, string>? _groupMirror;   // mirror node -> its source in the group
    string? _loadDrag;                   // node whose load arrow is being dragged to another node
    bool _circleDrag, _circleChanged;    // the heating element (a round space) is being dragged
    int _circleIdx;
    Vector _circleOffset;
    public string? PendingNode { get; private set; }
    public string Hint { get; set; } = "";

    public event Action? BeforeChange;
    public event Action<string>? Changed;
    public event Action<string>? SupportRequested;
    public event Action<string>? LoadRequested;
    public event Action<string>? StatusText;
    /// <summary>The symmetry axis was dragged to a new x [m].</summary>
    public event Action<double>? AxisMoved;
    bool _asSlepen;

    /// <summary>The mouse is on the dashed symmetry axis (within 6 px).</summary>
    bool OpAs(Point s) => Symmetry && !ReadOnly && Math.Abs(s.X - ToScreen(Axis, 0).X) <= 6;
    public event Action? SelectionChanged;

    double _scale = 200;                 // pixels per metre
    Point _origin = new(60, 400);        // screen position of (0, 0)
    Point _cursor;                       // world position of the mouse (m)
    Point? _panStart;
    Point _panOrigin;
    bool _dragging, _dragChanged, _dragOnAxis;
    string? _dragMirror;
    bool _fitPending = true;
    double _dpi = 1.0;
    double? _guideX, _guideY;

    public TrussCanvas2D()
    {
        Focusable = true;
        ClipToBounds = true;
        Loaded += (_, _) =>
        {
            _dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (_fitPending) FitView();
        };
        SizeChanged += (_, _) => { if (_fitPending) FitView(); else InvalidateVisual(); };
    }

    bool Dark => Backdrop == Backdrop.Blueprint;

    // ------------------------------------------------------------------ transforms
    Point ToScreen(double x, double y) => new(_origin.X + x * _scale, _origin.Y - y * _scale);
    Point ToScreen(Vec3 p) => ToScreen(p.X, p.Y);
    Point ToWorld(Point s) => new((s.X - _origin.X) / _scale, (_origin.Y - s.Y) / _scale);

    public double Axis
    {
        get
        {
            if (SymmetryX is double x) return x;
            if (Truss.Eisen is Requirements e) return (e.Bouwruimte.X0 + e.Bouwruimte.X1) / 2;
            if (Truss.NodeCount > 0) { var b = Truss.BBox(); return (b.x0 + b.x1) / 2; }
            return 1.0;
        }
    }

    double DeformFactor
    {
        get
        {
            if (!ShowDeformed || Result?.Displacements is not { Count: > 0 } u) return 0;
            if (DeformScale > 0) return DeformScale * DeformPhase;
            double max = u.Values.Max(v => v.Length);
            return max < 1e-15 ? 0 : 0.06 * Truss.ModelSize() / max * DeformPhase;
        }
    }

    /// <summary>Displayed position (deformed when the deflection view is on).</summary>
    Vec3 Pos(string n)
    {
        var p = Truss.P(n);
        double f = DeformFactor;
        if (f > 0 && Result?.Displacements is { } u && u.TryGetValue(n, out var d)) return p + d * f;
        return p;
    }

    public void FitView()
    {
        if (ActualWidth < 10 || ActualHeight < 10) { _fitPending = true; return; }
        _fitPending = false;
        double x0, x1, y0, y1;
        if (Truss.NodeCount > 0)
        {
            var b = Truss.BBox();
            (x0, x1, y0, y1) = (b.x0, b.x1, b.y0, b.y1);
        }
        else (x0, x1, y0, y1) = (0, 2, 0, 1);
        if (ToonEisen && Truss.Eisen is Requirements e)
        {
            x0 = Math.Min(x0, Math.Min(e.Bouwruimte.X0, 0));
            x1 = Math.Max(x1, Math.Max(e.Bouwruimte.X1, e.Pallet.Breedte));
            y0 = Math.Min(y0, -0.08);
            y1 = Math.Max(y1, e.Bouwruimte.YMax);
        }
        double w = Math.Max(x1 - x0, 1e-3), h = Math.Max(y1 - y0, 1e-3);
        double marge = 70;
        _scale = Math.Min((ActualWidth - 2 * marge) / w, (ActualHeight - 2 * marge) / h);
        if (_scale <= 0 || double.IsNaN(_scale)) _scale = 100;
        _origin = new Point(ActualWidth / 2 - (x0 + w / 2) * _scale, ActualHeight / 2 + (y0 + h / 2) * _scale);
        InvalidateVisual();
    }

    public void Zoom(double f, Point? rond = null)
    {
        var c = rond ?? new Point(ActualWidth / 2, ActualHeight / 2);
        var w = ToWorld(c);
        _scale = Math.Clamp(_scale * f, 0.5, 1e6);
        _origin = new Point(c.X - w.X * _scale, c.Y + w.Y * _scale);
        InvalidateVisual();
    }

    /// <summary>Grid step (m): a 'round' number so the main lines are at least ~70 px apart.</summary>
    double GridStep()
    {
        double min = 70 / _scale;
        double p = Math.Pow(10, Math.Floor(Math.Log10(min)));
        foreach (var f in new[] { 1.0, 2.0, 5.0, 10.0 })
            if (p * f >= min) return p * f;
        return p * 10;
    }

    double SnapSize => SnapStep ?? GridStep() / 5;

    /// <summary>Snap: to an existing node (10 px), otherwise to the grid, then to alignment guides with other nodes and the axis.</summary>
    Point Snap(Point w, string? exclude = null)
    {
        _guideX = _guideY = null;
        var n = NodeAt(ToScreen(w.X, w.Y));
        if (n is not null && n != exclude) { var p = Truss.P(n); return new Point(p.X, p.Y); }
        double s = SnapSize;
        var q = new Point(Math.Round(w.X / s) * s, Math.Round(w.Y / s) * s);
        double tol = 7 / _scale;
        double bx = tol, by = tol;
        foreach (var kv in Truss.Nodes)
        {
            if (kv.Key == exclude || kv.Key == _dragMirror) continue;
            if (Math.Abs(kv.Value.X - w.X) < bx) { bx = Math.Abs(kv.Value.X - w.X); _guideX = kv.Value.X; }
            if (Math.Abs(kv.Value.Y - w.Y) < by) { by = Math.Abs(kv.Value.Y - w.Y); _guideY = kv.Value.Y; }
        }
        if (Symmetry && Math.Abs(Axis - w.X) < bx) _guideX = Axis;
        if (_guideX is double gx) q.X = gx;
        if (_guideY is double gy) q.Y = gy;
        return q;
    }

    string? NodeAt(Point scherm, double straal = 10)
    {
        string? beste = null;
        double bd = straal * straal;
        foreach (var n in Truss.NodeNames)
        {
            var s = ToScreen(Pos(n));
            double d = (s.X - scherm.X) * (s.X - scherm.X) + (s.Y - scherm.Y) * (s.Y - scherm.Y);
            if (d <= bd) { bd = d; beste = n; }
        }
        return beste;
    }

    Member? MemberAt(Point scherm, double straal = 6)
    {
        Member? beste = null;
        double bd = straal;
        foreach (var m in Truss.Members)
        {
            var a = ToScreen(Pos(m.A));
            var b = ToScreen(Pos(m.B));
            double d = Requirements.SegmentPointDistance((a.X, a.Y), (b.X, b.Y), (scherm.X, scherm.Y));
            if (d <= bd) { bd = d; beste = m; }
        }
        return beste;
    }

    // ------------------------------------------------------------------ symmetry helpers
    public bool OnAxis(double x) => Math.Abs(x - Axis) < 1e-6;
    double Mir(double x) => 2 * Axis - x;

    public string? NodeAtWorld(double x, double y, double tol = 1e-6)
    {
        foreach (var kv in Truss.Nodes)
            if (Math.Abs(kv.Value.X - x) < tol && Math.Abs(kv.Value.Y - y) < tol) return kv.Key;
        return null;
    }

    /// <summary>The mirror image of a node (itself if it lies on the axis), or null.</summary>
    public string? MirrorOf(string n)
    {
        var p = Truss.P(n);
        return OnAxis(p.X) ? n : NodeAtWorld(Mir(p.X), p.Y);
    }

    string EnsureMirrorNode(string n)
    {
        var p = Truss.P(n);
        if (OnAxis(p.X)) return n;
        var m = NodeAtWorld(Mir(p.X), p.Y);
        if (m is not null) return m;
        var naam = Truss.NewNodeName();
        Truss.AddNode(naam, Mir(p.X), p.Y);
        return naam;
    }

    void AutoConnectNode(string n)
    {
        foreach (var o in Truss.NodeNames.Where(o => o != n).OrderBy(o => Truss.Length(n, o)).Take(6).ToList())
        {
            if (Truss.Members.Count(m => m.Has(n)) >= 2) break;
            if (AutoMembers.Allowed(Truss, n, o)) Truss.AddMember(n, o);
        }
    }

    public void ClearSelection()
    {
        SelectedNode = null;
        SelectedMember = null;
        PendingNode = null;
        _selN.Clear();
        _selM.Clear();
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public void SelectNode(string? n)
    {
        SelectedNode = n;
        SelectedMember = null;
        _selN.Clear();
        _selM.Clear();
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public void SelectMember(Member? m)
    {
        SelectedNode = null;
        SelectedMember = m;
        _selN.Clear();
        _selM.Clear();
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Selects these nodes and members; one item becomes the normal single selection.</summary>
    public void SelectMany(IEnumerable<string> nodes, IEnumerable<Member> members)
    {
        var ns = nodes.Where(Truss.HasNode).Distinct().ToList();
        var ms = members.Where(m => Truss.FindMember(m.A, m.B) is not null).Distinct().ToList();
        if (ns.Count + ms.Count <= 1)
        {
            if (ns.Count == 1) SelectNode(ns[0]);
            else if (ms.Count == 1) SelectMember(ms[0]);
            else ClearSelection();
            return;
        }
        SelectedNode = null;
        SelectedMember = null;
        PendingNode = null;
        _selN.Clear(); _selN.UnionWith(ns);
        _selM.Clear(); _selM.UnionWith(ms);
        SelectionChanged?.Invoke();
        InvalidateVisual();
        StatusText?.Invoke(SelectionText());
    }

    public void SelectAll() => SelectMany(Truss.NodeNames, Truss.Members);

    /// <summary>All selected nodes / members, single or multi.</summary>
    public List<string> AllSelectedNodes() => SelectedNode is string n ? new() { n } : _selN.ToList();
    public List<Member> AllSelectedMembers() => SelectedMember is Member m ? new() { m } : _selM.ToList();

    string SelectionText()
    {
        int n = _selN.Count, m = _selM.Count;
        return Lang.Dutch
            ? $"{n} {(n == 1 ? "knoop" : "knopen")} en {m} {(m == 1 ? "staaf" : "staven")} geselecteerd  ·  Delete = verwijderen, slepen = verplaatsen, Ctrl+klik = toevoegen/weghalen, Esc = loslaten"
            : $"{n} {(n == 1 ? "node" : "nodes")} and {m} {(m == 1 ? "member" : "members")} selected  ·  Delete = remove, drag = move, Ctrl+click = add/remove, Esc = deselect";
    }

    /// <summary>Ctrl+click: add the item to the selection or take it out.</summary>
    void Toggle(string? n, Member? m)
    {
        var ns = AllSelectedNodes();
        var ms = AllSelectedMembers();
        if (n is not null) { if (!ns.Remove(n)) ns.Add(n); }
        else if (m is Member mm) { if (!ms.Remove(mm)) ms.Add(mm); }
        SelectMany(ns, ms);
    }

    bool IsSelected(string n) => n == SelectedNode || _selN.Contains(n);
    bool IsSelected(Member m) => (SelectedMember is Member s && s == m) || _selM.Contains(m);

    /// <summary>Box from left to right: only what lies fully inside. From right to left: also what it touches.</summary>
    void FinishBox()
    {
        if (_boxStart is not Point a) return;
        var r = new Rect(a, _boxEnd);
        bool raken = _boxEnd.X < a.X;
        var ns = Truss.NodeNames.Where(n => r.Contains(ToScreen(Pos(n)))).ToList();
        var ms = Truss.Members.Where(m =>
        {
            Point p = ToScreen(Pos(m.A)), q = ToScreen(Pos(m.B));
            bool pin = r.Contains(p), qin = r.Contains(q);
            return raken ? pin || qin || SegmentHitsRect(p, q, r) : pin && qin;
        }).ToList();
        if (_boxAdd) { ns.AddRange(AllSelectedNodes()); ms.AddRange(AllSelectedMembers()); }
        _boxStart = null;
        SelectMany(ns, ms);
    }

    /// <summary>Screen length of the longest load arrow (same scale as TekenLasten).</summary>
    (Point tail, Point head)? LoadArrow(string n)
    {
        if (!Truss.Loads.TryGetValue(n, out var f) || !Truss.HasNode(n)) return null;
        double lmax = Truss.Loads.Values.Max(v => Math.Sqrt(v.X * v.X + v.Y * v.Y));
        double mag = Math.Sqrt(f.X * f.X + f.Y * f.Y);
        if (lmax < 1e-12 || mag < 1e-12) return null;
        var s = ToScreen(Pos(n));
        var v = new Vector(f.X, -f.Y) * (55 / lmax);
        return (s - v * 1.3, s);
    }

    /// <summary>The node whose load arrow (or its label) is under the mouse.</summary>
    string? LoadArrowAt(Point s)
    {
        foreach (var n in Truss.Loads.Keys)
            if (LoadArrow(n) is { } p && DistToSegment(s, p.tail, p.head) <= 7 && (s - p.head).Length > 9) return n;
        return null;
    }

    static double DistToSegment(Point p, Point a, Point b)
    {
        var ab = b - a;
        double L2 = ab.LengthSquared;
        double t = L2 < 1e-12 ? 0 : Math.Clamp(Vector.Multiply(p - a, ab) / L2, 0, 1);
        return (p - (a + ab * t)).Length;
    }

    /// <summary>The round space (heating element) under the mouse, when the requirements are shown.</summary>
    CircleSpace? OnCircle(Point s)
    {
        if (!ToonEisen || Truss.Eisen is not Requirements e || e.Eigen) return null;
        var w = ToWorld(s);
        return e.Cirkels.FirstOrDefault(c => Math.Sqrt((w.X - c.X) * (w.X - c.X) + (w.Y - c.Y) * (w.Y - c.Y)) <= c.D / 2);
    }

    /// <summary>Moves the heating element to (x, y) inside the build space and above the free space; the load point follows it.</summary>
    void MoveCircle(Requirements e, CircleSpace c, double x, double y)
    {
        double r = c.D / 2;
        var b = e.Bouwruimte;
        double top = e.VrijeRuimtes.Count > 0 ? e.VrijeRuimtes.Max(v => v.Y1) : 0;
        double yMin = top + r + 0.05;                       // room for a bottom chord between the free space and the tube
        double yMax = b.YMax - r - 0.03;                    // room for a top chord over it
        x = Math.Clamp(x, b.X0 + r, b.X1 - r);
        y = yMax > yMin ? Math.Clamp(y, yMin, yMax) : yMin;
        double dy = y - c.Y;
        bool volgt = e.Cirkels.Count > 0 && e.Cirkels[0] == c;
        c.X = x;
        c.Y = y;
        if (volgt)
        {
            e.Lastpunt.X = x;
            if (e.Lastpunt.YMax > 0) e.Lastpunt.YMax = Math.Round((e.Lastpunt.YMax + dy) * 1000) / 1000;
        }
    }

    static bool SegmentHitsRect(Point p, Point q, Rect r)
    {
        Point tl = r.TopLeft, tr = r.TopRight, bl = r.BottomLeft, br = r.BottomRight;
        return Cross(p, q, tl, tr) || Cross(p, q, tr, br) || Cross(p, q, br, bl) || Cross(p, q, bl, tl);

        static double O(Point a, Point b, Point c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        static bool Cross(Point a, Point b, Point c, Point d) =>
            O(a, b, c) * O(a, b, d) <= 0 && O(c, d, a) * O(c, d, b) <= 0;
    }

    // ------------------------------------------------------------------ mouse
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Zoom(e.Delta > 0 ? 1.15 : 1 / 1.15, e.GetPosition(this));
        e.Handled = true;
    }

    static string Mm(double m) => (m * 1000).ToString("0.#", CultureInfo.InvariantCulture);

    Point AngleSnap(Point from, Point to)
    {
        double dx = to.X - from.X, dy = to.Y - from.Y, L = Math.Sqrt(dx * dx + dy * dy);
        if (L < 1e-12) return to;
        double a = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 12)) * (Math.PI / 12);
        double s = SnapSize;
        L = Math.Max(s, Math.Round(L / s) * s);
        return new Point(from.X + L * Math.Cos(a), from.Y + L * Math.Sin(a));
    }

    Point Target(Point world)
    {
        var w = Snap(world);
        if (PendingNode is not null && Truss.HasNode(PendingNode) && (Keyboard.Modifiers & ModifierKeys.Shift) != 0 && NodeAt(ToScreen(world.X, world.Y)) is null)
        {
            var a = Truss.P(PendingNode);
            w = AngleSnap(new Point(a.X, a.Y), world);
            _guideX = _guideY = null;
        }
        return w;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        var s = e.GetPosition(this);
        if (e.ChangedButton == MouseButton.Right || e.ChangedButton == MouseButton.Middle)
        {
            _panStart = s;
            _panOrigin = _origin;
            CaptureMouse();
            return;
        }
        if (e.ChangedButton != MouseButton.Left) return;
        var w = Target(ToWorld(s));
        var hitN = NodeAt(s);
        var mode = ReadOnly ? EditMode.Select : Mode;
        switch (mode)
        {
            case EditMode.Select:
                if (hitN is null && OpAs(s))
                {
                    // drag the symmetry axis itself
                    _asSlepen = true;
                    CaptureMouse();
                    break;
                }
                bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                var hitM = hitN is null ? MemberAt(s) : null;
                if (ctrl && (hitN is not null || hitM is not null))
                {
                    Toggle(hitN, hitM);
                    break;
                }
                if (hitN is not null && _selN.Contains(hitN) && !ReadOnly && !ShowDeformed)
                {
                    // drag the whole selection
                    _groupDrag = true;
                    _dragChanged = false;
                    _groupAnchor = hitN;
                    _groupStart = _selN.Where(Truss.HasNode).ToDictionary(n => n, n => Truss.P(n));
                    _groupMirror = new();
                    if (Symmetry)
                        foreach (var n in _groupStart.Keys)
                            if (MirrorOf(n) is string mi && mi != n && !_groupStart.ContainsKey(mi)) _groupMirror[mi] = n;
                    CaptureMouse();
                    break;
                }
                if (hitN is null && !ctrl && !ReadOnly && !ShowDeformed && LoadArrowAt(s) is string ln)
                {
                    // drag a load arrow onto another node
                    _loadDrag = ln;
                    CaptureMouse();
                    StatusText?.Invoke(Lang.Dutch ? $"Last van {ln}: sleep naar een andere knoop en laat los" : $"Load of {ln}: drag onto another node and release");
                    break;
                }
                if (hitN is null && hitM is null && !ctrl && !ReadOnly && !ShowDeformed && OnCircle(s) is CircleSpace cs)
                {
                    // drag the heating element; the load point goes with it
                    _circleDrag = true;
                    _circleChanged = false;
                    _circleIdx = Truss.Eisen!.Cirkels.IndexOf(cs);
                    var cw = ToWorld(s);
                    _circleOffset = new Vector(cs.X - cw.X, cs.Y - cw.Y);
                    CaptureMouse();
                    break;
                }
                if (hitN is null && hitM is null)
                {
                    // empty space: start a selection box
                    _boxStart = s;
                    _boxEnd = s;
                    _boxAdd = ctrl;
                    if (!ctrl && (SelectedNode is not null || SelectedMember is not null || HasMultiSelection)) ClearSelection();
                    CaptureMouse();
                    break;
                }
                if (hitN is not null)
                {
                    SelectNode(hitN);
                    if (!ReadOnly && !ShowDeformed)
                    {
                        _dragging = true;
                        _dragChanged = false;
                        _dragMirror = Symmetry ? MirrorOf(hitN) : null;
                        if (_dragMirror == hitN) _dragMirror = null;
                        _dragOnAxis = Symmetry && OnAxis(Truss.P(hitN).X);
                        CaptureMouse();
                    }
                }
                else SelectMember(hitM);
                break;
            case EditMode.Node:
                if (hitN is null)
                {
                    BeforeChange?.Invoke();
                    var naam = Truss.NewNodeName();
                    Truss.AddNode(naam, w.X, w.Y);
                    string extra = "";
                    if (Symmetry && !OnAxis(w.X))
                    {
                        var m = EnsureMirrorNode(naam);
                        if (AutoConnect) AutoConnectNode(m);
                        extra = $" and mirror node {m}";
                    }
                    if (AutoConnect) AutoConnectNode(naam);
                    SelectNode(naam);
                    Changed?.Invoke($"Node {naam} placed at ({Mm(w.X)}; {Mm(w.Y)}) mm{extra}");
                }
                break;
            case EditMode.Member:
            {
                string doel = hitN ?? "";
                bool nieuw = false;
                if (hitN is null)
                {
                    BeforeChange?.Invoke();
                    nieuw = true;
                    doel = Truss.NewNodeName();
                    Truss.AddNode(doel, w.X, w.Y);
                }
                if (PendingNode is not null && PendingNode != doel)
                {
                    if (!nieuw) BeforeChange?.Invoke();
                    if (Truss.AddMember(PendingNode, doel))
                    {
                        string extra = "";
                        if (Symmetry)
                        {
                            var ma = EnsureMirrorNode(PendingNode);
                            var mb = EnsureMirrorNode(doel);
                            if (!(ma == PendingNode && mb == doel) && Truss.AddMember(ma, mb)) extra = $" + mirror {ma}-{mb}";
                        }
                        Changed?.Invoke($"Member {PendingNode}-{doel} added ({Mm(Truss.Length(PendingNode, doel))} mm){extra}");
                    }
                }
                else if (nieuw)
                {
                    if (Symmetry) EnsureMirrorNode(doel);
                    Changed?.Invoke($"Node {doel} placed");
                }
                PendingNode = doel;       // chain: the next click makes the next member (Esc stops)
                break;
            }
            case EditMode.Support:
                if (hitN is not null) SupportRequested?.Invoke(hitN);
                break;
            case EditMode.Load:
                if (hitN is not null) LoadRequested?.Invoke(hitN);
                break;
            case EditMode.Delete:
                if (hitN is not null)
                {
                    BeforeChange?.Invoke();
                    var mir = Symmetry ? MirrorOf(hitN) : null;
                    Truss.RemoveNode(hitN);
                    if (mir is not null && mir != hitN) Truss.RemoveNode(mir);
                    ClearSelection();
                    Changed?.Invoke($"Node {hitN} deleted" + (mir is not null && mir != hitN ? $" (and mirror {mir})" : ""));
                }
                else if (MemberAt(s) is Member m)
                {
                    BeforeChange?.Invoke();
                    Member? mm = null;
                    if (Symmetry && MirrorOf(m.A) is string a2 && MirrorOf(m.B) is string b2) mm = Truss.FindMember(a2, b2);
                    Truss.RemoveMember(m);
                    if (mm is Member x && x != m) Truss.RemoveMember(x);
                    ClearSelection();
                    Changed?.Invoke($"Member {m} deleted");
                }
                break;
        }
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var s = e.GetPosition(this);
        var w = ToWorld(s);
        _cursor = w;
        if (_panStart is Point p0)
        {
            _origin = new Point(_panOrigin.X + s.X - p0.X, _panOrigin.Y + s.Y - p0.Y);
            InvalidateVisual();
            return;
        }
        if (_asSlepen && e.LeftButton == MouseButtonState.Pressed)
        {
            var q = Snap(w);                                  // grid, nodes and the build space edges
            SymmetryX = Math.Round(q.X * 1000) / 1000;
            InvalidateVisual();
            StatusText?.Invoke(Lang.Dutch ? $"Symmetrieas: x = {Mm(Axis)} mm (loslaten om te plaatsen)" : $"Symmetry axis: x = {Mm(Axis)} mm (release to place)");
            return;
        }
        if (_loadDrag is not null && e.LeftButton == MouseButtonState.Pressed)
        {
            InvalidateVisual();
            var doel = NodeAt(s);
            StatusText?.Invoke(doel is not null && doel != _loadDrag
                ? (Lang.Dutch ? $"Loslaten: last naar {doel}" : $"Release: load to {doel}")
                : (Lang.Dutch ? $"Last van {_loadDrag}: sleep naar een andere knoop" : $"Load of {_loadDrag}: drag onto another node"));
            return;
        }
        if (_circleDrag && Truss.Eisen is Requirements eis && _circleIdx < eis.Cirkels.Count && e.LeftButton == MouseButtonState.Pressed)
        {
            if (!_circleChanged) { BeforeChange?.Invoke(); _circleChanged = true; }
            var c = eis.Cirkels[_circleIdx];
            var q = Snap(new Point(w.X + _circleOffset.X, w.Y + _circleOffset.Y));
            _guideX = _guideY = null;
            MoveCircle(eis, c, Math.Round(q.X * 1000) / 1000, Math.Round(q.Y * 1000) / 1000);
            InvalidateVisual();
            StatusText?.Invoke(Lang.Dutch ? $"{Lang.T(c.Naam)}: x = {Mm(c.X)} mm   y = {Mm(c.Y)} mm (loslaten om te plaatsen)"
                                          : $"{c.Naam}: x = {Mm(c.X)} mm   y = {Mm(c.Y)} mm (release to place)");
            return;
        }
        if (_boxStart is Point b0 && e.LeftButton == MouseButtonState.Pressed)
        {
            _boxEnd = s;
            InvalidateVisual();
            StatusText?.Invoke(s.X >= b0.X
                ? (Lang.Dutch ? "Selectievak →: alleen wat er helemaal in ligt" : "Selection box →: only what lies fully inside")
                : (Lang.Dutch ? "Selectievak ←: alles wat het vak raakt" : "Selection box ←: everything the box touches"));
            return;
        }
        if (_groupDrag && _groupStart is not null && _groupAnchor is not null && e.LeftButton == MouseButtonState.Pressed)
        {
            if (!_dragChanged) { BeforeChange?.Invoke(); _dragChanged = true; }
            var q = Snap(w, _groupAnchor);
            var a0 = _groupStart[_groupAnchor];
            double dx = q.X - a0.X, dy = q.Y - a0.Y;
            foreach (var kv in _groupStart)
                if (Truss.HasNode(kv.Key))
                {
                    double nx = Symmetry && OnAxis(kv.Value.X) ? kv.Value.X : kv.Value.X + dx;
                    Truss.MoveNode(kv.Key, new Vec3(nx, kv.Value.Y + dy, 0));
                }
            if (_groupMirror is not null)
                foreach (var kv in _groupMirror)
                    if (Truss.HasNode(kv.Key))
                    {
                        var src = _groupStart[kv.Value];
                        Truss.MoveNode(kv.Key, new Vec3(Mir(src.X + dx), src.Y + dy, 0));
                    }
            Result = null;
            Design = null;
            InvalidateVisual();
            StatusText?.Invoke($"Δx = {Mm(dx)} mm   Δy = {Mm(dy)} mm   ({_groupStart.Count} {(Lang.Dutch ? "knopen" : "nodes")})");
            return;
        }
        if (Mode == EditMode.Select && !_dragging)
        {
            bool vrij = NodeAt(s) is null;
            Cursor = vrij && OpAs(s) ? Cursors.SizeWE
                   : vrij && !ReadOnly && LoadArrowAt(s) is not null ? Cursors.Hand
                   : vrij && !ReadOnly && MemberAt(s) is null && OnCircle(s) is not null ? Cursors.SizeAll
                   : null;
        }
        if (_dragging && SelectedNode is not null && e.LeftButton == MouseButtonState.Pressed)
        {
            if (!_dragChanged) { BeforeChange?.Invoke(); _dragChanged = true; }
            var q = Snap(w, SelectedNode);
            if (_dragOnAxis) q.X = Axis;
            Truss.MoveNode(SelectedNode, new Vec3(q.X, q.Y, 0));
            if (_dragMirror is not null && Truss.HasNode(_dragMirror)) Truss.MoveNode(_dragMirror, new Vec3(Mir(q.X), q.Y, 0));
            Result = null;
            Design = null;
            InvalidateVisual();
            StatusText?.Invoke($"{SelectedNode}: x = {Mm(q.X)} mm   y = {Mm(q.Y)} mm");
            return;
        }
        if (Mode is EditMode.Node or EditMode.Member && !ReadOnly)
        {
            var sn = Target(w);
            string extra = PendingNode is not null && Truss.HasNode(PendingNode)
                ? $"   L = {Mm(Math.Sqrt(Math.Pow(sn.X - Truss.P(PendingNode).X, 2) + Math.Pow(sn.Y - Truss.P(PendingNode).Y, 2)))} mm   (Shift = 15° steps)"
                : "";
            StatusText?.Invoke($"x = {Mm(sn.X)} mm   y = {Mm(sn.Y)} mm{extra}");
            InvalidateVisual();
        }
        else StatusText?.Invoke($"x = {Mm(w.X)} mm   y = {Mm(w.Y)} mm");
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_panStart is not null && (e.ChangedButton == MouseButton.Right || e.ChangedButton == MouseButton.Middle))
        {
            _panStart = null;
            ReleaseMouseCapture();
            return;
        }
        if (_asSlepen && e.ChangedButton == MouseButton.Left)
        {
            _asSlepen = false;
            _guideX = _guideY = null;
            ReleaseMouseCapture();
            AxisMoved?.Invoke(Axis);
            InvalidateVisual();
            return;
        }
        if (_loadDrag is string bron && e.ChangedButton == MouseButton.Left)
        {
            _loadDrag = null;
            ReleaseMouseCapture();
            var doel = NodeAt(e.GetPosition(this));
            if (doel is not null && doel != bron && Truss.Loads.TryGetValue(bron, out var f))
            {
                BeforeChange?.Invoke();
                Truss.Loads.Remove(bron);
                var oud = Truss.Loads.TryGetValue(doel, out var g) ? g : new Vec3(0, 0, 0);
                Truss.AddLoad(doel, oud.X + f.X, oud.Y + f.Y, oud.Z + f.Z);
                Result = null;
                Design = null;
                SelectNode(doel);
                Changed?.Invoke($"Load moved from {bron} to {doel}");
            }
            InvalidateVisual();
            return;
        }
        if (_circleDrag && e.ChangedButton == MouseButton.Left)
        {
            _circleDrag = false;
            _guideX = _guideY = null;
            ReleaseMouseCapture();
            if (_circleChanged && Truss.Eisen is Requirements eis && _circleIdx < eis.Cirkels.Count)
            {
                var c = eis.Cirkels[_circleIdx];
                Changed?.Invoke($"Heating element moved to ({Mm(c.X)}; {Mm(c.Y)}) mm");
            }
            InvalidateVisual();
            return;
        }
        if (_boxStart is Point b0 && e.ChangedButton == MouseButton.Left)
        {
            ReleaseMouseCapture();
            if ((e.GetPosition(this) - b0).Length < 4) { _boxStart = null; InvalidateVisual(); return; }   // just a click on empty space
            _boxEnd = e.GetPosition(this);
            FinishBox();
            if (!HasMultiSelection && SelectedNode is null && SelectedMember is null)
                StatusText?.Invoke(Lang.Dutch ? "Niets in het selectievak" : "Nothing inside the selection box");
            InvalidateVisual();
            return;
        }
        if (_groupDrag && e.ChangedButton == MouseButton.Left)
        {
            _groupDrag = false;
            _guideX = _guideY = null;
            ReleaseMouseCapture();
            if (_dragChanged && _groupStart is not null && _groupAnchor is not null && Truss.HasNode(_groupAnchor))
            {
                var p = Truss.P(_groupAnchor);
                var a0 = _groupStart[_groupAnchor];
                Changed?.Invoke($"{_groupStart.Count} nodes moved by ({Mm(p.X - a0.X)}; {Mm(p.Y - a0.Y)}) mm");
                SelectMany(_groupStart.Keys, _selM);
            }
            else if (!_dragChanged && _groupAnchor is not null) SelectNode(_groupAnchor);   // a click without moving: just that node
            _groupStart = null;
            _groupMirror = null;
            _groupAnchor = null;
            return;
        }
        if (_dragging && e.ChangedButton == MouseButton.Left)
        {
            _dragging = false;
            _guideX = _guideY = null;
            ReleaseMouseCapture();
            if (_dragChanged && SelectedNode is not null)
            {
                var p = Truss.P(SelectedNode);
                Changed?.Invoke($"Node {SelectedNode} moved to ({Mm(p.X)}; {Mm(p.Y)}) mm" + (_dragMirror is not null ? $" (mirror {_dragMirror} too)" : ""));
            }
            _dragMirror = null;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_boxStart is not null) { _boxStart = null; ReleaseMouseCapture(); }
            ClearSelection();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    // ------------------------------------------------------------------ text helpers
    FormattedText Tekst(string s, double grootte, Brush kleur, bool vet = false) =>
        new(Lang.T(s), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, vet ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            grootte, kleur, _dpi);

    void TekstOp(DrawingContext dc, string s, Point p, double grootte, Brush kleur, bool midden = false, bool vlak = false, bool vet = false)
    {
        var ft = Tekst(s, grootte, kleur, vet);
        var o = midden ? new Point(p.X - ft.Width / 2, p.Y - ft.Height / 2) : p;
        if (vlak) dc.DrawRoundedRectangle(Kleuren.WitDoor, null, new Rect(o.X - 3, o.Y, ft.Width + 6, ft.Height), 3, 3);
        dc.DrawText(ft, o);
    }

    static string Getal(double v) => v.ToString("0.###", CultureInfo.CurrentCulture);

    // ------------------------------------------------------------------ render
    protected override void OnRender(DrawingContext dc)
    {
        TekenAchtergrond(dc);
        TekenRaster(dc);
        if (ToonEisen && Truss.Eisen is Requirements e) TekenEisen(dc, e);
        if (Symmetry) TekenSymmetrie(dc);
        TekenProbleemStaven(dc);
        TekenStaven(dc);
        TekenOpleggingen(dc);
        TekenLasten(dc);
        if (Result is not null && ToonKrachten && !ShowDeformed) TekenReacties(dc, Result);
        TekenKnopen(dc);
        TekenProbleemKnopen(dc);
        TekenTekenhulp(dc);
        TekenOverlay(dc);
        TekenSelectievak(dc);
    }

    /// <summary>What is wrong with the model (failed requirements, a mechanism, loose nodes ...): drawn in red so you see where.</summary>
    public IReadOnlyList<Problem> Problemen { get; set; } = Array.Empty<Problem>();

    static readonly Brush ProbleemGloed = Kleuren.B("#e53935", 0.30);
    static readonly Brush ProbleemRood = Kleuren.B("#d32f2f");
    static readonly Pen ProbleemRing = Kleuren.P(Kleuren.B("#d32f2f"), 2.2, 3, 2);

    void TekenProbleemStaven(DrawingContext dc)
    {
        if (Problemen.Count == 0) return;
        var ms = Problemen.Where(p => !p.IsWarning).SelectMany(p => p.Members).ToHashSet();
        var ws = Problemen.Where(p => p.IsWarning).SelectMany(p => p.Members).Where(m => !ms.Contains(m)).ToHashSet();
        foreach (var (set, br) in new[] { (ms, ProbleemGloed), (ws, Kleuren.B("#ef6c00", 0.28)) })
            foreach (var m in set)
            {
                if (!Truss.HasNode(m.A) || !Truss.HasNode(m.B)) continue;
                dc.DrawLine(new Pen(br, 16) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, ToScreen(Pos(m.A)), ToScreen(Pos(m.B)));
            }
    }

    void TekenProbleemKnopen(DrawingContext dc)
    {
        if (Problemen.Count == 0) return;
        var ns = Problemen.Where(p => !p.IsWarning).SelectMany(p => p.Nodes).Distinct().Where(Truss.HasNode).ToList();
        if (ns.Count > Truss.NodeCount * 0.8 && ns.Count > 6) ns.Clear();          // "the whole truss": the banner says it, no rings everywhere
        foreach (var n in ns)
        {
            var s = ToScreen(Pos(n));
            dc.DrawEllipse(ProbleemGloed, ProbleemRing, s, 12, 12);
            TekstOp(dc, "!", s + new Vector(8, 4), 12, ProbleemRood, vet: true);
        }
        // a short banner top left: how many problems, where to read them
        int fouten = Problemen.Count(p => !p.IsWarning);
        if (fouten == 0) return;
        string tekst = Lang.Dutch
            ? $"⚠  {fouten} {(fouten == 1 ? "probleem" : "problemen")} in het model: rood gemarkeerd (details in Eisen / Info; klik een rij om ze te selecteren)"
            : $"⚠  {fouten} problem{(fouten == 1 ? "" : "s")} in the model: marked in red (details in Requirements / Info; click a row to select them)";
        var ft = Tekst(tekst, 12, Brushes.White, true);
        var r = new Rect(10, 10, ft.Width + 16, ft.Height + 8);
        dc.DrawRoundedRectangle(Kleuren.B("#c62828", 0.92), null, r, 5, 5);
        dc.DrawText(ft, new Point(18, 14));
    }

    static readonly Brush VakVulling = Kleuren.B("#2e86de", 0.10);
    static readonly Brush VakVullingRaak = Kleuren.B("#43a047", 0.10);
    static readonly Pen VakPen = Kleuren.P(Kleuren.B("#2e86de"), 1.2);
    static readonly Pen VakPenRaak = Kleuren.P(Kleuren.B("#43a047"), 1.2, 5, 3);

    /// <summary>Left to right: blue solid box (fully inside). Right to left: green dashed box (touching).</summary>
    void TekenSelectievak(DrawingContext dc)
    {
        if (_loadDrag is string bron && LoadArrow(bron) is { } pijl)
        {
            // ghost of the load arrow under the mouse; ring on the node it will go to
            var kop = ToScreen(_cursor.X, _cursor.Y);
            if (NodeAt(kop) is string doel && doel != bron) { kop = ToScreen(Pos(doel)); dc.DrawEllipse(null, Kleuren.SelectiePen, kop, 10, 10); }
            var v = (pijl.head - pijl.tail) / 1.3;
            Pijl(dc, kop - v, kop, Kleuren.B("#ef6c00", 0.55), 2.2);
        }
        if (_boxStart is not Point a || (_boxEnd - a).Length < 4) return;
        var r = new Rect(a, _boxEnd);
        bool raken = _boxEnd.X < a.X;
        dc.DrawRectangle(raken ? VakVullingRaak : VakVulling, raken ? VakPenRaak : VakPen, r);
    }

    // ------------------------------------------------------------------ backgrounds
    Rect Scherm => new(0, 0, ActualWidth, ActualHeight);

    double Vloer => Truss.Eisen is not null ? -0.06 : 0.0;

    void Lucht(DrawingContext dc, string boven, string onder)
    {
        var g = new LinearGradientBrush(Kleuren.C(boven), Kleuren.C(onder), 90);
        g.Freeze();
        dc.DrawRectangle(g, null, Scherm);
    }

    void TekenAchtergrond(DrawingContext dc)
    {
        double vy = ToScreen(0, Vloer).Y;
        switch (Backdrop)
        {
            case Backdrop.Workshop:
            {
                Lucht(dc, "#f4f1ec", "#ebe6de");
                // wall panels
                var paneel = Kleuren.P(Kleuren.B("#d8d0c4", 0.6), 1);
                double st = 0.6;
                var lb = ToWorld(new Point(0, ActualHeight));
                var rt = ToWorld(new Point(ActualWidth, 0));
                for (double x = Math.Floor(lb.X / st) * st; x <= rt.X; x += st)
                    dc.DrawLine(paneel, ToScreen(x, Vloer), new Point(ToScreen(x, 0).X, 0));
                // pegboard with tools on the left of the work area
                var pb = new Rect(ToScreen(-0.75, 1.15), ToScreen(-0.2, 0.55));
                if (pb.Right > 0)
                {
                    dc.DrawRoundedRectangle(Kleuren.B("#c9a16b", 0.55), Kleuren.P(Kleuren.B("#9a7b3c", 0.6), 1), pb, 4, 4);
                    for (double y = pb.Top + 8; y < pb.Bottom; y += 12)
                        for (double x = pb.Left + 8; x < pb.Right; x += 12)
                            dc.DrawEllipse(Kleuren.B("#7a5c2e", 0.35), null, new Point(x, y), 1.2, 1.2);
                }
                // floor
                if (vy < ActualHeight)
                {
                    dc.DrawRectangle(Kleuren.B("#cfc8bd"), null, new Rect(0, vy, ActualWidth, Math.Max(0, ActualHeight - vy)));
                    dc.DrawLine(Kleuren.P(Kleuren.B("#a89f92"), 2), new Point(0, vy), new Point(ActualWidth, vy));
                    var voeg = Kleuren.P(Kleuren.B("#b7aea1", 0.7), 1);
                    for (double x = Math.Floor(lb.X / 0.4) * 0.4; x <= rt.X; x += 0.4)
                        dc.DrawLine(voeg, ToScreen(x, Vloer), new Point(ToScreen(x, 0).X, ActualHeight));
                }
                break;
            }
            case Backdrop.Greenhouse:
            {
                Lucht(dc, "#cfe6fb", "#f3fbff");
                double x0 = 0, x1 = 1.2, ym = 1.2;
                if (Truss.Eisen is Requirements e) { x0 = e.Bouwruimte.X0; x1 = e.Bouwruimte.X1; ym = e.Bouwruimte.YMax; }
                else if (Truss.NodeCount > 0) { var b = Truss.BBox(); x0 = b.x0; x1 = b.x1; ym = b.y1; }
                double l = x0 - 0.18, r = x1 + 0.18, goot = ym + 0.08, nok = ym + 0.08 + (r - l) * 0.28;
                var glas = new StreamGeometry();
                using (var c = glas.Open())
                {
                    c.BeginFigure(ToScreen(l, Vloer), true, true);
                    c.LineTo(ToScreen(l, goot), true, false);
                    c.LineTo(ToScreen((l + r) / 2, nok), true, false);
                    c.LineTo(ToScreen(r, goot), true, false);
                    c.LineTo(ToScreen(r, Vloer), true, false);
                }
                glas.Freeze();
                dc.DrawGeometry(Kleuren.B("#e9f7f4", 0.65), Kleuren.P(Kleuren.B("#8aa0a8"), 2.2), glas);
                var roede = Kleuren.P(Kleuren.B("#8aa0a8", 0.7), 1);
                for (double x = l + 0.3; x < r - 0.05; x += 0.3)
                {
                    double top = goot + (nok - goot) * (1 - Math.Abs(x - (l + r) / 2) / ((r - l) / 2));
                    dc.DrawLine(roede, ToScreen(x, Vloer), ToScreen(x, top));
                }
                dc.DrawLine(roede, ToScreen(l, goot), ToScreen(r, goot));
                // soil and plants
                if (vy < ActualHeight)
                {
                    dc.DrawRectangle(Kleuren.B("#8d6e4f"), null, new Rect(0, vy, ActualWidth, Math.Max(0, ActualHeight - vy)));
                    var rnd = new Random(7);
                    for (double x = l - 1.5; x < r + 1.5; x += 0.13)
                    {
                        if (Truss.Eisen is not null && x > -0.02 && x < (Truss.Eisen?.Pallet.Breedte ?? 0) + 0.02) continue;
                        double hgt = 0.06 + rnd.NextDouble() * 0.12;
                        var basis = ToScreen(x, Vloer);
                        dc.DrawLine(Kleuren.P(Kleuren.B("#4e7d32"), 1.5), basis, ToScreen(x, Vloer + hgt));
                        dc.DrawEllipse(Kleuren.B("#6aa84f", 0.9), null, ToScreen(x - 0.02, Vloer + hgt * 0.7), 0.035 * _scale, 0.018 * _scale);
                        dc.DrawEllipse(Kleuren.B("#7cbf5a", 0.9), null, ToScreen(x + 0.02, Vloer + hgt * 0.9), 0.03 * _scale, 0.016 * _scale);
                    }
                }
                break;
            }
            case Backdrop.Quay:
            {
                Lucht(dc, "#bcdcf5", "#eef7ff");
                double kade = 0.25;
                if (Truss.Eisen is Requirements e && e.VrijeRuimtes.FirstOrDefault(r => r.Y1 <= 1e-9) is FreeSpace w) kade = w.X0;
                double top = Vloer;
                var kx = ToScreen(kade, top).X;
                // water
                double wy = ToScreen(0, top - 0.12).Y;
                dc.DrawRectangle(Kleuren.B("#3f88c5", 0.85), null, new Rect(kx, wy, Math.Max(0, ActualWidth - kx), Math.Max(0, ActualHeight - wy)));
                var golf = Kleuren.P(Kleuren.B("#ffffff", 0.5), 1.2);
                for (double y = wy + 6; y < ActualHeight; y += 14)
                    for (double x = kx + ((y / 14) % 2) * 12; x < ActualWidth; x += 28)
                        dc.DrawLine(golf, new Point(x, y), new Point(x + 10, y));
                // quay wall
                dc.DrawRectangle(Kleuren.B("#9e9e9e"), Kleuren.P(Kleuren.B("#6d6d6d"), 1.5), new Rect(-5, ToScreen(0, top).Y, kx + 5, Math.Max(0, ActualHeight)));
                var blok = Kleuren.P(Kleuren.B("#7d7d7d", 0.6), 1);
                for (double y = ToScreen(0, top).Y + 16; y < ActualHeight; y += 16) dc.DrawLine(blok, new Point(0, y), new Point(kx, y));
                dc.DrawRectangle(Kleuren.B("#f2c94c"), null, new Rect(kx - 6, ToScreen(0, top).Y, 6, 10));
                break;
            }
            case Backdrop.Sky:
            {
                Lucht(dc, "#7fb5e8", "#e8f3ff");
                var zon = new Point(ActualWidth * 0.85, ActualHeight * 0.15);
                dc.DrawEllipse(Kleuren.B("#fff3b0", 0.6), null, zon, 46, 46);
                dc.DrawEllipse(Kleuren.B("#ffe066"), null, zon, 26, 26);
                foreach (var (fx, fy) in new[] { (0.2, 0.18), (0.55, 0.1), (0.4, 0.3) })
                {
                    var c = new Point(ActualWidth * fx, ActualHeight * fy);
                    foreach (var (dx, dy, r) in new[] { (0.0, 0.0, 22.0), (24, 4, 18), (-22, 6, 16), (8, -10, 18) })
                        dc.DrawEllipse(Kleuren.B("#ffffff", 0.8), null, new Point(c.X + dx, c.Y + dy), r * 1.4, r);
                }
                if (vy < ActualHeight) dc.DrawRectangle(Kleuren.B("#a5c882"), null, new Rect(0, vy, ActualWidth, Math.Max(0, ActualHeight - vy)));
                break;
            }
            case Backdrop.Blueprint:
                dc.DrawRectangle(Kleuren.B("#0d3b66"), null, Scherm);
                break;
            case Backdrop.Image:
                dc.DrawRectangle(Kleuren.Achtergrond, null, Scherm);
                if (BackdropImage is not null)
                {
                    var r = BackdropRect;
                    dc.PushOpacity(0.75);
                    dc.DrawImage(BackdropImage, new Rect(ToScreen(r.X, r.Y + r.Height), ToScreen(r.X + r.Width, r.Y)));
                    dc.Pop();
                }
                break;
            default:
                dc.DrawRectangle(Kleuren.Achtergrond, null, Scherm);
                break;
        }
    }

    void TekenRaster(DrawingContext dc)
    {
        bool licht = Backdrop is Backdrop.Workshop or Backdrop.Greenhouse or Backdrop.Quay or Backdrop.Sky or Backdrop.Image;
        var fijnPen = Dark ? Kleuren.P(Kleuren.B("#ffffff", 0.07), 1) : licht ? Kleuren.P(Kleuren.B("#1f3b5c", 0.035), 1) : Kleuren.RasterPen;
        var hoofdPen = Dark ? Kleuren.P(Kleuren.B("#ffffff", 0.18), 1) : licht ? Kleuren.P(Kleuren.B("#1f3b5c", 0.08), 1) : Kleuren.RasterHoofdPen;
        var tekst = Dark ? Kleuren.B("#cfe3ff", 0.8) : Kleuren.TekstZacht;
        double st = GridStep(), fijn = st / 5;
        var lb = ToWorld(new Point(0, ActualHeight));
        var rt = ToWorld(new Point(ActualWidth, 0));
        if (fijn * _scale >= 8)
        {
            for (double x = Math.Floor(lb.X / fijn) * fijn; x <= rt.X; x += fijn)
                dc.DrawLine(fijnPen, new Point(ToScreen(x, 0).X, 0), new Point(ToScreen(x, 0).X, ActualHeight));
            for (double y = Math.Floor(lb.Y / fijn) * fijn; y <= rt.Y; y += fijn)
                dc.DrawLine(fijnPen, new Point(0, ToScreen(0, y).Y), new Point(ActualWidth, ToScreen(0, y).Y));
        }
        bool mm = st < 5;
        for (double x = Math.Floor(lb.X / st) * st; x <= rt.X; x += st)
        {
            double sx = ToScreen(x, 0).X;
            dc.DrawLine(hoofdPen, new Point(sx, 0), new Point(sx, ActualHeight));
            TekstOp(dc, mm ? Getal(Math.Round(x * 1000, 6)) : Getal(Math.Round(x, 9)), new Point(sx + 2, ActualHeight - 16), 10, tekst);
        }
        for (double y = Math.Floor(lb.Y / st) * st; y <= rt.Y; y += st)
        {
            double sy = ToScreen(0, y).Y;
            dc.DrawLine(hoofdPen, new Point(0, sy), new Point(ActualWidth, sy));
            TekstOp(dc, mm ? Getal(Math.Round(y * 1000, 6)) : Getal(Math.Round(y, 9)), new Point(3, sy - 14), 10, tekst);
        }
        TekstOp(dc, mm ? "mm" : "m", new Point(ActualWidth - 26, ActualHeight - 16), 10, tekst, vet: true);
        var o = ToScreen(0, 0);
        var asPen = Dark ? Kleuren.P(Kleuren.B("#ffffff", 0.4), 1) : Kleuren.AsPen;
        dc.DrawLine(asPen, new Point(o.X, 0), new Point(o.X, ActualHeight));
        dc.DrawLine(asPen, new Point(0, o.Y), new Point(ActualWidth, o.Y));
    }

    Rect WereldRect(double x0, double y0, double x1, double y1) => new(ToScreen(x0, y0), ToScreen(x1, y1));

    void TekenEisen(DrawingContext dc, Requirements e)
    {
        dc.DrawRectangle(Kleuren.Pallet, Kleuren.PalletPen, WereldRect(0, -0.06, e.Pallet.Breedte, -0.012));
        for (double x = 0.05; x < e.Pallet.Breedte; x += 0.1)
            dc.DrawLine(Kleuren.P(Kleuren.B("#9a7b3c", 0.35), 1), ToScreen(x, -0.06), ToScreen(x, -0.012));
        foreach (var g in e.Grondplaten)
        {
            if (g.X1 - g.X0 <= 0.02 + 1e-9)
            {
                // a single bolt: small plate, the bolt head and its distance from the nearest pallet edge
                double bx = Requirements.Mid(g), rb = Math.Max(3, 0.006 * _scale);
                dc.DrawRectangle(Kleuren.Plaat, Kleuren.OplegPen, WereldRect(bx - 0.02, -0.012, bx + 0.02, 0));
                dc.DrawEllipse(Kleuren.B("#2b3540"), null, ToScreen(bx, -0.006), rb, rb);
                double rand = Math.Min(bx, e.Pallet.Breedte - bx);
                var pt = ToScreen(bx, -0.06);
                TekstOp(dc, $"bolt {rand * 1000:0.#}", new Point(pt.X, pt.Y + 9), 10, Kleuren.B("#4d5a66"), midden: true);
                continue;
            }
            dc.DrawRectangle(Kleuren.Plaat, Kleuren.OplegPen, WereldRect(g.X0, -0.012, g.X1, 0));
            foreach (double bx in new[] { g.X0 + 0.02, g.X1 - 0.02 })
                if (g.X1 - g.X0 > 0.05) dc.DrawEllipse(Kleuren.B("#4d5a66"), null, ToScreen(bx, -0.006), Math.Max(2, 0.005 * _scale), Math.Max(2, 0.005 * _scale));
        }
        var geplaatst = Truss is null ? e.VrijeRuimtes : e.PlacedFreeSpaces(Truss);
        for (int i = 0; i < geplaatst.Count; i++)
        {
            var r = geplaatst[i];
            bool water = r.Y1 <= 1e-9;
            if (r.Schuift && !water)
            {
                // where the free space may lie: a dashed outline from the leftmost to the rightmost position
                var bereik = WereldRect(r.SchuifMin, r.Y0, r.SchuifMax + (r.X1 - r.X0), r.Y1);
                var stip = new Pen(Kleuren.B("#2e86de", 0.55), 1) { DashStyle = DashStyles.Dash };
                dc.DrawRectangle(null, stip, bereik);
                double wl = r.X0 - e.Bouwruimte.X0, wr = e.Bouwruimte.X1 - r.X1;
                var pl = ToScreen((e.Bouwruimte.X0 + r.X0) / 2, r.Y1 * 0.5);
                var pr = ToScreen((r.X1 + e.Bouwruimte.X1) / 2, r.Y1 * 0.5);
                TekstOp(dc, $"wall {wl * 1000:0.#}", pl, 10, Kleuren.VrijTekst, midden: true, vlak: true);
                TekstOp(dc, $"wall {wr * 1000:0.#}", pr, 10, Kleuren.VrijTekst, midden: true, vlak: true);
            }
            var rect = WereldRect(r.X0, r.Y0, r.X1, r.Y1);
            dc.DrawRectangle(water ? Kleuren.Water : Kleuren.Vrij, Kleuren.VrijPen, rect);
            if (!water)
            {
                var arcering = Kleuren.P(Kleuren.B("#2e86de", 0.18), 1);
                dc.PushClip(new RectangleGeometry(rect));
                for (double k = -rect.Height; k < rect.Width; k += 14)
                    dc.DrawLine(arcering, new Point(rect.X + k, rect.Bottom), new Point(rect.X + k + rect.Height, rect.Top));
                dc.Pop();
                TekstOp(dc, $"keep clear {(r.X1 - r.X0) * 1000:0} × {(r.Y1 - r.Y0) * 1000:0}", new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2),
                        11, Kleuren.VrijTekst, midden: true, vlak: true);
                if (r.Schuift)
                    TekstOp(dc, "may lie anywhere between the bolts", new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2 + 18),
                            10, Kleuren.VrijTekst, midden: true, vlak: true);
            }
        }
        foreach (var c in e.Cirkels)
            dc.DrawEllipse(Kleuren.Cirkel, Kleuren.CirkelPen, ToScreen(c.X, c.Y), c.D / 2 * _scale, c.D / 2 * _scale);
        var b = e.Bouwruimte;
        var g0 = new StreamGeometry();
        using (var ctx = g0.Open())
        {
            ctx.BeginFigure(ToScreen(b.X0, 0), false, false);
            ctx.LineTo(ToScreen(b.X0, b.YMax), true, false);
            ctx.LineTo(ToScreen(b.X1, b.YMax), true, false);
            ctx.LineTo(ToScreen(b.X1, 0), true, false);
        }
        g0.Freeze();
        dc.DrawGeometry(null, Kleuren.EisPen, g0);
        TekstOp(dc, $"max. height {b.YMax * 1000:0} mm", ToScreen(b.X0 + 0.01, b.YMax) + new Vector(2, -16), 10.5, Kleuren.Eis, vlak: true);
        if (e.Eigen)
        {
            // own project: every force as an arrow into its point, with its size
            foreach (var k in e.Krachten)
            {
                double tot = Math.Max(k.Total, 1e-9);
                var richting = new Vector(k.KgX / tot, -k.Kg / tot);           // world direction of the force
                var punt = ToScreen(k.X, k.Y);
                var staart = ToScreen(k.X - richting.X * 0.14, k.Y - richting.Y * 0.14);
                Pijl(dc, staart, punt, Kleuren.Eis, 1.8);
                dc.DrawEllipse(null, Kleuren.P(Kleuren.Eis, 1.4), punt, 4, 4);
                string kracht = Math.Abs(k.KgX) > 1e-9 ? $"{k.Kg:0.#} kg ↓  {Math.Abs(k.KgX):0.#} kg {(k.KgX > 0 ? "→" : "←")}" : $"{k.Kg:0.#} kg";
                TekstOp(dc, (k.Naam.Length > 0 ? k.Naam + ": " : "") + kracht, staart + new Vector(6, -8), 11, Kleuren.Eis, vlak: true);
            }
            return;
        }
        var lp = e.Lastpunt;
        double y0 = lp.Soort == "haak" ? lp.YMin : (e.Cirkels.Count > 0 ? e.Cirkels[0].Y : lp.YMin);
        Pijl(dc, ToScreen(lp.X, y0), ToScreen(lp.X, y0 - 0.14), Kleuren.Eis, 1.6);
        TekstOp(dc, $"{e.Massa:0.#} kg", ToScreen(lp.X, y0 - 0.08) + new Vector(5, 0), 11, Kleuren.Eis, vlak: true);
    }

    void TekenSymmetrie(DrawingContext dc)
    {
        double sx = ToScreen(Axis, 0).X;
        dc.DrawLine(Kleuren.SymmetriePen, new Point(sx, 0), new Point(sx, ActualHeight));
        TekstOp(dc, $"symmetry  x = {Axis * 1000:0} mm", new Point(sx + 6, 34), 10.5, Kleuren.Symmetrie, vlak: true, vet: true);
        if (!ReadOnly && Mode == EditMode.Select)
            TekstOp(dc, "drag to move", new Point(sx + 6, 52), 9.5, Kleuren.Symmetrie, vlak: true);
        if (_asSlepen) dc.DrawLine(Kleuren.P(Kleuren.Symmetrie, 3.0), new Point(sx, 0), new Point(sx, ActualHeight));
    }

    // ------------------------------------------------------------------ members
    MemberEval? Eval(Member m) => Design?.Members.FirstOrDefault(x => x.Member == m);

    Profiel? ProfileOf(Member m) => Truss.Profiles.TryGetValue(m, out var n) ? Profielen.Zoek(n) : null;

    Color MemberColor(Member m, double fmax)
    {
        var plain = Dark ? Kleuren.C("#e8f1ff") : Kleuren.C("#34495e");
        double? N = Result is not null && Result.Forces.TryGetValue(m, out var n) ? n : null;
        switch (ColorBy)
        {
            case ColorMode.Force:
                return N is double f ? Kleuren.Sample(Kleuren.ForceScale, f / fmax) : plain;
            case ColorMode.Utilisation:
                if (Eval(m) is MemberEval ev && ev.HasProfile) return Kleuren.Sample(Kleuren.UtilScale, ev.Util);
                return N is double f2 ? Kleuren.Sample(Kleuren.UtilScale, Math.Abs(f2) / fmax) : plain;
            case ColorMode.Material:
                var p = ProfileOf(m);
                return p is null ? Kleuren.C("#8a96a3") : Kleuren.MetalColor(DesignCheck.MaterialOf(p, DefaultMaterial ?? Materialen.Alle[0]));
            default:
                return plain;
        }
    }

    bool UtilFromDesign => Design is not null && Design.Members.Any(x => x.HasProfile);

    void TekenStaven(DrawingContext dc)
    {
        var res = Result;
        double fmax = Math.Max(res?.MaxAbsForce ?? 1.0, 1e-9);
        bool labels = ToonLabels && Truss.Members.Count <= 160;
        if (ShowDeformed && DeformFactor > 0)
            foreach (var m in Truss.Members)
                dc.DrawLine(Kleuren.OrigineelPen, ToScreen(Truss.P(m.A)), ToScreen(Truss.P(m.B)));
        foreach (var m in Truss.Members)
        {
            var a = ToScreen(Pos(m.A));
            var b = ToScreen(Pos(m.B));
            var kleur = MemberColor(m, fmax);
            var prof = ShowProfiles ? ProfileOf(m) : null;
            double dikte = 2.2;
            if (prof is not null) dikte = Math.Clamp(prof.H / 1000.0 * _scale, 3.0, 22.0);
            else if (res is not null && res.Forces.TryGetValue(m, out double N0) && ColorBy is ColorMode.Force or ColorMode.Utilisation)
                dikte = 1.6 + 4.0 * Math.Abs(N0) / fmax;
            if (IsSelected(m)) dc.DrawLine(Kleuren.P(Kleuren.Selectie, dikte + 7), a, b);
            var rand = Kleuren.Darker(kleur, 0.55);
            dc.DrawLine(new Pen(Kleuren.B(rand), dikte + 1.6) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat }, a, b);
            dc.DrawLine(new Pen(Kleuren.B(kleur), dikte) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat }, a, b);
            if (prof is not null && prof.Vorm is "U" or "hoek" or "2U" or "2L" && dikte >= 6)
            {
                // flange edge line: shows the open side of an open profile in elevation
                var d = b - a;
                if (d.Length > 1)
                {
                    d.Normalize();
                    var nrm = new Vector(-d.Y, d.X) * (dikte / 2 - 1.5);
                    dc.DrawLine(Kleuren.P(Kleuren.B(rand, 0.8), 1), a + nrm, b + nrm);
                    if (prof.Vorm is "U" or "2U") dc.DrawLine(Kleuren.P(Kleuren.B(rand, 0.8), 1), a - nrm, b - nrm);
                }
            }
            if (ShowProfiles && Eval(m)?.Splice is SplicePlan sp) TekenLas(dc, a, b, sp, dikte, Truss.Length(m) * 1000);
            if (!ShowDeformed && Eval(m) is MemberEval kev && kev.Buckles) TekenKnik(dc, a, b, dikte);
            var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            double lenPx = (b - a).Length;
            if (prof is not null && lenPx > 50) TekenDoorsnede(dc, prof, mid, Kleuren.Darker(Kleuren.MetalColor(DesignCheck.MaterialOf(prof, DefaultMaterial ?? Materialen.Alle[0])), 0.85));
            if (labels && lenPx > 36)
            {
                var regels = new List<string>();
                if (ShowMemberNames && Labels is not null && Labels.TryGetValue(m, out var naam)) regels.Add(naam);
                // short members: only the most important value, so labels do not pile up
                bool kort = lenPx < 110;
                if (kort && regels.Count > 0 && ColorBy != ColorMode.Utilisation) { }
                else if (ToonKrachten && res is not null && res.Forces.TryGetValue(m, out double N))
                {
                    if (ColorBy == ColorMode.Utilisation && Eval(m) is MemberEval ev && ev.HasProfile) regels.Add($"{ev.Util * 100:0}%");
                    else regels.Add(N.ToString("+0.000;-0.000;0", CultureInfo.CurrentCulture) + " kN");
                }
                if (prof is not null && ShowProfiles && !kort) regels.Add(Tr.ProfileShort(prof));
                if (regels.Count > 0)
                {
                    var pos = prof is not null && lenPx > 50 ? mid + new Vector(0, 22) : mid;
                    TekstOp(dc, string.Join("  ", regels), pos, 10.5, Kleuren.B(Kleuren.Darker(kleur, 0.7)), midden: true, vlak: true);
                }
            }
        }
    }

    /// <summary>A member that buckles: its buckled shape (half sine wave) as a dashed red line beside it, and a warning label.</summary>
    void TekenKnik(DrawingContext dc, Point a, Point b, double dikte)
    {
        var d = b - a;
        double len = d.Length;
        if (len < 16) return;
        d.Normalize();
        var n = new Vector(-d.Y, d.X);
        if (n.Y > 0) n = -n;                                   // bow to the upper side (away from the labels below)
        double amp = Math.Min(0.07 * len, 10) + dikte / 2 + 2;
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(a, false, false);
            const int stappen = 24;
            for (int i = 1; i <= stappen; i++)
            {
                double s = (double)i / stappen;
                x.LineTo(a + d * (s * len) + n * (amp * Math.Sin(Math.PI * s)), true, true);
            }
        }
        g.Freeze();
        var rood = Kleuren.B("#d62828");
        dc.DrawGeometry(null, new Pen(rood, 1.6) { DashStyle = new DashStyle(new[] { 3.0, 2.0 }, 0) }, g);
        // the label only where there is room for it (short members: the red bow says enough)
        if (len > 90) TekstOp(dc, "⚠ " + Lang.T("buckles"), a + d * (len / 2) + n * (amp + 9), 9.5, rood, midden: true, vlak: true);
    }

    /// <summary>Splice of a long member (made of several strips): the splice plate over the joint, the joint line and the bolts.</summary>
    void TekenLas(DrawingContext dc, Point a, Point b, SplicePlan sp, double dikte, double Lmm)
    {
        var d = b - a;
        double len = d.Length;
        if (len < 1 || Lmm <= 0) return;
        d.Normalize();
        var n = new Vector(-d.Y, d.X);
        double pxPerMm = len / Lmm;
        double hl = Math.Max(5, sp.PlateLength / 2 * pxPerMm), hw = dikte / 2 + 2.5;
        foreach (var pos in sp.Positions)
        {
            var c = a + d * (pos * pxPerMm);
            var g = new StreamGeometry();
            using (var x = g.Open())
            {
                x.BeginFigure(c - d * hl + n * hw, true, true);
                x.LineTo(c + d * hl + n * hw, true, false);
                x.LineTo(c + d * hl - n * hw, true, false);
                x.LineTo(c - d * hl - n * hw, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(Kleuren.B("#cfd6de", 0.95), Kleuren.P(Kleuren.B("#4d5a66"), 1), g);
            dc.DrawLine(Kleuren.P(Kleuren.B("#1f2d3d"), 1.4), c + n * (hw + 2), c - n * (hw + 2));
            double r = Math.Max(1.4, Math.Min(3, 2 * pxPerMm));
            for (int i = 0; i < sp.BoltsEachSide; i++)
            {
                double s = (sp.EndDistance + i * sp.Pitch) * pxPerMm;
                if (s > hl) s = hl * (i + 1) / (sp.BoltsEachSide + 1);
                dc.DrawEllipse(Kleuren.B("#3a434c"), null, c + d * s, r, r);
                dc.DrawEllipse(Kleuren.B("#3a434c"), null, c - d * s, r, r);
            }
        }
    }

    /// <summary>Small cross-section symbol of the profile (strip, L, U, box, 2L, 2U) so the shape is recognisable in 2D.</summary>
    void TekenDoorsnede(DrawingContext dc, Profiel p, Point c, Color kleur)
    {
        double s = 9;
        dc.DrawRoundedRectangle(Kleuren.B("#ffffff", 0.95), Kleuren.P(Kleuren.B("#9aa5b1"), 0.8), new Rect(c.X - s - 3, c.Y - s - 3, 2 * s + 6, 2 * s + 6), 4, 4);
        var pen = new Pen(Kleuren.B(kleur), 2.4) { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square, LineJoin = PenLineJoin.Miter };
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            void Poly(params (double, double)[] pts)
            {
                x.BeginFigure(new Point(c.X + pts[0].Item1 * s, c.Y + pts[0].Item2 * s), false, false);
                foreach (var q in pts.Skip(1)) x.LineTo(new Point(c.X + q.Item1 * s, c.Y + q.Item2 * s), true, true);
            }
            switch (p.Vorm)
            {
                case "strip": Poly((-0.8, 0), (0.8, 0)); break;
                case "hoek": Poly((-0.6, -0.7), (-0.6, 0.6), (0.7, 0.6)); break;
                case "U": Poly((0.6, -0.7), (-0.5, -0.7), (-0.5, 0.7), (0.6, 0.7)); break;
                case "2L": Poly((-0.12, -0.75), (-0.12, 0.6), (-0.85, 0.6)); Poly((0.12, -0.75), (0.12, 0.6), (0.85, 0.6)); break;
                case "2U": Poly((-0.8, -0.7), (-0.12, -0.7), (-0.12, 0.7), (-0.8, 0.7)); Poly((0.8, -0.7), (0.12, -0.7), (0.12, 0.7), (0.8, 0.7)); break;
                case "buis": x.BeginFigure(new Point(c.X + 0.7 * s, c.Y), false, true); x.ArcTo(new Point(c.X - 0.7 * s, c.Y), new Size(0.7 * s, 0.7 * s), 0, false, SweepDirection.Clockwise, true, true); x.ArcTo(new Point(c.X + 0.7 * s, c.Y), new Size(0.7 * s, 0.7 * s), 0, false, SweepDirection.Clockwise, true, true); break;
                default: Poly((-0.65, -0.65), (0.65, -0.65), (0.65, 0.65), (-0.65, 0.65), (-0.65, -0.65)); break;
            }
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }

    void TekenKnopen(DrawingContext dc)
    {
        bool labels = ToonLabels && Truss.NodeCount <= 160;
        var labelKleur = Dark ? Kleuren.B("#ffffff") : Kleuren.Tekst;
        foreach (var n in Truss.NodeNames)
        {
            var s = ToScreen(Pos(n));
            if (IsSelected(n) || n == PendingNode) dc.DrawEllipse(null, Kleuren.SelectiePen, s, 8, 8);
            dc.DrawEllipse(Kleuren.Wit, Kleuren.KnoopPen, s, 4, 4);
            if (labels) TekstOp(dc, n, s + new Vector(6, -18), 11, labelKleur, vet: true);
        }
    }

    void TekenOpleggingen(DrawingContext dc)
    {
        foreach (var kv in Truss.SupportsByNode)
        {
            if (!Truss.HasNode(kv.Key)) continue;
            var s = ToScreen(Pos(kv.Key));
            double h = 13;
            bool zij = kv.Value == "rol-verticaal";
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(s, true, true);
                if (zij)
                {
                    ctx.LineTo(new Point(s.X - h, s.Y - h * 0.7), true, false);
                    ctx.LineTo(new Point(s.X - h, s.Y + h * 0.7), true, false);
                }
                else
                {
                    ctx.LineTo(new Point(s.X - h * 0.7, s.Y + h), true, false);
                    ctx.LineTo(new Point(s.X + h * 0.7, s.Y + h), true, false);
                }
            }
            g.Freeze();
            dc.DrawGeometry(Kleuren.Plaat, Kleuren.OplegPen, g);
            if (kv.Value.StartsWith("rol"))
            {
                if (zij) dc.DrawLine(Kleuren.OplegPen, new Point(s.X - h - 4, s.Y - h), new Point(s.X - h - 4, s.Y + h));
                else dc.DrawLine(Kleuren.OplegPen, new Point(s.X - h, s.Y + h + 4), new Point(s.X + h, s.Y + h + 4));
            }
            else if (!zij)
                for (int i = -2; i <= 2; i++)
                    dc.DrawLine(Kleuren.OplegPen, new Point(s.X + i * 5, s.Y + h), new Point(s.X + i * 5 - 4, s.Y + h + 5));
        }
    }

    static void Pijl(DrawingContext dc, Point van, Point naar, Brush kleur, double dikte)
    {
        var pen = Kleuren.P(kleur, dikte);
        dc.DrawLine(pen, van, naar);
        var d = naar - van;
        if (d.Length < 1e-6) return;
        d.Normalize();
        var n = new Vector(-d.Y, d.X);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(naar, true, true);
            ctx.LineTo(naar - d * 10 + n * 4, true, false);
            ctx.LineTo(naar - d * 10 - n * 4, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(kleur, null, g);
    }

    void TekenLasten(DrawingContext dc)
    {
        if (Truss.Loads.Count == 0) return;
        double lmax = Truss.Loads.Values.Max(f => Math.Sqrt(f.X * f.X + f.Y * f.Y));
        if (lmax < 1e-12) return;
        foreach (var kv in Truss.Loads)
        {
            if (!Truss.HasNode(kv.Key)) continue;
            var f = kv.Value;
            double mag = Math.Sqrt(f.X * f.X + f.Y * f.Y);
            if (mag < 1e-12) continue;
            var s = ToScreen(Pos(kv.Key));
            var v = new Vector(f.X, -f.Y) * (55 / lmax);
            Pijl(dc, s - v, s, Kleuren.Last, 2.2);
            TekstOp(dc, $"{mag:0.###} kN ({mag * 1000 / 9.81:0.#} kg)", s - v * 1.3, 11, Kleuren.Last, midden: true, vlak: true, vet: true);
        }
    }

    void TekenReacties(DrawingContext dc, TrussResult r)
    {
        double rmax = r.Reactions.Count == 0 ? 1 : Math.Max(r.Reactions.Max(x => Math.Abs(x.Value)), 1e-12);
        foreach (var x in r.Reactions)
        {
            if (Math.Abs(x.Value) < 1e-6 || !Truss.HasNode(x.Node)) continue;
            var s = ToScreen(Truss.P(x.Node));
            var v = new Vector(x.Direction.X, -x.Direction.Y) * (x.Value / rmax * 45);
            Pijl(dc, s - v, s, Kleuren.Reactie, 2);
            TekstOp(dc, x.Value.ToString("+0.000;-0.000", CultureInfo.CurrentCulture), s - v * 1.3, 10.5, Kleuren.Reactie, midden: true, vlak: true, vet: true);
        }
    }

    void TekenTekenhulp(DrawingContext dc)
    {
        if (ReadOnly) return;
        bool tekenen = Mode is EditMode.Node or EditMode.Member || _dragging;
        if (!tekenen) return;
        var w = _dragging && SelectedNode is not null ? new Point(Truss.P(SelectedNode).X, Truss.P(SelectedNode).Y) : Target(_cursor);
        var sw = ToScreen(w.X, w.Y);
        // alignment guides
        if (_guideX is double gx) dc.DrawLine(Kleuren.GidsPen, new Point(ToScreen(gx, 0).X, 0), new Point(ToScreen(gx, 0).X, ActualHeight));
        if (_guideY is double gy) dc.DrawLine(Kleuren.GidsPen, new Point(0, ToScreen(0, gy).Y), new Point(ActualWidth, ToScreen(0, gy).Y));
        if (_dragging) return;
        if (PendingNode is not null && Truss.HasNode(PendingNode))
        {
            var a = Truss.P(PendingNode);
            var sa = ToScreen(a);
            dc.DrawLine(Kleuren.RubberPen, sa, sw);
            double L = Math.Sqrt((w.X - a.X) * (w.X - a.X) + (w.Y - a.Y) * (w.Y - a.Y));
            if (L > 1e-9)
            {
                double hoek = Math.Atan2(w.Y - a.Y, w.X - a.X) * 180 / Math.PI;
                TekstOp(dc, $"L = {L * 1000:0} mm   {hoek:0.0}°", new Point((sa.X + sw.X) / 2, (sa.Y + sw.Y) / 2 + 14), 11, Kleuren.Last, midden: true, vlak: true);
            }
            if (Symmetry && !(OnAxis(a.X) && OnAxis(w.X)))
                dc.DrawLine(Kleuren.P(Kleuren.B("#7b1fa2", 0.55), 1.2, 4, 3), ToScreen(Mir(a.X), a.Y), ToScreen(Mir(w.X), w.Y));
        }
        dc.DrawEllipse(null, Kleuren.RubberPen, sw, 5, 5);
        if (Symmetry && !OnAxis(w.X)) dc.DrawEllipse(null, Kleuren.P(Kleuren.B("#7b1fa2", 0.7), 1.2, 3, 2), ToScreen(Mir(w.X), w.Y), 5, 5);
    }

    // ------------------------------------------------------------------ overlay: hint, legend, empty state
    void TekenOverlay(DrawingContext dc)
    {
        if (Truss.NodeCount == 0 && !ReadOnly)
        {
            var t1 = Tekst("Start here", 20, Kleuren.Tekst, true);
            var t2 = Tekst("Pick a template on the Home screen (KUBO, Octatube, Mammoet, or a truss generator),\n" +
                           "or click  Node  and click in the grid, then  Member  to connect nodes.\n" +
                           "Tip: place a few nodes and press  Auto members  to connect them for you.", 13, Kleuren.TekstZacht);
            double w = Math.Max(t1.Width, t2.Width) + 44, h = t1.Height + t2.Height + 38;
            var r = new Rect(ActualWidth / 2 - w / 2, ActualHeight / 2 - h / 2, w, h);
            dc.DrawRoundedRectangle(Kleuren.Wit, Kleuren.P(Kleuren.B("#d9dee5"), 1), r, 10, 10);
            dc.DrawText(t1, new Point(r.X + 22, r.Y + 15));
            dc.DrawText(t2, new Point(r.X + 22, r.Y + 22 + t1.Height));
        }
        if (!string.IsNullOrEmpty(Hint) && !ReadOnly)
        {
            var ft = Tekst(Hint, 12.5, Kleuren.B("#123a6b"));
            var r = new Rect(12, 10, ft.Width + 22, ft.Height + 10);
            dc.DrawRoundedRectangle(Kleuren.B("#eaf2ff", 0.95), Kleuren.P(Kleuren.B("#9cc3ea"), 1), r, 7, 7);
            dc.DrawText(ft, new Point(r.X + 11, r.Y + 5));
        }
        TekenLegenda(dc);
    }

    void TekenLegenda(DrawingContext dc)
    {
        if (Truss.Members.Count == 0) return;
        var regels = new List<(Action<Rect> teken, double hoogte)>();
        double W = 270;
        string? titel = null;
        Kleuren.Stop[]? schaal = null;
        string[] ticks = Array.Empty<string>();
        double[] at = Array.Empty<double>();
        if (ColorBy == ColorMode.Utilisation && Result is not null)
        {
            schaal = Kleuren.UtilScale;
            titel = UtilFromDesign ? $"Utilisation (forces × safety factor {Design!.Settings.SafetyFactor:0.##})" : "Relative load  |N| / |N|max  (no profiles yet)";
            ticks = new[] { "0", "50", "70", "85", "100", ">125 %" };
            at = new[] { 0, 0.5, 0.7, 0.85, 1.0, 1.25 };
        }
        else if (ColorBy == ColorMode.Force && Result is not null)
        {
            schaal = Kleuren.ForceScale;
            double f = Result.MaxAbsForce;
            titel = "Axial force  (blue = compression, red = tension)";
            ticks = new[] { $"-{f:0.00}", $"-{f / 2:0.00}", "0", $"+{f / 2:0.00}", $"+{f:0.00} kN" };
            at = new[] { -1, -0.5, 0, 0.5, 1.0 };
        }
        double x = 12, hTot;
        if (schaal is not null)
        {
            hTot = 64;
            int knikt = !ShowDeformed ? Design?.Members.Count(m => m.Buckles) ?? 0 : 0;
            double extra = (ShowDeformed ? 22 : 0) + (knikt > 0 ? 20 : 0);
            var y = ActualHeight - hTot - 12 - extra;
            var achter = new Rect(x - 2, y, W + 24, hTot + extra);
            dc.DrawRoundedRectangle(Kleuren.B("#ffffff", 0.93), Kleuren.P(Kleuren.B("#d9dee5"), 1), achter, 8, 8);
            if (knikt > 0)
            {
                var rood = Kleuren.B("#d62828");
                double yk = y + hTot + (ShowDeformed ? 22 : 0);
                var p0 = new Point(x + 10, yk + 10);
                var g = new StreamGeometry();
                using (var s = g.Open())
                {
                    s.BeginFigure(p0, false, false);
                    for (int i = 1; i <= 12; i++) s.LineTo(p0 + new Vector(28.0 * i / 12, -5 * Math.Sin(Math.PI * i / 12)), true, true);
                }
                g.Freeze();
                dc.DrawGeometry(null, new Pen(rood, 1.6) { DashStyle = new DashStyle(new[] { 3.0, 2.0 }, 0) }, g);
                dc.DrawText(Tekst(string.Format(CultureInfo.CurrentCulture, Lang.T("{0} × buckling: red dashed line = buckled shape"), knikt), 10.5, rood),
                            new Point(x + 44, yk + 1));
            }
            dc.DrawText(Tekst(titel!, 11.5, Kleuren.Tekst, true), new Point(x + 10, y + 6));
            var bar = new Rect(x + 10, y + 26, W, 12);
            dc.DrawRoundedRectangle(Kleuren.Gradient(schaal), Kleuren.P(Kleuren.B("#9aa5b1"), 0.8), bar, 3, 3);
            double lo = schaal[0].At, hi = schaal[^1].At;
            for (int i = 0; i < ticks.Length; i++)
            {
                double px = bar.X + (at[i] - lo) / (hi - lo) * bar.Width;
                dc.DrawLine(Kleuren.P(Kleuren.B("#5f6b7a"), 1), new Point(px, bar.Bottom), new Point(px, bar.Bottom + 4));
                var ft = Tekst(ticks[i], 10, Kleuren.TekstZacht);
                dc.DrawText(ft, new Point(Math.Clamp(px - ft.Width / 2, bar.X - 4, bar.Right - ft.Width + 18), bar.Bottom + 5));
            }
            if (ShowDeformed) TekenDoorbuigRegel(dc, new Point(x + 10, y + hTot));
        }
        else if (ColorBy == ColorMode.Material)
        {
            var y = ActualHeight - 46;
            var achter = new Rect(x - 2, y - 4, 330, 36);
            dc.DrawRoundedRectangle(Kleuren.B("#ffffff", 0.93), Kleuren.P(Kleuren.B("#d9dee5"), 1), achter, 8, 8);
            double cx = x + 10;
            foreach (var (kl, t) in new[] { (Kleuren.C(Kleuren.SteelHex), "Steel"), (Kleuren.C(Kleuren.AluHex), "Aluminium"), (Kleuren.C("#8a96a3"), "No profile") })
            {
                dc.DrawRoundedRectangle(Kleuren.B(kl), Kleuren.P(Kleuren.B(Kleuren.Darker(kl, 0.55)), 1), new Rect(cx, y + 7, 26, 12), 2, 2);
                dc.DrawText(Tekst(t, 11.5, Kleuren.Tekst), new Point(cx + 32, y + 4));
                cx += 105;
            }
        }
        else if (ShowDeformed)
        {
            var y = ActualHeight - 36;
            dc.DrawRoundedRectangle(Kleuren.B("#ffffff", 0.93), Kleuren.P(Kleuren.B("#d9dee5"), 1), new Rect(x - 2, y - 4, 330, 28), 8, 8);
            TekenDoorbuigRegel(dc, new Point(x + 10, y));
        }
    }

    void TekenDoorbuigRegel(DrawingContext dc, Point p)
    {
        if (Result?.Displacements is not { Count: > 0 } u) return;
        double max = u.Values.Max(v => v.Length);
        double f = DeformFactor / Math.Max(DeformPhase, 1e-9);
        dc.DrawLine(Kleuren.OrigineelPen, new Point(p.X, p.Y + 8), new Point(p.X + 24, p.Y + 8));
        dc.DrawText(Tekst($"undeformed      deformed × {f:0}   (max. {max * 1000:0.00} mm)", 11, Kleuren.Tekst), new Point(p.X + 30, p.Y));
    }
}
