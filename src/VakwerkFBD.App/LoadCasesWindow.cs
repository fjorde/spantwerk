using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>Load cases and combinations (EN 1990): snow, wind, crop, maintenance, permanent and own loads as a distributed load
/// on the top or bottom chord; partial factors γG / γQ and ψ0; every combination checked, per member the governing one.</summary>
public sealed class LoadCasesWindow : Window
{
    public sealed class CaseRow
    {
        public string Naam { get; set; } = "";
        public int Soort { get; set; } = (int)LoadKind.Snow;
        public int Verdeling { get; set; } = (int)Distribution.TopVertical;
        public double Q { get; set; }
        /// <summary>Nodal loads as text (LoadCase.NodalText).</summary>
        public string Knopen { get; set; } = "";
    }
    public sealed record ComboRow(string Naam, string Soort, string Benutting, string Staaf, string Doorbuiging, string Oordeel, Brush Kleur, Combination Combinatie, DesignResult Resultaat);
    public sealed record StaafRow(string Staaf, string Benutting, string Combinatie, string Maatgevend, string Trek, string Druk, Brush Kleur);

    readonly Truss _t;
    readonly Materiaal _mat;
    readonly AnalysisSettings _as;
    readonly SheetSettings _sheets;
    readonly Action<LoadSet?> _opslaan;
    readonly Action<DesignResult, string> _toon;
    readonly ObservableCollection<CaseRow> _rijen = new();
    readonly TextBox _gG = new(), _gGf = new(), _gQ = new(), _pCrop = new(), _pSnow = new(), _pWind = new(), _pMaint = new(), _pUser = new();
    readonly TextBox _opp = new() { Text = "0.5" }, _breedte = new() { Text = "0.25" };
    readonly TextBlock _qUit = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    readonly Dictionary<LoadKind, double> _psi2;
    readonly ComboBox _wat = new() { Width = 90 }, _factoren = new() { MinWidth = 240 };
    readonly TextBox _jaren = new() { Text = "50" };
    readonly CheckBox _actief = new() { Content = Lang.T("Check all combinations (Solve and Optimize)"), Margin = new Thickness(0, 6, 0, 6) };
    readonly ListView _combos = new() { BorderThickness = new Thickness(0) };
    readonly ListView _staven = new() { BorderThickness = new Thickness(0) };
    readonly TextBlock _samenvatting = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6), FontWeight = FontWeights.SemiBold };

    static readonly string[] Soorten = { "Permanent", "Crop", "Snow", "Wind", "Maintenance", "User", "Seismic" };
    static readonly string[] Verdelingen = { "Only nodal loads", "Top chord, vertical (per m horiz.)", "Top chord, perpendicular (− = suction)", "Bottom chord, vertical (per m horiz.)", "Moving load, bottom chord (q in kN)", "Moving load, top chord (q in kN)" };

    public LoadCasesWindow(Window owner, Truss t, Materiaal mat, AnalysisSettings a, SheetSettings sheets, Action<LoadSet?> opslaan, Action<DesignResult, string> toon)
    {
        Owner = owner;
        _t = t; _mat = mat; _as = a; _sheets = sheets; _opslaan = opslaan; _toon = toon;
        Title = Lang.T("Load cases and combinations");
        Width = 1400;
        Height = 820;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        Icon = AppInfo.Icoon;
        Stijl.Toepassen(this);

        var set = LoadSet.Of(t) ?? new LoadSet { Active = true };
        foreach (var c in set.Cases) _rijen.Add(new CaseRow { Naam = c.Name, Soort = (int)c.Kind, Verdeling = (int)c.Distribution, Q = c.Q, Knopen = c.NodalText(t.Dim) });
        _psi2 = set.Psi2;
        _gG.Text = G(set.GammaG); _gGf.Text = G(set.GammaGFavourable); _gQ.Text = G(set.GammaQ);
        double Psi(LoadKind k) => set.Psi0.TryGetValue(k, out var v) ? v : 0.7;
        _pCrop.Text = G(Psi(LoadKind.Crop)); _pSnow.Text = G(Psi(LoadKind.Snow)); _pWind.Text = G(Psi(LoadKind.Wind));
        _pMaint.Text = G(Psi(LoadKind.Maintenance)); _pUser.Text = G(Psi(LoadKind.User));
        _actief.IsChecked = set.Active;

        // ---------------- left: cases and factors
        var links = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
        links.Children.Add(new TextBlock { Text = Lang.T("Load cases and combinations"), FontSize = 18, FontWeight = FontWeights.SemiBold });
        links.Children.Add(Stijl.Zacht(Lang.T("The test load of the project stays the booklet check (× safety factor). Add snow, wind, crop and other loads here: Spantwerk makes the combinations of EN 1990 and checks every member for the governing one.")));
        links.Children.Add(Stijl.Sectie(Lang.T("Load cases")));
        var dg = new DataGrid
        {
            ItemsSource = _rijen, AutoGenerateColumns = false, CanUserAddRows = true, CanUserDeleteRows = true, HeadersVisibility = DataGridHeadersVisibility.Column,
            MinHeight = 120, MaxHeight = 260, RowHeaderWidth = 0, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, HorizontalGridLinesBrush = Stijl.Rand,
            BorderBrush = Stijl.Rand, Background = Stijl.Paneel,
        };
        dg.Columns.Add(new DataGridTextColumn { Header = Lang.T("Name"), Binding = new Binding("Naam"), Width = new DataGridLength(1.0, DataGridLengthUnitType.Star) });
        dg.Columns.Add(Keuze(Lang.T("Kind"), "Soort", Soorten, 0.8));
        dg.Columns.Add(Keuze(Lang.T("Applied to"), "Verdeling", Verdelingen, 2.3));
        dg.Columns.Add(new DataGridTextColumn { Header = "q [kN/m]", Binding = new Binding("Q") { ConverterCulture = CultureInfo.InvariantCulture }, Width = new DataGridLength(0.7, DataGridLengthUnitType.Star) });
        dg.Columns.Add(new DataGridTextColumn { Header = Lang.T("Nodal loads [kN]"), Binding = new Binding("Knopen"), Width = new DataGridLength(1.9, DataGridLengthUnitType.Star) });
        links.Children.Add(dg);
        links.Children.Add(Stijl.Zacht(Lang.T(t.Dim == 3
            ? "Nodal loads: node: x; y; z in kN, with a slash between nodes, for example T3: 0; 0; -0.5 / T4: 0; 0; -0.5. One number is a load straight down: T3: 0.5."
            : "Nodal loads: node: x; y in kN, with a slash between nodes, for example T3: 0; -0.5 / T4: 0; -0.5. One number is a load straight down: T3: 0.5.")));
        links.Children.Add(Stijl.Zacht(Lang.T("q is a line load along the chord of this truss: snow s or wind w [kN/m²] × the spacing between trusses [m]; crop kg/m × 0.00981. Cases of the same kind are alternatives (wind from the left or from the right).")));
        links.Children.Add(Stijl.Zacht(Lang.T("A moving load (trolley) is a point load q [kN] put on every chord node in turn; the check keeps the worst position. Seismic: q is the horizontal acceleration a/g; it pushes sideways on the permanent weight, the self-weight and 0.8 × the crop, in both directions (accidental combination G + AEd + ψ2·Q).")));
        var reken = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
        reken.Children.Add(Mini(Lang.T("load [kN/m²]"), _opp));
        reken.Children.Add(Mini(Lang.T("× spacing [m]"), _breedte));
        foreach (var s in new[] { "snow", "wind", "other" }) _wat.Items.Add(Lang.T(s));
        _wat.SelectedIndex = 0;
        _wat.SelectionChanged += (_, _) => RekenQ();
        _jaren.TextChanged += (_, _) => RekenQ();
        reken.Children.Add(_wat);
        reken.Children.Add(new TextBlock { Width = 10 });
        reken.Children.Add(Mini(Lang.T("return period [years]"), _jaren));
        reken.Children.Add(_qUit);
        _opp.TextChanged += (_, _) => RekenQ();
        _breedte.TextChanged += (_, _) => RekenQ();
        RekenQ();
        links.Children.Add(reken);
        var voorbeeld = Stijl.Knop(Stijl.INieuw, Lang.T("Add example: snow + wind"), Lang.T("Snow 0.5 kN/m² and wind pressure and suction 0.4 kN/m² on trusses 250 mm apart"), () =>
        {
            _rijen.Add(new CaseRow { Naam = Lang.T("snow"), Soort = (int)LoadKind.Snow, Verdeling = (int)Distribution.TopVertical, Q = 0.125 });
            _rijen.Add(new CaseRow { Naam = Lang.T("wind pressure"), Soort = (int)LoadKind.Wind, Verdeling = (int)Distribution.TopNormal, Q = 0.1 });
            _rijen.Add(new CaseRow { Naam = Lang.T("wind suction"), Soort = (int)LoadKind.Wind, Verdeling = (int)Distribution.TopNormal, Q = -0.1 });
        }, groot: false);
        voorbeeld.HorizontalAlignment = HorizontalAlignment.Left;
        if (voorbeeld.Content is Panel { Children: [_, TextBlock vt] }) vt.MaxWidth = 400;       // on one line
        links.Children.Add(voorbeeld);

        links.Children.Add(Stijl.Sectie(Lang.T("Partial factors (EN 1990, eq. 6.10)")));
        foreach (var p in LoadSet.FactorPresets) _factoren.Items.Add(Lang.T(p.Name));
        _factoren.HorizontalAlignment = HorizontalAlignment.Left;
        _factoren.Margin = new Thickness(0, 0, 0, 4);
        _factoren.SelectedIndex = Array.FindIndex(LoadSet.FactorPresets, p => p.G == set.GammaG && p.GFav == set.GammaGFavourable && p.Q == set.GammaQ);
        _factoren.SelectionChanged += (_, _) =>
        {
            if (_factoren.SelectedIndex < 0) return;
            var p = LoadSet.FactorPresets[_factoren.SelectedIndex];
            (_gG.Text, _gGf.Text, _gQ.Text) = (G(p.G), G(p.GFav), G(p.Q));
        };
        links.Children.Add(_factoren);
        // other factors than the preset: the list no longer names it
        foreach (var tb in new[] { _gG, _gGf, _gQ })
            tb.TextChanged += (_, _) => _factoren.SelectedIndex = Array.FindIndex(LoadSet.FactorPresets, p => (G(p.G), G(p.GFav), G(p.Q)) == (_gG.Text.Trim().Replace(',', '.'), _gGf.Text.Trim().Replace(',', '.'), _gQ.Text.Trim().Replace(',', '.')));
        links.Children.Add(Rij("γG " + Lang.T("permanent, unfavourable"), _gG));
        links.Children.Add(Rij("γG " + Lang.T("permanent, favourable"), _gGf));
        links.Children.Add(Rij("γQ " + Lang.T("variable"), _gQ));
        links.Children.Add(Rij("ψ0 " + Lang.T("crop"), _pCrop));
        links.Children.Add(Rij("ψ0 " + Lang.T("snow"), _pSnow));
        links.Children.Add(Rij("ψ0 " + Lang.T("wind"), _pWind));
        links.Children.Add(Rij("ψ0 " + Lang.T("maintenance"), _pMaint));
        links.Children.Add(Rij("ψ0 " + Lang.T("own loads"), _pUser));
        links.Children.Add(Stijl.Zacht(Lang.T("ψ0: defaults of EN 1990 (table A1.1). EN 13031-1:2019 has no partial factors of its own: it refers to EN 1990 and the national annex. The greenhouse preset is consequence class CC1 in the Netherlands; check it against the national annex before you use it for a real building.")));
        links.Children.Add(_actief);
        var knoppen = new WrapPanel();
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Check all combinations"), Bereken, true, 170));
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Save"), () => { if (Lees() is var (s, ok) && ok) { _opslaan(s); Close(); } }, false, 96));
        links.Children.Add(knoppen);

        // ---------------- right: results
        var rechts = new DockPanel { Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(_samenvatting, Dock.Top);
        rechts.Children.Add(_samenvatting);
        var cv = new GridView();
        foreach (var (kop, veld, w) in new[] { (Lang.T("Combination"), "Naam", 268.0), (Lang.T("Type"), "Soort", 44.0), (Lang.T("Util."), "Benutting", 54.0), (Lang.T("Member"), "Staaf", 54.0), (Lang.T("Defl."), "Doorbuiging", 64.0) })
            cv.Columns.Add(new GridViewColumn { Header = kop, DisplayMemberBinding = new Binding(veld), Width = w });
        cv.Columns.Add(new GridViewColumn { Header = Lang.T("Verdict"), Width = 150, CellTemplate = Kleurcel("Oordeel") });
        _combos.View = cv;
        _combos.SelectionChanged += (_, _) => { if (_combos.SelectedItem is ComboRow r) _toon(r.Resultaat, r.Naam); };
        var sv = new GridView();
        foreach (var (kop, veld, w) in new[] { (Lang.T("Member"), "Staaf", 54.0), (Lang.T("Util."), "Benutting", 54.0), (Lang.T("Governing combination"), "Combinatie", 240.0), (Lang.T("Check"), "Maatgevend", 190.0), ("N+ [kN]", "Trek", 56.0), ("N− [kN]", "Druk", 56.0) })
            sv.Columns.Add(new GridViewColumn { Header = kop, DisplayMemberBinding = new Binding(veld), Width = w });
        _staven.View = sv;
        var resultaat = new Grid();
        resultaat.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        resultaat.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        resultaat.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        resultaat.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.3, GridUnitType.Star) });
        var k1 = new TextBlock { Text = Lang.T("Combinations (click one to show it in the drawing)"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 4, 2, 4) };
        var b1 = new Border { Child = _combos, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) };
        var k2 = new TextBlock { Text = Lang.T("Members: governing combination (envelope)"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 8, 2, 4) };
        var b2 = new Border { Child = _staven, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) };
        Grid.SetRow(b1, 1); Grid.SetRow(k2, 2); Grid.SetRow(b2, 3);
        resultaat.Children.Add(k1); resultaat.Children.Add(b1); resultaat.Children.Add(k2); resultaat.Children.Add(b2);
        rechts.Children.Add(resultaat);

        var grid = new Grid { Margin = new Thickness(8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(680) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new Border
        {
            Child = new ScrollViewer { Content = links, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        });
        Grid.SetColumn(rechts, 1);
        grid.Children.Add(rechts);
        Content = grid;
        _samenvatting.Text = Lang.T("Add load cases and click Check all combinations.");
    }

    static string G(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    void RekenQ()
    {
        try
        {
            double jaar = InvoerVenster.Getal(_jaren.Text);
            double f = jaar < 2 ? throw new FormatException() : _wat.SelectedIndex switch { 0 => LoadSet.SnowReturn(jaar), 1 => LoadSet.WindReturn(jaar), _ => 1 };
            _qUit.Text = $"= q {InvoerVenster.Getal(_opp.Text) * InvoerVenster.Getal(_breedte.Text) * f:0.###} kN/m" + (Math.Abs(f - 1) > 1e-6 ? $"  (× {f:0.00})" : "");
        }
        catch (FormatException) { _qUit.Text = ""; }
    }

    static DataGridComboBoxColumn Keuze(string kop, string veld, string[] items, double breedte) => new()
    {
        Header = kop, ItemsSource = items.Select((s, i) => new KeyValuePair<int, string>(i, Lang.T(s))).ToList(),
        SelectedValuePath = "Key", DisplayMemberPath = "Value", SelectedValueBinding = new Binding(veld),
        Width = new DataGridLength(breedte, DataGridLengthUnitType.Star),
    };

    static DataTemplate Kleurcel(string veld)
    {
        var f = new FrameworkElementFactory(typeof(TextBlock));
        f.SetBinding(TextBlock.TextProperty, new Binding(veld));
        f.SetBinding(TextBlock.ForegroundProperty, new Binding("Kleur"));
        f.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        return new DataTemplate { VisualTree = f };
    }

    static UIElement Rij(string label, TextBox tb)
    {
        var dp = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
        dp.Children.Add(new TextBlock { Text = label, Width = 240, VerticalAlignment = VerticalAlignment.Center });
        tb.Width = 80;
        tb.HorizontalAlignment = HorizontalAlignment.Left;
        dp.Children.Add(tb);
        return dp;
    }

    static UIElement Mini(string label, TextBox tb)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0) };
        sp.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
        tb.Width = 60;
        sp.Children.Add(tb);
        return sp;
    }

    /// <summary>The load set as entered, or (null, false) with a message.</summary>
    (LoadSet? set, bool ok) Lees()
    {
        try
        {
            var s = new LoadSet
            {
                Active = _actief.IsChecked == true,
                Psi2 = _psi2,
                GammaG = InvoerVenster.Getal(_gG.Text), GammaGFavourable = InvoerVenster.Getal(_gGf.Text), GammaQ = InvoerVenster.Getal(_gQ.Text),
                Psi0 = new()
                {
                    [LoadKind.Crop] = InvoerVenster.Getal(_pCrop.Text), [LoadKind.Snow] = InvoerVenster.Getal(_pSnow.Text), [LoadKind.Wind] = InvoerVenster.Getal(_pWind.Text),
                    [LoadKind.Maintenance] = InvoerVenster.Getal(_pMaint.Text), [LoadKind.User] = InvoerVenster.Getal(_pUser.Text),
                },
            };
            int i = 1;
            foreach (var r in _rijen)
            {
                string naam = string.IsNullOrWhiteSpace(r.Naam) ? $"{Lang.T("case")} {i}" : r.Naam.Trim();
                Dictionary<string, double[]> knopen;
                try { knopen = LoadCase.ParseNodal(r.Knopen, _t); }
                catch (FormatException ex)
                {
                    Dlg.Show(this, Lang.T("Cannot read the nodal loads of this load case (unknown node or no number):") + $" {naam}: {ex.Message}", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return (null, false);
                }
                s.Cases.Add(new LoadCase { Nodal = knopen, Name = naam, Kind = (LoadKind)Math.Clamp(r.Soort, 0, 6), Distribution = (Distribution)Math.Clamp(r.Verdeling, 0, 5), Q = r.Q });
                i++;
            }
            if (s.Cases.Select(c => c.Name).Distinct().Count() != s.Cases.Count)
            {
                Dlg.Show(this, "Give every load case its own name.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return (null, false);
            }
            return (s, true);
        }
        catch (FormatException)
        {
            Dlg.Show(this, "Enter valid numbers.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return (null, false);
        }
    }

    void Bereken()
    {
        if (Lees() is not (LoadSet s, true)) return;
        if (_t.Members.Any(m => DesignCheck.ProfileOf(_t, m) is null))
        {
            Dlg.Show(this, "Every member needs a profile first (Optimize, F6).", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var berekend = s.Clone();
        berekend.Active = true;                                  // the check here always uses the cases
        EnvelopeResult env;
        try { env = LoadCombinations.Run(_t, _mat, _as, berekend, Naming.MemberLabels(_t), _sheets); }
        catch (InvalidOperationException ex) { Dlg.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        var rijen = new List<ComboRow>();
        foreach (var (c, d) in env.PerCombination)
        {
            bool ok = c.Uls ? EnvelopeResult.Carried(d) : d.MaxDeflectionMm <= _as.MaxDeflectionMm;
            double df = c.Booklet ? d.LoadPointDeflectionMm : d.MaxDeflectionMm;
            // a cross below 100 %: say what it is, otherwise it looks like a mistake
            string reden = ok || !c.Uls || d.MaxUtil > 1 ? "" : d.Members.FirstOrDefault(m => !m.SlenderOk) is { } sl ? $" {Lang.T("too slender")} ({sl.Label})"
                : d.Members.FirstOrDefault(m => m.Check?.Toegestaan == false) is { } nt ? $" {Lang.T("profile not allowed")} ({nt.Label})" : "";
            rijen.Add(new ComboRow(Lang.T(c.Name), c.Uls ? "ULS" : "SLS", c.Uls ? $"{d.MaxUtil * 100:0} %" : "", c.Uls ? d.Critical?.Label ?? "" : d.MaxDeflectionNode ?? "",
                                   $"{df:0.0} mm", ok ? "✔" : "✖" + reden, ok ? Stijl.Goed : Stijl.Fout, c, d));
        }
        _combos.ItemsSource = rijen;
        _staven.ItemsSource = env.Members.Values.OrderByDescending(m => m.Util).Select(m => new StaafRow(m.Label, $"{m.Util * 100:0} %", Lang.T(m.Combination), Tr.Governing(m.Governing),
            $"{m.NTension:0.000}", $"{m.NCompression:0.000}", m.Util <= 1 ? Stijl.Goed : Stijl.Fout)).ToList();
        var k = env.Critical;
        _samenvatting.Text = (env.Ok ? "✔ " + Lang.T("Every combination is carried") : "✖ " + Lang.T("Not every combination is carried")) +
                             $"  ·  {env.PerCombination.Count} " + Lang.T("combinations") +
                             (k is null ? "" : $"  ·  " + Lang.T("highest utilisation") + $" {k.Util * 100:0} % ({k.Label}, {Lang.T(k.Combination)})") +
                             $"  ·  " + Lang.T("deflection") + $" {env.MaxDeflectionMm:0.0} mm (" + Lang.T("limit") + $" {env.DeflectionLimitMm:0} mm)";
        var niet = env.Unbuildable.ToList();
        if (niet.Count > 0)
            _samenvatting.Text += "\n! " + Lang.T("Not buildable as drawn (independent of the loads)") + $": {string.Join(", ", niet.Take(6).Select(m => m.Label))}" + (niet.Count > 6 ? " ..." : "") + $" — {niet[0].Problem}";
        _samenvatting.Foreground = env.Ok ? Stijl.Goed : Stijl.Fout;
    }
}
