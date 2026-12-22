using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

public record KnoopRij(string Naam, string X, string Y, string Z, string Extra);
public record StaafRij(string Naam, string Knopen, string Lengte, string N, string Soort, Brush Kleur);
public record ReactieRij(string Reactie, string Knoop, string Waarde);
public record EisRij(string Status, string Eis, string Toelichting, Brush Kleur, string Code = "");
public record ProfielRij(string Staaf, string Profiel, string Materiaal, string N, string L, string Benut, string Maatgevend, string Massa, Brush Kleur);

/// <summary>Main window (built in code): header bar, ribbon, properties and nodes on the left, the drawing (2D or 3D)
/// in the middle, results / members / requirements on the right, and the start screen on top.</summary>
public partial class MainWindow : Window
{
    Truss _t = new(2) { Title = "New 2D truss" };
    TrussResult? _r;
    DesignResult? _design;
    Dictionary<Member, string> _labels = new();
    string? _pad;
    bool _gewijzigd;
    bool _toon3D;
    readonly List<string> _undo = new();
    readonly List<string> _redo = new();
    Materiaal _mat = Materialen.Get(Materialen.StaalProject);
    readonly AnalysisSettings _as = new() { SkewMm = 10, SkewDegrees = 2 };
    readonly OptimizerSettings _os = new();

