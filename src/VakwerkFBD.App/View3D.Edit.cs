using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using VakwerkFBD.Core.Model;

namespace VakwerkFBD.App;

/// <summary>Editing in the 3D view: picking nodes and members on screen (no slow 3D hit test, the merged meshes have no
/// identity), select, drag a node in a plane, add nodes and members on a work plane, supports, loads and delete, with
/// hover highlight, a coordinate label and a rubber band. The truss itself is changed here; the main window is told
/// through the same events as the 2D drawing (BeforeChange for undo, Changed afterwards).</summary>
public partial class View3D
{
    // ------------------------------------------------------------------ state shared with the main window
    public EditMode Mode { get; set; } = EditMode.Select;
    /// <summary>Snap step [m] for placed and dragged nodes (0 = none).</summary>
    public Func<double> SnapStap { get; set; } = () => 0.005;
    public IReadOnlyDictionary<Member, string>? Labels { get; set; }
    public event Action? BeforeChange;
    public event Action<string>? Changed;
    public event Action<string?, Member?>? Selected;
    public event Action<string>? SupportRequested;
    public event Action<string>? LoadRequested;
    public event Action<string>? StatusText;

    Truss? _t;
    Func<string, Point3D>? _pt;
    double _straal = 0.005, _knoopStraal = 0.008;
    readonly ModelVisual3D _overlay = new();
    readonly GridLinesVisual3D _vloer = new() { Visible = false };
    readonly Canvas _teken2D = new() { IsHitTestVisible = false };
    readonly Border _label = new()
    {
        Background = Kleuren.B("#0f1f3d", 0.88), CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 3, 7, 4), Visibility = Visibility.Collapsed,
        Child = new TextBlock { Foreground = Brushes.White, FontSize = 11.5 },
    };
    readonly TextBlock _hint = new() { FontSize = 11.5, Foreground = Kleuren.Tekst, TextWrapping = TextWrapping.Wrap, MaxWidth = 620 };

    string? _sel, _hoverNode, _pending;
    Member? _selM, _hoverM;
    // dragging
    string? _drag;
    Point _dragStart;
    bool _dragBezig;
    Point3D? _dragNaar;
    Point3D? _muisPunt;            // point on the work plane under the mouse (draw modes)
    Point3D _werkPunt;            // a point of the work plane (last chosen node)
    bool _werkPuntGezet;

    /// <summary>Highlight the selection made elsewhere (property panel, tables, 2D).</summary>
    public void Markeer(string? node, Member? member)
    {
        _sel = node; _selM = member;
        if (node is not null && _t is not null && _t.HasNode(node)) ZetWerkpunt(node);
        TekenMarkering();
    }

    public void ZetModus(EditMode m)
    {
        Mode = m;
        _pending = null;
        _drag = null; _dragBezig = false; _dragNaar = null; _muisPunt = null;
        Viewport.Cursor = m == EditMode.Select ? null : Cursors.Cross;
        _hint.Text = Hint();
        TekenMarkering();
    }

    string Hint() => Lang.T(Mode switch
    {
        EditMode.Node => "Node: click to place a node on the work plane (blue) · click a node to move the work plane there · Shift = horizontal plane",
        EditMode.Member => "Member: click node after node (empty spot = new node on the work plane) · Esc = stop",
        EditMode.Support => "Support: click a node",
        EditMode.Load => "Load: click a node",
        EditMode.Delete => "Delete: click a node or member",
        _ => "Select: click a node or member · drag a node to move it (Shift = horizontal) · right-drag = rotate, wheel = zoom, middle-drag = pan",
    });

    // ------------------------------------------------------------------ toolbar: hint and standard views
    UIElement Werkbalk()
    {
        var rij = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var (tekst, actie) in new (string, Action)[]
                 {
                     ("Front", () => Aanzicht(new Vector3D(0, 1, 0), new Vector3D(0, 0, 1))),
                     ("Side", () => Aanzicht(new Vector3D(-1, 0, 0), new Vector3D(0, 0, 1))),
                     ("Top", () => Aanzicht(new Vector3D(0, 0, -1), new Vector3D(0, 1, 0))),
                     ("3D", () => Aanzicht(new Vector3D(0.9, 1.3, -0.8), new Vector3D(0, 0, 1))),
                     ("Fit", () => Viewport.ZoomExtents(250)),
                 })
        {
            var b = new Button
            {
                Content = new TextBlock { Text = Lang.T(tekst), FontSize = 11.5 }, Padding = new Thickness(10, 3, 10, 4), Margin = new Thickness(0, 0, 4, 0),
                Background = Kleuren.B("#ffffff", 0.92), BorderBrush = Kleuren.B("#cfd7e1"), Cursor = Cursors.Hand, Focusable = false,
            };
            b.Click += (_, _) => actie();
            rij.Children.Add(b);
        }
        _hint.Text = Hint();
        var sp = new StackPanel();
        sp.Children.Add(new Border
        {
            Child = _hint, Background = Kleuren.B("#ffffff", 0.9), BorderBrush = Kleuren.B("#d9dee5"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 10, 6), HorizontalAlignment = HorizontalAlignment.Left,
        });
        sp.Children.Add(rij);
        _teken2D.Children.Add(_label);
        return new Border { Child = sp, Margin = new Thickness(12, 10, 12, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    }

    void Aanzicht(Vector3D kijk, Vector3D op)
    {
        if (_t is null || _t.NodeCount == 0) return;
        var b = _t.BBox();
        var c = _t.Dim == 3 ? new Point3D((b.x0 + b.x1) / 2, (b.y0 + b.y1) / 2, (b.z0 + b.z1) / 2) : new Point3D((b.x0 + b.x1) / 2, 0, (b.y0 + b.y1) / 2);
        kijk.Normalize();
        double afstand = _t.ModelSize() * 3;
        Viewport.SetView(c - kijk * afstand, kijk * afstand, op, 0);
        Viewport.ZoomExtents(250);
    }

    /// <summary>Light floor grid under the model (100 mm squares, 500 mm lines darker).</summary>
    void Vloer(Truss t)
    {
        if (t.NodeCount == 0) { _vloer.Visible = false; return; }
        var b = t.BBox();
        double x0 = b.x0, x1 = b.x1, y0 = t.Dim == 3 ? b.y0 : -0.15, y1 = t.Dim == 3 ? b.y1 : 0.15, z0 = t.Dim == 3 ? b.z0 : b.y0;
        if (ShowEnvironment && t.Eisen is not null) z0 = Math.Min(z0, -0.125);
        double marge = 0.3;
        double L = Math.Ceiling((x1 - x0 + 2 * marge) / 0.5) * 0.5, W = Math.Ceiling((y1 - y0 + 2 * marge) / 0.5) * 0.5;
        _vloer.Center = new Point3D((x0 + x1) / 2, (y0 + y1) / 2, z0 - 0.001);
        _vloer.Normal = new Vector3D(0, 0, 1);
        _vloer.LengthDirection = new Vector3D(1, 0, 0);
        _vloer.Length = L;
        _vloer.Width = W;
        _vloer.MinorDistance = 0.1;
        _vloer.MajorDistance = 0.5;
        _vloer.Thickness = Math.Clamp(t.ModelSize() * 0.0016, 0.0015, 0.004);
        _vloer.Fill = Backdrop == Backdrop.Blueprint ? Kleuren.B("#ffffff", 0.3) : Kleuren.B("#7a8a9b", 0.45);
        _vloer.Visible = true;
    }

    // ------------------------------------------------------------------ picking on screen
    void KoppelMuis()
    {
        Viewport.PreviewMouseLeftButtonDown += MuisNeer;
        Viewport.PreviewMouseMove += MuisBeweeg;
        Viewport.PreviewMouseLeftButtonUp += MuisOp;
        Viewport.MouseLeave += (_, _) => { _hoverNode = null; _hoverM = null; _muisPunt = null; _label.Visibility = Visibility.Collapsed; TekenMarkering(); };
    }

    Point Scherm(Point3D p) => Viewport3DHelper.Point3DtoPoint2D(Viewport.Viewport, p);

    string? KnoopOp(Point m)
    {
        if (_t is null || _pt is null) return null;
        string? best = null;
        double bd = 11;
        foreach (var n in _t.NodeNames)
        {
            var s = Scherm(_pt(n));
            if (double.IsNaN(s.X)) continue;
            double d = (s - m).Length;
            if (d < bd) { bd = d; best = n; }
        }
        return best;
    }

    Member? StaafOp(Point m)
    {
        if (_t is null || _pt is null) return null;
        Member? best = null;
        double bd = 7;
        foreach (var mm in _t.Members)
        {
            Point a = Scherm(_pt(mm.A)), b = Scherm(_pt(mm.B));
            if (double.IsNaN(a.X) || double.IsNaN(b.X)) continue;
            var ab = b - a;
            double l2 = ab.LengthSquared;
            double u = l2 < 1e-9 ? 0 : Math.Clamp(Vector.Multiply(m - a, ab) / l2, 0, 1);
            double d = (a + ab * u - m).Length;
            if (d < bd) { bd = d; best = mm; }
        }
        return best;
    }

    Vec3 Model(Point3D p) => _t!.Dim == 3 ? new Vec3(p.X, p.Y, p.Z) : new Vec3(p.X, p.Z, 0);
    Point3D Wereld(Vec3 v) => _t!.Dim == 3 ? new Point3D(v.X, v.Y, v.Z) : new Point3D(v.X, 0, v.Y);

    void ZetWerkpunt(string n)
    {
        _werkPunt = Wereld(_t!.P(n));
        _werkPuntGezet = true;
    }

    Point3D Werkpunt()
    {
        if (!_werkPuntGezet && _t is not null && _t.NodeCount > 0)
        {
            var b = _t.BBox();
            _werkPunt = _t.Dim == 3 ? new Point3D(b.x0, b.y0, b.z0) : new Point3D(b.x0, 0, b.y0);
        }
        return _werkPunt;
    }

    /// <summary>Normal of the plane to place or drag in: horizontal with Shift; otherwise the vertical plane (x-z or y-z)
    /// that faces the camera most. A 2D model always uses its own plane.</summary>
    Vector3D Vlaknormaal()
    {
        if (_t is { Dim: 2 }) return new Vector3D(0, 1, 0);
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) return new Vector3D(0, 0, 1);
        var k = Viewport.Camera.LookDirection;
        return Math.Abs(k.Y) >= Math.Abs(k.X) ? new Vector3D(0, 1, 0) : new Vector3D(1, 0, 0);
    }

    static string Vlaknaam(Vector3D n) => n.Z != 0 ? "x-y" : n.Y != 0 ? "x-z" : "y-z";

    Point3D? OpVlak(Point m, Point3D door, Vector3D n)
    {
        var p = Viewport3DHelper.UnProject(Viewport.Viewport, m, door, n);
        if (p is not Point3D q) return null;
        double s = SnapStap();
        double R(double v) => s > 1e-9 ? Math.Round(v / s) * s : v;
        // the coordinate across the plane stays exact, the two in the plane snap
        return new Point3D(n.X != 0 ? door.X : R(q.X), n.Y != 0 ? door.Y : R(q.Y), n.Z != 0 ? door.Z : R(q.Z));
    }

    string Coord(Point3D p)
    {
        var v = Model(p);
        return _t!.Dim == 3 ? $"({v.X * 1000:0}; {v.Y * 1000:0}; {v.Z * 1000:0}) mm" : $"({v.X * 1000:0}; {v.Y * 1000:0}) mm";
    }

    void Label(Point m, string? tekst)
    {
        if (tekst is null) { _label.Visibility = Visibility.Collapsed; return; }
        ((TextBlock)_label.Child).Text = tekst;
        var p = Viewport.Viewport.TranslatePoint(m, _teken2D);
        Canvas.SetLeft(_label, p.X + 16);
        Canvas.SetTop(_label, p.Y + 14);
        _label.Visibility = Visibility.Visible;
    }

    string LabelVan(Member m) => Labels is not null && Labels.TryGetValue(m, out var l) ? l : $"{m.A}-{m.B}";

    // ------------------------------------------------------------------ mouse
    void MuisNeer(object sender, MouseButtonEventArgs e)
    {
        if (Neer(e.GetPosition(Viewport.Viewport))) e.Handled = true;
    }

    /// <summary>Left button pressed at screen point m (Viewport3D coordinates). Returns true when the click was used.</summary>
    internal bool Neer(Point m)
    {
        var e = new Afgehandeld();
        if (_t is null || _pt is null) return false;
        var n = KnoopOp(m);
        var mm = n is null ? StaafOp(m) : null;
        bool drie = _t.Dim == 3;
        switch (Mode)
        {
            case EditMode.Select:
                if (n is not null)
                {
                    Selected?.Invoke(n, null);
                    if (drie) { _drag = n; _dragStart = m; _dragBezig = false; Viewport.CaptureMouse(); }
                }
                else if (mm is Member sm) Selected?.Invoke(null, sm);
                else Selected?.Invoke(null, null);
                e.Handled = true;
                break;
            case EditMode.Node when drie:
                if (n is not null) { ZetWerkpunt(n); Selected?.Invoke(n, null); StatusText?.Invoke(WerkvlakTekst()); }
                else if (OpVlak(m, Werkpunt(), Vlaknormaal()) is Point3D p) NieuweKnoop(p);
                e.Handled = true;
                break;
            case EditMode.Member when drie:
            {
                string? doel = n;
                if (doel is null && OpVlak(m, Werkpunt(), Vlaknormaal()) is Point3D p) doel = NieuweKnoop(p, melden: _pending is null);
                if (doel is null) break;
                if (_pending is not null && _pending != doel)
                {
                    BeforeChange?.Invoke();
                    if (_t.AddMember(_pending, doel)) Changed?.Invoke($"Member {_pending}-{doel} added ({_t.Length(_pending, doel) * 1000:0} mm)");
                }
                _pending = doel;
                ZetWerkpunt(doel);
                TekenMarkering();
                e.Handled = true;
                break;
            }
            case EditMode.Support when n is not null: SupportRequested?.Invoke(n); e.Handled = true; break;
            case EditMode.Load when n is not null: LoadRequested?.Invoke(n); e.Handled = true; break;
            case EditMode.Delete:
                if (n is not null) { BeforeChange?.Invoke(); _t.RemoveNode(n); Selected?.Invoke(null, null); Changed?.Invoke($"Node {n} deleted"); }
                else if (mm is Member dm) { BeforeChange?.Invoke(); _t.RemoveMember(dm); Selected?.Invoke(null, null); Changed?.Invoke($"Member {LabelVan(dm)} deleted"); }
                e.Handled = true;
                break;
        }
        return e.Handled;
    }

    sealed class Afgehandeld { public bool Handled; }

    string WerkvlakTekst()
    {
        var w = Model(Werkpunt());
        var n = Vlaknormaal();
        return Lang.Dutch
            ? $"Werkvlak {Vlaknaam(n)} door {(n.Z != 0 ? $"z = {w.Z * 1000:0}" : n.Y != 0 ? $"y = {w.Y * 1000:0}" : $"x = {w.X * 1000:0}")} mm"
            : $"Work plane {Vlaknaam(n)} through {(n.Z != 0 ? $"z = {w.Z * 1000:0}" : n.Y != 0 ? $"y = {w.Y * 1000:0}" : $"x = {w.X * 1000:0}")} mm";
    }

    string NieuweKnoop(Point3D p, bool melden = true)
    {
        var v = Model(p);
        // an existing node at this spot is reused
        foreach (var k in _t!.NodeNames)
            if ((_t.P(k) - v).Length < 1e-6) return k;
        BeforeChange?.Invoke();
        string naam = _t.NewNodeName();
        _t.AddNode(naam, v.X, v.Y, v.Z);
        _werkPunt = p; _werkPuntGezet = true;
        if (melden) Changed?.Invoke($"Node {naam} placed at {Coord(p)}");
        else Changed?.Invoke($"Node {naam} added");
        return naam;
    }

    void MuisBeweeg(object sender, MouseEventArgs e)
    {
        if (Beweeg(e.GetPosition(Viewport.Viewport), e.LeftButton == MouseButtonState.Pressed)) e.Handled = true;
    }

    /// <summary>Mouse moved to m; links = left button held. Returns true while a node is being dragged.</summary>
    internal bool Beweeg(Point m, bool links)
    {
        if (_t is null || _pt is null) return false;
        if (_drag is not null && links && _t.HasNode(_drag))
        {
            if (!_dragBezig && (m - _dragStart).Length > 4) _dragBezig = true;
            if (_dragBezig)
            {
                var n = Vlaknormaal();
                _dragNaar = OpVlak(m, Wereld(_t.P(_drag)), n);
                if (_dragNaar is Point3D q) Label(m, $"{_drag}  {Coord(q)}  ·  {Lang.T("plane")} {Vlaknaam(n)}");
                TekenMarkering();
                return true;
            }
        }
        var hn = KnoopOp(m);
        var hm = hn is null ? StaafOp(m) : null;
        bool tekenen = Mode is EditMode.Node or EditMode.Member && _t.Dim == 3;
        _muisPunt = tekenen && hn is null ? OpVlak(m, Werkpunt(), Vlaknormaal()) : null;
        if (hn != _hoverNode || !Equals(hm, _hoverM) || tekenen)
        {
            _hoverNode = hn; _hoverM = hm;
            TekenMarkering();
        }
        string? tekst = hn is not null ? $"{hn}  {Coord(_pt(hn))}"
                      : hm is Member sm ? $"{LabelVan(sm)}  ·  {_t.Length(sm) * 1000:0} mm"
                      : _muisPunt is Point3D mp ? $"{Coord(mp)}  ·  {WerkvlakTekst()}" : null;
        Label(m, tekst);
        Viewport.Cursor = hn is not null || hm is not null ? Cursors.Hand : Mode == EditMode.Select ? null : Cursors.Cross;
        return false;
    }

    void MuisOp(object sender, MouseButtonEventArgs e)
    {
        if (Op()) e.Handled = true;
    }

    /// <summary>Left button released: finishes a drag. Returns true when a node was moved.</summary>
    internal bool Op()
    {
        var e = new Afgehandeld();
        if (_drag is null) return false;
        Viewport.ReleaseMouseCapture();
        string n = _drag;
        _drag = null;
        if (_dragBezig && _dragNaar is Point3D q && _t is not null && _t.HasNode(n))
        {
            var nieuw = Model(q);
            if ((nieuw - _t.P(n)).Length > 1e-9)
            {
                BeforeChange?.Invoke();
                _t.MoveNode(n, nieuw);
                _werkPunt = q;
                Changed?.Invoke($"Node {n} moved to {Coord(q)}");
                Selected?.Invoke(n, null);
            }
            e.Handled = true;
        }
        _dragBezig = false;
        _dragNaar = null;
        _label.Visibility = Visibility.Collapsed;
        TekenMarkering();
        return e.Handled;
    }

    // ------------------------------------------------------------------ highlight layer (rebuilt cheaply, separate from the model)
    void TekenMarkering()
    {
        if (_t is null || _pt is null) { _overlay.Content = null; return; }
        var g = new Model3DGroup();
        void Mesh(MeshBuilder mb, Color c, byte alpha = 255)
        {
            if (mb.Positions.Count == 0) return;
            var mat = MaterialHelper.CreateMaterial(Color.FromArgb(alpha, c.R, c.G, c.B));
            g.Children.Add(new GeometryModel3D(mb.ToMesh(true), mat) { BackMaterial = mat });
        }
        Color blauw = K("#2563eb"), oranje = K("#f59e0b"), groen = K("#16a34a");
        double r = Math.Max(_knoopStraal, _straal * 1.7);

        var sel = new MeshBuilder(false, false);
        var hov = new MeshBuilder(false, false);
        var pen = new MeshBuilder(false, false);
        if (_selM is Member sm && _t.FindMember(sm.A, sm.B) is not null) sel.AddCylinder(_pt(sm.A), _pt(sm.B), _straal * 1.9, 14);
        if (_hoverM is Member hm && !Equals(hm, _selM) && _t.FindMember(hm.A, hm.B) is not null) hov.AddCylinder(_pt(hm.A), _pt(hm.B), _straal * 1.7, 14);
        if (_sel is string s && _t.HasNode(s)) sel.AddSphere(_pt(s), r * 1.5, 18, 14);
        if (_hoverNode is string h && h != _sel && _t.HasNode(h)) hov.AddSphere(_pt(h), r * 1.4, 18, 14);
        if (_pending is string p && _t.HasNode(p))
        {
            pen.AddSphere(_pt(p), r * 1.6, 18, 14);
            var naar = _hoverNode is string hh && _t.HasNode(hh) ? _pt(hh) : _muisPunt;
            if (naar is Point3D q && (q - _pt(p)).Length > 1e-6) pen.AddCylinder(_pt(p), q, _straal * 0.9, 10);
        }
        if (_muisPunt is Point3D mp && _pending is null) pen.AddSphere(mp, r * 1.1, 14, 10);
        else if (_muisPunt is Point3D mp2) pen.AddSphere(mp2, r * 1.1, 14, 10);
        Mesh(sel, blauw);
        Mesh(hov, oranje);
        Mesh(pen, groen);

        // ghost of a dragged node with its members
        if (_drag is not null && _dragBezig && _dragNaar is Point3D d && _t.HasNode(_drag))
        {
            var spook = new MeshBuilder(false, false);
            spook.AddSphere(d, r * 1.5, 18, 14);
            foreach (var m in _t.Members.Where(x => x.Has(_drag)))
                spook.AddCylinder(d, _pt(m.Other(_drag)), _straal * 1.2, 12);
            Mesh(spook, blauw, 170);
            var lijn = new MeshBuilder(false, false);
            lijn.AddCylinder(_pt(_drag), d, _straal * 0.5, 8);
            Mesh(lijn, K("#64748b"), 160);
        }

        // work plane while placing nodes
        if (Mode is EditMode.Node or EditMode.Member && _t.Dim == 3 && _t.NodeCount > 0)
        {
            var b = _t.BBox();
            var n = Vlaknormaal();
            var w = Werkpunt();
            double mg = 0.25;
            var vl = new MeshBuilder(false, false);
            Point3D A, B, C, D;
            if (n.Z != 0) { A = new(b.x0 - mg, b.y0 - mg, w.Z); B = new(b.x1 + mg, b.y0 - mg, w.Z); C = new(b.x1 + mg, b.y1 + mg, w.Z); D = new(b.x0 - mg, b.y1 + mg, w.Z); }
            else if (n.Y != 0) { A = new(b.x0 - mg, w.Y, Math.Min(b.z0, 0) - 0.02); B = new(b.x1 + mg, w.Y, Math.Min(b.z0, 0) - 0.02); C = new(b.x1 + mg, w.Y, b.z1 + mg); D = new(b.x0 - mg, w.Y, b.z1 + mg); }
            else { A = new(w.X, b.y0 - mg, Math.Min(b.z0, 0) - 0.02); B = new(w.X, b.y1 + mg, Math.Min(b.z0, 0) - 0.02); C = new(w.X, b.y1 + mg, b.z1 + mg); D = new(w.X, b.y0 - mg, b.z1 + mg); }
            vl.AddQuad(A, B, C, D);
            Mesh(vl, K("#3b82f6"), 38);
        }
        _overlay.Content = g;
    }
}
