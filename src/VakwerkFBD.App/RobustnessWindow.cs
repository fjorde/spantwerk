using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>Robustness check (Monte Carlo): the design 'built' many times with realistic deviations; histogram of the failure loads,
/// 5 % lower bound, chance of not carrying the test load, and the weak spots.</summary>
public class RobustnessWindow : Window
{
    /// <summary>Scatter settings, shared by the main window and the lab for this session.</summary>
    public static RobustSettings Instellingen { get; } = new();

    readonly Truss _t;
    readonly Materiaal _mat;
    readonly AnalysisSettings _as;
    readonly SheetSettings _sheets;
    readonly UniformGrid _kaarten = new() { Columns = 3 };
    readonly Canvas _hist = new() { Height = 260, Background = Kleuren.B("#f7f9fc"), ClipToBounds = true };
    readonly StackPanel _zwak = new();
    readonly TextBlock _status = new() { Foreground = Stijl.TekstZacht, TextWrapping = TextWrapping.Wrap };
    RobustResult? _r;

    public RobustnessWindow(Window owner, Truss t, Materiaal mat, AnalysisSettings a, SheetSettings sheets)
    {
        Owner = owner;
        _t = t.Clone();
        _mat = mat;
        _as = a.Clone();
        _sheets = sheets.Clone();
        Title = "Robustness check";
        Width = 1100;
        Height = 760;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        Icon = AppInfo.Icoon;
        Stijl.Toepassen(this);

        var root = new DockPanel { Margin = new Thickness(14) };
        var kop = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        kop.Children.Add(new TextBlock { Text = "Robustness check — " + t.Title, FontSize = 17, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        kop.Children.Add(Stijl.Zacht("The calculation assumes exact material, thickness, straight strips and perfect joints. Here the design is 'built' many times " +
                                     "with realistic random deviations: strength and stiffness per sheet, sheet thickness tolerance, crooked strips, joints where the " +
                                     "force enters a little off-centre or the bolts are not tight, nodes a few mm off, and the load a little beside its place or pulling askew (Loads & safety). Each copy gets its own failure load."));
        var knoppen = new StackPanel { Orientation = Orientation.Horizontal };
        knoppen.Children.Add(Stijl.Knop(Stijl.IOplossen, "Run again", "New check with the current settings", Start, groot: false, accent: true));
        knoppen.Children.Add(Stijl.Knop(Stijl.IInstel, "Scatter settings...", "How much the material, thickness, strips, joints and nodes deviate", Instellen, groot: false));
        kop.Children.Add(knoppen);
        kop.Children.Add(_status);
        DockPanel.SetDock(kop, Dock.Top);
        root.Children.Add(kop);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var links = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        links.Children.Add(_kaarten);
        links.Children.Add(Stijl.Sectie("Failure load of the built copies"));
        links.Children.Add(new Border { Child = _hist, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6) });
        links.Children.Add(Stijl.Zacht("Bars: number of copies per failure load. Lines: red = test load, orange = test load × safety factor, " +
                                       "blue dashed = calculated (nominal), green = 5 % lower bound (19 of 20 copies carry at least this)."));
        grid.Children.Add(links);
        var rechts = new StackPanel();
        rechts.Children.Add(Stijl.Sectie("Where it fails first"));
        rechts.Children.Add(_zwak);
        var sv = new ScrollViewer { Content = rechts, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetColumn(sv, 1);
        grid.Children.Add(sv);
        root.Children.Add(grid);
        Content = root;
        _hist.SizeChanged += (_, _) => Teken();
        Loaded += (_, _) => Start();
    }

    async void Start()
    {
        var r = Instellingen.Clone();
        _status.Text = $"Building {r.Samples} copies ...";
        Cursor = System.Windows.Input.Cursors.AppStarting;
        var t = _t;
        var voortgang = new Progress<int>(k => _status.Text = $"Building copies: {k} / {r.Samples}");
        try { _r = await Task.Run(() => Robustness.Run(t, _mat, _as, _sheets, r, default, voortgang)); }
        catch (InvalidOperationException ex) { _status.Text = ex.Message; Cursor = null; return; }
        Cursor = null;
        if (_r.FailureKg.Count == 0) { _status.Text = "Every member needs a profile first (Optimize, F6)."; return; }
        _status.Text = $"{_r.FailureKg.Count} copies built.";
        Vul();
        Teken();
    }

    void Instellen()
    {
        var r = Instellingen;
        string G(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        var v = InvoerVenster.Vraag(this, "Scatter settings", new[]
        {
            new Veld("sm", "Real strength / assumed minimum (mean)", G(r.StrengthMean)),
            new Veld("sc", "Strength scatter per sheet (CoV)", G(r.StrengthCov)),
            new Veld("ec", "Stiffness scatter (CoV)", G(r.StiffnessCov)),
            new Veld("tt", "Sheet thickness tolerance [mm]", G(r.ThicknessTolerance)),
            new Veld("cr", "Crooked strips: imperfection factor up to", G(r.Crookedness)),
            new Veld("je", "Joint: force off-centre up to [mm]", G(r.JointEccentricity)),
            new Veld("jq", "Joint: bolt group at least this strong (0-1)", G(r.JointQuality)),
            new Veld("nt", "Node position error [mm] (standard deviation)", G(r.NodeTolerance)),
            new Veld("n", "Number of copies", r.Samples.ToString(CultureInfo.InvariantCulture)),
        }, "Defaults are realistic for a student-built sheet-metal truss. A tensile test of the real sheet gives the strength; careful drilling and " +
           "tight bolts reduce the joint values.");
        if (v is null) return;
        try
        {
            r.StrengthMean = InvoerVenster.Getal(v["sm"]); r.StrengthCov = InvoerVenster.Getal(v["sc"]); r.StiffnessCov = InvoerVenster.Getal(v["ec"]);
            r.ThicknessTolerance = InvoerVenster.Getal(v["tt"]); r.Crookedness = Math.Max(1, InvoerVenster.Getal(v["cr"]));
            r.JointEccentricity = Math.Max(0, InvoerVenster.Getal(v["je"])); r.JointQuality = Math.Clamp(InvoerVenster.Getal(v["jq"]), 0.1, 1);
            r.NodeTolerance = Math.Max(0, InvoerVenster.Getal(v["nt"])); r.Samples = Math.Clamp((int)InvoerVenster.Getal(v["n"]), 20, 5000);
        }
        catch (FormatException) { Dlg.Show(this, "Enter valid numbers.", "Scatter settings", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        Start();
    }

    static UIElement Kaart(string titel, string waarde, string sub, Brush kleur)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = titel, Foreground = Stijl.TekstZacht, FontSize = 11 });
        sp.Children.Add(new TextBlock { Text = waarde, Foreground = kleur, FontSize = 18, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = sub, Foreground = Stijl.TekstZacht, FontSize = 10.5, TextWrapping = TextWrapping.Wrap });
        var b = Stijl.Kaart(sp);
        b.Margin = new Thickness(0, 0, 6, 6);
        return b;
    }

    void Vul()
    {
        var r = _r!;
        double veilig = r.AppliedKg * r.SafetyFactor;
        _kaarten.Children.Clear();
        _kaarten.Children.Add(Kaart("Calculated (nominal)", $"{r.NominalKg:0} kg", "perfect material and joints", Kleuren.Tekst));
        _kaarten.Children.Add(Kaart("5 % lower bound", $"{r.P5:0} kg", "19 of 20 built copies carry at least this", r.P5 >= veilig ? Stijl.Goed : r.P5 >= r.AppliedKg ? Stijl.Let : Stijl.Fout));
        _kaarten.Children.Add(Kaart("Median / 95 %", $"{r.P50:0} / {r.P95:0} kg", $"{(r.P50 / Math.Max(r.NominalKg, 1e-9) - 1) * 100:+0;-0} % against the calculation", Kleuren.Tekst));
        _kaarten.Children.Add(Kaart("Robust score", $"{r.RobustScore:0}×", "5 % lower bound / own weight", Stijl.Accent));
        _kaarten.Children.Add(Kaart("Booklet score (nominal)", $"{(r.Mass > 0 ? r.NominalKg / r.Mass : 0):0}×", $"own weight {r.Mass * 1000:0} g", Kleuren.Tekst));
        _kaarten.Children.Add(Kaart("Chance below the test load", $"{r.ChanceBelowLoad * 100:0.#} %", $"{r.AppliedKg:0} kg; below × SF {r.FailureKg.Count(x => x < veilig) * 100.0 / r.FailureKg.Count:0.#} %",
                                    r.ChanceBelowLoad > 0.01 ? Stijl.Fout : Stijl.Goed));
        _zwak.Children.Clear();
        foreach (var kv in r.WeakSpots.Take(10))
        {
            var rij = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var naam = new TextBlock { Text = kv.Key, Width = 56, FontWeight = FontWeights.SemiBold };
            rij.Children.Add(naam);
            var balk = new Border { Height = 12, Width = Math.Max(2, 180 * kv.Value), Background = Kleuren.B(Kleuren.Sample(Kleuren.UtilScale, 0.6 + 0.6 * kv.Value)), CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            rij.Children.Add(balk);
            rij.Children.Add(new TextBlock { Text = $"{kv.Value * 100:0} %  ·  {Tr.Governing(r.WeakModes.TryGetValue(kv.Key, out var m) ? m : "")}", Foreground = Stijl.TekstZacht });
            _zwak.Children.Add(rij);
        }
        if (r.WeakSpots.Count > 0)
        {
            var eerste = r.WeakSpots.First();
            _zwak.Children.Add(Stijl.Zacht($"{eerste.Key} fails first in {eerste.Value * 100:0} % of the copies: making this member a size bigger, or building its joints " +
                                           "extra carefully (holes on the centre line, tight bolts), raises the lower bound the most."));
        }
    }

    void Teken()
    {
        _hist.Children.Clear();
        if (_r is null || _r.FailureKg.Count == 0) return;
        double W = _hist.ActualWidth, H = _hist.ActualHeight;
        if (W < 50) return;
        var r = _r;
        double veilig = r.AppliedKg * r.SafetyFactor;
        double lo = Math.Min(r.FailureKg.Min(), r.AppliedKg) * 0.9, hi = Math.Max(r.FailureKg.Max(), Math.Max(r.NominalKg, veilig)) * 1.05;
        int bakken = 30;
        var tel = new int[bakken];
        foreach (var x in r.FailureKg) tel[Math.Clamp((int)((x - lo) / (hi - lo) * bakken), 0, bakken - 1)]++;
        int max = Math.Max(1, tel.Max());
        double X(double kg) => 10 + (W - 20) * (kg - lo) / (hi - lo);
        double bw = (W - 20) / bakken;
        for (int i = 0; i < bakken; i++)
        {
            double h = (H - 40) * tel[i] / max;
            var rect = new Rectangle { Width = Math.Max(1, bw - 2), Height = h, Fill = Kleuren.B("#8aa4c8"), RadiusX = 2, RadiusY = 2 };
            Canvas.SetLeft(rect, 10 + i * bw + 1);
            Canvas.SetTop(rect, H - 22 - h);
            _hist.Children.Add(rect);
        }
        void Lijn(double kg, Brush kleur, string tekst, bool streep = false, double y = 4)
        {
            var l = new Line { X1 = X(kg), X2 = X(kg), Y1 = 0, Y2 = H - 22, Stroke = kleur, StrokeThickness = 2 };
            if (streep) l.StrokeDashArray = new DoubleCollection { 4, 3 };
            _hist.Children.Add(l);
            var tb = new TextBlock { Text = tekst, FontSize = 10.5, Foreground = kleur, Background = Kleuren.B("#ffffff", 0.85) };
            Canvas.SetLeft(tb, Math.Min(X(kg) + 3, W - 90));
            Canvas.SetTop(tb, y);
            _hist.Children.Add(tb);
        }
        Lijn(r.AppliedKg, Stijl.Fout, $"test load {r.AppliedKg:0} kg");
        Lijn(veilig, Stijl.Let, $"× SF {veilig:0} kg", y: 20);
        Lijn(r.P5, Stijl.Goed, $"5 % {r.P5:0} kg", y: 36);
        Lijn(r.NominalKg, Stijl.Accent, $"calculated {r.NominalKg:0} kg", true, 52);
        for (int k = 0; k <= 4; k++)
        {
            double kg = lo + (hi - lo) * k / 4;
            var tb = new TextBlock { Text = $"{kg:0} kg", FontSize = 10, Foreground = Stijl.TekstZacht };
            Canvas.SetLeft(tb, Math.Min(X(kg) - 12, W - 40));
            Canvas.SetTop(tb, H - 18);
            _hist.Children.Add(tb);
        }
    }
}