    readonly TrussCanvas2D _canvas = new();
    readonly View3D _view3d = new();
    readonly ContentControl _midden = new();
    readonly ListView _knopen, _staven, _reacties, _eisen, _profielen;
    readonly StackPanel _eigenschappen = new() { Margin = new Thickness(12, 10, 12, 10) };
    readonly StackPanel _samenvatting = new();
    readonly StackPanel _profielSamenvatting = new();
    readonly Border _eisBanner = new() { CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 6) };
    readonly TextBlock _status = new() { Text = "Ready" };
    readonly TextBlock _modelInfo = new() { Foreground = Stijl.TekstZacht };
    readonly TextBlock _positie = new() { Foreground = Stijl.TekstZacht };
    readonly TextBlock _kopTitel = new() { Foreground = Stijl.KopbalkTekst, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), Opacity = 0.85 };
    readonly StackPanel _info = new() { Margin = new Thickness(4, 6, 4, 6) };
    readonly TabControl _tabs = new() { Margin = new Thickness(0, 6, 6, 6) };
    readonly Dictionary<EditMode, ToggleButton> _modeKnoppen = new();
    readonly Grid _root = new();
    WelcomeScreen? _welkom;
    TabItem _tabResultaten = null!, _tabProfielen = null!, _tabEisen = null!, _tabInfo = null!;
    readonly DispatcherTimer _anim = new() { Interval = TimeSpan.FromMilliseconds(33) };
    DateTime _animStart;
    bool? _startMetWelkom;

    public MainWindow()
    {
        Width = 1500;
        Height = 920;
        MinWidth = 1050;
        MinHeight = 660;
        Scherm.Pas(this, maximaliseerAlsTeGroot: true);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        Icon = AppInfo.Icoon;
        Stijl.Toepassen(this);
        _knopen = Lijst(Tekstkolom("Node", "Naam", 56), Tekstkolom("x [mm]", "X", 64), Tekstkolom("y [mm]", "Y", 64), Tekstkolom("z [mm]", "Z", 54), Tekstkolom("Support / load", "Extra", 130));
        _staven = Lijst(Tekstkolom("Member", "Naam", 58), Tekstkolom("Nodes", "Knopen", 76), Tekstkolom("L [mm]", "Lengte", 60), Kleurkolom("N [kN]", "N", "Kleur", 70), Kleurkolom("Type", "Soort", "Kleur", 92));
        _reacties = Lijst(Tekstkolom("Reaction", "Reactie", 96), Tekstkolom("Node", "Knoop", 70), Tekstkolom("Value [kN]", "Waarde", 96));
        _eisen = Lijst(Kleurkolom("", "Status", "Kleur", 28), Tekstkolom("Requirement", "Eis", 170), Tekstkolom("Details", "Toelichting", 420));
        // a failed requirement: select the nodes / members it is about in the drawing
        _eisen.SelectionChanged += (_, _) =>
        {
            if (_eisen.SelectedItem is not EisRij { Code.Length: > 0 } rij || _t.Eisen is not Requirements e) return;
            if (!e.Offenders(_t).TryGetValue(rij.Code, out var it)) return;
            _canvas.SelectMany(it.Nodes, it.Members);
            _status.Text = rij.Eis + ": " + string.Join(", ", it.Nodes.Concat(it.Members.Select(m => _labels.TryGetValue(m, out var l) ? l : m.ToString())).Take(15));
        };
        _profielen = Lijst(Tekstkolom("Member", "Staaf", 58), Tekstkolom("Profile", "Profiel", 126), Tekstkolom("Metal", "Materiaal", 72), Tekstkolom("N [kN]", "N", 62),
                           Kleurkolom("Util.", "Benut", "Kleur", 54), Tekstkolom("Governing", "Maatgevend", 170), Tekstkolom("Mass [g]", "Massa", 60));

        var dock = new DockPanel();
        var kop = MaakKopbalk();
        DockPanel.SetDock(kop, Dock.Top);
        dock.Children.Add(kop);
        var lint = MaakLint();
        DockPanel.SetDock(lint, Dock.Top);
        dock.Children.Add(lint);
        var sb = new StatusBar { Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(6, 1, 6, 1) };
        sb.Items.Add(new StatusBarItem { Content = _status });
        sb.Items.Add(new Separator());
        sb.Items.Add(new StatusBarItem { Content = _modelInfo });
        sb.Items.Add(new Separator());
        sb.Items.Add(new StatusBarItem { Content = _positie });
        DockPanel.SetDock(sb, Dock.Bottom);
        dock.Children.Add(sb);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300), MinWidth = 220 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(470), MinWidth = 280 });
        var links = MaakLinks();
        Grid.SetColumn(links, 0);
        grid.Children.Add(links);
        grid.Children.Add(Splitter(1));
        var midden = new Border
        {
            Child = _midden, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), Margin = new Thickness(0, 6, 0, 6), Background = Kleuren.Achtergrond,
            CornerRadius = new CornerRadius(8), ClipToBounds = true,
        };
        Grid.SetColumn(midden, 2);
        grid.Children.Add(midden);
        grid.Children.Add(Splitter(3));
        MaakTabs();
        Grid.SetColumn(_tabs, 4);
        grid.Children.Add(_tabs);
        dock.Children.Add(grid);
        _root.Children.Add(dock);
        Content = _root;

        var s = AppSettings.Current;
        _canvas.Backdrop = Enum.TryParse<Backdrop>(s.Backdrop, out var bd) ? bd : Backdrop.Workshop;
        _view3d.Backdrop = _canvas.Backdrop;
        _view3d.Joints = _as.Connections;
        _canvas.ColorBy = _view3d.ColorBy = Enum.TryParse<ColorMode>(s.ColorMode, out var cm) ? cm : ColorMode.Utilisation;
        _canvas.AutoConnect = s.AutoConnect;
        _canvas.Symmetry = s.Symmetry;
        _canvas.AxisMoved += x => _status.Text = Lang.Dutch ? $"Symmetrieas verplaatst naar x = {x * 1000:0} mm." : $"Symmetry axis moved to x = {x * 1000:0} mm.";
        ZetSnap(s.Snap);
        LaadAchtergrondAfbeelding();

        _midden.Content = _canvas;
        _canvas.BeforeChange += Snapshot;
        _canvas.Changed += msg => NaWijziging(msg);
        _canvas.SupportRequested += DlgOplegging;
        _canvas.LoadRequested += DlgBelasting;
        _canvas.StatusText += st => _positie.Text = st;
        _canvas.SelectionChanged += VernieuwEigenschappen;
        // the 3D view edits the same truss and shares the selection with the 2D drawing (one selection, one property panel)
        _canvas.SelectionChanged += () => _view3d.Markeer(_canvas.SelectedNode, _canvas.SelectedMember);
        _view3d.SnapStap = () => _canvas.SnapStep ?? 0.01;
        _view3d.BeforeChange += Snapshot;
        _view3d.Changed += msg => NaWijziging(msg);
        _view3d.SupportRequested += DlgOplegging;
        _view3d.LoadRequested += DlgBelasting;
        _view3d.StatusText += st => _status.Text = st;
        _view3d.Selected += (n, m) =>
        {
            if (n is not null) _canvas.SelectNode(n);
            else if (m is Member mm) _canvas.SelectMember(mm);
            else _canvas.ClearSelection();
        };
        _knopen.SelectionChanged += (_, _) =>
        {
            if (_knopen.SelectedItem is KnoopRij k && k.Naam != _canvas.SelectedNode) _canvas.SelectNode(k.Naam);
        };
        _knopen.MouseDoubleClick += (_, _) => { if (_knopen.SelectedItem is KnoopRij k) DlgKnoopBewerken(k.Naam); };
        _staven.SelectionChanged += (_, _) => SelecteerUitLijst(_staven.SelectedItem is StaafRij r ? r.Naam : null);
        _profielen.SelectionChanged += (_, _) => SelecteerUitLijst(_profielen.SelectedItem is ProfielRij r ? r.Staaf : null);
        _anim.Tick += (_, _) => AnimatieStap();
        if (Lang.Dutch)
        {
            // status texts are set in many places: translate them as they change
            var d = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
            foreach (var tb in new[] { _status, _modelInfo })
                d.AddValueChanged(tb, (_, _) => { var x = Lang.T(tb.Text); if (x != tb.Text) tb.Text = x; });
        }
        PreviewKeyDown += Toetsen;
        ZetModel(_t, null, "Welcome. Choose a start option, or draw with Node and Member.");
        ZetModus(EditMode.Select);
        TaalKnop.Wissel = WisselTaal;
        Loaded += (_, _) =>
        {
            if (_startMetWelkom ?? AppSettings.Current.ShowWelcome) ToonWelkom();
            else ToonUitlegAlsNodig();
            // quiet update check a few seconds after start-up (installed program only, see Updater)
            var klok = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            klok.Tick += (_, _) => { klok.Stop(); ZoekUpdate(false); };
            klok.Start();
        };
    }

    // ------------------------------------------------------------------ building blocks
    static GridViewColumn Tekstkolom(string kop, string pad, double breedte) =>
        new() { Header = kop, DisplayMemberBinding = new Binding(pad), Width = breedte };

    static GridViewColumn Kleurkolom(string kop, string pad, string kleurPad, double breedte)
    {
        var f = new FrameworkElementFactory(typeof(TextBlock));
        f.SetBinding(TextBlock.TextProperty, new Binding(pad));
        f.SetBinding(TextBlock.ForegroundProperty, new Binding(kleurPad));
        f.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        return new GridViewColumn { Header = kop, Width = breedte, CellTemplate = new DataTemplate { VisualTree = f } };
    }

    static ListView Lijst(params GridViewColumn[] kolommen)
    {
        var gv = new GridView();
        foreach (var k in kolommen) gv.Columns.Add(k);
        return new ListView { View = gv, BorderThickness = new Thickness(0) };
    }

    static GridSplitter Splitter(int kolom)
    {
        var s = new GridSplitter { Width = 6, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext, Background = Brushes.Transparent };
        Grid.SetColumn(s, kolom);
        return s;
    }

    Border MaakKopbalk()
    {
        var dp = new DockPanel { Height = 42 };
        var logo = new Image { Source = AppInfo.Icoon, Width = 24, Height = 24, Margin = new Thickness(12, 0, 8, 0) };
        dp.Children.Add(logo);
        dp.Children.Add(new TextBlock { Text = AppInfo.Naam, Foreground = Brushes.White, FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        dp.Children.Add(new TextBlock { Text = "  " + AppInfo.Versie, Foreground = Stijl.KopbalkTekst, Opacity = 0.6, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
        var rechts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0) };
        Button Kopknop(string glyph, string tekst, string tip, Action a)
        {
            var b = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock { Text = glyph, FontFamily = Stijl.Iconen, Foreground = Brushes.White, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) },
                        new TextBlock { Text = tekst, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
                ToolTip = tip, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(2, 6, 2, 6), Cursor = Cursors.Hand,
            };
            b.Template = HeaderTemplate();
            b.Click += (_, _) => a();
            return b;
        }
        rechts.Children.Add(Kopknop(Stijl.IHome, "Start screen", "Back to the start screen (templates, simulations, recent files)", ToonWelkom));
        rechts.Children.Add(Kopknop(Stijl.ILab, "Simulation lab", "Test the KUBO / Octatube / Mammoet trusses with different profiles", () => OpenSimLab(null)));
        rechts.Children.Add(Kopknop(Stijl.IInfo, "How it works", "Short guide (can be switched off)", () => ToonUitleg(true)));
        var taal = TaalKnop.Maak(donker: true);
        taal.Margin = new Thickness(10, 0, 4, 0);
        rechts.Children.Add(taal);
        DockPanel.SetDock(rechts, Dock.Right);
        dp.Children.Add(rechts);
        dp.Children.Add(_kopTitel);
        return new Border { Background = Stijl.Kopbalk, Child = dp };
    }

    static ControlTemplate HeaderTemplate()
    {
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        bd.SetBinding(Border.PaddingProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        var tpl = new ControlTemplate(typeof(Button)) { VisualTree = bd };
        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Border.BackgroundProperty, Kleuren.B("#ffffff", 0.12), "bd"));
        tpl.Triggers.Add(over);
        return tpl;
    }

    UIElement MaakLinks()
    {
        var grid = new Grid { Margin = new Thickness(6, 6, 0, 6) };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.4, GridUnitType.Star), MinHeight = 140 });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 120 });
        var eig = new Border
        {
            Child = new ScrollViewer { Content = _eigenschappen, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        };
        grid.Children.Add(eig);
        var sp = new GridSplitter { Height = 6, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeDirection = GridResizeDirection.Rows, Background = Brushes.Transparent };
        Grid.SetRow(sp, 1);
        grid.Children.Add(sp);
        var kn = new DockPanel();
        var kop = new TextBlock { Text = "Nodes  (double-click to edit)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(12, 9, 12, 4) };
        DockPanel.SetDock(kop, Dock.Top);
        kn.Children.Add(kop);
        kn.Children.Add(_knopen);
        var knb = new Border { Child = kn, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), ClipToBounds = true };
        Grid.SetRow(knb, 2);
        grid.Children.Add(knb);
        return grid;
    }

    void MaakTabs()
    {
        var res = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(_samenvatting, Dock.Top);
        res.Children.Add(_samenvatting);
        var rk = new TextBlock { Text = "Support reactions", FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 8, 2, 4) };
        DockPanel.SetDock(_reacties, Dock.Bottom);
        _reacties.MaxHeight = 170;
        res.Children.Add(_reacties);
        DockPanel.SetDock(rk, Dock.Bottom);
        res.Children.Add(rk);
        res.Children.Add(_staven);
        _tabResultaten = new TabItem { Header = "Results", Content = res };
        _tabProfielen = new TabItem { Header = "Members & profiles", Content = MaakProfielTab() };

        var eis = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(_eisBanner, Dock.Top);
        eis.Children.Add(_eisBanner);
        var knoppen = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        knoppen.Children.Add(Stijl.Knop(Stijl.IEis, "Check again", "Check the model against the project requirements", EisenToetsen, groot: false));
        knoppen.Children.Add(Stijl.Knop(Stijl.IStaaf, "Edit dimensions...", "Enter the dimensions of the test rig (mm)", DlgEisenAanpassen, groot: false));
        DockPanel.SetDock(knoppen, Dock.Top);
        eis.Children.Add(knoppen);
        eis.Children.Add(_eisen);
        _tabEisen = new TabItem { Header = "Requirements", Content = eis };
        _tabInfo = new TabItem { Header = "Info", Content = new ScrollViewer { Content = _info, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        foreach (var tab in new[] { _tabResultaten, _tabProfielen, _tabEisen, _tabInfo }) _tabs.Items.Add(tab);
    }

    UIElement MaakProfielTab()
    {
        var dp = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(_profielSamenvatting, Dock.Top);
        dp.Children.Add(_profielSamenvatting);
        var knoppen = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        knoppen.Children.Add(Stijl.Knop(Stijl.IAuto, "Optimize (F6)", "Find the lightest profile for every member (steel and aluminium, all shapes)", DlgOptimaliseer, groot: false));
        knoppen.Children.Add(Stijl.Knop(Stijl.IProfiel, "Same profile for all...", "Give every member the same profile", () => DlgProfielToewijzen(null), groot: false));
        knoppen.Children.Add(Stijl.Knop(Stijl.IPlaat, "Cutting plan", "Strips on the sheets (nesting) and cutting list", ToonSnijplan, groot: false));
        DockPanel.SetDock(knoppen, Dock.Top);
        dp.Children.Add(knoppen);
        dp.Children.Add(_profielen);
        return dp;
    }

    void SelecteerUitLijst(string? label)
    {
        if (label is null) return;
        var m = _labels.FirstOrDefault(kv => kv.Value == label).Key;
        if (_t.FindMember(m.A ?? "", m.B ?? "") is Member mm && _canvas.SelectedMember != mm) _canvas.SelectMember(mm);
    }

    // ------------------------------------------------------------------ properties panel
    static TextBox Invoer(string tekst) => new() { Text = tekst, Margin = new Thickness(0, 2, 0, 2) };

    static Grid Rijen(params (string label, UIElement veld)[] rijen)
    {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 8) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < rijen.Length; i++)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = new TextBlock { Text = rijen[i].label, VerticalAlignment = VerticalAlignment.Center, Foreground = Stijl.TekstZacht, Margin = new Thickness(0, 2, 4, 2) };
            Grid.SetRow(l, i);
            g.Children.Add(l);
            Grid.SetRow(rijen[i].veld, i);
            Grid.SetColumn(rijen[i].veld, 1);
            g.Children.Add(rijen[i].veld);
        }
        return g;
    }

    static string Mm(double m) => (m * 1000).ToString("0.###", CultureInfo.InvariantCulture);

    void VernieuwEigenschappen()
    {
        var p = _eigenschappen;
        p.Children.Clear();
        if (_canvas.SelectedNode is string n && _t.HasNode(n)) EigenschappenKnoop(p, n);
        else if (_canvas.SelectedMember is Member m && _t.FindMember(m.A, m.B) is Member mm) EigenschappenStaaf(p, mm);
        else
        {
            p.Children.Add(Stijl.Kop("Properties", 15));
            p.Children.Add(Stijl.Zacht("Click a node or a member in the drawing to see and change its data here."));
            p.Children.Add(Stijl.Sectie("Model"));
            var det = _t.GetDeterminacy();
            p.Children.Add(Rijen(("Title", new TextBlock { Text = _t.Title, TextWrapping = TextWrapping.Wrap }),
                                 ("Type", new TextBlock { Text = _t.Dim == 2 ? "2D truss" : "3D truss" }),
                                 ("Nodes", new TextBlock { Text = det.Nodes.ToString() }),
                                 ("Members", new TextBlock { Text = det.Members.ToString() }),
                                 ("Stability", new TextBlock { Text = det.Text, TextWrapping = TextWrapping.Wrap, Foreground = det.Degree < 0 ? Stijl.Fout : Kleuren.Tekst }),
                                 ("Safety factor", new TextBlock { Text = $"{_as.SafetyFactor:0.##}  (dynamic × {_as.DynamicFactor:0.##}, self-weight {(_as.IncludeSelfWeight ? "on" : "off")})", TextWrapping = TextWrapping.Wrap })));
            var w = new WrapPanel();
            w.Children.Add(Stijl.Knop(Stijl.IInstel, "Loads & safety...", "Safety factor, dynamic factor, self-weight, deflection limit, bolts", DlgInstellingen, groot: false));
            w.Children.Add(Stijl.Knop(Stijl.INaam, "Tidy node names", "Rename nodes logically: S = support, T = top chord, B = bottom chord", HernoemKnopen, groot: false));
            p.Children.Add(w);
            p.Children.Add(Stijl.Sectie("Member names"));
            p.Children.Add(Stijl.Zacht("TC = top chord, BC = bottom chord, V = vertical, D = diagonal, LG = support leg; in 3D also C = chord, P = purlin, X = bracing. Numbered from left to right."));
        }
    }

    void EigenschappenKnoop(StackPanel p, string n)
    {
        var q = _t.P(n);
        p.Children.Add(Stijl.Kop($"Node {n}", 15));
        var naam = Invoer(n);
        var ex = Invoer(Mm(q.X));
        var ey = Invoer(Mm(q.Y));
        var ez = Invoer(Mm(q.Z));
        var types = new List<string> { "(none)" };
        types.AddRange(Supports.Table(_t.Dim).Keys.Select(Tr.Support));
        var opl = new ComboBox { ItemsSource = types, Margin = new Thickness(0, 2, 0, 2) };
        opl.SelectedItem = _t.SupportsByNode.TryGetValue(n, out var st) ? Tr.Support(st) : "(none)";
        _t.Loads.TryGetValue(n, out var f);
        var fx = Invoer(InvoerVenster.Tekst(Math.Round(f.X, 6)));
        var fy = Invoer(InvoerVenster.Tekst(Math.Round(f.Y, 6)));
        var fz = Invoer(InvoerVenster.Tekst(Math.Round(f.Z, 6)));
        var rijen = new List<(string, UIElement)> { ("Name", naam), ("x [mm]", ex), ("y [mm]", ey) };
        if (_t.Dim == 3) rijen.Add(("z [mm]", ez));
        rijen.Add(("Support", opl));
        rijen.Add(("Fx [kN]", fx));
        rijen.Add(("Fy [kN]", fy));
        if (_t.Dim == 3) rijen.Add(("Fz [kN]", fz));
        p.Children.Add(Rijen(rijen.ToArray()));
        p.Children.Add(Stijl.Zacht(_t.Dim == 2 ? "Downward load = negative Fy. 70 kg = 0.687 kN." : "Downward load = negative Fz. 70 kg = 0.687 kN."));
        if (_r?.Displacements is Dictionary<string, Vec3> u && u.TryGetValue(n, out var du))
            p.Children.Add(Stijl.Zacht($"Displacement: {du.Length * 1000:0.00} mm"));
        if (_canvas.Symmetry && _canvas.MirrorOf(n) is string mi && mi != n) p.Children.Add(Stijl.Zacht($"Mirror node: {mi} (moves along when you drag)."));
        var knoppen = new WrapPanel();
        knoppen.Children.Add(Stijl.Knop(Stijl.IEis, "Apply", "Apply name, position, support and load", () =>
        {
            try
            {
                var nieuw = new Vec3(InvoerVenster.Getal(ex.Text) / 1000, InvoerVenster.Getal(ey.Text) / 1000, _t.Dim == 3 ? InvoerVenster.Getal(ez.Text) / 1000 : 0.0);
                double gx = InvoerVenster.Getal(fx.Text), gy = InvoerVenster.Getal(fy.Text), gz = _t.Dim == 3 ? InvoerVenster.Getal(fz.Text) : 0.0;
                string nn = naam.Text.Trim();
                if (nn.Length == 0 || (nn != n && _t.HasNode(nn))) throw new FormatException();
                Snapshot();
                _t.MoveNode(n, nieuw);
                var sel = opl.SelectedItem as string;
                if (sel is not null && sel != "(none)") _t.AddSupport(n, Tr.SupportKey(sel)); else _t.SupportsByNode.Remove(n);
                _t.AddLoad(n, gx, gy, gz);
                if (nn != n) _t.RenameNodes(new Dictionary<string, string> { [n] = nn });
                NaWijziging($"Node {nn} updated");
                _canvas.SelectNode(nn);
            }
            catch (FormatException)
            {
                Dlg.Show(this, "Enter numbers everywhere (point or comma) and a unique name.", "Node", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }, groot: false));
        knoppen.Children.Add(Stijl.Knop(Stijl.IWeg, "Delete", "Delete this node and its members (Del)", VerwijderSelectie, groot: false));
        p.Children.Add(knoppen);
    }

    void EigenschappenStaaf(StackPanel p, Member mm)
    {
        string lab = _labels.TryGetValue(mm, out var l) ? l : mm.ToString();
        p.Children.Add(Stijl.Kop($"Member {lab}", 15));
        p.Children.Add(Stijl.Zacht($"{Tr.Role(lab)}, from node {mm.A} to {mm.B}"));
        var rijen = new List<(string, UIElement)> { ("Length", new TextBlock { Text = $"{_t.Length(mm) * 1000:0.#} mm" }) };
        var ev = _design?.Members.FirstOrDefault(x => x.Member == mm);
        if (_r is not null && _r.Forces.TryGetValue(mm, out double N))
        {
            var kleur = N > 1e-9 ? Kleuren.Trek : N < -1e-9 ? Kleuren.Druk : Kleuren.Nul;
            rijen.Add(("Force", new TextBlock { Text = $"{N:+0.000;-0.000;0.000} kN", Foreground = kleur, FontWeight = FontWeights.SemiBold }));
            rijen.Add(("Type", new TextBlock { Text = N > 1e-9 ? "tension" : N < -1e-9 ? "compression (buckling!)" : "zero-force member", Foreground = kleur }));
        }
        else rijen.Add(("Force", new TextBlock { Text = "not solved yet (F5)", Foreground = Stijl.TekstZacht }));
        var prof = DesignCheck.ProfileOf(_t, mm);
        if (prof is not null)
        {
            var mat = DesignCheck.MaterialOf(prof, _mat);
            rijen.Add(("Profile", new TextBlock { Text = Tr.Profile(prof.Naam), FontWeight = FontWeights.SemiBold }));
            rijen.Add(("Section", new TextBlock { Text = $"A = {prof.A:0.0} mm²,  I min = {prof.Imin:0} mm⁴,  i = {prof.I:0.0} mm", TextWrapping = TextWrapping.Wrap }));
            rijen.Add(("Mass", new TextBlock { Text = $"{prof.A * 1e-6 * mat.Rho * 1000:0.0} g/m  →  {prof.A * 1e-6 * mat.Rho * _t.Length(mm) * 1000:0.0} g" }));
            if (prof.Project) rijen.Add(("Flat strip", new TextBlock { Text = $"{prof.Strook:0.#} mm wide{(prof.Pieces > 1 ? " (× 2 pieces)" : "")}" }));
            if (prof.Project && ev is null && Splice.Plan(prof, _t.Length(mm) * 1000, _os.Sheets, _as.Connections) is SplicePlan sp0)
                rijen.Add(("Made of", new TextBlock { Text = $"{sp0.Parts} parts: {string.Join(" + ", sp0.PartLengths.Select(x => $"{x:0}"))} mm with {sp0.Splices} bolted splice plate(s) (solve for the check)", TextWrapping = TextWrapping.Wrap }));
            if (ev is not null && ev.HasProfile)
            {
                rijen.Add(("Utilisation", new TextBlock { Text = $"{ev.Util * 100:0} %  ({Tr.Governing(ev.Governing)})", Foreground = BenutKleur(ev.Util), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }));
                if (ev.Check is ToetsResultaat tr)
                    rijen.Add(("Capacity", new TextBlock { Text = $"{tr.Cap:0.00} kN" + (tr.Trek ? "" : $"  (λ {tr.Lam:0}, χ {tr.Chi:0.00})"), TextWrapping = TextWrapping.Wrap }));
                if (ev.Connection is ConnectionCheck cc)
                    rijen.Add(("Bolts", new TextBlock { Text = $"{_as.Connections.For(_t).BoltsPerEnd} × M{_as.Connections.BoltDiameter}: {cc.Capacity:0.00} kN ({cc.Mode}), use {ev.UtilConnection * 100:0} %", TextWrapping = TextWrapping.Wrap }));
                if (ev.Problem is string probleem)
                    rijen.Add(("Workshop", new TextBlock { Text = "Cannot be built: " + probleem, Foreground = Stijl.Fout, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }));
                if (ev.Splice is SplicePlan sp)
                    rijen.Add(("Made of", new TextBlock
                    {
                        Text = $"{sp.Parts} parts: {string.Join(" + ", sp.PartLengths.Select(x => $"{x:0}"))} mm (one strip is max. {_os.Sheets.MaxStrip:0} mm). " +
                               $"{sp.Splices} splice plate{(sp.Splices == 1 ? "" : "s")} {sp.PlateLength:0} × {sp.PlateWidth:0} × {sp.PlateThickness:0.#} mm" +
                               $"{(prof.Pieces > 1 ? " (×2)" : "")} with {sp.BoltsEachSide} + {sp.BoltsEachSide} × M{_as.Connections.BoltDiameter}; splice use {ev.UtilSplice * 100:0} %",
                        TextWrapping = TextWrapping.Wrap, Foreground = ev.UtilSplice > 1 ? Stijl.Fout : Kleuren.Tekst,
                    }));
                if (!double.IsInfinity(ev.LoadFactor)) rijen.Add(("Fails at", new TextBlock { Text = $"{ev.LoadFactor * (_design?.AppliedLoadKg ?? 0):0} kg on the structure" }));
            }
        }
        else rijen.Add(("Profile", new TextBlock { Text = "none yet: choose below or Optimize (F6)", Foreground = Stijl.TekstZacht, TextWrapping = TextWrapping.Wrap }));
        p.Children.Add(Rijen(rijen.ToArray()));

        // ------------------------------------------------ profile editor
        p.Children.Add(Stijl.Sectie("Assign profile"));
        var vormen = new[] { "strip", "hoek", "U", "koker", "2L", "2U" };
        var vorm = new ComboBox { ItemsSource = vormen.Select(Tr.ShapeLong).ToList(), Margin = new Thickness(0, 2, 0, 2) };
        var metaal = new ComboBox { ItemsSource = new[] { "Steel (DC01)", "Aluminium (1050A)" }, Margin = new Thickness(0, 2, 0, 2) };
        var eh = Invoer(prof?.Project == true ? InvoerVenster.Tekst(prof.H) : "20");
        var eb = Invoer(prof?.Project == true ? InvoerVenster.Tekst(prof.Vorm == "2U" ? (prof.B - Profielen.GapBackToBack) / 2 : prof.Vorm is "2L" or "hoek" ? prof.H : prof.B) : "15");
        var et = Invoer(InvoerVenster.Tekst(prof?.Project == true ? prof.T : _os.Thickness));
        vorm.SelectedIndex = prof?.Project == true ? Math.Max(0, Array.IndexOf(vormen, prof.Vorm)) : 2;
        metaal.SelectedIndex = prof is not null && DesignCheck.MaterialOf(prof, _mat).IsAlu ? 1 : 0;
        var afbeelding = new Image { Height = 74, Margin = new Thickness(0, 4, 0, 4), HorizontalAlignment = HorizontalAlignment.Left };
        void Voorbeeld()
        {
            string v = vormen[Math.Max(0, vorm.SelectedIndex)];
            afbeelding.Source = Doorsnedebeeld.Maak(v, Lees(eh, 20), Lees(eb, 15), Lees(et, 2), metaal.SelectedIndex == 1);
            eb.IsEnabled = v is "U" or "koker" or "2U";
        }
        vorm.SelectionChanged += (_, _) => Voorbeeld();
        metaal.SelectionChanged += (_, _) => Voorbeeld();
        eh.TextChanged += (_, _) => Voorbeeld();
        eb.TextChanged += (_, _) => Voorbeeld();
        et.TextChanged += (_, _) => Voorbeeld();
        p.Children.Add(Rijen(("Shape", vorm), ("Metal", metaal), ("h / width [mm]", eh), ("flange b [mm]", eb), ("t [mm]", et)));
        p.Children.Add(afbeelding);
        Voorbeeld();
        Profiel? Gekozen()
        {
            try
            {
                string v = vormen[Math.Max(0, vorm.SelectedIndex)];
                double h = InvoerVenster.Getal(eh.Text), b = InvoerVenster.Getal(eb.Text), t = InvoerVenster.Getal(et.Text);
                if (h <= 2 * t || t <= 0 || (v is "U" or "koker" or "2U" && b <= t)) throw new FormatException();
                return Profielen.Maak(v, h, v is "hoek" or "2L" or "strip" ? h : b, t, metaal.SelectedIndex == 1 ? Optimizer.Aluminium : Optimizer.Steel);
            }
            catch (FormatException)
            {
                Dlg.Show(this, "Enter valid sizes: h and b larger than 2 × t.", "Profile", MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }
        }
        var w = new WrapPanel();
        w.Children.Add(Stijl.Knop(Stijl.IEis, "This member", "Give this member the profile", () =>
        {
            if (Gekozen() is not Profiel g) return;
            Snapshot();
            _t.Profiles[mm] = g.Naam;
            if (_canvas.Symmetry && _canvas.MirrorOf(mm.A) is string a2 && _canvas.MirrorOf(mm.B) is string b2 && _t.FindMember(a2, b2) is Member sm) _t.Profiles[sm] = g.Naam;
            NaProfielWijziging($"{lab}: {Tr.Profile(g.Naam)}");
            _canvas.SelectMember(mm);
        }, groot: false));
        string rol = new(lab.TakeWhile(char.IsLetter).ToArray());
        w.Children.Add(Stijl.Knop(Stijl.ITabel, $"All {rol} members", $"Give every {Tr.Role(lab)} this profile", () =>
        {
            if (Gekozen() is not Profiel g) return;
            Snapshot();
            foreach (var kv in _labels.Where(kv => new string(kv.Value.TakeWhile(char.IsLetter).ToArray()) == rol)) _t.Profiles[kv.Key] = g.Naam;
            NaProfielWijziging($"All {Tr.Role(lab)} members: {Tr.Profile(g.Naam)}");
            _canvas.SelectMember(mm);
        }, groot: false));
        w.Children.Add(Stijl.Knop(Stijl.IWeg, "Delete member", "Delete this member (Del)", VerwijderSelectie, groot: false));
        p.Children.Add(w);
    }

    static double Lees(TextBox tb, double standaard)
    {
        try { return InvoerVenster.Getal(tb.Text); } catch (FormatException) { return standaard; }
    }

    // ------------------------------------------------------------------ model and view
    void ZetModel(Truss t, string? pad, string melding)
    {
        _t = t;
        _r = null;
        _design = null;
        _pad = pad;
        _gewijzigd = false;
        _undo.Clear();
        _redo.Clear();
        _canvas.Truss = t;
        _canvas.Result = null;
        _canvas.Design = null;
        _canvas.SymmetryX = null;
        _canvas.ClearSelection();
        LeesMateriaal();
        StopAnimatie();
        if (t.Dim == 3 && !_toon3D) Wissel3D(true);
        if (t.Dim == 2 && _toon3D) Wissel3D(false);
        _canvas.FitView();
        Vernieuw(melding, zoom3D: true);
    }

    void Vernieuw(string? melding = null, bool zoom3D = false)
    {
        Title = $"{AppInfo.Naam}  -  {_t.Title}{(_gewijzigd ? "  *" : "")}";
        _kopTitel.Text = _t.Title + (_gewijzigd ? "  •" : "");
        _labels = Naming.MemberLabels(_t);
        _knopen.ItemsSource = _t.Nodes.Select(kv =>
        {
            var extra = new List<string>();
            if (_t.SupportsByNode.TryGetValue(kv.Key, out var s)) extra.Add(Tr.Support(s));
            if (_t.Loads.TryGetValue(kv.Key, out var f)) extra.Add($"{f.Length:0.###} kN");
            return new KnoopRij(kv.Key, Mm(kv.Value.X), Mm(kv.Value.Y), _t.Dim == 3 ? Mm(kv.Value.Z) : "", string.Join(", ", extra));
        }).ToList();
        VernieuwResultaten();
        VernieuwProfielen();
        VernieuwEisen();
        VernieuwInfo();
        VernieuwEigenschappen();
        var det = _t.GetDeterminacy();
        _modelInfo.Text = $"{(_t.Dim == 2 ? "2D" : "3D")}  ·  {det.Nodes} nodes  ·  {det.Members} members  ·  {det.Text}";
        _canvas.Problemen = BerekenProblemen();
        _canvas.Result = _r;
        _canvas.Design = _design;
        _canvas.Labels = _labels;
        _canvas.DefaultMaterial = _mat;
        _canvas.InvalidateVisual();
        _view3d.Design = _design;
        _view3d.StandaardMateriaal = _mat;
        _view3d.Labels = _labels;
        if (_toon3D) _view3d.Toon(_t, _r, zoom3D);
        if (melding is not null) _status.Text = melding;
    }

    /// <summary>After a failed solve: keep looking for the free nodes (the mechanism) after every change, until it solves again.</summary>
    bool _zoekMechanisme;

    /// <summary>Everything that is wrong, with the nodes and members it is about: loose or double nodes, a mechanism (after a
    /// failed solve), failed project requirements and members that do not pass their check. The drawing marks them in red.</summary>
    List<Problem> BerekenProblemen()
    {
        var uit = new List<Problem>();
        try
        {
            uit.AddRange(Problems.Find(_t, _zoekMechanisme && _r is null));
            if (_t.Eisen is Requirements e && _t.NodeCount > 0)
            {
                var items = e.Offenders(_t);
                foreach (var c in e.Check(_t))
                    if (!c.Ok && items.TryGetValue(c.Name, out var it))
                        uit.Add(new Problem(Tr.Requirement(c.Name) + ": " + Lang.T(c.Text), it.Nodes, it.Members, c.IsWarning));
            }
            if (_design is not null)
            {
                var slecht = _design.Members.Where(m => m.HasProfile && !m.Ok).ToList();
                if (slecht.Count > 0)
                    uit.Add(new Problem((Lang.Dutch ? "Staven die de toets niet halen: " : "Members that fail their check: ") +
                                        string.Join(", ", slecht.Take(10).Select(m => $"{m.Label} {m.Util * 100:0} %")) + (slecht.Count > 10 ? " ..." : ""),
                                        Array.Empty<string>(), slecht.Select(m => m.Member).ToList()));
            }
        }
        catch (Exception) { /* never let the marking stop the drawing */ }
        return uit;
    }

    UIElement Getalkaart(string titel, string waarde, string sub, Brush kleur)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = titel, Foreground = Stijl.TekstZacht, FontSize = 11 });
        sp.Children.Add(new TextBlock { Text = waarde, Foreground = kleur, FontSize = 18, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = sub, Foreground = Stijl.TekstZacht, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis });
        var b = Stijl.Kaart(sp);
        b.Margin = new Thickness(0, 0, 6, 6);
        b.Padding = new Thickness(10, 7, 10, 7);
        return b;
    }

    static string Gram(double kg) => kg < 10 ? $"{kg * 1000:0} g" : $"{kg:0.0} kg";

    void VernieuwResultaten()
    {
        _samenvatting.Children.Clear();
        if (_r is null)
        {
            _staven.ItemsSource = null;
            _reacties.ItemsSource = null;
            _samenvatting.Children.Add(Stijl.Kaart(Stijl.Zacht(_t.NodeCount == 0
                ? "No model yet. Choose a template on the start screen or draw one yourself."
                : "Not solved yet. Press Solve (F5) to see member forces, reactions and deflection.")));
            return;
        }
        var r = _r;
        _staven.ItemsSource = _t.Members.Where(m => r.Forces.ContainsKey(m)).OrderBy(m => _labels.TryGetValue(m, out var l) ? l : "", StringComparer.Ordinal).Select(m =>
        {
            double n = r.Forces[m];
            var kleur = n > 1e-9 ? Kleuren.Trek : n < -1e-9 ? Kleuren.Druk : Kleuren.Nul;
            return new StaafRij(_labels.TryGetValue(m, out var l) ? l : m.ToString(), $"{m.A}-{m.B}", (_t.Length(m) * 1000).ToString("0", CultureInfo.InvariantCulture),
                                n.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture), Lang.T(n > 1e-9 ? "tension" : n < -1e-9 ? "compression" : "zero"), kleur);
        }).ToList();
        _reacties.ItemsSource = r.Reactions.Select(x => new ReactieRij(x.Label, x.Node, x.Value.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture))).ToList();
        var kaarten = new UniformGrid { Columns = 3 };
        if (_design is DesignResult d && d.Members.Any(x => x.HasProfile))
        {
            kaarten.Children.Add(Getalkaart("Structure mass", Gram(d.TotalMass), $"members {Gram(d.MemberMass)} + joints {Gram(d.ConnectionMass)}", Kleuren.Tekst));
            kaarten.Children.Add(Getalkaart("Predicted failure load", double.IsInfinity(d.FailureLoadKg) ? "-" : $"{d.FailureLoadKg:0} kg",
                d.FirstToFail is null ? "" : $"first: {d.FirstToFail.Label} ({Tr.Governing(d.FirstToFail.Governing)})", d.FailureLoadKg >= d.AppliedLoadKg * _as.SafetyFactor ? Stijl.Goed : Stijl.Fout));
            kaarten.Children.Add(Getalkaart("Efficiency", $"{d.Efficiency:0}×", "carried load / own weight", Stijl.Accent));
            kaarten.Children.Add(Getalkaart("Highest utilisation", $"{d.MaxUtil * 100:0} %", d.Critical is null ? "" : $"{d.Critical.Label}, SF {_as.SafetyFactor:0.##}", BenutKleur(d.MaxUtil)));
            kaarten.Children.Add(Getalkaart("Deflection at load", $"{d.LoadPointDeflectionMm:0.00} mm", $"limit {_as.MaxDeflectionMm:0} mm, max {d.MaxDeflectionMm:0.00} mm", d.DeflectionOk ? Stijl.Goed : Stijl.Fout));
            kaarten.Children.Add(Getalkaart("Working load", double.IsInfinity(d.WorkingLoadKg) ? "-" : $"{d.WorkingLoadKg:0} kg", $"failure load / SF {_as.SafetyFactor:0.##}", Kleuren.Tekst));
        }
        else
        {
            var trek = r.Forces.OrderByDescending(kv => kv.Value).FirstOrDefault();
            var druk = r.Forces.OrderBy(kv => kv.Value).FirstOrDefault();
            string L(Member m) => _labels.TryGetValue(m, out var l) ? l : m.ToString();
            kaarten.Children.Add(Getalkaart("Largest tension", trek.Value > 1e-9 ? $"{trek.Value:+0.000} kN" : "-", trek.Value > 1e-9 ? $"member {L(trek.Key)}" : "", Kleuren.Trek));
            kaarten.Children.Add(Getalkaart("Largest compression", druk.Value < -1e-9 ? $"{druk.Value:0.000} kN" : "-", druk.Value < -1e-9 ? $"member {L(druk.Key)} (buckling!)" : "", Kleuren.Druk));
            string verpl = r.Displacements is { Count: > 0 } u ? $"{u.Values.Max(v => v.Length) * 1000:0.00} mm" : "-";
            kaarten.Children.Add(Getalkaart("Max. displacement", verpl, "without profiles: A = 1000 mm², steel", Kleuren.Tekst));
        }
        _samenvatting.Children.Add(kaarten);
        _samenvatting.Children.Add(Stijl.Zacht($"Solved with the {Tr.Method(r.Method)} in {r.MillisecondsUsed:0.0} ms." +
                                               (_design is not null && _as.IncludeSelfWeight && _t.Profiles.Count > 0 ? " Self-weight included." : "")));
    }

    void VernieuwEisen()
    {
        if (_t.Eisen is null)
        {
            _eisBanner.Background = Stijl.Hover;
            _eisBanner.Child = Stijl.Zacht("This model has no project requirements. Choose KUBO, Octatube or Mammoet on the start screen, or click 'Check again' to pick a project.");
            _eisen.ItemsSource = null;
            return;
        }
        double? kg = _design is { AllProfiles: true } d && !double.IsInfinity(d.FailureLoadKg) ? d.FailureLoadKg : null;
        double? mm = _design is { AllProfiles: true } d2 ? d2.LoadPointDeflectionMm : null;
        var c = _t.Eisen.Check(_t, kg, mm);
        int fout = c.Count(x => !x.Ok && !x.IsWarning), let = c.Count(x => !x.Ok && x.IsWarning);
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = fout == 0 ? $"✔  Meets the requirements of {_t.Eisen.Project}" : $"✖  Does not meet {fout} requirement{(fout == 1 ? "" : "s")} of {_t.Eisen.Project}",
            FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = fout == 0 ? Stijl.Goed : Stijl.Fout,
        });
        if (let > 0) sp.Children.Add(Stijl.Zacht($"{let} point{(let == 1 ? "" : "s")} of attention (orange)."));
        sp.Children.Add(Stijl.Zacht($"Test load {_t.Eisen.Massa:0.#} kg, max. deflection {_t.Eisen.DoorzakMax:0} mm." +
                                    (kg is null ? " Load capacity and deflection are checked once every member has a profile (Optimize, F6)." : "")));
        _eisBanner.Child = sp;
        _eisBanner.Background = fout == 0 ? Stijl.GoedZacht : Stijl.FoutZacht;
        _eisen.ItemsSource = c.Select(x => new EisRij(x.Ok ? "✔" : x.IsWarning ? "!" : "✖", Tr.Requirement(x.Name), Lang.T(x.Text),
                                                      x.Ok ? Stijl.Goed : x.IsWarning ? Stijl.Let : Stijl.Fout, x.Ok ? "" : x.Name)).ToList();
    }

    /// <summary>Info tab: cards with a key-value table (model, analysis settings) and bullet lists (attention, limits, project).</summary>
    void VernieuwInfo()
    {
        _info.Children.Clear();
        var ci = CultureInfo.CurrentCulture;
        string F(string fmt, params object[] a) => string.Format(ci, Lang.T(fmt), a);

        Border Kaart(string titel, UIElement inhoud, Brush? achtergrond = null)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = Lang.T(titel), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            sp.Children.Add(inhoud);
            var b = Stijl.Kaart(sp, achtergrond);
            b.Margin = new Thickness(0, 0, 0, 8);
            return b;
        }
        Grid Tabel(params (string key, string waarde, Brush? kleur)[] rijen)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < rijen.Length; i++)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var k = new TextBlock { Text = Lang.T(rijen[i].key), Foreground = Stijl.TekstZacht, Margin = new Thickness(0, 1, 14, 3) };
                var v = new TextBlock { Text = rijen[i].waarde, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 3) };
                if (rijen[i].kleur is Brush br) { v.Foreground = br; v.FontWeight = FontWeights.SemiBold; }
                Grid.SetRow(k, i); Grid.SetRow(v, i); Grid.SetColumn(v, 1);
                g.Children.Add(k); g.Children.Add(v);
            }
            return g;
        }
        StackPanel Lijst(IEnumerable<string> punten)
        {
            var sp = new StackPanel();
            foreach (var p in punten)
            {
                var g = new Grid { Margin = new Thickness(0, 1, 0, 4) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.Children.Add(new TextBlock { Text = "•", Foreground = Stijl.Accent });
                var t = new TextBlock { Text = Lang.T(p), TextWrapping = TextWrapping.Wrap };
                Grid.SetColumn(t, 1);
                g.Children.Add(t);
                sp.Children.Add(g);
            }
            return sp;
        }

        var det = _t.GetDeterminacy();
        var model = new List<(string, string, Brush?)>
        {
            ("Title", _t.Title, null),
            ("Type", _t.Dim == 2 ? Lang.T("2D truss") : Lang.T("3D truss"), null),
            ("Nodes / members / reactions", $"{det.Nodes} / {det.Members} / {det.Reactions}", null),
            ("Determinacy", $"m + r − {_t.Dim}n = {det.Members} + {det.Reactions} − {det.Equations} = {det.Degree}:  {Lang.T(det.Text)}",
             det.Degree < 0 ? Stijl.Fout : null),
        };
        if (_r is not null)
            model.Add(("Solved", F("{0} in {1:0.0} ms (residual {2:G3})", Lang.T(Tr.Method(_r.Method)), _r.MillisecondsUsed, _r.Residual), null));
        _info.Children.Add(Kaart("Model", Tabel(model.ToArray())));

        var w = _t.Validate();
        if (w.Count > 0) _info.Children.Add(Kaart("Attention", Lijst(w), Stijl.FoutZacht));

        var c = _as.Connections.For(_t);
        _info.Children.Add(Kaart("Analysis settings", Tabel(
            ("Safety factor", _as.SafetyFactor.ToString("0.##", ci), null),
            ("Dynamic factor", _as.DynamicFactor.ToString("0.##", ci), null),
            ("Self-weight", Lang.T(_as.IncludeSelfWeight ? "included" : "not included"), null),
            ("Buckling length factor β", _as.BetaPerMember is { Count: > 0 } ? Lang.T("from the stability analysis (per member)") : _as.Beta.ToString("0.##", ci), null),
            ("Deflection limit", $"{_as.MaxDeflectionMm:0} mm", null),
            ("Bolts per member end", F("{0} × M{1} ({3}), end distance {2:0} mm", c.BoltsPerEnd, _as.Connections.BoltDiameter, _as.Connections.EndDistance, BoutKlasse(_as.Connections.BoltFub)), null),
            ("Joint allowance", _as.JointEccentricityMm > 0 ? $"{_as.JointEccentricityMm:0.#} mm" : Lang.T("off"), null),
            ("Skewed load", _as.SkewMm > 0 || _as.SkewDegrees > 0 ? $"{_as.SkewMm:0.#} mm, {_as.SkewDegrees:0.#}°" : Lang.T("off"), null))));

        _info.Children.Add(Kaart("Model limits (be aware)", Lijst(new[]
        {
            "Solve uses pin-jointed bars (truss analysis). Bending from joint eccentricity is in the member check; bending from stiff joints and self-weight is in Frame analysis.",
            "Buckling of the whole structure and second-order effects: see Stability. Buckling of each member on its own is in every member check (χ).",
            "Material properties of the project sheets are assumed minimum values (DC01 Re = 200, 1050A-H14 Rp0.2 = 85 N/mm²): verify them with a tensile test before the test day.",
            "Bolt hole clearance is not included: the real truss deflects more than calculated.",
        })));

        if (_t.Eisen is Requirements e)
        {
            var proj = new StackPanel();
            proj.Children.Add(new TextBlock { Text = Lang.T(e.Opdracht), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            proj.Children.Add(new TextBlock { Text = Lang.T("General rules (project booklet)"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 4) });
            proj.Children.Add(Lijst(Requirements.Algemeen));
            _info.Children.Add(Kaart(F("Project {0}", e.Project), proj));
            if (e.Aannames.Count > 0)
            {
                var aa = new StackPanel();
                aa.Children.Add(Stijl.Zacht(Lang.T("Check them in the workshop; change them under Requirements > Edit dimensions.")));
                aa.Children.Add(Lijst(e.Aannames));
                _info.Children.Add(Kaart("Assumptions", aa, Stijl.LetZacht));
            }
        }
    }

    void Snapshot()
    {
        _undo.Add(VwpFile.ToJson(_t));
        if (_undo.Count > 100) _undo.RemoveAt(0);
        _redo.Clear();
    }

    void NaWijziging(string melding)
    {
        _r = null;
        _design = null;
        _gewijzigd = true;
        _as.BetaPerMember = null;                 // buckling lengths from the stability analysis belong to the old model
        StopAnimatie();
        Vernieuw(melding);
    }

    /// <summary>After a profile change: re-run the analysis if the model was solved, so colours stay up to date.</summary>
    void NaProfielWijziging(string melding)
    {
        bool was = _r is not null;
        _gewijzigd = true;
        _as.BetaPerMember = null;
        if (was) Oplossen(stil: true);
        else Vernieuw();
        _status.Text = melding;
    }

    void Herstel(string json, string melding)
    {
        var t = VwpFile.FromJson(json);
        _t = t;
        if (t.Dim == 2 && _toon3D) Wissel3D(false);
        _canvas.Truss = t;
        _canvas.ClearSelection();
        LeesMateriaal();
        _r = null;
        _design = null;
        _gewijzigd = true;
        if (t.Dim == 3 && !_toon3D) Wissel3D(true);
        Vernieuw(melding);
    }

    void Ongedaan()
    {
        if (_undo.Count == 0) { _status.Text = "Nothing to undo"; return; }
        _redo.Add(VwpFile.ToJson(_t));
        var s = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        Herstel(s, "Undone");
    }

    void Opnieuw()
    {
        if (_redo.Count == 0) { _status.Text = "Nothing to redo"; return; }
        _undo.Add(VwpFile.ToJson(_t));
        var s = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        Herstel(s, "Redone");
    }

    static string HintVoor(EditMode m) => m switch
    {
        EditMode.Node => "Node: click in the grid  ·  snaps to grid, nodes and dashed alignment guides",
        EditMode.Member => "Member: click node after node (empty spot = new node)  ·  Shift = 15° steps  ·  Esc = stop",
        EditMode.Support => "Support: click a node",
        EditMode.Load => "Load: click a node",
        EditMode.Delete => "Delete: click a node or member",
        _ => "Select: click a node or member  ·  drag to move  ·  wheel = zoom, right-drag = pan",
    };

    void ZetModus(EditMode m)
    {
        // a 2D model is drawn in the 2D view; a 3D model is edited directly in the 3D view
        if (_toon3D && m != EditMode.Select && _t.Dim == 2) Wissel3D(false);
        if (m != EditMode.Select && _canvas.ShowDeformed) ZetDoorbuiging(false);
        _canvas.Mode = m;
        _canvas.ClearSelection();
        _canvas.Hint = HintVoor(m);
        _canvas.InvalidateVisual();
        _view3d.ZetModus(m);
        foreach (var kv in _modeKnoppen) kv.Value.IsChecked = kv.Key == m;
        _status.Text = _toon3D ? Lang.T(_t.Dim == 3 && m is EditMode.Node or EditMode.Member ? "Click in the 3D view; the blue plane is the work plane. Click a node to move the plane there." : HintVoor(m)) : HintVoor(m);
    }

    void Wissel3D(bool aan)
    {
        if (!aan && _t.Dim == 3)
        {
            _status.Text = "A 3D model is only shown in 3D.";
            aan = true;
        }
        _toon3D = aan;
        if (_knop3D is not null) _knop3D.IsChecked = aan;
        _midden.Content = aan ? _view3d.Root : _canvas;
        if (aan) _view3d.Toon(_t, _r, true);
        else _canvas.InvalidateVisual();
    }

    void AllesPassend()
    {
        if (_toon3D) _view3d.ZoomPassend();
        else _canvas.FitView();
    }

    // ------------------------------------------------------------------ keyboard
    void Toetsen(object sender, KeyEventArgs e)
    {
        if (_welkom is not null && _welkom.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape) { VerbergWelkom(); e.Handled = true; }
            return;
        }
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool inTekst = Keyboard.FocusedElement is TextBox;
        switch (e.Key)
        {
            case Key.F5: Oplossen(); e.Handled = true; break;
            case Key.F3: Wissel3D(!_toon3D); e.Handled = true; break;
            case Key.F6: DlgOptimaliseer(); e.Handled = true; break;
            case Key.N when ctrl: Nieuw(2); e.Handled = true; break;
            case Key.O when ctrl: Openen(); e.Handled = true; break;
            case Key.S when ctrl: Opslaan(false); e.Handled = true; break;
            case Key.Z when ctrl && !inTekst: Ongedaan(); e.Handled = true; break;
            case Key.Y when ctrl && !inTekst: Opnieuw(); e.Handled = true; break;
            case Key.Delete when !inTekst: VerwijderSelectie(); e.Handled = true; break;
            case Key.F when !ctrl && !inTekst: AllesPassend(); e.Handled = true; break;
            case Key.A when ctrl && !inTekst && !_toon3D: _canvas.SelectAll(); e.Handled = true; break;
            case Key.A when !ctrl && !inTekst: AutoStaven(false); e.Handled = true; break;
            case Key.M when !ctrl && !inTekst: ZetSymmetrie(!_canvas.Symmetry); e.Handled = true; break;
            case Key.Escape when !inTekst: ZetModus(EditMode.Select); e.Handled = true; break;
        }
    }

    // ------------------------------------------------------------------ file
    bool MagWeggooien()
    {
        if (!_gewijzigd) return true;
        var a = Dlg.Show(this, "The model has unsaved changes. Save first?", AppInfo.Naam, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (a == MessageBoxResult.Cancel) return false;
        if (a == MessageBoxResult.Yes) return Opslaan(false);
        return true;
    }

    void Nieuw(int dim)
    {
        if (!MagWeggooien()) return;
        ZetModel(new Truss(dim) { Title = dim == 2 ? "New 2D truss" : "New 3D truss" }, null,
                 dim == 2 ? "New 2D truss: choose Node or Member and click in the drawing" : "New 3D truss: add nodes and members with Add node / Add member");
        if (dim == 2) ZetModus(EditMode.Node);
    }

    void NieuwProject(string naam)
    {
        if (!MagWeggooien()) return;
        var t = Templates.Project(naam);
        t.RenameNodes(Naming.LogicalNodeNames(t));
        ZetModel(t, null, $"Project template {naam}: the requirements are shown in the drawing and on the right under Requirements");
        _gewijzigd = true;
        Oplossen();
        _tabs.SelectedItem = _tabEisen;
    }

    void Openen()
    {
        if (!MagWeggooien()) return;
        var dlg = new OpenFileDialog { Filter = "Spantwerk / VakwerkFBD project (*.vwp)|*.vwp|JSON (*.json)|*.json|All files|*.*" };
        if (dlg.ShowDialog(this) == true) OpenFile(dlg.FileName);
    }

    public void OpenFile(string pad)
    {
        try
        {
            var t = VwpFile.Load(pad);
            ZetModel(t, pad, $"Opened: {System.IO.Path.GetFileName(pad)} ({t.NodeCount} nodes, {t.Members.Count} members)");
            AppSettings.Current.AddRecent(pad);
            VerbergWelkom();
        }
        catch (Exception ex)
        {
            Dlg.Show(this, $"{pad}\n\n{ex.Message}", "Opening failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    bool Opslaan(bool als)
    {
        string? pad = _pad;
        if (als || pad is null)
        {
            var dlg = new SaveFileDialog { Filter = "Spantwerk project (*.vwp)|*.vwp", FileName = MaakBestandsnaam(_t.Title) + ".vwp" };
            if (dlg.ShowDialog(this) != true) return false;
            pad = dlg.FileName;
        }
        try
        {
            VwpFile.Save(pad, _t);
            _pad = pad;
            _gewijzigd = false;
            AppSettings.Current.AddRecent(pad);
            Vernieuw($"Saved: {pad}");
            return true;
        }
        catch (Exception ex)
        {
            Dlg.Show(this, ex.Message, "Saving failed", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    void OpslaanSolidWorks()
    {
        if (_t.Members.Count == 0) { _status.Text = "There are no members to export yet"; return; }
        var dlg = new SaveFileDialog { Title = "Export for SolidWorks (STEP)", Filter = "STEP file for SolidWorks (*.step)|*.step", FileName = MaakBestandsnaam(_t.Title) + ".step" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var uitleg = StepExport.Schrijf(_t, dlg.FileName);
            _status.Text = $"SolidWorks files saved: {dlg.FileName}";
            Dlg.Show(this, uitleg, "Export for SolidWorks", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Dlg.Show(this, ex.Message, "Export for SolidWorks failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    static string MaakBestandsnaam(string titel)
    {
        var ongeldig = System.IO.Path.GetInvalidFileNameChars();
        var s = new string(titel.Select(c => ongeldig.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrEmpty(s) ? "truss" : s;
    }

    /// <summary>Looks for a newer version on GitHub (manual = the Help button: always answers).</summary>
    async void ZoekUpdate(bool handmatig)
    {
        try
        {
            await Updater.CheckAsync(this, handmatig, MagWeggooien, () => { _gewijzigd = false; Close(); }, st => _status.Text = st);
        }
        catch (Exception) { /* never let an update check disturb the work */ }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!MagWeggooien()) e.Cancel = true;
        base.OnClosing(e);
    }

    // ------------------------------------------------------------------ solve
    void Oplossen() => Oplossen(false);

    void Oplossen(bool stil)
    {
        if (_t.NodeCount < 2 || _t.Members.Count == 0) { _status.Text = "Draw a truss first (at least 2 nodes and 1 member)"; return; }
        try
        {
            _design = DesignCheck.Run(_t, _mat, _as, Naming.MemberLabels(_t), _os.Sheets);
            _r = _design.Result;
        }
        catch (InvalidOperationException ex)
        {
            _r = null;
            _design = null;
            _zoekMechanisme = true;
            Vernieuw("Solving failed: see the message");
            var vrij = _canvas.Problemen.Where(p => !p.IsWarning).SelectMany(p => p.Nodes).Distinct().ToList();
            string waar = vrij.Count > 0 && vrij.Count < _t.NodeCount
                ? "\n\n" + (Lang.Dutch ? "In rood gemarkeerd in de tekening: " : "Marked in red in the drawing: ") + string.Join(", ", vrij.Take(15)) + (vrij.Count > 15 ? " ..." : "")
                : "";
            if (!stil) Dlg.Show(this, ex.Message + waar + "\n\nTip: use Auto members to add the missing members.", "Solve", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _zoekMechanisme = false;
        string combi = "";
        if (_design.AllProfiles && LoadSet.Of(_t) is { HasCases: true } set)
        {
            // every load combination: the envelope in the status line (details in Analysis > Load cases)
            try
            {
                var env = LoadCombinations.Run(_t, _mat, _as, set, Naming.MemberLabels(_t), _os.Sheets);
                combi = $"  ·  {env.PerCombination.Count} " + Lang.T("combinations") + ": " + (env.Ok ? "✔" : "✖") + $" {env.MaxUtil * 100:0} % ({env.Critical?.Label})";
            }
            catch (InvalidOperationException) { combi = "  ·  " + Lang.T("combinations could not be analysed"); }
        }
        Vernieuw($"Solved with the {Tr.Method(_r.Method)} in {_r.MillisecondsUsed:0.0} ms" +
                 (_design.AllProfiles ? $"  ·  mass {Gram(_design.TotalMass)}  ·  failure load {_design.FailureLoadKg:0} kg  ·  efficiency {_design.Efficiency:0}×" : "") + combi +
                 (_as.BetaPerMember is { Count: > 0 } ? "  ·  " + Lang.T("buckling lengths from the model") : ""));
        if (!stil && _tabs.SelectedItem == _tabInfo) _tabs.SelectedItem = _tabResultaten;
    }

    void EisenToetsen()
    {
        if (_t.Eisen is null)
        {
            var r = InvoerVenster.Vraag(this, "Project requirements", new[] { new Veld("p", "Project", "KUBO", Requirements.ProjectNames.ToArray()) },
                                        "This model has no project requirements yet. Which project do you want to check it against?");
            if (r is null) return;
            Snapshot();
            _t.Eisen = Requirements.Default(r["p"]);
            _gewijzigd = true;
        }
        Vernieuw();
        _tabs.SelectedItem = _tabEisen;
        var c = _t.Eisen!.Check(_t);
        bool ok = c.Where(x => !x.IsWarning).All(x => x.Ok);
        _status.Text = ok ? "The model meets the project requirements" : "The model does NOT meet all project requirements (see Requirements)";
    }

    void DlgEisenAanpassen()
    {
        if (_t.Eisen is null) { EisenToetsen(); if (_t.Eisen is null) return; }
        if (EisenDialoog.Bewerk(this, _t.Eisen) is not Requirements e) return;
        Snapshot();
        _t.Eisen = e;
        NaWijziging("Project requirements changed");
        EisenToetsen();
    }
    void Modelcontrole()
    {
        var det = _t.GetDeterminacy();
        var w = _t.Validate();
        Dlg.Show(this, $"{det.Text} (m + r - {_t.Dim}n = {det.Degree}).\n\n" + (w.Count == 0 ? "No warnings." : string.Join("\n", w)),
                        "Model check", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ------------------------------------------------------------------ 2D to 3D
    void DlgNaar3D()
    {
        if (_t.Dim != 2 || _t.Members.Count == 0)
        {
            Dlg.Show(this, "Draw or open a 2D truss first. This function turns it into a 3D model.", "2D to 3D", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_t.SupportsByNode.Count < 2)
        {
            Dlg.Show(this, "The truss needs at least two supports.", "2D to 3D", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        bool klein = _t.Eisen is not null || _t.ModelSize() < 3.0;
        var r = InvoerVenster.Vraag(this, "2D to 3D (parallel trusses)", new[]
        {
            new Veld("n", "Number of trusses", klein ? "2" : "3"),
            new Veld("d", "Distance between the trusses [m] (one value, or per bay separated by ;)", klein ? "0.25" : "4"),
            new Veld("v", "Purlins and bracing", "automatic (stable)", new[] { "automatic (stable)", "none (draw yourself)" }),
        }, klein
            ? "The truss is repeated a few times one behind the other (y = depth). For the project 0.25 m is a good choice: the bolt square of the base plate."
            : "The truss is repeated one behind the other (y = length of the roof). Purlins and the minimal bracing make the whole stable.");
        if (r is null) return;
        try
        {
            int n = (int)InvoerVenster.Getal(r["n"]);
            var stappen = Spanten3D.ParseStappen(r["d"], n);
            var (t3, info) = Spanten3D.Maak(_t, n, stappen, r["v"].StartsWith("auto"));
            var vorig = VwpFile.ToJson(_t);
            var undo = _undo.ToList();
            ZetModel(t3, null, info.Tekst);
            _undo.AddRange(undo);
            _undo.Add(vorig);
            _gewijzigd = true;
            if (info.Stabiel) Oplossen();
            Dlg.Show(this, info.Tekst + "\n\nRotate with the left mouse button, zoom with the wheel. Back to 2D: Ctrl+Z.",
                            "2D to 3D", MessageBoxButton.OK, info.Stabiel ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex) when (ex is ArgumentException || ex is FormatException)
        {
            Dlg.Show(this, ex.Message, "2D to 3D", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
