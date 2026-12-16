using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;

namespace VakwerkFBD.App;

/// <summary>Own projects, saved as JSON in %APPDATA%\Spantwerk\projects.</summary>
public static class ProjectStore
{
    static string Map => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spantwerk", "projects");
    static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    static string Bestand(string naam)
    {
        var veilig = new string(naam.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).Trim();
        return Path.Combine(Map, (veilig.Length == 0 ? "project" : veilig) + ".json");
    }

    public static List<Requirements> All()
    {
        var uit = new List<Requirements>();
        try
        {
            if (!Directory.Exists(Map)) return uit;
            foreach (var f in Directory.GetFiles(Map, "*.json").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                try { if (JsonSerializer.Deserialize<Requirements>(File.ReadAllText(f)) is Requirements e && e.Eigen) uit.Add(e); }
                catch (Exception ex) when (ex is JsonException or IOException) { /* damaged file: skip */ }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return uit;
    }

    public static void Save(Requirements e, string? oudeNaam = null)
    {
        Directory.CreateDirectory(Map);
        if (oudeNaam is not null && !string.Equals(oudeNaam, e.Project, StringComparison.OrdinalIgnoreCase)) Delete(oudeNaam);
        File.WriteAllText(Bestand(e.Project), JsonSerializer.Serialize(e, Opts));
    }

    public static void Delete(string naam)
    {
        try { File.Delete(Bestand(naam)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>Project editor: your own project with a build space, base plates (supports), obstacles to keep clear (rectangles and
/// circles) and the forces with their points. The preview shows everything as you type; "Show optimal layout" shows the load path
/// the generator finds around the obstacles.</summary>
public sealed class ProjectEditor : Window
{
    public sealed class SteunRij { public double Van { get; set; } public double Tot { get; set; } = 200; }
    public sealed class RechthoekRij { public double Links { get; set; } = 300; public double Rechts { get; set; } = 900; public double Onder { get; set; } public double Boven { get; set; } = 500; }
    public sealed class CirkelRij { public double X { get; set; } = 600; public double Y { get; set; } = 500; public double D { get; set; } = 200; }
    public sealed class KrachtRij { public string Naam { get; set; } = ""; public double X { get; set; } = 600; public double Y { get; set; } = 700; public double Kg { get; set; } = 70; public double KgX { get; set; } }

    /// <summary>The saved project (null when cancelled or deleted).</summary>
    public Requirements? Resultaat { get; private set; }
    public bool Verwijderd { get; private set; }

    readonly string? _oudeNaam;
    readonly TextBox _naam = new(), _breedte = new(), _hoogte = new(), _diepte = new(), _doorzak = new(), _maxStaaf = new();
    readonly CheckBox _beide = new() { Content = "Must use steel and aluminium", Margin = new Thickness(0, 4, 0, 4) };
    readonly ObservableCollection<SteunRij> _steunen = new();
    readonly ObservableCollection<RechthoekRij> _rechthoeken = new();
    readonly ObservableCollection<CirkelRij> _cirkels = new();
    readonly ObservableCollection<KrachtRij> _krachten = new();
    readonly TrussCanvas2D _voorbeeld = new() { ReadOnly = true, ToonEisen = true, ColorBy = ColorMode.Utilisation };
    readonly TextBlock _melding = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    Truss? _layout;

    public ProjectEditor(Window owner, Requirements e, bool bestaand)
    {
        Owner = owner;
        _oudeNaam = bestaand ? e.Project : null;
        Title = Lang.T(bestaand ? "Edit project" : "New project");
        Width = 1250;
        Height = 820;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        Icon = AppInfo.Icoon;
        Stijl.Toepassen(this);

        _naam.Text = e.Project;
        _breedte.Text = Mm(e.Bouwruimte.X1 - e.Bouwruimte.X0);
        _hoogte.Text = Mm(e.Bouwruimte.YMax);
        _diepte.Text = Mm(e.Pallet.Diepte);
        _doorzak.Text = G(e.DoorzakMax);
        _maxStaaf.Text = Mm(e.MaxStaaf);
        _beide.IsChecked = e.BothMetals;
        foreach (var g in e.Grondplaten) _steunen.Add(new SteunRij { Van = R(g.X0 * 1000), Tot = R(g.X1 * 1000) });
        foreach (var r in e.VrijeRuimtes) _rechthoeken.Add(new RechthoekRij { Links = R(r.X0 * 1000), Rechts = R(r.X1 * 1000), Onder = R(r.Y0 * 1000), Boven = R(r.Y1 * 1000) });
        foreach (var c in e.Cirkels) _cirkels.Add(new CirkelRij { X = R(c.X * 1000), Y = R(c.Y * 1000), D = R(c.D * 1000) });
        foreach (var k in e.Krachten) _krachten.Add(new KrachtRij { Naam = k.Naam, X = R(k.X * 1000), Y = R(k.Y * 1000), Kg = k.Kg, KgX = k.KgX });

        var links = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
        links.Children.Add(new TextBlock { Text = Lang.T(bestaand ? "Edit project" : "New project"), FontSize = 18, FontWeight = FontWeights.SemiBold });
        links.Children.Add(Stijl.Zacht(Lang.T("Describe the test rig: where the truss may stand, what it must keep clear and which forces act on it. The generator builds the lightest trusses around it.")));
        links.Children.Add(Stijl.Sectie(Lang.T("Project")));
        links.Children.Add(Rij("Name", _naam));
        links.Children.Add(Rij("Width of the build space [mm]", _breedte));
        links.Children.Add(Rij("Maximum height [mm]", _hoogte));
        links.Children.Add(Rij("Depth (for 3D) [mm]", _diepte));
        links.Children.Add(Stijl.Sectie(Lang.T("Supports (base plates on the floor)")));
        links.Children.Add(Tabel(_steunen, ("From x [mm]", "Van"), ("To x [mm]", "Tot")));
        links.Children.Add(Stijl.Sectie(Lang.T("Obstacles: keep clear (rectangles)")));
        links.Children.Add(Tabel(_rechthoeken, ("Left [mm]", "Links"), ("Right [mm]", "Rechts"), ("Bottom [mm]", "Onder"), ("Top [mm]", "Boven")));
        links.Children.Add(Stijl.Sectie(Lang.T("Obstacles: keep clear (circles)")));
        links.Children.Add(Tabel(_cirkels, ("Centre x [mm]", "X"), ("Centre y [mm]", "Y"), ("Diameter [mm]", "D")));
        links.Children.Add(Stijl.Sectie(Lang.T("Forces")));
        links.Children.Add(Tabel(_krachten, ("Name", "Naam"), ("x [mm]", "X"), ("y [mm]", "Y"), ("kg down", "Kg"), ("kg sideways (+ = right)", "KgX")));
        links.Children.Add(Stijl.Sectie(Lang.T("Rules")));
        links.Children.Add(Rij("Max. deflection [mm]", _doorzak));
        links.Children.Add(Rij("Longest member, one strip [mm] (0 = no limit)", _maxStaaf));
        links.Children.Add(_beide);
        links.Children.Add(Stijl.Zacht(Lang.T("x from the left edge of the build space, y from the floor. Add a row in the empty bottom line of a table; select a row and press Delete to remove it.")));

        foreach (var tb in new[] { _naam, _breedte, _hoogte, _diepte, _doorzak, _maxStaaf }) tb.LostFocus += (_, _) => Vernieuw();
        _beide.Click += (_, _) => Vernieuw();
        _steunen.CollectionChanged += (_, _) => Vernieuw();
        _rechthoeken.CollectionChanged += (_, _) => Vernieuw();
        _cirkels.CollectionChanged += (_, _) => Vernieuw();
        _krachten.CollectionChanged += (_, _) => Vernieuw();

        var knoppen = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        if (bestaand) knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Delete project"), Verwijder, false, 110));
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Cancel"), () => DialogResult = false, false, 96));
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Save"), Opslaan, true, 96));

        var rechts = new DockPanel { Margin = new Thickness(8, 0, 0, 0) };
        var boven = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var toon = Stijl.Knop(Stijl.IGenerator, "Show optimal layout", "A quick search: the lightest truss the generator builds around the obstacles", ToonLayout, groot: false);
        DockPanel.SetDock(toon, Dock.Right);
        boven.Children.Add(toon);
        boven.Children.Add(new TextBlock { Text = Lang.T("Preview"), FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(boven, Dock.Top);
        rechts.Children.Add(boven);
        DockPanel.SetDock(knoppen, Dock.Bottom);
        rechts.Children.Add(knoppen);
        DockPanel.SetDock(_melding, Dock.Bottom);
        rechts.Children.Add(_melding);
        rechts.Children.Add(new Border { Child = _voorbeeld, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), ClipToBounds = true });

        var grid = new Grid { Margin = new Thickness(8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(470) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new Border
        {
            Child = new ScrollViewer { Content = links, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        });
        Grid.SetColumn(rechts, 1);
        grid.Children.Add(rechts);
        Content = grid;
        Loaded += (_, _) => { Vernieuw(); _voorbeeld.FitView(); };
    }

    static string G(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    static string Mm(double m) => G(Math.Round(m * 1000, 1));
    static double R(double v) => Math.Round(v, 1);

    static UIElement Rij(string label, Control c)
    {
        var dp = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var tb = new TextBlock { Text = Lang.T(label), Width = 230, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        dp.Children.Add(tb);
        c.Margin = new Thickness(0, 1, 0, 1);
        dp.Children.Add(c);
        return dp;
    }

    DataGrid Tabel<T>(ObservableCollection<T> rijen, params (string kop, string veld)[] kolommen)
    {
        var dg = new DataGrid
        {
            ItemsSource = rijen, AutoGenerateColumns = false, CanUserAddRows = true, CanUserDeleteRows = true, HeadersVisibility = DataGridHeadersVisibility.Column,
            Margin = new Thickness(0, 0, 0, 4), MinHeight = 56, MaxHeight = 190, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            HorizontalGridLinesBrush = Stijl.Rand, BorderBrush = Stijl.Rand, Background = Stijl.Paneel, RowHeaderWidth = 0,
        };
        foreach (var (kop, veld) in kolommen)
            dg.Columns.Add(new DataGridTextColumn
            {
                Header = Lang.T(kop), Binding = new Binding(veld) { ConverterCulture = CultureInfo.InvariantCulture, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus },
                Width = new DataGridLength(1, DataGridLengthUnitType.Star),
            });
        dg.RowEditEnding += (_, _) => Dispatcher.BeginInvoke(Vernieuw, System.Windows.Threading.DispatcherPriority.Background);
        dg.CellEditEnding += (_, _) => Dispatcher.BeginInvoke(Vernieuw, System.Windows.Threading.DispatcherPriority.Background);
        return dg;
    }

    /// <summary>The project as described now, or null with the reason.</summary>
    Requirements? Lees(out string? fout)
    {
        string? probleem = null;
        double Getal(TextBox t, double standaard)
        {
            try { return string.IsNullOrWhiteSpace(t.Text) ? standaard : InvoerVenster.Getal(t.Text); }
            catch (FormatException) { probleem = Lang.T("Enter numbers in mm."); return standaard; }
        }
        double B = Getal(_breedte, 1200) / 1000, H = Getal(_hoogte, 1000) / 1000;
        var e = new Requirements
        {
            Project = _naam.Text.Trim(), Titel = _naam.Text.Trim(),
            Opdracht = "Own project: lightest truss in the build space, around the keep-clear spaces, carrying the forces.",
            Pallet = new Pallet { Breedte = B, Diepte = Getal(_diepte, 800) / 1000 },
            Bouwruimte = new BuildSpace { X0 = 0, X1 = B, YMax = H },
            DoorzakMax = Getal(_doorzak, 80), MaxStaaf = Math.Max(0, Getal(_maxStaaf, 500) / 1000), BothMetals = _beide.IsChecked == true,
        };
        int i = 1;
        foreach (var s in _steunen) e.Grondplaten.Add(new BasePlate { Naam = $"support {i++}", X0 = Math.Min(s.Van, s.Tot) / 1000, X1 = Math.Max(s.Van, s.Tot) / 1000 });
        i = 1;
        foreach (var r in _rechthoeken)
            e.VrijeRuimtes.Add(new FreeSpace { Naam = $"obstacle {i++}", X0 = Math.Min(r.Links, r.Rechts) / 1000, X1 = Math.Max(r.Links, r.Rechts) / 1000,
                                               Y0 = Math.Min(r.Onder, r.Boven) / 1000, Y1 = Math.Max(r.Onder, r.Boven) / 1000 });
        i = 1;
        foreach (var c in _cirkels) e.Cirkels.Add(new CircleSpace { Naam = $"round obstacle {i++}", X = c.X / 1000, Y = c.Y / 1000, D = Math.Abs(c.D) / 1000 });
        i = 1;
        foreach (var k in _krachten)
        {
            e.Krachten.Add(new PointLoad { Naam = k.Naam.Length > 0 ? k.Naam : $"load {i}", X = k.X / 1000, Y = k.Y / 1000, Kg = k.Kg, KgX = k.KgX });
            i++;
        }
        e.Massa = Math.Round(e.Krachten.Sum(k => k.Total), 3);
        e.Lastpunt = new LoadPoint { Soort = "haak", X = e.Krachten.FirstOrDefault()?.X ?? 0, Dx = 0.005, YMin = e.Krachten.FirstOrDefault()?.Y ?? 0, Naam = "forces of the project" };
        fout = probleem;
        return e;
    }

    /// <summary>What does not work yet (red) or needs a look (orange).</summary>
    static List<(string tekst, bool fout)> Controle(Requirements e)
    {
        var uit = new List<(string, bool)>();
        if (e.Project.Length == 0) uit.Add((Lang.T("Give the project a name."), true));
        if (Requirements.ProjectNames.Contains(e.Project, StringComparer.OrdinalIgnoreCase)) uit.Add((Lang.T("KUBO, Octatube and Mammoet are the booklet projects: choose another name."), true));
        if (e.Bouwruimte.X1 <= 0.05 || e.Bouwruimte.YMax <= 0.05) uit.Add((Lang.T("The build space needs a width and a height."), true));
        if (e.Grondplaten.Count == 0) uit.Add((Lang.T("Add at least one support (base plate)."), true));
        if (e.Krachten.Count == 0) uit.Add((Lang.T("Add at least one force."), true));
        foreach (var g in e.Grondplaten)
            if (g.X1 < e.Bouwruimte.X0 || g.X0 > e.Bouwruimte.X1) uit.Add(($"{g.Naam}: " + Lang.T("outside the build space."), true));
        foreach (var k in e.Krachten)
        {
            if (k.X < e.Bouwruimte.X0 || k.X > e.Bouwruimte.X1 || k.Y < 0 || k.Y > e.Bouwruimte.YMax) uit.Add(($"{k.Naam}: " + Lang.T("outside the build space."), true));
            bool binnen = e.VrijeRuimtes.Any(r => k.X > r.X0 && k.X < r.X1 && k.Y > r.Y0 && k.Y < r.Y1)
                          || e.Cirkels.Any(c => Math.Sqrt((k.X - c.X) * (k.X - c.X) + (k.Y - c.Y) * (k.Y - c.Y)) < c.D / 2);
            if (binnen) uit.Add(($"{k.Naam}: " + Lang.T("inside an obstacle: the truss cannot reach it."), true));
            if (k.Total <= 0) uit.Add(($"{k.Naam}: " + Lang.T("has no force (kg)."), true));
        }
        // supports that overlap are used as one
        var gp = e.Grondplaten.OrderBy(g => g.X0).ToList();
        for (int i = 1; i < gp.Count; i++)
            if (gp[i].X0 < gp[i - 1].X1 - 1e-9) uit.Add(($"{gp[i - 1].Naam} + {gp[i].Naam}: " + Lang.T("they overlap and are used as one support."), false));
        // far bigger than the booklet material (sheet profiles of 1-2 mm, strips of 50 cm) is meant for
        double B = e.Bouwruimte.X1 - e.Bouwruimte.X0, H = e.Bouwruimte.YMax;
        if (B > 3.0 || H > 3.0)
            uit.Add((Lang.T("Large project") + $" ({B * 1000:0} × {H * 1000:0} mm): " +
                     Lang.T("the booklet material (1-2 mm sheet profiles, strips of 50 cm) is meant for about 1 m. This gives hundreds of members, takes long to generate and the thin profiles are probably too weak. Check the units: all sizes are in mm."), false));
        if (e.Krachten.Sum(k => k.Total) > 200)
            uit.Add((Lang.T("Large forces for 1-2 mm sheet profiles") + $" ({e.Krachten.Sum(k => k.Total):0} kg): " + Lang.T("the generator may find no design that is strong enough."), false));
        if (e.Grondplaten.Count == 1 && e.Grondplaten[0].X1 - e.Grondplaten[0].X0 < 0.1)
            uit.Add((Lang.T("One narrow support: the truss can only stand if the support is wide enough (two supports are safer)."), false));
        return uit;
    }

    void Vernieuw()
    {
        var e = Lees(out var fout);
        if (e is null) return;
        var t = _layout is not null ? _layout : new Truss(2);
        if (_layout is not null && JsonSerializer.Serialize(_layout.Eisen) != JsonSerializer.Serialize(e)) { _layout = null; t = new Truss(2); }
        t.Eisen = e;
        bool eerste = _voorbeeld.Truss.Eisen is null;
        _voorbeeld.Truss = t;
        _voorbeeld.Labels = Naming.MemberLabels(t);
        _voorbeeld.Result = null;
        _voorbeeld.Design = null;
        if (eerste) _voorbeeld.FitView();
        _voorbeeld.InvalidateVisual();
        var c = Controle(e);
        if (fout is not null) c.Insert(0, (fout, true));
        _melding.Text = c.Count == 0 ? "✔ " + Lang.T("The project is complete. Show optimal layout shows the lightest truss of a quick search; Save to use it in the Simulation lab.")
                                     : string.Join("\n", c.Select(x => (x.fout ? "✖ " : "! ") + x.tekst));
        _melding.Foreground = c.Any(x => x.fout) ? Stijl.Fout : c.Count > 0 ? Stijl.Let : Stijl.Goed;
    }

    async void ToonLayout()
    {
        var e = Lees(out var fout);
        if (e is null || fout is not null || Controle(e).Any(x => x.fout)) { Vernieuw(); return; }
        _melding.Text = Lang.T("Searching the load path around the obstacles ...");
        _melding.Foreground = Stijl.TekstZacht;
        var lijst = await Task.Run(() => DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings(), 1, default, null));
        if (lijst.Count == 0)
        {
            _melding.Text = Lang.T("No truss found that carries the forces: check that the forces can be reached from the supports past the obstacles, or allow longer members.");
            _melding.Foreground = Stijl.Fout;
            return;
        }
        var t = lijst[0].Model.Clone();
        string desc = $"{lijst[0].Pattern}, {lijst[0].Description}, {lijst[0].Mass * 1000:0} g";
        t.Eisen = e;
        _layout = t;
        _voorbeeld.Truss = t;
        _voorbeeld.Labels = Naming.MemberLabels(t);
        _voorbeeld.Design = lijst[0].Design;
        _voorbeeld.Result = lijst[0].Design?.Result;
        _voorbeeld.InvalidateVisual();
        _melding.Text = "✔ " + Lang.T("Lightest truss of a quick search") + $": {t.Members.Count} " + Lang.T("members") + $" ({desc}). " +
                        Lang.T("The Simulation lab tries many more variants, also in 3D.");
        _melding.Foreground = Stijl.Goed;
    }

    void Opslaan()
    {
        var e = Lees(out var fout);
        var c = e is null ? new List<(string tekst, bool fout)>() : Controle(e);
        if (e is null || fout is not null || c.Any(x => x.fout))
        {
            Vernieuw();
            Dlg.Show(this, fout ?? string.Join("\n", c.Where(x => x.fout).Select(x => x.tekst)), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        ProjectStore.Save(e, _oudeNaam);
        Resultaat = e;
        DialogResult = true;
    }

    void Verwijder()
    {
        if (_oudeNaam is null) return;
        if (Dlg.Show(this, Lang.T("Delete this project? This cannot be undone.") + $"\n\n{_oudeNaam}", Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        ProjectStore.Delete(_oudeNaam);
        Verwijderd = true;
        DialogResult = true;
    }
}
