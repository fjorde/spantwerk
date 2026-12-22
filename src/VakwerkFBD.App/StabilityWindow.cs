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

/// <summary>Stability (4.3): buckling modes and αcr, buckling lengths from the model and the second-order check.</summary>
public sealed class StabilityWindow : Window
{
    public sealed record Rij(string Staaf, string N, string Ncr, string Beta, string Mode, string U1, string UM, string U2, string Util, string Maatgevend, Brush Kleur);

    readonly Truss _t;
    readonly Materiaal _mat;
    readonly AnalysisSettings _as;
    readonly Action<StabilityResult?> _gebruik;
    readonly ComboBox _type = new() { Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
    readonly ComboBox _modus = new() { MinWidth = 300, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 4) };
    readonly ComboBox _combi = new() { Width = 370, HorizontalAlignment = HorizontalAlignment.Left };
    LoadSet? _gevallen;
    readonly TextBlock _samenvatting = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) };
    readonly TextBlock _details = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 4, 0, 4) };
    readonly ListView _lijst = new() { BorderThickness = new Thickness(0) };
    readonly ModeView _view = new();
    StabilityResult? _r;

    static readonly JointType[] Types = { JointType.Pinned, JointType.SemiRigid, JointType.Rigid };

    public StabilityWindow(Window owner, Truss t, Materiaal mat, AnalysisSettings a, JointType start, Action<StabilityResult?> gebruik)
    {
        Owner = owner;
        _t = t; _mat = mat; _as = a; _gebruik = gebruik;
        Title = Lang.T("Stability: buckling and second order");
        Width = 1320;
        Height = 860;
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
        _modus.SelectionChanged += (_, _) => { _view.Mode = _r is not null && _modus.SelectedIndex >= 0 && _modus.SelectedIndex < _r.Buckling.Modes.Count ? _r.Buckling.Modes[_modus.SelectedIndex] : null; _view.InvalidateVisual(); };

        var links = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
        links.Children.Add(new TextBlock { Text = Lang.T("Stability: buckling and second order"), FontSize = 18, FontWeight = FontWeights.SemiBold });
        links.Children.Add(Stijl.Zacht(Lang.T("Every member is split into 2 to 4 beam parts so it can bow between its nodes. Under the design load (forces × safety factor) Spantwerk finds the load factors λ at which the structure buckles, the buckling length of every compressed member, and the forces with second-order effects.")));
        links.Children.Add(Stijl.Sectie(Lang.T("Joints")));
        links.Children.Add(_type);
        if (LoadSet.Of(t) is { HasCases: true } set)
        {
            links.Children.Add(Stijl.Sectie(Lang.T("Loads")));
            _gevallen = set;
            _combi.Items.Add(Lang.T("Loads of the model (test load)"));
            _combi.Items.Add(Lang.T("Worst of all combinations"));
            foreach (var k in set.Combinations(t, a.SafetyFactor, mat, a).Where(k => k.Uls && !k.Booklet)) _combi.Items.Add(k.Name);
            _combi.SelectedIndex = 1;      // the same as the check overview, F6 and the report: the worst combination
            _combi.SelectionChanged += (_, _) => Bereken();
            links.Children.Add(_combi);
        }
        links.Children.Add(_samenvatting);
        links.Children.Add(_details);
        links.Children.Add(Stijl.Sectie(Lang.T("Methods")));
        links.Children.Add(Stijl.Zacht(Lang.T("β = 1: the normal member check (pinned ends, system length). β model: N_cr = λ·N_Ed of the lowest mode the member takes part in, β = π·√(E·I_min/N_cr)/L (in 2D out-of-plane buckling stays β = 1). 2nd order: P-Δ analysis with the sway imperfection in the shape of the lowest global mode, then N + M with β = 1 (EN 1993-1-1 5.2.2(7)b). The verdict uses the second-order check.")));
        var knoppen = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Analyse"), Bereken, true, 110));
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Use buckling lengths in Solve"), GebruikKniklengtes, false, 230));
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Back to β = 1"), () => _gebruik(null), false, 130));
        links.Children.Add(knoppen);

        var gv = new GridView();
        foreach (var (kop, veld, w) in new[] { (Lang.T("Member"), "Staaf", 60.0), ("N_Ed [kN]", "N", 74.0), ("N_cr [kN]", "Ncr", 74.0), ("β", "Beta", 50.0), (Lang.T("Mode"), "Mode", 48.0),
                                                 ("β = 1", "U1", 56.0), (Lang.T("β model"), "UM", 64.0), (Lang.T("2nd order"), "U2", 70.0) })
            gv.Columns.Add(new GridViewColumn { Header = kop, DisplayMemberBinding = new Binding(veld), Width = w });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Util."), Width = 60, CellTemplate = Kleurcel("Util") });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Governing"), DisplayMemberBinding = new Binding("Maatgevend"), Width = 230 });
        _lijst.View = gv;
        _lijst.SelectionChanged += (_, _) => { _view.Selected = _lijst.SelectedItem is Rij r ? r.Staaf : null; _view.InvalidateVisual(); };

        var rechts = new Grid { Margin = new Thickness(8, 0, 0, 0) };
        rechts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rechts.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.1, GridUnitType.Star) });
        rechts.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var kop1 = new StackPanel { Orientation = Orientation.Horizontal };
        kop1.Children.Add(new TextBlock { Text = Lang.T("Buckling mode") + ": ", FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 4, 6, 4), VerticalAlignment = VerticalAlignment.Center });
        kop1.Children.Add(_modus);
        rechts.Children.Add(kop1);
        var b1 = new Border { Child = _view, Background = Brushes.White, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 8), ClipToBounds = true };
        var b2 = new Border { Child = _lijst, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) };
        Grid.SetRow(b1, 1); Grid.SetRow(b2, 2);
        rechts.Children.Add(b1); rechts.Children.Add(b2);

        var grid = new Grid { Margin = new Thickness(8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(420) });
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

    public StabilityResult? Result => _r;

    static DataTemplate Kleurcel(string veld)
    {
        var f = new FrameworkElementFactory(typeof(TextBlock));
        f.SetBinding(TextBlock.TextProperty, new Binding(veld));
        f.SetBinding(TextBlock.ForegroundProperty, new Binding("Kleur"));
        f.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        return new DataTemplate { VisualTree = f };
    }

    static string P(double u) => $"{u * 100:0} %";

    /// <summary>Solve analyses the loads of the model, so the buckling lengths come from those loads, also when the window shows
    /// a load combination.</summary>
    async void GebruikKniklengtes()
    {
        if (_r is not StabilityResult r || _bezig) return;
        if (r.Combination != "" && _t.Loads.Count > 0)
        {
            var model = _t.Clone();
            var instellingen = _as.Clone();
            Cursor = System.Windows.Input.Cursors.Wait;
            try { r = await Task.Run(() => StabilityCheck.Run(model, _mat, instellingen, r.Joints, Naming.MemberLabels(model))); }
            catch (InvalidOperationException ex) { _samenvatting.Text = ex.Message; _samenvatting.Foreground = Stijl.Fout; return; }
            finally { Cursor = null; }
        }
        _gebruik(r);
    }

    bool _bezig, _opnieuw;

    async void Bereken()
    {
        if (_t.Members.Any(m => DesignCheck.ProfileOf(_t, m) is null))
        {
            _samenvatting.Text = Lang.T("Every member needs a profile first (Optimize, F6).");
            _samenvatting.Foreground = Stijl.Fout;
            return;
        }
        var type = Types[Math.Max(0, _type.SelectedIndex)];
        if (_bezig) { _opnieuw = true; return; }
        _bezig = true;
        Cursor = System.Windows.Input.Cursors.Wait;
        _samenvatting.Text = Lang.T("Analysing...");
        _samenvatting.Foreground = Brushes.DimGray;
        var model = _t.Clone();
        var instellingen = _as.Clone();
        int keuze = _gevallen is null ? 0 : _combi.SelectedIndex;
        string combinatie = keuze > 1 ? (string)_combi.SelectedItem : "";
        var gevallen = _gevallen?.Clone();
        try
        {
            if (keuze <= 0 || gevallen is null) _r = await Task.Run(() => StabilityCheck.Run(model, _mat, instellingen, type, Naming.MemberLabels(model)));
            else
            {
                var (c0, r0) = await Task.Run(() =>
                {
                    if (keuze == 1) return StabilityCheck.RunCombinations(model, _mat, instellingen, type, gevallen).First();
                    var c = gevallen.Combinations(model, instellingen.SafetyFactor, _mat, instellingen).First(c => c.Name == combinatie);
                    return (c, StabilityCheck.Run(LoadSet.Loaded(model, c), _mat, LoadSet.SettingsFor(instellingen, c), type, Naming.MemberLabels(model)));
                });
                _r = r0;
                combinatie = c0.Name;
            }
        }
        catch (InvalidOperationException ex)
        {
            _r = null;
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
        var r = _r;
        Tag = r;
        var labels = Naming.MemberLabels(_t);
        string Lab(Member? m) => m is Member x && labels.TryGetValue(x, out var l) ? l : "-";
        _modus.Items.Clear();
        for (int i = 0; i < r.Buckling.Modes.Count; i++)
        {
            var md = r.Buckling.Modes[i];
            _modus.Items.Add($"{i + 1}:  λ = {md.Lambda:0.00}  ·  " + (md.Global ? Lang.T("global") : Lang.T("member") + " " + Lab(md.Main)));
        }
        _modus.SelectedIndex = r.Buckling.Modes.Count > 0 ? 0 : -1;
        _lijst.ItemsSource = r.Members.OrderByDescending(m => m.Util).Select(m => new Rij(m.Label, $"{m.NEd:0.000}",
            m.Ncr is double n ? $"{n:0.00}" : "-", m.BetaModel is double b ? $"{b:0.00}" : "-", m.Mode is int k ? $"{k + 1}" : "-",
            P(m.UtilBeta1), P(m.UtilModel), m.UtilSecondOrder is double u2 ? P(u2) : "-", P(m.Util), Tr.Governing(m.Governing),
            m.Ok ? m.Util > 0.85 ? Brushes.DarkOrange : Stijl.Goed : Stijl.Fout)).ToList();
        var c = r.Critical;
        _samenvatting.Text = (r.Ok ? "✔ " + Lang.T("Stable, and every member carries the second-order forces") : "✖ " + Lang.T("Not stable enough or a member is overloaded")) +
            (combinatie == "" ? "" : "\n" + Lang.T("Combination") + ": " + Lang.T(combinatie)) +
            $"\nαcr = {r.AlphaCr:0.00}" + (double.IsPositiveInfinity(r.AlphaCrGlobal) ? "" : $"  ·  αcr,global = {r.AlphaCrGlobal:0.00}") +
            (c is null ? "" : "\n" + Lang.T("highest utilisation") + $" {c.Util * 100:0} % ({c.Label})");
        _samenvatting.Foreground = r.Ok ? Stijl.Goed : Stijl.Fout;
        var so = r.SecondOrder;
        _details.Text = Lang.T(r.Classification) +
            "\n" + (combinatie == "" ? Lang.T("Design load = (load × dynamic factor + self-weight) × safety factor") + $" {r.LoadFactor:0.##}." : Lang.T("The factors of the combination are in the loads.")) +
            (so is null ? "\n" + Lang.T("Second order") + ": " + Lang.T(r.SecondOrderError ?? "-")
                        : "\n" + Lang.T("Imperfection") + ": " + Lang.T(so.ImperfectionText) + "." +
                          "\n" + Lang.T("Second order") + $": {so.Iterations} " + Lang.T("iterations") + (so.Converged ? "" : " (" + Lang.T("not converged") + ")") +
                          $", " + Lang.T("displacements × ") + $"{so.Amplification:0.00}.") +
            "\n" + string.Format(CultureInfo.InvariantCulture, Lang.T("Model: {0} parts per member, {1} unknowns, {2:0} ms."), r.Buckling.Subdivisions, r.Buckling.Dofs, r.Buckling.MillisecondsUsed);
        _view.Zet(_t, r);
        _view.Mode = r.Buckling.Modes.FirstOrDefault();
        _view.InvalidateVisual();
    }

    /// <summary>The model with a buckling mode on top (2D: drawing plane; 3D: oblique projection).</summary>
    sealed class ModeView : FrameworkElement
    {
        Truss? _t;
        StabilityResult? _r;
        public BucklingMode? Mode;
        public string? Selected;

        public void Zet(Truss t, StabilityResult r) { _t = t; _r = r; }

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
            var grijs = new Pen(new SolidColorBrush(Color.FromRgb(0xc4, 0xcb, 0xd4)), 1.5);
            var blauw = new Pen(new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xeb)), 2);
            var oranje = new Pen(new SolidColorBrush(Color.FromRgb(0xe6, 0x7e, 0x22)), 3);
            var labels = Naming.MemberLabels(_t);
            double amp = 0.12 * Math.Max(x1 - x0, y1 - y0);
            foreach (var m in _t.Members)
            {
                dc.DrawLine(grijs, S(pts[m.A]), S(pts[m.B]));
                if (Mode is null || !Mode.MemberShape.TryGetValue(m, out var sh)) continue;
                var a = _t.P(m.A); var b = _t.P(m.B);
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    for (int i = 0; i < sh.Length; i++)
                    {
                        var p = a + (b - a) * (i / (double)(sh.Length - 1)) + sh[i] * amp;
                        if (i == 0) ctx.BeginFigure(S(Pr(p)), false, false); else ctx.LineTo(S(Pr(p)), true, false);
                    }
                }
                bool sel = labels.TryGetValue(m, out var lb) && lb == Selected;
                dc.DrawGeometry(null, sel ? oranje : blauw, g);
            }
            if (Mode is not null)
            {
                var tekst = new FormattedText($"λ = {Mode.Lambda:0.00}", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                                              new Typeface("Segoe UI"), 13, Brushes.DimGray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(tekst, new Point(10, 8));
            }
        }
    }
}
