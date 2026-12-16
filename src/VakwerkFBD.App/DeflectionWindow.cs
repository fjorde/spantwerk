using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>Deflection of a node worked out by hand two ways (superposition per load and the unit-load method per member), as a
/// check of the stiffness method and to see which members cause the deflection.</summary>
public sealed class DeflectionWindow : Window
{
    /// <summary>Row of a table; Balk = width of the share bar [px], BalkKleur its colour (red adds to the deflection, blue reduces it).</summary>
    public sealed record LastRij(string Last, string Fx, string Fy, string Fz, string Delta, string Aandeel, double Balk, Brush BalkKleur);
    public sealed record StaafRij(string Staaf, string N, string n, string L, string EA, string Delta, string Aandeel, Brush Kleur, double Balk, Brush BalkKleur);
    sealed record KnoopItem(string Naam, string Tekst) { public override string ToString() => Tekst; }

    const double BalkMax = 90;
    static readonly Brush Plus = Kleuren.B("#e07a5f"), Min = Kleuren.B("#6c9bd2");

    readonly Truss _t;
    readonly Materiaal _mat;
    readonly AnalysisSettings _as;
    readonly IReadOnlyDictionary<Member, string> _labels;
    readonly ComboBox _knoop = new() { Width = 190, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
    readonly TextBlock _waarde = new() { FontSize = 26, FontWeight = FontWeights.SemiBold };
    readonly TextBlock _waardeSub = new() { Foreground = Stijl.TekstZacht, FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
    readonly Border _status = new() { CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2, 9, 3), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    readonly TextBlock _superWaarde = new() { FontSize = 20, FontWeight = FontWeights.SemiBold };
    readonly TextBlock _eenhWaarde = new() { FontSize = 20, FontWeight = FontWeights.SemiBold };
    readonly TextBlock _controle = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
    readonly Border _waarschuwing = new() { Visibility = Visibility.Collapsed };
    readonly TextBlock _waarschuwingTekst = new() { TextWrapping = TextWrapping.Wrap, Foreground = Stijl.Fout };
    readonly ListView _lasten = new() { BorderThickness = new Thickness(0) };
    readonly ListView _staven = new() { BorderThickness = new Thickness(0) };
    readonly TextBlock _lastenTotaal = new() { FontWeight = FontWeights.SemiBold };
    readonly TextBlock _stavenTotaal = new() { FontWeight = FontWeights.SemiBold };
    readonly TextBlock _stavenRest = new() { Foreground = Stijl.TekstZacht, FontSize = 11.5 };
    readonly GridViewColumn _fz = new() { Header = "Fz [kN]", DisplayMemberBinding = new Binding("Fz"), Width = 0 };

    public DeflectionWindow(Window owner, Truss t, Materiaal mat, AnalysisSettings a, IReadOnlyDictionary<Member, string> labels, string? start)
    {
        Owner = owner;
        _t = t; _mat = mat; _as = a; _labels = labels;
        Title = Lang.T("Deflection by hand");
        Width = 1280;
        Height = 840;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        Icon = AppInfo.Icoon;
        Stijl.Toepassen(this);

        // node list: loaded nodes first (marked), then the other free nodes
        var vrij = t.NodeNames.Where(n => !t.SupportsByNode.ContainsKey(n)).ToList();
        foreach (var n in vrij.Where(n => t.Loads.ContainsKey(n))) _knoop.Items.Add(new KnoopItem(n, $"{n}   · {Lang.T("load point")}"));
        foreach (var n in vrij.Where(n => !t.Loads.ContainsKey(n))) _knoop.Items.Add(new KnoopItem(n, n));
        _knoop.SelectedItem = _knoop.Items.Cast<KnoopItem>().FirstOrDefault(k => k.Naam == start) ?? (_knoop.Items.Count > 0 ? _knoop.Items[0] : null);
        _knoop.SelectionChanged += (_, _) => Bereken();

        // ---- top: node choice and the result of the three methods
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var hoofd = new StackPanel();
        var kiesRij = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        kiesRij.Children.Add(new TextBlock { Text = Lang.T("Deflection of node"), FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        kiesRij.Children.Add(_knoop);
        hoofd.Children.Add(kiesRij);
        var waardeRij = new StackPanel { Orientation = Orientation.Horizontal };
        waardeRij.Children.Add(_waarde);
        waardeRij.Children.Add(_status);
        hoofd.Children.Add(waardeRij);
        hoofd.Children.Add(_waardeSub);
        top.Children.Add(Kaartje(hoofd, new Thickness(0, 0, 4, 0)));

        var k2 = Kaartje(Tegel("1", Lang.T("Superposition"), Lang.T("sum of every load on its own"), _superWaarde), new Thickness(4, 0, 4, 0));
        Grid.SetColumn(k2, 1); top.Children.Add(k2);
        var k3 = Kaartje(Tegel("2", Lang.T("Unit-load method"), "δ = Σ N·n·L / (E·A)", _eenhWaarde), new Thickness(4, 0, 0, 0));
        Grid.SetColumn(k3, 2); top.Children.Add(k3);

        _waarschuwing.Child = new DockPanel
        {
            Children = { new TextBlock { Text = "⚠", FontSize = 16, Foreground = Stijl.Fout, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top }, _waarschuwingTekst },
        };
        _waarschuwing.Background = Stijl.FoutZacht;
        _waarschuwing.BorderBrush = Kleuren.B("#f0c4bd");
        _waarschuwing.BorderThickness = new Thickness(1);
        _waarschuwing.CornerRadius = new CornerRadius(8);
        _waarschuwing.Padding = new Thickness(12, 8, 12, 8);
        _waarschuwing.Margin = new Thickness(0, 8, 0, 0);

        // ---- table 1: loads
        var gl = new GridView();
        gl.Columns.Add(new GridViewColumn { Header = Lang.T("Load"), DisplayMemberBinding = new Binding("Last"), Width = 175 });
        gl.Columns.Add(new GridViewColumn { Header = "Fx [kN]", CellTemplate = Rechts("Fx"), Width = 70 });
        gl.Columns.Add(new GridViewColumn { Header = "Fy [kN]", CellTemplate = Rechts("Fy"), Width = 70 });
        _fz.CellTemplate = Rechts("Fz");
        _fz.DisplayMemberBinding = null;
        gl.Columns.Add(_fz);
        gl.Columns.Add(new GridViewColumn { Header = "δ [mm]", CellTemplate = Rechts("Delta", vet: true), Width = 78 });
        gl.Columns.Add(new GridViewColumn { Header = Lang.T("Share"), CellTemplate = Balkcel(), Width = 145 });
        _lasten.View = gl;

        // ---- table 2: members
        var gs = new GridView();
        gs.Columns.Add(new GridViewColumn { Header = Lang.T("Member"), DisplayMemberBinding = new Binding("Staaf"), Width = 62 });
        foreach (var (kop, veld, w) in new[] { ("N [kN]", "N", 76.0), ("n [-]", "n", 66.0), ("L [mm]", "L", 62.0), ("E·A [kN]", "EA", 74.0) })
            gs.Columns.Add(new GridViewColumn { Header = kop, CellTemplate = Rechts(veld), Width = w });
        gs.Columns.Add(new GridViewColumn { Header = "N·n·L/(E·A) [mm]", CellTemplate = Rechts("Delta", vet: true, kleur: true), Width = 120 });
        gs.Columns.Add(new GridViewColumn { Header = Lang.T("Share"), CellTemplate = Balkcel(), Width = 150 });
        _staven.View = gs;

        var tabel1 = Tabel(Lang.T("1. Superposition: deflection from each load on its own"), _lasten, _lastenTotaal, null);
        var tabel2 = Tabel(Lang.T("2. Unit-load method: share of every member (largest first)"), _staven, _stavenTotaal, _stavenRest);

        // ---- explanation (how to do it by hand)
        var uitleg = new StackPanel();
        uitleg.Children.Add(Stijl.Kop(Lang.T("How to do it by hand"), 13));
        uitleg.Children.Add(Stap("1", Lang.T("Superposition"), Lang.T("The structure is linear elastic, so every load can be applied on its own and the deflections added up: δ = δ₁ + δ₂ + … + δ_self-weight. The table at the top shows each part.")));
        uitleg.Children.Add(Stap("2", Lang.T("Unit-load method (virtual work)"), Lang.T("Put a force of 1 at the node in the direction it moves: this gives member forces n. Then δ = Σ N·n·L / (E·A), with N the member forces of the real load. Members with a large share make the truss soft: a bigger profile there reduces the deflection most.")));
        uitleg.Children.Add(new Border { Height = 1, Background = Stijl.Rand, Margin = new Thickness(0, 6, 0, 8) });
        uitleg.Children.Add(_controle);
        uitleg.Children.Add(new TextBlock { Text = Lang.T("Red bar: adds to the deflection. Blue bar: works against it."), Foreground = Stijl.TekstZacht, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        uitleg.Children.Add(new TextBlock { Text = Lang.T("Limits: linear elastic truss analysis (pinned joints), service load = applied load × dynamic factor + self-weight, no safety factor. Bolt hole clearance makes the real truss softer."), Foreground = Stijl.TekstZacht, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });

        var links = new Grid();
        links.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        links.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        links.Children.Add(tabel1);
        var uitlegKaart = Kaartje(new ScrollViewer { Content = uitleg, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 330 }, new Thickness(0, 8, 0, 0));
        Grid.SetRow(uitlegKaart, 1);
        links.Children.Add(uitlegKaart);

        var onder = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        onder.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) });
        onder.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        links.Margin = new Thickness(0, 0, 4, 0);
        onder.Children.Add(links);
        tabel2.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(tabel2, 1);
        onder.Children.Add(tabel2);

        var root = new DockPanel { Margin = new Thickness(10) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_waarschuwing, Dock.Top);
        root.Children.Add(top);
        root.Children.Add(_waarschuwing);
        root.Children.Add(onder);
        Content = root;
        Loaded += (_, _) => Bereken();
    }

    static Border Kaartje(UIElement inhoud, Thickness marge) => new()
    {
        Child = inhoud, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14, 10, 14, 10), Margin = marge,
    };

    static UIElement Nummer(string n) => new Border
    {
        Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Stijl.AccentZacht, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Top,
        Child = new TextBlock { Text = n, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Stijl.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
    };

    static UIElement Tegel(string n, string titel, string sub, TextBlock waarde)
    {
        var sp = new StackPanel();
        var kop = new StackPanel { Orientation = Orientation.Horizontal };
        kop.Children.Add(Nummer(n));
        kop.Children.Add(new TextBlock { Text = titel, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(kop);
        waarde.Margin = new Thickness(28, 4, 0, 0);
        sp.Children.Add(waarde);
        sp.Children.Add(new TextBlock { Text = sub, Foreground = Stijl.TekstZacht, FontSize = 11.5, Margin = new Thickness(28, 0, 0, 0), TextWrapping = TextWrapping.Wrap });
        return sp;
    }

    static UIElement Stap(string n, string titel, string tekst)
    {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 8) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(Nummer(n));
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = titel, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 1, 0, 2) });
        sp.Children.Add(new TextBlock { Text = tekst, Foreground = Stijl.TekstZacht, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(sp, 1);
        g.Children.Add(sp);
        return g;
    }

    /// <summary>Card with a title, the list and a footer with the total (outside the list, so it is always visible).</summary>
    static Border Tabel(string titel, ListView lijst, TextBlock totaal, TextBlock? rest)
    {
        var dp = new DockPanel();
        var kop = new TextBlock { Text = titel, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 2, 6), TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(kop, Dock.Top);
        dp.Children.Add(kop);
        var voet = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var voetRand = new Border { Child = voet, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(6, 6, 6, 0) };
        if (rest is not null) { DockPanel.SetDock(rest, Dock.Top); rest.Margin = new Thickness(0, 0, 0, 4); voet.Children.Add(rest); }
        voet.Children.Add(totaal);
        DockPanel.SetDock(voetRand, Dock.Bottom);
        dp.Children.Add(voetRand);
        dp.Children.Add(lijst);
        return new Border
        {
            Child = dp, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 10, 10, 8),
        };
    }

    static DataTemplate Rechts(string veld, bool vet = false, bool kleur = false)
    {
        var f = new FrameworkElementFactory(typeof(TextBlock));
        f.SetBinding(TextBlock.TextProperty, new Binding(veld));
        f.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Right);
        f.SetValue(TextBlock.MarginProperty, new Thickness(0, 0, 8, 0));
        if (vet) f.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        if (kleur) f.SetBinding(TextBlock.ForegroundProperty, new Binding("Kleur"));
        return new DataTemplate { VisualTree = f };
    }

    /// <summary>Share as a small bar plus the percentage.</summary>
    static DataTemplate Balkcel()
    {
        var sp = new FrameworkElementFactory(typeof(StackPanel));
        sp.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        var spoor = new FrameworkElementFactory(typeof(Border));
        spoor.SetValue(Border.WidthProperty, BalkMax);
        spoor.SetValue(Border.HeightProperty, 9.0);
        spoor.SetValue(Border.BackgroundProperty, Kleuren.B("#eef1f5"));
        spoor.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
        spoor.SetValue(Border.VerticalAlignmentProperty, VerticalAlignment.Center);
        var balk = new FrameworkElementFactory(typeof(Border));
        balk.SetBinding(Border.WidthProperty, new Binding("Balk"));
        balk.SetBinding(Border.BackgroundProperty, new Binding("BalkKleur"));
        balk.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
        balk.SetValue(Border.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        spoor.AppendChild(balk);
        sp.AppendChild(spoor);
        var t = new FrameworkElementFactory(typeof(TextBlock));
        t.SetBinding(TextBlock.TextProperty, new Binding("Aandeel"));
        t.SetValue(TextBlock.MarginProperty, new Thickness(8, 0, 0, 0));
        t.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
        sp.AppendChild(t);
        return new DataTemplate { VisualTree = sp };
    }

    static string G(double v, string f) => v.ToString(f, CultureInfo.CurrentCulture);

    void Bereken()
    {
        if (_knoop.SelectedItem is not KnoopItem k) return;
        string node = k.Naam;
        DeflectionBreakdownResult b;
        try { b = DeflectionBreakdown.Run(_t, _mat, _as, node, _labels); }
        catch (InvalidOperationException ex)
        {
            _waarde.Text = "-";
            _waardeSub.Text = Lang.T("Cannot be calculated: ") + Lang.T(ex.Message);
            _waardeSub.Foreground = Stijl.Fout;
            _status.Visibility = Visibility.Collapsed;
            _lasten.ItemsSource = null; _staven.ItemsSource = null;
            return;
        }
        double tot = b.TotalMm;
        double Deel(double d) => Math.Abs(tot) > 1e-12 ? d / tot : 0;
        string P(double d) => Math.Abs(tot) <= 1e-12 ? "-" : Math.Abs(d / tot) > 9.995 ? (d / tot > 0 ? "> 999 %" : "< -999 %") : $"{d / tot * 100:0} %";
        string Richting(Vec3 d) => _t.Dim == 2 ? $"({G(d.X, "0.00")}; {G(d.Y, "0.00")})" : $"({G(d.X, "0.00")}; {G(d.Y, "0.00")}; {G(d.Z, "0.00")})";

        _waarde.Text = $"{G(tot, "0.00")} mm";
        _waarde.Foreground = b.Ok ? Stijl.Goed : Stijl.Fout;
        _status.Visibility = Visibility.Visible;
        _status.Background = b.Ok ? Stijl.GoedZacht : Stijl.FoutZacht;
        _status.Child = new TextBlock { Text = Lang.T(b.Ok ? "OK" : "TOO MUCH"), FontWeight = FontWeights.Bold, FontSize = 12, Foreground = b.Ok ? Stijl.Goed : Stijl.Fout };
        _waardeSub.Foreground = Stijl.TekstZacht;
        _waardeSub.Text = string.Format(CultureInfo.CurrentCulture, Lang.T("limit {0:0} mm · direction of movement {1} · stiffness method"), b.LimitMm, Richting(b.Direction));
        bool gelijk1 = Math.Abs(b.SuperpositionMm - tot) <= 1e-3 * Math.Max(1, Math.Abs(tot));
        bool gelijk2 = Math.Abs(b.UnitLoadMm - tot) <= 1e-3 * Math.Max(1, Math.Abs(tot));
        _superWaarde.Text = $"{G(b.SuperpositionMm, "0.00")} mm  " + (gelijk1 ? "✓" : "≠");
        _superWaarde.Foreground = gelijk1 ? Kleuren.Tekst : Stijl.Fout;
        _eenhWaarde.Text = $"{G(b.UnitLoadMm, "0.00")} mm  " + (gelijk2 ? "✓" : "≠");
        _eenhWaarde.Foreground = gelijk2 ? Kleuren.Tekst : Stijl.Fout;
        _controle.Text = string.Format(CultureInfo.CurrentCulture, Lang.T("Check: stiffness method {0:0.000} mm · superposition {1:0.000} mm · unit-load method {2:0.000} mm."), tot, b.SuperpositionMm, b.UnitLoadMm)
                         + (b.WithoutProfile > 0 ? " " + string.Format(CultureInfo.CurrentCulture, Lang.T("{0} member(s) without a profile: calculated with A = 1000 mm² steel, so only indicative."), b.WithoutProfile) : "");

        // parts much larger than the total with opposite signs: they cancel only because the load is exactly balanced
        double grootsteDeel = b.Loads.Count > 0 ? b.Loads.Max(x => Math.Abs(x.DeltaMm)) : 0;
        _waarschuwing.Visibility = b.Loads.Count > 1 && grootsteDeel > 3 * Math.Abs(tot) + 0.5 ? Visibility.Visible : Visibility.Collapsed;
        _waarschuwingTekst.Text = string.Format(CultureInfo.CurrentCulture, Lang.T("Watch out: the separate loads give up to {0:0.0} mm, with opposite signs, and only cancel out because the load is exactly balanced. The truss is very soft for a one-sided load: if the load is a little off-centre, the deflection is much larger. Add a diagonal or stiffer members where the unit-load table shows the largest shares."), grootsteDeel);

        // bars scaled to the largest part, so small totals with large opposite parts still show
        double schaalL = Math.Max(Math.Abs(tot), b.Loads.Count > 0 ? b.Loads.Max(x => Math.Abs(x.DeltaMm)) : 0);
        double BalkL(double d) => schaalL > 1e-12 ? Math.Min(BalkMax, Math.Abs(d) / schaalL * BalkMax) : 0;
        _fz.Width = _t.Dim == 3 ? 70 : 0;
        string F(double v) => G(v, "0.000;-0.000;0");
        _lasten.ItemsSource = b.Loads.Select(x => new LastRij(
            x.Node.Length > 0 ? Lang.T("load on") + " " + x.Node + (b.DynamicFactor != 1 ? $" (× {G(b.DynamicFactor, "0.##")})" : "")
                              : Lang.T("self-weight") + (b.SelfWeightFactor != 1 ? $" (× {G(b.SelfWeightFactor, "0.##")})" : ""),
            x.Node.Length > 0 ? F(x.Load.X) : "", x.Node.Length > 0 ? F(x.Load.Y) : "", x.Node.Length > 0 ? F(x.Load.Z) : "",
            G(x.DeltaMm, "0.000"), P(x.DeltaMm), BalkL(x.DeltaMm), Deel(x.DeltaMm) >= 0 ? Plus : Min)).ToList();
        _lastenTotaal.Text = string.Format(CultureInfo.CurrentCulture, Lang.T("Total (sum): δ = {0:0.000} mm"), b.SuperpositionMm);

        // members: the ones that matter; the rest (< 0.5 % each) folded into one line
        double schaalS = b.Members.Count > 0 ? b.Members.Max(x => Math.Abs(x.DeltaMm)) : 0;
        double BalkS(double d) => schaalS > 1e-12 ? Math.Abs(d) / schaalS * BalkMax : 0;
        var tonen = b.Members.Where(x => Math.Abs(Deel(x.DeltaMm)) >= 0.005).ToList();
        if (tonen.Count == 0) tonen = b.Members.Take(10).ToList();
        var rest = b.Members.Except(tonen).ToList();
        _staven.ItemsSource = tonen.Select(x => new StaafRij(x.Label, G(x.N, "+0.000;-0.000;0"), G(x.n, "+0.000;-0.000;0"), G(x.L * 1000, "0"), G(x.EA, "0"),
                G(x.DeltaMm, "+0.000;-0.000;0.000"), P(x.DeltaMm),
                schaalS > 0 && Math.Abs(x.DeltaMm) >= 0.5 * schaalS ? Stijl.Fout : schaalS > 0 && Math.Abs(x.DeltaMm) >= 0.2 * schaalS ? Stijl.Let : Kleuren.Tekst,
                BalkS(x.DeltaMm), Deel(x.DeltaMm) >= 0 ? Plus : Min)).ToList();
        _stavenRest.Visibility = rest.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _stavenRest.Text = string.Format(CultureInfo.CurrentCulture, Lang.T("+ {0} other member(s) with less than 0.5 % each (together {1:0.000} mm): {2}"),
                                         rest.Count, rest.Sum(x => x.DeltaMm), string.Join(", ", rest.Select(x => x.Label)));
        _stavenRest.TextWrapping = TextWrapping.Wrap;
        _stavenTotaal.Text = string.Format(CultureInfo.CurrentCulture, Lang.T("Total (sum): δ = Σ N·n·L/(E·A) = {0:0.000} mm"), b.UnitLoadMm);
    }
}
