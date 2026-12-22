using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>Frame analysis: the members as beams with bending, the joints hinged, semi-rigid (bolt groups) or rigid;
/// moment diagram and the N + M check per member.</summary>
public sealed class FrameWindow : Window
{
    public sealed record Rij(string Staaf, string N, string My, string Mz, string MEind, string UN, string UM, string UB, string Util, string Maatgevend, string Combinatie, Brush Kleur);

    readonly Truss _t;
    readonly Materiaal _mat;
    readonly AnalysisSettings _as;
    readonly SheetSettings _sheets;
    readonly Action<FrameDesignResult> _toon;
    readonly ComboBox _type = new() { Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
    readonly ComboBox _combi = new() { Width = 360, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBlock _samenvatting = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) };
    readonly TextBlock _veer = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 4, 0, 4) };
    readonly ListView _lijst = new() { BorderThickness = new Thickness(0) };
    readonly MomentDiagram _diagram = new();

    static readonly JointType[] Types = { JointType.Pinned, JointType.SemiRigid, JointType.Rigid };

    public FrameWindow(Window owner, Truss t, Materiaal mat, AnalysisSettings a, SheetSettings sheets, JointType start, Action<FrameDesignResult> toon)
    {
        Owner = owner;
        _t = t; _mat = mat; _as = a; _sheets = sheets; _toon = toon;
        Title = Lang.T("Frame analysis (bending)");
        Width = 1400;
        Height = 840;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        Icon = AppInfo.Icoon;
        Stijl.Toepassen(this);

        foreach (var s in new[] { "Hinged (truss: axial forces only)", "Semi-rigid (bolt groups)", "Rigid (welded / continuous)" }) _type.Items.Add(Lang.T(s));
        _type.SelectedIndex = Array.IndexOf(Types, start);
        _type.SelectionChanged += (_, _) => Bereken();

        var links = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
        links.Children.Add(new TextBlock { Text = Lang.T("Frame analysis (bending)"), FontSize = 18, FontWeight = FontWeights.SemiBold });
        links.Children.Add(Stijl.Zacht(Lang.T("The truss analysis assumes hinges: only axial forces. Here every member is a beam: self-weight along the members and stiff joints give bending moments as well.")));
        links.Children.Add(Stijl.Sectie(Lang.T("Joints")));
        links.Children.Add(_type);
        int nb = a.Connections.For(t).BoltsPerEnd;
        var c = a.Connections.For(t);
        _veer.Text = nb <= 1
            ? Lang.T("1 bolt per member end: the joint can turn around the bolt, so semi-rigid is the same as hinged.")
            : string.Format(CultureInfo.InvariantCulture, Lang.T("{0} bolts per member end, pitch {1:0} mm: rotational stiffness k = k_b·Σr² = {2:0.00} kNm/rad (k_b = 16·d²·f_ub/d_M16 = {3:0} N/mm per bolt, EN 1993-1-8 table 6.11)."),
                            nb, Manufacture.Pitch(c), FrameCheck.EndSpring(c), FrameCheck.BoltStiffness(c));
        links.Children.Add(_veer);
        if (LoadSet.Of(t) is { HasCases: true } set)
        {
            links.Children.Add(Stijl.Sectie(Lang.T("Loads")));
            _gevallen = set;
            _combi.Items.Add(Lang.T("Loads of the model (test load)"));
            _combi.Items.Add(Lang.T("Worst of all combinations"));
            foreach (var k in set.Combinations(t, a.SafetyFactor, mat, a).Where(k => k.Uls && !k.Booklet)) _combi.Items.Add(k.Name);
            _combi.SelectedIndex = t.Loads.Count > 0 ? 0 : 1;
            _combi.SelectionChanged += (_, _) => Bereken();
            links.Children.Add(_combi);
            links.Children.Add(Stijl.Zacht(Lang.T("In a combination snow, wind and crop act along the chord members, so they bend the chords between the nodes as well.")));
        }
        links.Children.Add(Stijl.Sectie(Lang.T("Check")));
        links.Children.Add(Stijl.Zacht(Lang.T("N·SF/N_Rd + k·My·SF/My,Rd + k·Mz·SF/Mz,Rd ≤ 1 (EN 1993-1-1 6.3.3 / EN 1999-1-1 6.3.3, simplified): N_Rd with buckling, M_Rd = χ_LT·W_el·fy, k = 1/(1 − N·SF/Ncr) in compression. Bolts: the end moment loads the outer bolt with M·r/Σr², together with N/n.")));
        links.Children.Add(Stijl.Zacht(Lang.T("Limits: linear elastic, no second-order effects yet (4.3), bolt hole clearance not included (makes real joints softer), Iy is the strong axis in the plane of the truss.")));
        links.Children.Add(_samenvatting);
        var knoppen = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Analyse"), Bereken, true, 120));
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Show in the drawing"), () => { if (_laatste is not null) _toon(_laatste); }, false, 170));
        links.Children.Add(knoppen);

        var gv = new GridView();
        foreach (var (kop, veld, w) in new[] { (Lang.T("Member"), "Staaf", 54.0), ("N [kN]", "N", 62.0), ("My [Nm]", "My", 62.0), ("Mz [Nm]", "Mz", 62.0),
                                                 (Lang.T("M end [Nm]"), "MEind", 78.0), ("N", "UN", 52.0), ("M", "UM", 52.0), (Lang.T("Bolts"), "UB", 56.0) })
            gv.Columns.Add(new GridViewColumn { Header = kop, DisplayMemberBinding = new Binding(veld), Width = w });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Util."), Width = 56, CellTemplate = Kleurcel("Util") });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Governing"), DisplayMemberBinding = new Binding("Maatgevend"), Width = 176 });
        if (_gevallen is not null) gv.Columns.Add(_kolomCombi);
        _lijst.View = gv;
        _lijst.SelectionChanged += (_, _) => { _diagram.Selected = _lijst.SelectedItem is Rij r ? r.Staaf : null; _diagram.InvalidateVisual(); };

        var rechts = new Grid { Margin = new Thickness(8, 0, 0, 0) };
        rechts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rechts.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.1, GridUnitType.Star) });
        rechts.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        rechts.Children.Add(new TextBlock { Text = Lang.T("Bending moments (size per member; click a member in the list to highlight it)"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 4, 2, 4) });
        var b1 = new Border { Child = _diagram, Background = Brushes.White, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 8), ClipToBounds = true };
        var b2 = new Border { Child = _lijst, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) };
        Grid.SetRow(b1, 1); Grid.SetRow(b2, 2);
        rechts.Children.Add(b1); rechts.Children.Add(b2);

        var grid = new Grid { Margin = new Thickness(8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new Border
        {
            Child = new ScrollViewer { Content = links, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        });
        Grid.SetColumn(rechts, 1);
        grid.Children.Add(rechts);
        Content = grid;
        Loaded += (_, _) => Bereken();
    }

    FrameDesignResult? _laatste;
    LoadSet? _gevallen;
    bool _bezig, _opnieuw;
    /// <summary>Which combination governs a member; only shown for the worst of all combinations.</summary>
    readonly GridViewColumn _kolomCombi = new() { Header = Lang.T("Governing combination"), DisplayMemberBinding = new Binding("Combinatie"), Width = 0 };

    static DataTemplate Kleurcel(string veld)
    {
        var f = new FrameworkElementFactory(typeof(TextBlock));
        f.SetBinding(TextBlock.TextProperty, new Binding(veld));
        f.SetBinding(TextBlock.ForegroundProperty, new Binding("Kleur"));
        f.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        return new DataTemplate { VisualTree = f };
    }

    static Rij RijVan(FrameMemberEval m, string c) =>
        new(m.Label, $"{m.N:0.000}", $"{m.MyMax * 1000:0.00}", $"{m.MzMax * 1000:0.00}",
            $"{m.MEnd * 1000:0.00}", P(m.UtilN), P(m.UtilM), m.UtilBolt > 0 ? P(m.UtilBolt) : "-", P(m.Util), Tr.Governing(m.Governing), c,
            m.Ok ? m.Util > 0.85 ? Brushes.DarkOrange : Stijl.Goed : Stijl.Fout);

    static string P(double u) => $"{u * 100:0} %";

    async void Bereken()
    {
        if (_bezig) { _opnieuw = true; return; }
        if (_t.Members.Any(m => DesignCheck.ProfileOf(_t, m) is null))
        {
            _samenvatting.Text = Lang.T("Every member needs a profile first (Optimize, F6).");
            _samenvatting.Foreground = Stijl.Fout;
            return;
        }
        var type = Types[Math.Max(0, _type.SelectedIndex)];
        FrameDesignResult r;
        // per member the combination in which it is used most (only for the worst of all combinations)
        var rijen = new List<(FrameMemberEval m, string combi)>();
        int keuze = _gevallen is null ? 0 : _combi.SelectedIndex;
        string naam = keuze > 1 ? (string)_combi.SelectedItem : "";
        var (model, set) = (_t.Clone(), _gevallen?.Clone());
        var inst = _as.Clone();
        _bezig = true;
        Cursor = System.Windows.Input.Cursors.Wait;
        try
        {
            if (keuze <= 0 || set is null) r = await Task.Run(() => FrameCheck.Run(model, _mat, inst, type, Naming.MemberLabels(model), _sheets));
            else
            {
                var alle = await Task.Run(() => FrameCheck.RunCombinations(model, _mat, inst, type, set, Naming.MemberLabels(model), _sheets));
                if (keuze > 1) alle = alle.Where(x => x.Combination.Name == naam).ToList();
                if (alle.Count == 0) return;
                var ergst = alle.MaxBy(x => x.Result.MaxUtil);
                r = ergst.Result;
                naam = ergst.Combination.Name;
                rijen = alle.SelectMany(x => x.Result.Members.Select(m => (m, x.Combination.Name))).GroupBy(x => x.m.Label).Select(g => g.MaxBy(x => x.m.Util)).ToList();
            }
        }
        catch (InvalidOperationException ex)
        {
            _samenvatting.Text = ex.Message;
            _samenvatting.Foreground = Stijl.Fout;
            return;
        }
        finally
        {
            Cursor = null;
            _bezig = false;
            if (_opnieuw) { _opnieuw = false; _ = Dispatcher.BeginInvoke(Bereken); }
        }
        if (rijen.Count == 0) rijen = r.Members.Select(m => (m, "")).ToList();
        _laatste = r;
        Tag = r;
        _kolomCombi.Width = keuze == 1 ? 232 : 0;
        _lijst.ItemsSource = rijen.OrderByDescending(x => x.m.Util).Select(x => RijVan(x.m, keuze == 1 ? Lang.T(x.combi) : "")).ToList();
        double truss = r.Truss.MaxUtil;
        var k = r.Critical;
        _samenvatting.Text = (r.StrengthOk ? "✔ " + Lang.T("Every member carries N + M") : "✖ " + Lang.T("Not every member carries N + M")) +
            (naam == "" ? "" : "\n" + Lang.T("Combination") + ": " + Lang.T(naam)) +
            (k is null ? "" : "\n" + Lang.T("highest utilisation") + $" {k.Util * 100:0} % ({k.Label}, {Tr.Governing(k.Governing)})") +
            "\n" + Lang.T("truss analysis (hinges)") + $": {truss * 100:0} %" +
            "\n" + Lang.T("largest moment") + $" {r.MaxMomentKNm * 1000:0.00} Nm  ·  " + Lang.T("deflection at the load") + $" {r.LoadPointDeflectionMm:0.0} mm" +
            $" ({Lang.T("truss")}: {r.Truss.LoadPointDeflectionMm:0.0} mm)";
        var niet = r.Truss.Members.Where(e => e.HasProfile && (!e.Buildable || !e.SlenderOk || !(e.Check?.Toegestaan ?? true))).ToList();
        if (niet.Count > 0)
            _samenvatting.Text += "\n! " + Lang.T("Not buildable as drawn (independent of the loads)") + $": {string.Join(", ", niet.Take(6).Select(m => m.Label))}" + (niet.Count > 6 ? " ..." : "") +
                                  (niet[0].Problem is string pr ? $" — {pr}" : "");
        _samenvatting.Foreground = r.Ok ? Stijl.Goed : Stijl.Fout;
        _diagram.Zet(_t, r);
    }

    /// <summary>Members and their moment diagram (2D: in the drawing plane; 3D: projected on x-z, resultant moment).</summary>
    sealed class MomentDiagram : FrameworkElement
    {
        Truss? _t;
        FrameDesignResult? _r;
        public string? Selected;

        public void Zet(Truss t, FrameDesignResult r) { _t = t; _r = r; InvalidateVisual(); }

        Point Pr(Vec3 p) => _t!.Dim == 2 ? new Point(p.X, p.Y) : new Point(p.X + 0.35 * p.Y, p.Z + 0.2 * p.Y);

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            if (_t is null || _r is null || _t.NodeCount == 0) return;
            var pts = _t.NodeNames.ToDictionary(n => n, n => Pr(_t.P(n)));
            double x0 = pts.Values.Min(p => p.X), x1 = pts.Values.Max(p => p.X), y0 = pts.Values.Min(p => p.Y), y1 = pts.Values.Max(p => p.Y);
            double pad = 40, w = Math.Max(ActualWidth - 2 * pad, 10), h = Math.Max(ActualHeight - 2 * pad, 10);
            double s = Math.Min(w / Math.Max(x1 - x0, 1e-6), h / Math.Max(y1 - y0, 1e-6));
            Point S(Point p) => new(pad + (p.X - x0) * s + (w - (x1 - x0) * s) / 2, ActualHeight - pad - (p.Y - y0) * s - (h - (y1 - y0) * s) / 2);
            var lijn = new Pen(new SolidColorBrush(Color.FromRgb(0x8a, 0x96, 0xa3)), 1.5);
            var labels = Naming.MemberLabels(_t);
            double mmax = Math.Max(_r.MaxMomentKNm, 1e-12);
            double schaal = 0.08 * Math.Min(w, h) / mmax;    // px per kNm
            var vul = new SolidColorBrush(Color.FromArgb(90, 0x25, 0x63, 0xeb));
            var vulSel = new SolidColorBrush(Color.FromArgb(150, 0xe6, 0x7e, 0x22));
            var rand = new Pen(new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xeb)), 1);
            foreach (var m in _t.Members)
            {
                var a = S(pts[m.A]); var b = S(pts[m.B]);
                dc.DrawLine(lijn, a, b);
                if (!_r.Frame.Members.TryGetValue(m, out var f)) continue;
                var v = b - a;
                if (v.Length < 1e-9) continue;
                var nrm = new Vector(-v.Y, v.X); nrm.Normalize();
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(a, true, true);
                    for (int i = 0; i <= 20; i++)
                    {
                        double x = f.L * i / 20.0;
                        double mm = _t.Dim == 2 ? f.MyAt(x) : Math.Sqrt(f.MyAt(x) * f.MyAt(x) + f.MzAt(x) * f.MzAt(x));
                        ctx.LineTo(a + v * (i / 20.0) + nrm * (mm * schaal), true, false);
                    }
                    ctx.LineTo(b, true, false);
                }
                bool sel = labels.TryGetValue(m, out var lb) && lb == Selected;
                dc.DrawGeometry(sel ? vulSel : vul, rand, g);
            }
            var tekst = new FormattedText(Lang.T("largest moment") + $" {mmax * 1000:0.00} Nm", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                                          new Typeface("Segoe UI"), 12, Brushes.DimGray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(tekst, new Point(10, 8));
        }
    }
}
