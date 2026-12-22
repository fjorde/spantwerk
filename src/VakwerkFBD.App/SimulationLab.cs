using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

public record SimRij(string Nr, string Ontwerp, string Profiel, string Metaal, string Massa, string Bezwijk, string Efficientie, string Benut, string Doorbuiging, string Oordeel, Brush Kleur)
{
    public Truss? Model { get; init; }
    /// <summary>Bending and stability of the design (semi-rigid joints, second order), empty when not checked.</summary>
    public string Stab { get; init; } = "";
}

/// <summary>Simulation lab: load the KUBO / Octatube / Mammoet truss (or your own model) with different profiles and metals,
/// compare mass, failure load, efficiency and deflection, or search all layouts of a project for the lightest design.</summary>
public class SimulationLab : Window
{
    public event Action<Truss>? OpenInEditor;

    Truss? _eigen;
    /// <summary>Your own requirements per project (KUBO / Octatube / Mammoet); missing = the booklet.</summary>
    readonly Dictionary<string, Requirements> _eisen = new();
    /// <summary>Own projects (project editor), saved in %APPDATA%\Spantwerk\projects.</summary>
    List<Requirements> _projecten = ProjectStore.All();

    /// <summary>Fill the Truss list: the booklet projects, your own projects and your own design; select one.</summary>
    void ZetNamen(string? kies)
    {
        var namen = Requirements.ProjectNames.ToList();
        namen.AddRange(_projecten.Select(p => p.Project).Where(n => !namen.Contains(n)));
        if (_eigen is not null) namen.Add(Eigen);
        _project.ItemsSource = namen;
        var doel = kies is not null && namen.Contains(kies) ? kies : namen[0];
        if (Equals(_project.SelectedItem, doel)) LaadProject(); else _project.SelectedItem = doel;
    }

