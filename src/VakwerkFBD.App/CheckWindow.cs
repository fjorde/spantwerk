using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>Check overview in a window of its own: every check of the design (members, member ends, splices, gusset plates,
/// node bolts, deflection with bolt slip, stability) from <see cref="CheckReport"/>, group by group, most used first.</summary>
public sealed class CheckWindow : Window
{
    public sealed record Rij(string Groep, string Item, string Toets, string Ed, string Rd, string Eenheid, string Benut, string Regel, string Opm, Brush Kleur, double U);

    readonly Truss _t;
    readonly Materiaal _mat;
    readonly AnalysisSettings _as;
    readonly SheetSettings _sheets;
    readonly TextBlock _oordeel = new() { FontSize = 22, FontWeight = FontWeights.SemiBold };
    readonly TextBlock _maatgevend = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    readonly Border _badge = new() { CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 3, 10, 4), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    readonly WrapPanel _tegels = new() { Margin = new Thickness(0, 8, 0, 0) };
    readonly TabControl _tabs = new() { Margin = new Thickness(0, 8, 0, 0) };
    readonly TextBlock _opmerkingen = new() { TextWrapping = TextWrapping.Wrap, Foreground = Stijl.TekstZacht, FontSize = 11.5 };
    CheckReportResult? _r;

    public CheckWindow(Window owner, Truss t, Materiaal mat, AnalysisSettings a, SheetSettings sheets)
    {
        Owner = owner;
        _t = t; _mat = mat; _as = a; _sheets = sheets;
        Title = Lang.T("Check overview");
        Width = 1280;
        Height = 820;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        Icon = AppInfo.Icoon;
        Stijl.Toepassen(this);

        var kop = new StackPanel();
        var titelRij = new StackPanel { Orientation = Orientation.Horizontal };
        titelRij.Children.Add(_oordeel);
        titelRij.Children.Add(_badge);
        kop.Children.Add(titelRij);
        kop.Children.Add(_maatgevend);
        kop.Children.Add(Stijl.Zacht(Lang.T("Design values are the member forces × safety factor (load × dynamic factor + self-weight). Use = design value / resistance; green < 85 %, orange 85-100 %, red > 100 %.")));
        kop.Children.Add(_tegels);
        var knoppen = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Check again"), Bereken, true, 130));
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Copy table"), Kopieer, false, 130));
        kop.Children.Add(knoppen);

        var opmKaart = Kaartje(new ScrollViewer { Content = _opmerkingen, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 120 }, new Thickness(0, 8, 0, 0));

        var root = new DockPanel { Margin = new Thickness(10) };
        var kopKaart = Kaartje(kop, new Thickness(0));
        DockPanel.SetDock(kopKaart, Dock.Top);
        DockPanel.SetDock(opmKaart, Dock.Bottom);
        root.Children.Add(kopKaart);
        root.Children.Add(opmKaart);
        root.Children.Add(_tabs);
        Content = root;
        Loaded += (_, _) => Bereken();
    }

    static Border Kaartje(UIElement inhoud, Thickness marge) => new()
    {
        Child = inhoud, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14, 10, 14, 10), Margin = marge,
    };

    static Brush Kleur(double u) => u > 1.0 + 1e-9 ? Stijl.Fout : u > 0.85 ? Stijl.Let : Stijl.Goed;
    static Brush KleurZacht(double u) => u > 1.0 + 1e-9 ? Stijl.FoutZacht : u > 0.85 ? Stijl.LetZacht : Stijl.GoedZacht;

    static string Getal(double v) => double.IsInfinity(v) ? "∞" : Math.Abs(v) >= 100 ? v.ToString("0.0", CultureInfo.CurrentCulture) : v.ToString("0.00", CultureInfo.CurrentCulture);

    static Rij RijVan(CheckRow r) => new(Lang.T(r.Group), Lang.T(r.Item), Naam(r), Getal(Math.Abs(r.Demand)), Getal(r.Capacity), r.Unit,
                                         r.Util >= 9.99 ? "> 999 %" : $"{r.Util * 100:0} %", Lang.T(r.Rule), string.Join(" ", r.Notes.Select(Lang.T)), Kleur(r.Util), r.Util);

    /// <summary>Name of a check; the member check gives its governing failure mode (as in the profile table).</summary>
    static string Naam(CheckRow r) => r.Group == CheckReport.Member ? Tr.Governing(r.Check) : Lang.T(r.Check);

    async void Bereken()
    {
        if (_t.Members.Count == 0) { Toon(null, Lang.T("Draw a truss first (at least 2 nodes and 1 member)")); return; }
        if (_t.Members.Any(m => DesignCheck.ProfileOf(_t, m) is null)) { Toon(null, Lang.T("Every member needs a profile first (Optimize, F6).")); return; }
        _oordeel.Text = Lang.T("Checking ...");
        _oordeel.Foreground = Stijl.TekstZacht;
        _badge.Visibility = Visibility.Collapsed;
        Cursor = Cursors.Wait;
        var t = _t.Clone();
        try
        {
            var r = await Task.Run(() => CheckReport.Run(t, _mat, _as, _sheets));
            Toon(r, null);
        }
        catch (InvalidOperationException ex) { Toon(null, ex.Message); }
        finally { Cursor = null; }
    }

    void Toon(CheckReportResult? r, string? fout)
    {
        _r = r;
        _tabs.Items.Clear();
        _tegels.Children.Clear();
        if (r is null)
        {
            _oordeel.Text = fout ?? "";
            _oordeel.Foreground = Stijl.Fout;
            _maatgevend.Text = "";
            _badge.Visibility = Visibility.Collapsed;
            _opmerkingen.Text = "";
            return;
        }

        int fouten = r.Rows.Count(x => !x.Ok);
        _oordeel.Text = Lang.T(fouten == 0 ? "All checks pass" : "Not every check passes");
        _oordeel.Foreground = fouten == 0 ? Stijl.Goed : Stijl.Fout;
        _badge.Visibility = Visibility.Visible;
        _badge.Background = KleurZacht(r.MaxUtil);
        _badge.Child = new TextBlock
        {
            Text = fouten == 0 ? string.Format(CultureInfo.CurrentCulture, Lang.T("{0} checks, highest use {1:0} %"), r.Rows.Count, r.MaxUtil * 100)
                               : string.Format(CultureInfo.CurrentCulture, Lang.T("{0} of {1} checks fail"), fouten, r.Rows.Count),
            Foreground = Kleur(r.MaxUtil), FontWeight = FontWeights.SemiBold,
        };
        _maatgevend.Text = r.Governing is CheckRow g
            ? Lang.T("Governing") + $": {Lang.T(g.Group)} · {Lang.T(g.Item)} · {Naam(g)}  ({Getal(Math.Abs(g.Demand))} / {Getal(g.Capacity)} {g.Unit} = {g.Util * 100:0} %)"
            : "";

        var alle = r.Rows.OrderByDescending(x => x.Util).Select(RijVan).ToList();
        _tabs.Items.Add(new TabItem { Header = Lang.T("All") + $" ({alle.Count})", Content = Lijst(alle, groep: true) });
        foreach (var naam in CheckReport.Groups)
        {
            var rijen = r.Group(naam).ToList();
            if (rijen.Count == 0) continue;
            double max = rijen[0].Util;
            _tegels.Children.Add(Tegel(Lang.T(naam), rijen.Count, max, rijen.Count(x => !x.Ok)));
            _tabs.Items.Add(new TabItem { Header = $"{Lang.T(naam)} ({rijen.Count})", Content = Lijst(rijen.Select(RijVan).ToList(), groep: false) });
        }
        _tabs.SelectedIndex = 0;
        _opmerkingen.Text = r.Notes.Count == 0 ? Lang.T("Every check of the program has been carried out.") : Lang.T("Not checked or simplified:") + "\n· " + string.Join("\n· ", r.Notes.Select(Lang.T));
    }

    static Border Tegel(string naam, int n, double max, int fout) => new()
    {
        Background = KleurZacht(max), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 6, 12, 7), Margin = new Thickness(0, 0, 8, 6), MinWidth = 130,
        Child = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = naam, FontWeight = FontWeights.SemiBold },
                new TextBlock { Text = $"{max * 100:0} %", FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Kleur(max) },
                new TextBlock { Text = fout == 0 ? $"{n} × OK" : string.Format(CultureInfo.CurrentCulture, Lang.T("{0} of {1} fail"), fout, n), Foreground = Stijl.TekstZacht, FontSize = 11.5 },
            },
        },
    };

    static ListView Lijst(List<Rij> rijen, bool groep)
    {
        var gv = new GridView();
        if (groep) gv.Columns.Add(new GridViewColumn { Header = Lang.T("Group"), DisplayMemberBinding = new Binding("Groep"), Width = 105 });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Item"), DisplayMemberBinding = new Binding("Item"), Width = 130 });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Check"), DisplayMemberBinding = new Binding("Toets"), Width = 230 });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Design value"), CellTemplate = Rechts("Ed"), Width = 90 });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Resistance"), CellTemplate = Rechts("Rd"), Width = 90 });
        gv.Columns.Add(new GridViewColumn { Header = "", DisplayMemberBinding = new Binding("Eenheid"), Width = 40 });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Use"), CellTemplate = Benutcel(), Width = 120 });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Rule"), DisplayMemberBinding = new Binding("Regel"), Width = 190 });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Remarks"), DisplayMemberBinding = new Binding("Opm"), Width = 260 });
        return new ListView { View = gv, ItemsSource = rijen, BorderThickness = new Thickness(0), Background = Stijl.Paneel };
    }

    static DataTemplate Rechts(string veld)
    {
        var f = new FrameworkElementFactory(typeof(TextBlock));
        f.SetBinding(TextBlock.TextProperty, new Binding(veld));
        f.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Right);
        f.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        return new DataTemplate { VisualTree = f };
    }

    /// <summary>Use as a bar (full width = 100 %) with the percentage next to it.</summary>
    static DataTemplate Benutcel()
    {
        var sp = new FrameworkElementFactory(typeof(StackPanel));
        sp.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        var achter = new FrameworkElementFactory(typeof(Border));
        achter.SetValue(FrameworkElement.WidthProperty, 50.0);
        achter.SetValue(FrameworkElement.HeightProperty, 8.0);
        achter.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        achter.SetValue(Border.BackgroundProperty, Stijl.Rand);
        achter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        var balk = new FrameworkElementFactory(typeof(Border));
        balk.SetBinding(FrameworkElement.WidthProperty, new Binding("U") { Converter = new BalkBreedte() });
        balk.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        balk.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        balk.SetBinding(Border.BackgroundProperty, new Binding("Kleur"));
        achter.AppendChild(balk);
        sp.AppendChild(achter);
        var tekst = new FrameworkElementFactory(typeof(TextBlock));
        tekst.SetBinding(TextBlock.TextProperty, new Binding("Benut"));
        tekst.SetBinding(TextBlock.ForegroundProperty, new Binding("Kleur"));
        tekst.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        tekst.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
        sp.AppendChild(tekst);
        return new DataTemplate { VisualTree = sp };
    }

    sealed class BalkBreedte : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is double u ? Math.Clamp(u, 0, 1) * 50.0 : 0.0;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>The whole table, tab-separated, for a spreadsheet or the report.</summary>
    void Kopieer()
    {
        if (_r is null) return;
        var sb = new StringBuilder();
        sb.AppendLine(string.Join("\t", Lang.T("Group"), Lang.T("Item"), Lang.T("Check"), Lang.T("Design value"), Lang.T("Resistance"), Lang.T("Unit"), Lang.T("Use"), Lang.T("Rule")));
        foreach (var x in _r.Rows.OrderByDescending(x => x.Util))
            sb.AppendLine(string.Join("\t", Lang.T(x.Group), Lang.T(x.Item), Naam(x), Getal(Math.Abs(x.Demand)), Getal(x.Capacity), x.Unit, $"{x.Util * 100:0} %", Lang.T(x.Rule)));
        try { Clipboard.SetText(sb.ToString()); _maatgevend.Text += "  ·  " + Lang.T("table copied"); }
        catch (System.Runtime.InteropServices.COMException) { }
    }
}