    void NieuwProject()
    {
        string naam = Lang.T("My project");
        for (int i = 2; _projecten.Any(p => p.Project == naam); i++) naam = Lang.T("My project") + $" {i}";
        var ed = new ProjectEditor(this, Requirements.NewProject(naam), bestaand: false);
        if (ed.ShowDialog() != true || ed.Resultaat is not Requirements e) return;
        _projecten = ProjectStore.All();
        _kg.Text = e.Massa.ToString("0.#", CultureInfo.InvariantCulture);
        ZetNamen(e.Project);
    }
    readonly TextBlock _eisInfo = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(0, 2, 0, 4) };
    Button? _herstelEisen;
    readonly AnalysisSettings _as;
    readonly OptimizerSettings _os;
    readonly TrussCanvas2D _canvas = new() { ReadOnly = true, ColorBy = ColorMode.Utilisation };
    readonly ComboBox _project = new();
    readonly ComboBox _vorm = new(), _metaal = new(), _kleur = new();
    readonly TextBox _kg = new() { Text = "70" }, _sf = new(), _h = new() { Text = "20" }, _b = new() { Text = "15" }, _t = new();
    readonly StackPanel _kaarten = new();
    readonly ListView _lijst;
    readonly TextBlock _voortgang = new() { Foreground = Stijl.TekstZacht, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    readonly ToggleButton _doorbuig;
    readonly Image _doorsnede = new() { Height = 70, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 4) };
    readonly List<Button> _knoppen = new();
    Truss _model = new(2);
    DesignResult? _d;
    CancellationTokenSource? _stop;
    static readonly string[] Vormen = { "strip", "hoek", "U", "koker", "2L", "2U" };
    static readonly string Eigen = Lang.T("Own design");

    public SimulationLab(Window owner, string? project, Truss? eigen, AnalysisSettings a, OptimizerSettings o)
    {
        Owner = owner;
        _eigen = eigen;
        _gevallen = eigen is null ? null : LoadSet.Of(eigen);
        _as = a.Clone();
        _os = o.Clone();
        Title = "Simulation lab";
        Width = 1400;
        Height = 860;
        Scherm.Pas(this, maximaliseerAlsTeGroot: true);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        Icon = AppInfo.Icoon;
        Stijl.Toepassen(this);
        _sf.Text = InvoerVenster.Tekst(_as.SafetyFactor);
        _view3d.Joints = _as.Connections;
        _t.Text = InvoerVenster.Tekst(_os.Thickness);

        var gv = new GridView();
        foreach (var (k, p, w) in new[] { ("#", "Nr", 30.0), ("Design", "Ontwerp", 170.0), ("Profile", "Profiel", 110.0), ("Metal", "Metaal", 66.0), ("Mass", "Massa", 60.0), ("Stability", "Stab", 118.0),
                                          ("Fails at", "Bezwijk", 64.0), ("Eff.", "Efficientie", 48.0), ("Util.", "Benut", 48.0), ("Defl.", "Doorbuiging", 58.0) })
            gv.Columns.Add(new GridViewColumn { Header = k, DisplayMemberBinding = new Binding(p) { Converter = Lang.Vertaler }, Width = w });
        var f = new FrameworkElementFactory(typeof(TextBlock));
        f.SetBinding(TextBlock.TextProperty, new Binding("Oordeel"));
        f.SetBinding(TextBlock.ForegroundProperty, new Binding("Kleur"));
        f.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        gv.Columns.Add(new GridViewColumn { Header = "Verdict", Width = 54, CellTemplate = new DataTemplate { VisualTree = f } });
        _lijst = new ListView { View = gv, BorderThickness = new Thickness(0) };
        _lijst.SelectionChanged += (_, _) => { if (_lijst.SelectedItem is SimRij r && r.Model is not null) Toon(r.Model.Clone(), r.Ontwerp); };

        _doorbuig = Stijl.Schakel(Stijl.IDoorbuig, "Show deflection", "Deformed shape (exaggerated)", () => { _canvas.ShowDeformed = _view3d.ShowDeformed = _doorbuig!.IsChecked == true; _canvas.InvalidateVisual(); Ververs3D(); }, groot: false);

        var root = new Grid { Margin = new Thickness(8) };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(560) });
        var links = new Border { Child = new ScrollViewer { Content = MaakBediening(), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) };
        root.Children.Add(links);
        var weergave = new Grid();
        weergave.Children.Add(_canvas);
        _view3d.Root.Visibility = Visibility.Collapsed;
        weergave.Children.Add(_view3d.Root);
        var midden = new Border { Child = weergave, Margin = new Thickness(8, 0, 8, 0), BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), ClipToBounds = true };
        Grid.SetColumn(midden, 1);
        root.Children.Add(midden);
        var rechts = new DockPanel();
        DockPanel.SetDock(_genKaart, Dock.Top);
        rechts.Children.Add(_genKaart);
        DockPanel.SetDock(_kaarten, Dock.Top);
        rechts.Children.Add(_kaarten);
        var lk = new TextBlock { Text = "Comparison  (click a row to show it)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 6, 2, 4) };
        DockPanel.SetDock(lk, Dock.Top);
        rechts.Children.Add(lk);
        rechts.Children.Add(new Border { Child = _lijst, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), ClipToBounds = true });
        Grid.SetColumn(rechts, 2);
        root.Children.Add(rechts);
        Content = root;

        var namen = Requirements.ProjectNames.ToList();
        namen.AddRange(_projecten.Select(p => p.Project).Where(n => !namen.Contains(n)));
        if (_eigen is not null) namen.Add(Eigen);
        _project.ItemsSource = namen;
        _project.SelectedItem = project is not null && namen.Contains(project) ? project : namen[0];
        _project.SelectionChanged += (_, _) => { if (_project.SelectedItem is not null) LaadProject(); };
        Loaded += (_, _) => LaadProject();
        Closed += (_, _) => { _stop?.Cancel(); _genKlok.Stop(); };
        _genKlok.Tick += (_, _) => GenVernieuw(false);
        MaakGenKaart();
    }

    // ------------------------------------------------------------------ design generator with live progress
    readonly ComboBox _diepte = new(), _metalen = new(), _dim = new(), _soorten = new(), _rang = new(), _benen = new(), _aandeel = new();
    static readonly double[] Aandelen = { 0.2, 0.3, 0.4, 0.5, 0.0 };
    DesignGenerator.LegMode Benen => (DesignGenerator.LegMode)Math.Max(0, _benen.SelectedIndex);
    bool OpScore => _rang.SelectedIndex is 1 or 2;
    bool OpRobuust => _rang.SelectedIndex == 2;
    bool OpKosten => _rang.SelectedIndex == 3;
    bool DrieD => _dim.SelectedIndex != 1;
    static readonly double[] Reserves = { 1.0, 0.90, 0.85, 0.80 };
    readonly ComboBox _reserve = new();
    readonly CheckBox _stabCheck = new()
    {
        Content = Lang.T("Then check bending and stability of the best designs"), IsChecked = true, Margin = new Thickness(0, 2, 0, 2),
        ToolTip = Lang.T("Semi-rigid bolted joints, self-weight along the members, buckling modes and a second-order check with a sway imperfection. Designs that pass go first."),
    };
    readonly CheckBox _live = new() { Content = "Show each design while it is tested", IsChecked = true, Margin = new Thickness(0, 4, 0, 2) };
    readonly TextBlock _aantal = new() { Foreground = Stijl.TekstZacht, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap };
    readonly Border _genKaart = new() { Visibility = Visibility.Collapsed };
    readonly ProgressBar _bar = new() { Height = 10, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 6, 0, 6) };
    readonly TextBlock _genTitel = new() { FontWeight = FontWeights.SemiBold, FontSize = 14, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _genTekst = new() { Foreground = Stijl.TekstZacht, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _genBeste = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    readonly Canvas _grafiek = new() { Height = 110, ClipToBounds = true, Background = Kleuren.B("#f7f9fc"), Margin = new Thickness(0, 6, 0, 0) };
    readonly System.Windows.Threading.DispatcherTimer _genKlok = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly List<(int nr, double massa)> _punten = new();
    readonly List<(int nr, double massa)> _besteLijn = new();
    readonly List<GeneratedDesign> _geldig = new();
    /// <summary>Results of the stability check of the last search, by design index: kept when the ranking changes.</summary>
    readonly Dictionary<int, (string tekst, bool ok, bool versterkt)> _stab = new();
    GeneratorProgress? _laatste;
    GeneratedDesign? _getoond;
    bool _bezigGen;

    // load cases (snow, wind ...) for every design of the lab, besides the test load
    LoadSet? _gevallen;
    readonly TextBlock _gevallenTekst = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Foreground = Stijl.TekstZacht, Margin = new Thickness(0, 2, 0, 4) };

    void GevallenTekst() => _gevallenTekst.Text = _gevallen is { HasCases: true } s
        ? string.Format(CultureInfo.CurrentCulture, Lang.T("{0} load case(s): every design is also sized for their combinations (nodal loads only in your own design). This takes longer."), s.Cases.Count)
        : Lang.T("No load cases: only the test load.");

    void BewerkGevallen()
    {
        var t = _model.Clone();
        if (_gevallen is not null) LoadSet.Store(t, _gevallen);
        new LoadCasesWindow(this, t, Optimizer.Steel, _as, _os.Sheets, set =>
        {
            _gevallen = set;
            GevallenTekst();
            ZetGevallen();
        }, (_, _) => { }).ShowDialog();
    }

    /// <summary>Puts the load cases of the lab on the shown model (nodal loads only on your own design: the node names of other designs differ).</summary>
    void ZetGevallen()
    {
        if (_gevallen is null) return;
        var s = _gevallen.Clone();
        if (_project.SelectedItem as string != Eigen) foreach (var c in s.Cases) c.Nodal.Clear();
        LoadSet.Store(_model, s);
    }

    void MaakGenKaart()
    {
        var sp = new StackPanel();
        sp.Children.Add(_genTitel);
        sp.Children.Add(_bar);
        sp.Children.Add(_genTekst);
        sp.Children.Add(_genBeste);
        sp.Children.Add(_grafiek);
        sp.Children.Add(new TextBlock { Text = "dots = designs that carry the load (own mass), line = lightest so far", FontSize = 10.5, Foreground = Stijl.TekstZacht });
        _genKaart.Child = Stijl.Kaart(sp);
        _grafiek.SizeChanged += (_, _) => TekenGrafiek();
    }

    int Niveau => Math.Max(0, _diepte.SelectedIndex) + 1;

    OptimizerSettings GenInstellingen()
    {
        var o = _os.Clone();
        o.UseSteel = _metalen.SelectedIndex != 2;
        o.UseAluminium = _metalen.SelectedIndex != 1;
        if (_aandeel.SelectedIndex >= 0) o.MinMetalShare = Aandelen[_aandeel.SelectedIndex];
        o.MaxUtil = Reserves[Math.Max(0, _reserve.SelectedIndex)];
        return o;
    }

    const string TorenTip = "In 3D every tower is a box with 4 posts: about 1.1 m² of strips, more than the two booklet sheets together. Towers in 3D need the third sheet.";
    const string VlakTip = "2D is for comparing only: a single truss plane on legs falls over sideways. To build it, generate in 3D (two planes + bracing).";
    const string KuboDerde = "A buildable KUBO in 3D (two planes, braced legs on both sides, 50 cm strips) needs about 1 m² of strips: more than two sheets hold. Choose Sheets > Booklet + third sheet (aluminium); the booklet allows a third sheet.";
    int _telNr;

    async void TelOntwerpen()
    {
        string naam = _project.SelectedItem as string ?? "KUBO";
        if (GenEisen(naam, out var waarom) is not Requirements eTel) { _aantal.Text = waarom ?? ""; return; }
        int nr = ++_telNr;
        int niveau = Niveau;
        bool drie = DrieD;
        var benen = Benen;
        int combis = Optimizer.ThicknessCombos(GenInstellingen()).Count;
        _aantal.Text = "Counting layouts ...";
        try
        {
            int n = await Task.Run(() => DesignGenerator.Layouts(eTel, niveau, drie, null, benen).Count);
            if (nr != _telNr) return;
            _aantal.Text = $"{n} layouts fit the build space; each is optimized for {combis} sheet thickness combination(s)." +
                           (drie ? " 3D: two truss planes on the 250 × 250 mm bolt square, bolted supports, purlins and bracing outside the free space." : "") +
                           (drie && naam == "KUBO" && benen == DesignGenerator.LegMode.Towers ? " " + Lang.T(TorenTip) : "") +
                           (!drie ? " " + Lang.T(VlakTip) : "");
        }
        catch (Exception) { if (nr == _telNr) _aantal.Text = ""; }
    }

    async void Genereer()
    {
        if (_bezigGen || !LeesInstellingen()) return;
        string naam = _project.SelectedItem as string ?? "KUBO";
        if (GenEisen(naam, out var waarom) is not Requirements e) { Dlg.Show(this, waarom ?? "", Title, MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var a = _as.Clone();
        var o = GenInstellingen();
        int niveau = Niveau;
        bool drie = DrieD;
        double torsie = _torsie.Value;
        bool score = OpScore;
        var prijzen = OpKosten ? AppSettings.Current.Costs.Clone() : null;
        var benen = Benen;
        var gevallen = _gevallen?.Clone();
        _stop = new CancellationTokenSource();
        var ct = _stop.Token;
        _punten.Clear();
        _besteLijn.Clear();
        _geldig.Clear();
        _stab.Clear();
        _laatste = null;
        _getoond = null;
        _bezigGen = true;
        _genKaart.Visibility = Visibility.Visible;
        _genTitel.Text = $"Generating {naam} designs{(drie ? " in 3D" : "")} ...";
        _genTekst.Text = "Building the layouts ...";
        _genBeste.Text = "";
        _bar.Value = 0;
        _lijst.ItemsSource = null;
        Bezig(true, "");
        _genKlok.Start();
        // why designs fail: too weak (no profile is strong enough), not on the sheets, too much deflection, not both metals
        int teZwak = 0, nietOpPlaten = 0, teSlap = 0, metalen = 0, getest = 0;
        var voortgang = new Progress<GeneratorProgress>(p =>
        {
            if (_laatste is null || p.Done >= _laatste.Done) _laatste = p;
            getest++;
            if (p.Latest.Valid)
            {
                _geldig.Add(p.Latest);
                _punten.Add((p.Done, p.Latest.Mass));
            }
            else
            {
                var r = p.Latest.Result;
                if (r.Design is null || r.NoSolution.Count > 0 || !r.Design.StrengthOk || !r.SkewOk) teZwak++;
                else if (!r.MetalsOk) metalen++;
                else if (r.SheetsRequired && !r.FitsSheets) nietOpPlaten++;
                else teSlap++;
            }
            if (p.NewBest && p.Best is not null) _besteLijn.Add((p.Done, p.Best.Mass));
        });
        List<GeneratedDesign> res;
        try { res = await Task.Run(() => DesignGenerator.Run(e, Optimizer.Steel, a, o, niveau, ct, voortgang, drie, drie ? torsie : 0, score, benen, prijzen, gevallen)); }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException) { res = _geldig.OrderBy(x => x.Rank(score)).ToList(); }
        await Task.Delay(300);                 // let the last progress reports arrive
        _genKlok.Stop();
        _bezigGen = false;
        bool gestopt = ct.IsCancellationRequested;
        Bezig(false, "");
        GenVernieuw(true);
        _genTitel.Text = gestopt ? $"Stopped: {res.Count} {naam} designs carry the load" : $"Done: {res.Count} {naam} designs carry the load";
        if (OpRobuust && res.Count > 0 && !gestopt)
        {
            _genTitel.Text = Lang.T("Checking robustness of the best designs ...");
            int top = Math.Min(30, res.Count);
            var vg = new Progress<int>(k => _genTekst.Text = $"Robustness: {k} / {top} designs, {RobustnessWindow.Instellingen.Samples / 2} copies each");
            var rs = RobustnessWindow.Instellingen.Clone();
            var shs = _os.Sheets.Clone();
            var gekozen = res.ToList();
            Bezig(true, "");
            var rob = await Task.Run(() => DesignGenerator.RankRobust(gekozen, Optimizer.Steel, a, shs, rs, top, Math.Max(40, rs.Samples / 2), default, vg));
            Bezig(false, "");
            int nr = 1;
            _lijst.ItemsSource = rob.Select(x => RijVan(nr++, $"{x.design.Pattern}, {x.design.Shape} · {x.design.Description}", x.design.Model, x.design.Design!, Dikte(x.design.Result)) with
            {
                Bezwijk = $"P5 {x.robust.P5:0} kg", Efficientie = $"{x.robust.RobustScore:0}×",
            }).ToList();
            _genTitel.Text = $"Done: {res.Count} {naam} designs carry the load; the best {top} ranked by robust score";
            res = rob.Select(x => x.design).ToList();
            _genBeste.Text = $"Most robust: {rob[0].robust.P5:0} kg carried by 19 of 20 built copies (calculated {rob[0].robust.NominalKg:0} kg), own weight {rob[0].robust.Mass * 1000:0} g, robust score {rob[0].robust.RobustScore:0}×";
        }
        if (_stabCheck.IsChecked == true && res.Count > 0 && !gestopt)
            res = await StabiliteitRonde(res, a, o, drie, naam, OpRobuust ? _lijst.ItemsSource as List<SimRij> : null);
        if (res.Count > 0) Toon(res[0].Model.Clone(), $"{(OpRobuust ? "Most robust design" : prijzen is not null ? "Cheapest generated design" : score ? "Best generated design (booklet score)" : "Lightest generated design")}: {res[0].Pattern}, {res[0].Shape} · {res[0].Description}");
        else if (!gestopt && getest == 0)
        {
            _genTekst.Text = Lang.T("0 layouts");
            _genBeste.Text = Lang.T(e.Eigen
                ? "No layout fits this project: the generator needs a support (base plate) on which a tower fits beside the obstacles, and every force reachable from a truss over the obstacles with members of at most one strip. Check the supports, the obstacles and the forces (all sizes in mm) in Edit requirements..."
                : "No layout fits the build space with these settings.");
        }
        else if (!gestopt && e.Eigen && teZwak >= getest - metalen && teZwak > 0)
            _genBeste.Text = Lang.T("No design is strong enough: even the strongest sheet profiles cannot carry these forces over these lengths (they buckle or the bolts tear out). Make the forces smaller, the project smaller (all sizes are in mm), or allow longer members and thicker sheets.") +
                             $" ({teZwak} / {getest} " + Lang.T("designs too weak") + ")";
        else if (!gestopt && e.Eigen && nietOpPlaten > 0 && nietOpPlaten >= teZwak)
            _genBeste.Text = Lang.T("The designs are strong enough but need more material than the sheets have. For a project this size, switch off Design must fit on the sheets, or add sheets under More sheet options.") +
                             $" ({nietOpPlaten} / {getest} " + Lang.T("designs do not fit on the sheets") + ")";
        else if (!gestopt && e.MaxStaaf > 0 && benen == DesignGenerator.LegMode.SingleLegs)
            _genBeste.Text = Lang.T("KUBO: every member must be one strip of at most 50 cm, so single legs of about 1 m are not possible. Choose Legs and towers or Only towers.");
        else if (!gestopt && e.BothMetals && _metalen.SelectedIndex != 0)
            _genBeste.Text = Lang.T("KUBO must use both steel and aluminium: choose Steel + aluminium under Metals.");
        else if (_os.RespectSheets && !gestopt && drie && naam == "KUBO" && benen == DesignGenerator.LegMode.Towers)
            _genBeste.Text = Lang.T(TorenTip);
        else if (_os.RespectSheets && !gestopt && drie && naam == "KUBO" && _os.Sheets.SteelSheets + _os.Sheets.AluSheets <= 2)
            _genBeste.Text = Lang.T(KuboDerde);
        else if (_os.RespectSheets && !gestopt)
            _genBeste.Text = Lang.T("None of the designs fits on the sheets with buildable bolted profiles. Try a third sheet (the booklet allows one), a single truss plane (2D), or allow more different profiles.");
    }

    /// <summary>Second pass over the best designs: frame analysis with semi-rigid bolted joints, buckling modes and the second-order
    /// check (4.2 / 4.3). A design that fails is strengthened where needed (Optimizer.Stabilize: stiffer profiles for the failing
    /// members and the members of the lowest global buckling mode) and checked again. The designs that pass go first (lightest
    /// first, or their old order for the robust ranking); the list shows αcr, the utilisation and the extra mass.</summary>
    async Task<List<GeneratedDesign>> StabiliteitRonde(List<GeneratedDesign> res, AnalysisSettings a, OptimizerSettings o, bool drie, string naam, List<SimRij>? robuusteRijen)
    {
        int top = Math.Min(drie ? 10 : 25, res.Count);
        _genTitel.Text = Lang.T("Checking bending and stability of the best designs ...");
        int klaar = 0;
        var vg = new Progress<int>(k => _genTekst.Text = $"{Lang.T("Stability")}: {k} / {top}");
        var lijst = res.Take(top).ToList();
        var oud = lijst.Select(g => g.Mass).ToArray();
        var prijzen = AppSettings.Current.Costs.Clone();
        Bezig(true, "");
        var uit = await Task.Run(() =>
        {
            var r = new (double util, double alpha, bool ok, int changes)?[lijst.Count];
            Parallel.For(0, lijst.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / (drie ? 2 : 1)) }, i =>
            {
                try
                {
                    var (nieuw, st, n) = Optimizer.Stabilize(lijst[i].Result, Optimizer.Steel, a, o, VakwerkFBD.Core.Solver.JointType.SemiRigid);
                    if (n > 0) lijst[i] = lijst[i] with { Result = nieuw };
                    if (n > 0 && lijst[i].Cost is not null) lijst[i] = lijst[i].WithCost(Optimizer.Steel, a, prijzen, o.Sheets);
                    r[i] = (st.MaxUtil, st.AlphaCr, st.Ok && nieuw.Valid, n);
                }
                catch (InvalidOperationException) { r[i] = (double.PositiveInfinity, 0, false, 0); }
                ((IProgress<int>)vg).Report(Interlocked.Increment(ref klaar));
            });
            return r;
        });
        Bezig(false, "");
        string Tekst(int i) => uit[i] is not (double u, double al, bool ok, int n) ? ""
            : double.IsPositiveInfinity(u) ? "✖ " + Lang.T("unstable")
            : $"{(ok ? "✔" : "✖")} {u * 100:0} %  ·  αcr {al:0.0}" + (n > 0 ? $"  ·  +{(lijst[i].Mass - oud[i]) * 1000:0} g" : "");
        var volgorde = Enumerable.Range(0, lijst.Count).OrderBy(i => uit[i]?.ok == true ? 0 : 1)
                                 .ThenBy(i => robuusteRijen is not null ? i : lijst[i].Rank(OpScore)).ToList();
        int goed = uit.Count(x => x?.ok == true);
        int versterkt = uit.Count(x => x?.ok == true && x.Value.changes > 0);
        var rijen = new List<SimRij>();
        int nr = 1;
        foreach (int i in volgorde)
        {
            var g = lijst[i];
            bool anders = uit[i]?.changes > 0;
            var basis = robuusteRijen is not null && i < robuusteRijen.Count && !anders ? robuusteRijen[i]
                : RijVan(0, $"{g.Pattern}, {g.Shape} · {g.Description}" + (anders ? " · " + Lang.T("strengthened for stability") : "") + Prijs(g), g.Model, g.Design!, Dikte(g.Result));
            rijen.Add(basis with { Nr = $"{nr++}", Stab = Tekst(i) });
            // kept for another choice of ranking, with the strengthened design in place of the first one
            _stab[g.Index] = (Tekst(i), uit[i]?.ok == true, anders);
            int plek = _geldig.FindIndex(x => x.Index == g.Index);
            if (anders && plek >= 0) _geldig[plek] = g;
        }
        foreach (var g in res.Skip(top)) rijen.Add(RijVan(nr++, $"{g.Pattern}, {g.Shape} · {g.Description}" + Prijs(g), g.Model, g.Design!, Dikte(g.Result)) with { Stab = Lang.T("not checked") });
        _lijst.ItemsSource = rijen;
        _genTitel.Text = $"{Lang.T("Done")}: {res.Count} {naam} " + Lang.T("designs carry the load") + $"; {goed} / {top} " + Lang.T("of the best also pass bending and stability (semi-rigid joints, second order)") +
                          (versterkt > 0 ? $"; {versterkt} " + Lang.T("of them after stiffer profiles where needed") : "");
        if (goed == 0)
            _genBeste.Text = Lang.T("None of the best designs passes bending and stability, even with stiffer profiles where needed. Choose Bending reserve (for example 15 %) and generate again, or try more panels or tower legs.");
        else if (uit[volgorde[0]]?.changes > 0 && lijst[volgorde[0]].Design is DesignResult d0)
            _genBeste.Text = $"{Lang.T(lijst[volgorde[0]].Cost is not null ? "Cheapest design that passes bending and stability" : "Lightest design that passes bending and stability")}: {d0.TotalMass * 1000:0} g  ·  {lijst[volgorde[0]].Pattern}, {lijst[volgorde[0]].Shape}, {lijst[volgorde[0]].Description}";
        return volgorde.Select(i => lijst[i]).Concat(res.Skip(top)).ToList();
    }

    /// <summary>After another choice of ranking: estimates the cost of the designs found so far, or drops it again.</summary>
    async Task HerprijsLijst()
    {
        var oud = _geldig.ToList();
        var nieuw = oud.Select(g => g with { Cost = null }).ToList();
        if (OpKosten)
        {
            var (a, prijzen, platen) = (_as.Clone(), AppSettings.Current.Costs.Clone(), _os.Sheets.Clone());
            Bezig(true, "");
            nieuw = await Task.Run(() => nieuw.AsParallel().AsOrdered().Select(g => g.WithCost(Optimizer.Steel, a, prijzen, platen)).ToList());
            Bezig(false, "");
        }
        if (_bezigGen || _geldig.Count != oud.Count) return;            // a new run started in the meantime
        _geldig.Clear();
        _geldig.AddRange(nieuw);
    }

    void GenVernieuw(bool einde)
    {
        var p = _laatste;
        if (p is null) return;
        _bar.Value = p.Total == 0 ? 0 : (double)p.Done / p.Total;
        string T(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        _genTekst.Text = $"{p.Done} / {p.Total} designs tested  ·  {p.Valid} carry the load  ·  {T(p.Elapsed)} elapsed" +
                         (einde || p.Done >= p.Total ? "" : $"  ·  about {T(p.Remaining)} left") + $"  ·  {Environment.ProcessorCount} cores";
        // ranking: the 30 best valid designs; designs that failed the stability check go last, as in the list right after the search
        var top = _geldig.OrderBy(x => _stab.TryGetValue(x.Index, out var s) && !s.ok ? 1 : 0).ThenBy(x => x.Rank(OpScore)).ThenBy(x => x.Mass).Take(30).ToList();
        var beste = einde ? top.FirstOrDefault() ?? p.Best : p.Best;       // after another choice of ranking the best design changes too
        if (beste is GeneratedDesign b && b.Design is DesignResult d)
        {
            double staal = d.Members.Where(m => m.Material is { IsAlu: false }).Sum(m => m.Mass);
            double alu = d.Members.Where(m => m.Material is { IsAlu: true }).Sum(m => m.Mass);
            _genBeste.Text = $"{BesteTot(b)}: {d.TotalMass * 1000:0} g  (steel {staal * 1000:0} g, aluminium {alu * 1000:0} g, joints {d.ConnectionMass * 1000:0} g)  ·  " +
                             $"fails at {d.FailureLoadKg:0} kg  ·  efficiency {d.Efficiency:0}×  ·  {b.Pattern}, {b.Shape}, {b.Description}" + Prijs(b) + Acr(b.AlphaCrGlobal) +
                             (b.Result.SteelThickness > 0 || b.Result.AluThickness > 0 ? $"  ·  sheets: {Dikte(b.Result)}" : "");
        }
        else _genBeste.Text = p.Done > 0 ? "No design carries the load yet ..." : "";
        int nr = 1;
        _lijst.ItemsSource = top.Select(g =>
        {
            bool getoetst = _stab.TryGetValue(g.Index, out var s);
            string extra = getoetst ? (s.versterkt ? " · " + Lang.T("strengthened for stability") : "") + Prijs(g) : Prijs(g) + Acr(g.AlphaCrGlobal);
            return RijVan(nr++, $"{g.Pattern}, {g.Shape} · {g.Description}" + extra, g.Model, g.Design!, Dikte(g.Result))
                with { Stab = getoetst ? s.tekst : _stab.Count > 0 ? Lang.T("not checked") : "" };
        }).ToList();
        // drawing: the design being tested (live) or the best one
        var toon = einde ? beste : _live.IsChecked == true ? p.Latest : p.Best;
        if (toon is not null && toon != _getoond && toon.Design is not null)
        {
            _getoond = toon;
            ToonSnel(toon, toon == beste ? BesteTot(toon) : $"Testing design {toon.Index}");
        }
        TekenGrafiek();
    }

    /// <summary>Global buckling factor of the whole design, when the generator calculated it (above 1 = stable, higher is stiffer).</summary>
    static string Acr(double? a) => a is double v ? (double.IsPositiveInfinity(v) ? "  ·  αcr > 1000" : $"  ·  αcr {v:0.0}") : "";

    /// <summary>Heading for the best design, named after the ranking.</summary>
    string BesteTot(GeneratedDesign g) => g.Cost is not null ? "Cheapest so far" : OpScore ? "Best score so far" : "Lightest so far";

    /// <summary>Estimated cost, when the designs are ranked by cost.</summary>
    static string Prijs(GeneratedDesign g) => g.Cost is double c && c < double.MaxValue ? $"  ·  € {c:0.00}" : "";

    static string Dikte(OptimizerResult r) =>
        string.Join(" / ", new[] { r.SteelThickness > 0 ? $"steel {r.SteelThickness:0.#}" : null, r.AluThickness > 0 ? $"alu {r.AluThickness:0.#}" : null }.Where(x => x is not null)) + " mm";

    void ToonSnel(GeneratedDesign g, string kop)
    {
        bool eerste = _canvas.Truss.NodeCount == 0 || _canvas.Truss.Eisen?.Project != g.Model.Eisen?.Project;
        bool camera = eerste || _model.Dim != g.Model.Dim;               // first 3D design after a 2D model: aim the 3D camera at it
        _model = g.Model;
        _canvas.Truss = g.Model;
        _canvas.Labels = Naming.MemberLabels(g.Model);
        _d = g.Design;
        _canvas.Result = _d?.Result;
        _canvas.Design = _d;
        if (eerste && g.Model.Dim == 2) _canvas.FitView();
        _canvas.InvalidateVisual();
        Zet3D(g.Model, zoom: camera);
        Kaarten($"{kop}: {g.Pattern}, {g.Shape} · {g.Description}" + (g.Valid ? "" : g.Design is DesignResult gd ? $"  (not valid: {Oordeel(g.Model, gd).waarom})" : "  (cannot be analysed)"));
    }

    void TekenGrafiek()
    {
        _grafiek.Children.Clear();
        double W = _grafiek.ActualWidth, H = _grafiek.ActualHeight;
        var p = _laatste;
        if (W < 20 || H < 20 || p is null || p.Total == 0 || _punten.Count == 0) return;
        double lo = _punten.Min(x => x.massa), hi = Math.Min(_punten.Max(x => x.massa), lo * 3);
        if (hi - lo < 1e-9) hi = lo * 1.1 + 1e-6;
        double X(int nr) => 6 + (W - 12) * nr / p.Total;
        double Y(double m) => H - 8 - (H - 22) * (Math.Min(m, hi) - lo) / (hi - lo);
        var stippen = new GeometryGroup();
        foreach (var (nr, m) in _punten) stippen.Children.Add(new EllipseGeometry(new Point(X(nr), Y(m)), 1.8, 1.8));
        stippen.Freeze();
        _grafiek.Children.Add(new System.Windows.Shapes.Path { Data = stippen, Fill = Kleuren.B("#8aa4c8", 0.75) });
        var lijn = new System.Windows.Shapes.Polyline { Stroke = Stijl.Accent, StrokeThickness = 2 };
        double? vorige = null;
        foreach (var (nr, m) in _besteLijn)
        {
            if (vorige is double v) lijn.Points.Add(new Point(X(nr), Y(v)));
            lijn.Points.Add(new Point(X(nr), Y(m)));
            vorige = m;
        }
        if (vorige is double laatste) lijn.Points.Add(new Point(X(p.Done), Y(laatste)));
        _grafiek.Children.Add(lijn);
        void Label(string t, double x, double y)
        {
            var tb = new TextBlock { Text = t, FontSize = 10, Foreground = Stijl.TekstZacht };
            Canvas.SetLeft(tb, x);
            Canvas.SetTop(tb, y);
            _grafiek.Children.Add(tb);
        }
        Label($"{hi * 1000:0} g", 4, 0);
        Label($"{lo * 1000:0} g", 4, H - 22);
        Label($"{p.Done} / {p.Total}", W - 70, H - 16);
    }

    UIElement MaakBediening()
    {
        var sp = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
        sp.Children.Add(new TextBlock { Text = "Simulation lab", FontSize = 18, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(Stijl.Zacht("Test a project truss with different profiles and metals, or let the lab search all layouts for the lightest design."));
        sp.Children.Add(Stijl.Sectie("Set-up"));
        sp.Children.Add(Rij("Truss", _project));
        sp.Children.Add(_eisInfo);
        var eisKnoppen = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        eisKnoppen.Children.Add(Stijl.Knop(Stijl.IEis, "Edit requirements...", "Your own build space, free space, base plates, load point, test load and rules", BewerkEisen, groot: false));
        _herstelEisen = Stijl.Knop(Stijl.IUndo, "Reset to booklet", "Use the requirements of the project booklet again", () =>
        {
            _eisen.Remove(_project.SelectedItem as string ?? "");
            LaadProject();
        }, groot: false);
        eisKnoppen.Children.Add(_herstelEisen);
        eisKnoppen.Children.Add(Stijl.Knop(Stijl.INieuw, "New project...", "Your own project: build space, supports, obstacles and forces; the generator builds around them", NieuwProject, groot: false));
        eisKnoppen.Children.Add(Stijl.Knop(Stijl.IOpenen, "Open design...", "Load your own design (.vwp) into the lab", OpenOntwerp, groot: false));
        sp.Children.Add(eisKnoppen);
        sp.Children.Add(Rij("Test load [kg]", _kg));
        sp.Children.Add(Rij("Safety factor", _sf));
        sp.Children.Add(MaakTorsie());
        sp.Children.Add(Stijl.Knop(Stijl.IInstel, "Load cases...", "Snow, wind, crop and other loads that every design must carry besides the test load", BewerkGevallen, groot: false));
        sp.Children.Add(_gevallenTekst);
        GevallenTekst();
        MaakPlaten(sp);

        sp.Children.Add(Stijl.Sectie("Test one profile for all members"));
        _vorm.ItemsSource = Vormen.Select(Tr.ShapeLong).ToList();
        _vorm.SelectedIndex = 2;
        _metaal.ItemsSource = new[] { "Steel (DC01)", "Aluminium (1050A)" };
        Lang.Items(_metaal);
        _metaal.SelectedIndex = 0;
        sp.Children.Add(Rij("Shape", _vorm));
        sp.Children.Add(Rij("Metal", _metaal));
        sp.Children.Add(Rij("h / width [mm]", _h));
        sp.Children.Add(Rij("flange b [mm]", _b));
        sp.Children.Add(Rij("t [mm]", _t));
        foreach (var c in new Control[] { _vorm, _metaal }) ((Selector)c).SelectionChanged += (_, _) => Voorbeeld();
        foreach (var tb in new[] { _h, _b, _t }) tb.TextChanged += (_, _) => Voorbeeld();
        sp.Children.Add(_doorsnede);
        sp.Children.Add(Knop(Stijl.IOplossen, "Run test", "Load the truss with this profile everywhere", TestUniform, accent: true));
        sp.Children.Add(Knop(Stijl.ITabel, "Compare all profiles", "Per shape and metal: the lightest size that holds (all members the same)", Vergelijk));

        sp.Children.Add(Stijl.Sectie("Generate designs"));
        sp.Children.Add(Stijl.Zacht("Builds many different trusses for the project (Pratt, Howe, Warren, X-braced; flat, gable, arch; spans, heights, panels), " +
                                    "gives each the lightest profiles and ranks the ones that carry the load by their own mass."));
        _diepte.ItemsSource = new[] { "Quick", "Normal", "Thorough" }.Select(Lang.T).ToArray();
        _diepte.SelectedIndex = 1;
        _diepte.SelectionChanged += (_, _) => TelOntwerpen();
        _metalen.ItemsSource = new[] { "Steel + aluminium", "Steel only", "Aluminium only" }.Select(Lang.T).ToArray();
        _metalen.SelectedIndex = 0;
        _dim.ItemsSource = new[] { "3D (two planes + bracing)", "2D (one truss plane)" }.Select(Lang.T).ToArray();
        _dim.SelectedIndex = 0;
        _dim.SelectionChanged += (_, _) => TelOntwerpen();
        sp.Children.Add(Rij("Model", _dim));
        _benen.ItemsSource = new[] { "Legs and towers", "Only single legs", "Only towers" }.Select(Lang.T).ToArray();
        _benen.SelectedIndex = 0;
        _benen.ToolTip = Lang.T("KUBO: single legs (3 or 4) or braced tower legs on the base plates");
        _benen.SelectionChanged += (_, _) => TelOntwerpen();
        sp.Children.Add(Rij("Search depth", _diepte));
        sp.Children.Add(Rij("Legs (KUBO)", _benen));
        sp.Children.Add(Rij("Metals", _metalen));
        _aandeel.ItemsSource = new[] { "each at least 20 % of the length", "each at least 30 % of the length", "each at least 40 % of the length",
                                       "half steel, half aluminium", "at least 2 members each" }.Select(Lang.T).ToArray();
        _aandeel.SelectedIndex = Math.Max(0, Array.IndexOf(Aandelen, _os.MinMetalShare));
        _aandeel.ToolTip = Lang.T("KUBO must use steel and aluminium: the smallest share of the total member length in each metal");
        _aandeel.SelectionChanged += (_, _) => { if (_aandeel.SelectedIndex >= 0) _os.MinMetalShare = Aandelen[_aandeel.SelectedIndex]; };
        sp.Children.Add(Rij("Steel / alu (KUBO)", _aandeel));
        _soorten.ItemsSource = new[] { "2", "3", "4", "6", Lang.T("no limit") };
        _soorten.SelectedItem = _os.MaxProfileTypes == 0 ? Lang.T("no limit") : _os.MaxProfileTypes.ToString(CultureInfo.InvariantCulture);
        if (_soorten.SelectedItem is null) _soorten.SelectedItem = "4";
        _soorten.SelectionChanged += (_, _) => _os.MaxProfileTypes = _soorten.SelectedItem as string is string v && int.TryParse(v, out var nv) ? nv : 0;
        sp.Children.Add(Rij("Different profiles", _soorten));
        _rang.ItemsSource = new[] { "Lightest (own mass)", "Booklet score (load ÷ own weight)", "Robust score (5 % lower bound ÷ own weight)", "Cheapest (cost estimate, prices under Report > Cost)" }.Select(Lang.T).ToArray();
        _rang.SelectedIndex = 0;
        _rang.SelectionChanged += async (_, _) => { if (!_bezigGen && _laatste is not null) { await HerprijsLijst(); GenVernieuw(true); } };
        sp.Children.Add(Rij("Rank by", _rang));
        _reserve.ItemsSource = new[] { "none (N up to 100 %)", "10 % (N up to 90 %)", "15 % (N up to 85 %)", "20 % (N up to 80 %)" }.Select(Lang.T).ToArray();
        _reserve.SelectedIndex = 0;
        _reserve.ToolTip = Lang.T("Room left in every member for the bending moments of bolted joints and for second-order effects");
        sp.Children.Add(Rij("Bending reserve", _reserve));
        sp.Children.Add(_live);
        sp.Children.Add(_stabCheck);
        sp.Children.Add(_aantal);
        sp.Children.Add(Knop(Stijl.IGenerator, "Generate designs", "Generate, optimize and rank many trusses on all processor cores", Genereer, accent: true));
        var stopGen = Stijl.Knop(Stijl.IKruis, "Stop", "Stop generating (the designs found so far are kept)", () => _stop?.Cancel(), groot: false);
        sp.Children.Add(stopGen);

        sp.Children.Add(Stijl.Sectie("Optimize"));
        sp.Children.Add(Knop(Stijl.IAuto, "Optimize per member", "Every member its own lightest profile (steel or aluminium)", Optimaliseer, accent: true));
        sp.Children.Add(Knop(Stijl.IZoek, "Search all layouts", "All spans, heights, panels and legs of the project family, optimized on all processor cores", Zoek));
        var stop = Stijl.Knop(Stijl.IKruis, "Stop search", "Stop the running search", () => _stop?.Cancel(), groot: false);
        sp.Children.Add(stop);
        sp.Children.Add(_voortgang);

        sp.Children.Add(Stijl.Sectie("View"));
        _kleur.ItemsSource = new[] { "Utilisation", "Force", "Material", "Plain" };
        Lang.Items(_kleur);
        _kleur.SelectedIndex = 0;
        _kleur.SelectionChanged += (_, _) => { if (Enum.TryParse<ColorMode>(_kleur.SelectedItem as string, out var m)) { _canvas.ColorBy = _view3d.ColorBy = m; _canvas.InvalidateVisual(); Ververs3D(); } };
        sp.Children.Add(Rij("Colour by", _kleur));
        sp.Children.Add(_doorbuig);
        var bouten = new CheckBox { Content = "Bolts & gusset plates in 3D", IsChecked = true, Margin = new Thickness(0, 4, 0, 0) };
        bouten.Click += (_, _) => { _view3d.ShowJoints = bouten.IsChecked == true; Ververs3D(); };
        sp.Children.Add(bouten);
        sp.Children.Add(Stijl.Sectie("Use the result"));
        sp.Children.Add(Knop(Stijl.ILab, "Check robustness", "Build the shown design many times with realistic deviations: spread of the failure load and weak spots", () =>
        {
            if (_model.Members.Any(m => DesignCheck.ProfileOf(_model, m) is null)) { _voortgang.Text = Lang.T("Every member needs a profile first (Optimize, F6)."); return; }
            new RobustnessWindow(this, _model, Optimizer.Steel, _as, _os.Sheets).Show();
        }));
        sp.Children.Add(Knop(Stijl.IExport, "Open in the editor", "Continue with this design in the main window", () => OpenInEditor?.Invoke(_model.Clone()), groot: true));
        Voorbeeld();
        return sp;
    }

    static UIElement Rij(string label, Control c)
    {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(new TextBlock { Text = label, Foreground = Stijl.TekstZacht, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 6, 0) });
        c.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(c, 1);
        g.Children.Add(c);
        return g;
    }

    Button Knop(string glyph, string tekst, string tip, Action a, bool accent = false, bool groot = false)
    {
        var b = Stijl.Knop(glyph, tekst, tip, a, groot: false, accent: accent);
        b.Margin = new Thickness(0, 3, 0, 3);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        b.Padding = new Thickness(10, 6, 10, 6);
        _knoppen.Add(b);
        return b;
    }

    void Bezig(bool aan, string tekst = "")
    {
        foreach (var b in _knoppen) b.IsEnabled = !aan;
        _rang.IsEnabled = !aan;                 // the ranking belongs to the running search or check
        Cursor = aan ? Cursors.AppStarting : null;
        _voortgang.Text = tekst;
    }

    void Voorbeeld()
    {
        string v = Vormen[Math.Max(0, _vorm.SelectedIndex)];
        _b.IsEnabled = v is "U" or "koker" or "2U";
        try
        {
            _doorsnede.Source = Doorsnedebeeld.Maak(v, InvoerVenster.Getal(_h.Text), InvoerVenster.Getal(_b.Text), InvoerVenster.Getal(_t.Text), _metaal.SelectedIndex == 1);
        }
        catch (FormatException) { _doorsnede.Source = null; }
    }

    bool LeesInstellingen()
    {
        try
        {
            _as.SafetyFactor = Math.Max(1, InvoerVenster.Getal(_sf.Text));
            _os.Thickness = InvoerVenster.Getal(_t.Text);
            ZetLast(InvoerVenster.Getal(_kg.Text));
            ZetGevallen();
            return true;
        }
        catch (FormatException)
        {
            Dlg.Show(this, "Enter valid numbers.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    void ZetLast(double kg)
    {
        double tot = _model.Loads.Values.Sum(v => v.Length);
        if (tot < 1e-12) return;
        double f = kg * 9.81 / 1000.0 / tot;
        foreach (var k in _model.Loads.Keys.ToList()) _model.Loads[k] = _model.Loads[k] * f;
    }

    Truss Basis(string naam, Truss? eigen)
    {
        if (naam == Eigen && eigen is not null) return eigen.Clone();
        Truss t;
        try { t = Templates.Project(EisenVan(naam)!); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            // the template family does not fit your dimensions: show the booklet template (the generator still uses your requirements)
            t = Templates.Project(naam);
            t.Eisen = EisenVan(naam);
        }
        t.RenameNodes(Naming.LogicalNodeNames(t));
        return t;
    }

    /// <summary>The requirements in use: your own for this project, the booklet, or those of your own design (null if it has none).</summary>
    Requirements? EisenVan(string naam)
    {
        if (naam == Eigen) return _eigen?.Eisen;
        if (_projecten.FirstOrDefault(p => p.Project == naam) is Requirements eigenProject) return eigenProject;
        return _eisen.TryGetValue(naam, out var e) ? e : Requirements.Default(naam);
    }

    /// <summary>Requirements for the generator / layout search (a copy with the test load of the lab), or null with the reason.</summary>
    Requirements? GenEisen(string naam, out string? waarom)
    {
        waarom = null;
        var e = EisenVan(naam);
        if (e is null || !(Requirements.ProjectNames.Contains(e.Project) || e.Eigen))
        {
            waarom = Lang.T("Your own design has no project requirements yet. Click Edit requirements... and choose the project type (KUBO, Octatube or Mammoet) whose layouts the generator should build.");
            return null;
        }
        var k = e.Clone();
        double kg = 0;
        try { kg = InvoerVenster.Getal(_kg.Text); } catch (FormatException) { }
        if (kg > 0)
        {
            if (k.Eigen && k.Massa > 0)
            {
                // own project: all forces scaled together to the test load of the lab
                double f = kg / k.Massa;
                foreach (var p in k.Krachten) { p.Kg *= f; p.KgX *= f; }
            }
            k.Massa = kg;
        }
        return k;
    }

    void EisInfo()
    {
        string naam = _project.SelectedItem as string ?? "KUBO";
        var e = EisenVan(naam);
        bool eigen = e is not null && EisenDialoog.Gewijzigd(e);
        _eisInfo.Text = e is null ? Lang.T("Requirements: none (your own design without project requirements).")
                      : eigen ? Lang.T("Requirements: your own") + $" ({e.Project}: " + Lang.T("build space") + $" {e.Bouwruimte.X0 * 1000:0}-{e.Bouwruimte.X1 * 1000:0} × {e.Bouwruimte.YMax * 1000:0} mm, {e.Massa:0.#} kg)"
                      : Lang.T("Requirements: project booklet") + $" ({e.Project})";
        _eisInfo.Foreground = eigen ? Stijl.Accent : Stijl.TekstZacht;
        if (_herstelEisen is not null) _herstelEisen.Visibility = eigen && Requirements.ProjectNames.Contains(naam) ? Visibility.Visible : Visibility.Collapsed;
        if (e is { Eigen: true } && naam != Eigen)
        {
            _eisInfo.Text = Lang.T("Own project") + $": {e.Grondplaten.Count} " + Lang.T("support(s)") + $", {e.VrijeRuimtes.Count + e.Cirkels.Count} " + Lang.T("obstacle(s)") +
                            $", {e.Krachten.Count} " + Lang.T("force(s)") + $", {e.Massa:0.#} kg";
            _eisInfo.Foreground = Stijl.Accent;
        }
    }

    void BewerkEisen()
    {
        string naam = _project.SelectedItem as string ?? "KUBO";
        var e = EisenVan(naam);
        if (e is { Eigen: true } && naam != Eigen)
        {
            // own project: the project editor (dimensions, supports, obstacles, forces)
            var ed = new ProjectEditor(this, e, bestaand: true);
            if (ed.ShowDialog() != true) return;
            _projecten = ProjectStore.All();
            if (ed.Verwijderd) { ZetNamen(null); return; }
            if (ed.Resultaat is Requirements nieuwP) { _kg.Text = nieuwP.Massa.ToString("0.#", CultureInfo.InvariantCulture); ZetNamen(nieuwP.Project); }
            return;
        }
        if (e is null)
        {
            var r = InvoerVenster.Vraag(this, Lang.T("Project requirements"), new[] { new Veld("p", Lang.T("Project type"), "KUBO", Requirements.ProjectNames.ToArray()) },
                Lang.T("Your own design has no requirements yet. Start from the requirements of which project? You can change every dimension next."));
            if (r is null) return;
            e = Requirements.Default(r["p"]);
        }
        if (EisenDialoog.Bewerk(this, e) is not Requirements nieuw) return;
        if (naam == Eigen && _eigen is not null) _eigen.Eisen = nieuw;
        else _eisen[naam] = nieuw;
        _kg.Text = nieuw.Massa.ToString("0.#", CultureInfo.InvariantCulture);
        LaadProject();
    }

    void OpenOntwerp()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Spantwerk / VakwerkFBD project (*.vwp)|*.vwp|JSON (*.json)|*.json|All files|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        try { _eigen = VakwerkFBD.Core.IO.VwpFile.Load(dlg.FileName); }
        catch (Exception ex) when (ex is System.IO.IOException or System.Text.Json.JsonException or InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            Dlg.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        ZetNamen(Eigen);
    }

    void LaadProject()
    {
        string naam = _project.SelectedItem as string ?? "KUBO";
        _model = Basis(naam, _eigen);
        EisInfo();
        _canvas.Backdrop = _view3d.Backdrop = (EisenVan(naam)?.Project ?? naam) switch { "KUBO" => Backdrop.Greenhouse, "Octatube" => Backdrop.Sky, "Mammoet" => Backdrop.Quay, _ => Backdrop.Workshop };
        _lijst.ItemsSource = null;
        Toon(_model, naam);
        _canvas.FitView();
        if (_model.Loads.Count > 0) _kg.Text = (_model.Loads.Values.Sum(v => v.Length) * 1000 / 9.81).ToString("0.#", CultureInfo.InvariantCulture);
        TelOntwerpen();
    }

    void Toon(Truss t, string titel)
    {
        _titel = titel;
        if (t.Dim == 3 && Torsion.Possible(t)) t = Torsion.Apply(t, _torsie.Value);
        if (t.Dim == 3 && _torsie.Value > 0) titel += $"  ·  torsion e = {_torsie.Value:0} mm (M = {Torsion.Moment(t, _torsie.Value):0.0} N·m)";
        _model = t;
        TorsieTekst();
        _canvas.Truss = t;
        _canvas.Labels = Naming.MemberLabels(t);
        _d = null;
        try { _d = DesignCheck.Run(t, Optimizer.Steel, _as, sheets: _os.Sheets); } catch (InvalidOperationException) { }
        _canvas.Result = _d?.Result;
        _canvas.Design = _d;
        _canvas.InvalidateVisual();
        Zet3D(t, zoom: true);
        Kaarten(titel);
    }

    // ------------------------------------------------------------------ 3D view (with pallet, base plates, bolts and keep-clear volume)
    readonly View3D _view3d = new() { ColorBy = ColorMode.Utilisation, ShowEnvironment = true, StandaardMateriaal = Optimizer.Steel };
    bool _was3D;

    void Zet3D(Truss t, bool zoom)
    {
        bool drie = t.Dim == 3;
        _canvas.Visibility = drie ? Visibility.Collapsed : Visibility.Visible;
        _view3d.Root.Visibility = drie ? Visibility.Visible : Visibility.Collapsed;
        if (!drie) { _was3D = false; return; }
        _view3d.Design = _d;
        _view3d.Toon(t, _d?.Result, zoom || !_was3D);
        _was3D = true;
    }

    void Ververs3D() { if (_model.Dim == 3) Zet3D(_model, zoom: false); }

    // ------------------------------------------------------------------ torsion: off-centre load
    readonly Slider _torsie = new() { Minimum = 0, Maximum = 125, SmallChange = 5, LargeChange = 25, TickFrequency = 5, IsSnapToTickEnabled = true, Margin = new Thickness(0, 2, 0, 0) };
    readonly TextBlock _torsieTekst = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Foreground = Stijl.TekstZacht };
    readonly System.Windows.Threading.DispatcherTimer _torsieKlok = new() { Interval = TimeSpan.FromMilliseconds(180) };
    string _titel = "";

    UIElement MaakTorsie()
    {
        var sp = new StackPanel { Margin = new Thickness(0, 6, 0, 2) };
        var kop = new DockPanel();
        var waarde = new TextBlock { FontWeight = FontWeights.SemiBold, Foreground = Stijl.Accent };
        DockPanel.SetDock(waarde, Dock.Right);
        kop.Children.Add(waarde);
        kop.Children.Add(new TextBlock { Text = "Torsion (load off-centre)", Foreground = Stijl.TekstZacht });
        sp.Children.Add(kop);
        sp.Children.Add(_torsie);
        sp.Children.Add(_torsieTekst);
        _torsie.ToolTip = "Shifts the test load sideways between the two truss planes. The structure is twisted by M = F × e; " +
                          "the bracing between the planes has to carry it. 0 = centred static load.";
        _torsie.ValueChanged += (_, _) =>
        {
            waarde.Text = $"e = {_torsie.Value:0} mm";
            TorsieTekst();
            _torsieKlok.Stop();
            _torsieKlok.Start();
        };
        _torsieKlok.Tick += (_, _) =>
        {
            _torsieKlok.Stop();
            if (_bezigGen || _model.Dim != 3) return;
            Toon(Torsion.Apply(_model, _torsie.Value), _titel);       // live re-check of the shown design
        };
        waarde.Text = "e = 0 mm";
        TorsieTekst();
        return sp;
    }

    void TorsieTekst()
    {
        double e = _torsie.Value;
        if (_model.Dim != 3)
        {
            _torsieTekst.Text = "Works on 3D designs (two truss planes): generate in 3D or open a 3D design. The generator then optimizes every design for this twist.";
            return;
        }
        double kg = _model.Loads.Values.Sum(v => v.Length) * 1000 / 9.81;
        _torsieTekst.Text = e <= 0
            ? "Centred load: no twist (the static test case)."
            : $"Twisting moment M = {Torsion.Moment(_model, e):0.0} N·m ({kg:0} kg × {e:0} mm). The generator and the optimizer design for it; the shown design is re-checked live.";
    }

    // ------------------------------------------------------------------ sheets of the project booklet
    readonly ComboBox _platen = new(), _staalDikte = new(), _aluDikte = new();
    readonly CheckBox _moetPassen = new() { Content = "Design must fit on the sheets", Margin = new Thickness(0, 4, 0, 2) };
    readonly TextBlock _plaatInfo = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Foreground = Stijl.TekstZacht };
    bool _plaatLaden;

    void MaakPlaten(StackPanel sp)
    {
        sp.Children.Add(Stijl.Sectie("Sheets (project booklet)"));
        _platen.ItemsSource = SheetPresets.Names;
        _staalDikte.ItemsSource = PlaatOpties.StaalKeuzes;
        _aluDikte.ItemsSource = PlaatOpties.AluKeuzes;
        foreach (var cb in new[] { _platen, _staalDikte, _aluDikte }) Lang.Items(cb);     // shown in the chosen language, the values stay English
        sp.Children.Add(Rij("Sheets", _platen));
        sp.Children.Add(Rij("Steel DC01", _staalDikte));
        sp.Children.Add(Rij("Aluminium", _aluDikte));
        sp.Children.Add(_moetPassen);
        sp.Children.Add(_plaatInfo);
        var meer = Stijl.Knop(Stijl.IPlaat, "More sheet options...", "Custom sizes, number of sheets, gusset plates, cutting loss, longest strip", () =>
        {
            if (PlaatOpties.Dialoog(this, _os)) { PlatenNaarScherm(); PlatenGewijzigd(); }
        }, groot: false);
        sp.Children.Add(meer);
        PlatenNaarScherm();
        _platen.SelectionChanged += (_, _) =>
        {
            if (_plaatLaden || _platen.SelectedItem is not string p) return;
            if (p == SheetPresets.Custom) { if (PlaatOpties.Dialoog(this, _os)) PlatenNaarScherm(); else { PlatenNaarScherm(); return; } }
            else SheetPresets.Apply(_os.Sheets, p);
            PlatenGewijzigd();
        };
        _staalDikte.SelectionChanged += (_, _) => { if (!_plaatLaden && _staalDikte.SelectedItem is string k) { PlaatOpties.ZetStaal(_os, k); PlatenGewijzigd(); } };
        _aluDikte.SelectionChanged += (_, _) => { if (!_plaatLaden && _aluDikte.SelectedItem is string k) { PlaatOpties.ZetAlu(_os, k); PlatenGewijzigd(); } };
        _moetPassen.Click += (_, _) => { _os.RespectSheets = _moetPassen.IsChecked == true; PlatenGewijzigd(); };
    }

    void PlatenNaarScherm()
    {
        _plaatLaden = true;
        _platen.SelectedItem = _os.Sheets.Preset;
        _staalDikte.SelectedItem = PlaatOpties.StaalTekst(_os);
        _aluDikte.SelectedItem = PlaatOpties.AluTekst(_os);
        _moetPassen.IsChecked = _os.RespectSheets;
        _plaatInfo.Text = PlaatOpties.Samenvatting(_os);
        _plaatLaden = false;
    }

    void PlatenGewijzigd()
    {
        _plaatInfo.Text = PlaatOpties.Samenvatting(_os);
        TelOntwerpen();
        if (!_bezigGen && _model.NodeCount > 0) Kaarten(_titel);
    }

    /// <summary>How much of each sheet the shown design uses (all cut pieces), and whether it fits.</summary>
    UIElement PlaatRegel()
    {
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 4) };
        if (!_model.Profiles.Values.Any(p => Profielen.Zoek(p)?.Project == true)) return tb;
        var n = Nesting.Nest(Nesting.Pieces(_model, Optimizer.Steel, Naming.MemberLabels(_model), _os.Sheets, _as.Connections), _os.Sheets);
        string Deel(bool alu)
        {
            var (L, W, aantal) = _os.Sheets.For(alu);
            double opp = n.Area(alu);
            if (opp <= 0) return Lang.T(alu ? "aluminium not used" : "steel not used");
            return Lang.T($"{(alu ? "aluminium" : "steel")} {opp / (L * W * Math.Max(aantal, 1)) * 100:0} % of {aantal} sheet{(aantal == 1 ? "" : "s")}");
        }
        bool past = n.Fits;
        tb.Inlines.Add(new System.Windows.Documents.Run((past ? "✔ " : "✖ ") + Lang.T(past ? "Fits on the sheets" : "Does NOT fit on the sheets") + ": ")
                       { FontWeight = FontWeights.SemiBold, Foreground = past ? Stijl.Goed : Stijl.Fout });
        tb.Inlines.Add(new System.Windows.Documents.Run($"{Deel(false)}, {Deel(true)}" +
                       (past ? "" : " " + Lang.T($"({n.Sheets.Count(x => x.Extra)} extra sheet(s) needed)")) + "  " + Lang.T(_as.Connections.GussetPlates ? "(strips and gusset plates)" : "(strips; members bolted directly)")) { Foreground = Stijl.TekstZacht });
        return tb;
    }

    /// <summary>Verdict of a design: carries the load with the safety factor, deflection within the limit, every member buildable,
    /// and (when required) fits on the sheets. Returns the first reason it fails.</summary>
    (bool ok, string waarom) Oordeel(Truss t, DesignResult d)
    {
        if (d.Members.FirstOrDefault(m => m.Problem is not null) is MemberEval pm) return (false, $"cannot be built: {pm.Label} {pm.Problem}");
        if (!d.StrengthOk || d.FailureLoadKg < d.AppliedLoadKg * _as.SafetyFactor - 1e-6) return (false, "overloaded or too slender");
        if (!d.DeflectionOk) return (false, "deflects too much");
        if (_os.RespectSheets && t.Profiles.Values.Any(p => Profielen.Zoek(p)?.Project == true)
            && !Nesting.Nest(Nesting.Pieces(t, Optimizer.Steel, Naming.MemberLabels(t), _os.Sheets, _as.Connections), _os.Sheets).Fits)
            return (false, "does not fit on the sheets");
        return (true, "");
    }

    void Kaarten(string titel)
    {
        _kaarten.Children.Clear();
        _kaarten.Children.Add(new TextBlock { Text = titel, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 6) });
        var d = _d;
        if (d is null || !d.AllProfiles)
        {
            _kaarten.Children.Add(Stijl.Kaart(Stijl.Zacht(d is null && _model.Members.Count == 0
                ? Lang.T("No starting truss for this project yet: Generate designs builds the trusses (if none fits, the message there says why).")
                : d is null ? "This truss cannot be analysed (mechanism)." :
                "No profiles yet: run a test with one profile, compare all profiles, or optimize per member.")));
            return;
        }
        var (ok, waarom) = Oordeel(_model, d);
        var g = new UniformGrid { Columns = 3 };
        g.Children.Add(Kaart("Verdict", ok ? "PASS" : "FAIL", ok ? $"holds {d.AppliedLoadKg:0} kg × SF {_as.SafetyFactor:0.##}, buildable" : waarom, ok ? Stijl.Goed : Stijl.Fout));
        g.Children.Add(Kaart("Structure mass", d.TotalMass < 10 ? $"{d.TotalMass * 1000:0} g" : $"{d.TotalMass:0.0} kg", $"joints {d.ConnectionMass * 1000:0} g", Kleuren.Tekst));
        g.Children.Add(Kaart("Efficiency", $"{d.Efficiency:0}×", "failure load / own weight", Stijl.Accent));
        g.Children.Add(Kaart("Fails at", double.IsInfinity(d.FailureLoadKg) ? "-" : $"{d.FailureLoadKg:0} kg", d.FirstToFail is null ? "" : $"{d.FirstToFail.Label}: {Tr.Governing(d.FirstToFail.Governing)}", Kleuren.Tekst));
        g.Children.Add(Kaart("Highest utilisation", $"{d.MaxUtil * 100:0} %", d.Critical?.Label ?? "", d.MaxUtil > 1 ? Stijl.Fout : d.MaxUtil > 0.85 ? Stijl.Let : Stijl.Goed));
        g.Children.Add(Kaart("Deflection", $"{d.LoadPointDeflectionMm:0.00} mm", $"limit {_as.MaxDeflectionMm:0} mm", d.DeflectionOk ? Stijl.Goed : Stijl.Fout));
        _kaarten.Children.Add(g);
        _kaarten.Children.Add(PlaatRegel());
    }

    static UIElement Kaart(string titel, string waarde, string sub, Brush kleur)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = titel, Foreground = Stijl.TekstZacht, FontSize = 11 });
        sp.Children.Add(new TextBlock { Text = waarde, Foreground = kleur, FontSize = 18, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = sub, Foreground = Stijl.TekstZacht, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis });
        var b = Stijl.Kaart(sp);
        b.Margin = new Thickness(0, 0, 6, 6);
        return b;
    }

    SimRij RijVan(int nr, string ontwerp, Truss t, DesignResult d, string? profiel = null, string? metaal = null)
    {
        bool ok = Oordeel(t, d).ok;
        var mats = d.Members.Where(m => m.Material is not null).Select(m => m.Material!.IsAlu).Distinct().ToList();
        return new SimRij(nr.ToString(), ontwerp,
            profiel ?? $"{d.Members.Where(m => m.Profile is not null).Select(m => m.Profile!.Naam).Distinct().Count()} profiles",
            metaal ?? (mats.Count == 2 ? "mixed" : mats.FirstOrDefault() ? "Alu" : "Steel"),
            $"{d.TotalMass * 1000:0} g", double.IsInfinity(d.FailureLoadKg) ? "-" : $"{d.FailureLoadKg:0} kg", $"{d.Efficiency:0}×",
            $"{d.MaxUtil * 100:0}%", $"{d.LoadPointDeflectionMm:0.0} mm", ok ? "PASS" : "FAIL", ok ? Stijl.Goed : Stijl.Fout) { Model = t.Clone() };
    }

    void TestUniform()
    {
        if (!LeesInstellingen()) return;
        try
        {
            string v = Vormen[Math.Max(0, _vorm.SelectedIndex)];
            double h = InvoerVenster.Getal(_h.Text), b = InvoerVenster.Getal(_b.Text), t = InvoerVenster.Getal(_t.Text);
            if (h <= 2 * t || t <= 0) throw new FormatException();
            var p = Profielen.Maak(v, h, v is "hoek" or "2L" or "strip" ? h : b, t, _metaal.SelectedIndex == 1 ? Optimizer.Aluminium : Optimizer.Steel);
            var m = _model.Clone();
            m.Profiles.Clear();
            foreach (var x in m.Members) m.Profiles[x] = p.Naam;
            Toon(m, $"{_project.SelectedItem}: {Tr.Profile(p.Naam)} for every member");
            if (_d is not null && _d.AllProfiles)
            {
                var rijen = (_lijst.ItemsSource as IEnumerable<SimRij>)?.ToList() ?? new List<SimRij>();
                rijen.Insert(0, RijVan(rijen.Count + 1, "Uniform test", m, _d, Tr.ProfileShort(p), _metaal.SelectedIndex == 1 ? "Alu" : "Steel"));
                _lijst.ItemsSource = rijen;
            }
        }
        catch (FormatException) { Dlg.Show(this, "Enter valid sizes: h larger than 2 × t.", Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    async void Vergelijk()
    {
        if (!LeesInstellingen()) return;
        var basis = _model.Clone();
        basis.Profiles.Clear();
        var a = _as.Clone();
        var o = _os.Clone();
        Bezig(true, "Comparing profiles ...");
        var rijen = await Task.Run(() =>
        {
            var uit = new List<(string vorm, bool alu, Truss t, DesignResult d, Profiel p)>();
            foreach (var v in Vormen)
                foreach (bool alu in new[] { false, true })
                {
                    var oo = o.Clone();
                    oo.Shapes = new HashSet<string> { v };
                    oo.UseSteel = !alu;
                    oo.UseAluminium = alu;
                    foreach (var c in Optimizer.Candidates(oo))
                    {
                        var t = basis.Clone();
                        foreach (var m in t.Members) t.Profiles[m] = c.Profile.Naam;
                        DesignResult d;
                        try { d = DesignCheck.Run(t, Optimizer.Steel, a, sheets: o.Sheets); } catch (InvalidOperationException) { break; }
                        if (d.StrengthOk && d.DeflectionOk) { uit.Add((v, alu, t, d, c.Profile)); break; }
                    }
                }
            return uit.OrderBy(x => x.d.TotalMass).ToList();
        });
        Bezig(false, rijen.Count == 0 ? "No uniform profile is strong enough in the allowed size range." : $"{rijen.Count} shape/metal combinations hold the load; lightest first.");
        _lijst.ItemsSource = rijen.Select((x, i) => RijVan(i + 1, Tr.ShapeLong(x.vorm), x.t, x.d, Tr.ProfileShort(x.p), x.alu ? "Alu" : "Steel")).ToList();
        if (rijen.Count > 0) Toon(rijen[0].t.Clone(), $"Lightest uniform profile: {Tr.Profile(rijen[0].p.Naam)}");
    }

    async void Optimaliseer()
    {
        if (!LeesInstellingen()) return;
        var basis = _model.Clone();
        var a = _as.Clone();
        var o = _os.Clone();
        Bezig(true, "Optimizing ...");
        OptimizerResult r;
        try { r = await Task.Run(() => Optimizer.Run(basis, Optimizer.Steel, a, o)); }
        catch (InvalidOperationException ex) { Bezig(false, ex.Message); return; }
        Bezig(false, string.Join(" ", r.Log));
        Toon(r.Model, $"{_project.SelectedItem}: optimized per member");
        if (_d is not null && _d.AllProfiles)
        {
            var rijen = (_lijst.ItemsSource as IEnumerable<SimRij>)?.ToList() ?? new List<SimRij>();
            rijen.Insert(0, RijVan(rijen.Count + 1, "Optimized per member", r.Model, _d));
            _lijst.ItemsSource = rijen;
        }
    }

    async void Zoek()
    {
        if (!LeesInstellingen()) return;
        string naam = _project.SelectedItem as string ?? "KUBO";
        if (GenEisen(naam, out var waarom) is not Requirements e) { Dlg.Show(this, waarom ?? "", Title, MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (e.Eigen) { Dlg.Show(this, Lang.T("For your own project, use Generate designs: it searches the load paths around your obstacles."), Title, MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var a = _as.Clone();
        var o = _os.Clone();
        _stop = new CancellationTokenSource();
        var ct = _stop.Token;
        Bezig(true, "Searching layouts ...");
        var voortgang = new Progress<string>(s => _voortgang.Text = s);
        List<OptimizerResult> res;
        try { res = await Task.Run(() => Optimizer.SearchLayouts(e, Optimizer.Steel, a, o, 1, 12, ct, voortgang), ct); }
        catch (OperationCanceledException) { Bezig(false, "Search stopped."); return; }
        Bezig(false, res.Count == 0 ? "No valid layout found." : $"{res.Count} lightest layouts; the best is shown. Click a row to compare.");
        var rijen = new List<SimRij>();
        int i = 1;
        foreach (var r in res)
        {
            r.Model.RenameNodes(Naming.LogicalNodeNames(r.Model));
            var d = DesignCheck.Run(r.Model, Optimizer.Steel, _as, sheets: _os.Sheets);
            rijen.Add(RijVan(i++, r.Model.Title.Split(':').Last().Trim(), r.Model, d));
        }
        _lijst.ItemsSource = rijen;
        if (res.Count > 0) Toon(res[0].Model.Clone(), "Lightest layout: " + res[0].Model.Title);
    }
}
