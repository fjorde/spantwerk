using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace VakwerkFBD.App;

/// <summary>Look and feel: light surfaces, a dark navy header, one blue accent, flat buttons with icons
/// (Segoe Fluent Icons on Windows 11, Segoe MDL2 Assets on Windows 10).</summary>
public static class Stijl
{
    public static readonly Brush Venster = Kleuren.B("#eef2f7");
    public static readonly Brush Paneel = Kleuren.B("#ffffff");
    public static readonly Brush PaneelZacht = Kleuren.B("#f6f8fb");
    public static readonly Brush Rand = Kleuren.B("#dde3ea");
    public static readonly Brush Kopbalk = Kleuren.B("#0f1f3d");
    public static readonly Brush KopbalkTekst = Kleuren.B("#e8eef8");
    public static readonly Brush Accent = Kleuren.B("#2563eb");
    public static readonly Brush AccentDonker = Kleuren.B("#1d4fc4");
    public static readonly Brush AccentZacht = Kleuren.B("#dbe7ff");
    public static readonly Brush Hover = Kleuren.B("#e8eef7");
    public static readonly Brush Druk = Kleuren.B("#c9d6ea");
    public static readonly Brush TekstZacht = Kleuren.B("#5f6b7a");
    public static readonly Brush Goed = Kleuren.B("#1e8449");
    public static readonly Brush GoedZacht = Kleuren.B("#e3f4ea");
    public static readonly Brush Fout = Kleuren.B("#c0392b");
    public static readonly Brush FoutZacht = Kleuren.B("#fbe5e2");
    public static readonly Brush Let = Kleuren.B("#b9770e");
    public static readonly Brush LetZacht = Kleuren.B("#fdf2dc");
    public static readonly FontFamily Iconen = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    // icons (Segoe MDL2 / Fluent)
    public const string INieuw = "", IOpenen = "", IOpslaan = "", IExport = "", ISelect = "",
        IKnoop = "", IStaaf = "", IOpleg = "", ILast = "", IWeg = "", IUndo = "",
        IRedo = "", I3D = "", IBeeld = "", IPassend = "", IOplossen = "", IEis = "",
        IProject = "", IInfo = "", IWaarsch = "", IKruis = "", IRekenen = "",
        IProfiel = "", ITabel = "", ILabel = "", IKleur = "", IRapport = "",
        IHome = "", IAuto = "", ISym = "", IInstel = "", ILab = "", IPlaat = "",
        IFoto = "", IDoorbuig = "", INaam = "", IGenerator = "", IZoek = "", IPlay = "", IPauze = "";

    static ControlTemplate Plat(Type type, bool accent = false)
    {
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        bd.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
        bd.SetBinding(Border.PaddingProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });
        bd.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
        bd.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetBinding(FrameworkElement.HorizontalAlignmentProperty, new Binding("HorizontalContentAlignment") { RelativeSource = RelativeSource.TemplatedParent });
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        var tpl = new ControlTemplate(type) { VisualTree = bd };
        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Border.BackgroundProperty, accent ? AccentDonker : Hover, "bd"));
        tpl.Triggers.Add(over);
        var druk = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        druk.Setters.Add(new Setter(Border.BackgroundProperty, accent ? Kleuren.B("#173f9e") : Druk, "bd"));
        tpl.Triggers.Add(druk);
        if (type == typeof(ToggleButton))
        {
            var aan = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            aan.Setters.Add(new Setter(Border.BackgroundProperty, AccentZacht, "bd"));
            aan.Setters.Add(new Setter(Border.BorderBrushProperty, Accent, "bd"));
            tpl.Triggers.Add(aan);
        }
        var uit = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        uit.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
        tpl.Triggers.Add(uit);
        return tpl;
    }

    static readonly ControlTemplate PlatKnop = Plat(typeof(Button));
    static readonly ControlTemplate PlatAccent = Plat(typeof(Button), accent: true);
    static readonly ControlTemplate PlatToggle = Plat(typeof(ToggleButton));

    static UIElement Inhoud(string glyph, string tekst, bool groot, Brush? kleur)
    {
        var sp = new StackPanel { Orientation = groot ? Orientation.Vertical : Orientation.Horizontal };
        sp.Children.Add(new TextBlock
        {
            Text = glyph, FontFamily = Iconen, FontSize = groot ? 21 : 14, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Foreground = kleur ?? Accent, Margin = groot ? new Thickness(0, 2, 0, 4) : new Thickness(0, 0, 7, 0),
        });
        sp.Children.Add(new TextBlock
        {
            Text = tekst, FontSize = groot ? 11.5 : 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
            MaxWidth = groot ? 80 : 180, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Foreground = kleur is null ? Kleuren.Tekst : Brushes.White,
        });
        return sp;
    }

    /// <summary>Ribbon button: large (icon above text) or small (side by side). tip = tooltip.</summary>
    public static Button Knop(string glyph, string tekst, string tip, Action actie, bool groot = true, bool accent = false)
    {
        var b = new Button
        {
            Template = accent ? PlatAccent : PlatKnop, Background = accent ? Accent : Brushes.Transparent, BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1), Padding = groot ? new Thickness(8, 4, 8, 4) : new Thickness(6, 3, 8, 3),
            Margin = new Thickness(1), MinWidth = groot ? 60 : 0, Content = Inhoud(glyph, tekst, groot, accent ? Brushes.White : null),
            ToolTip = tip, Cursor = System.Windows.Input.Cursors.Hand, HorizontalContentAlignment = groot ? HorizontalAlignment.Center : HorizontalAlignment.Left,
        };
        ToolTipService.SetInitialShowDelay(b, 300);
        b.Click += (_, _) => actie();
        return b;
    }

    public static ToggleButton Schakel(string glyph, string tekst, string tip, Action actie, bool groot = true)
    {
        var b = new ToggleButton
        {
            Template = PlatToggle, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1),
            Padding = groot ? new Thickness(8, 4, 8, 4) : new Thickness(6, 3, 8, 3), Margin = new Thickness(1), MinWidth = groot ? 60 : 0,
            Content = Inhoud(glyph, tekst, groot, null), ToolTip = tip, Cursor = System.Windows.Input.Cursors.Hand,
            HorizontalContentAlignment = groot ? HorizontalAlignment.Center : HorizontalAlignment.Left,
        };
        ToolTipService.SetInitialShowDelay(b, 300);
        b.Click += (_, _) => actie();
        return b;
    }

    /// <summary>Plain text button for dialogs.</summary>
    public static Button Tekstknop(string tekst, Action actie, bool accent = false, double breedte = 96)
    {
        var b = new Button
        {
            Template = accent ? PlatAccent : PlatKnop, Background = accent ? Accent : PaneelZacht, BorderBrush = accent ? Accent : Rand,
            BorderThickness = new Thickness(1), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(4, 0, 0, 0), MinWidth = breedte,
            Content = new TextBlock { Text = tekst, Foreground = accent ? Brushes.White : Kleuren.Tekst, FontWeight = accent ? FontWeights.SemiBold : FontWeights.Normal },
            Cursor = System.Windows.Input.Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        b.Click += (_, _) => actie();
        return b;
    }

    /// <summary>Ribbon group: buttons with a grey caption below and a separator line on the right.</summary>
    public static Border Groep(string titel, params UIElement[] knoppen)
    {
        var rij = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var k in knoppen) rij.Children.Add(k);
        var dp = new DockPanel();
        var cap = new TextBlock { Text = titel.ToUpperInvariant(), FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = TekstZacht,
                                  HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) };
        DockPanel.SetDock(cap, Dock.Bottom);
        dp.Children.Add(cap);
        dp.Children.Add(rij);
        return new Border { Child = dp, BorderBrush = Rand, BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(6, 2, 6, 2) };
    }

    /// <summary>Two or three small controls stacked (in a ribbon group).</summary>
    public static StackPanel Stapel(params UIElement[] knoppen)
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var k in knoppen) sp.Children.Add(k);
        return sp;
    }

    /// <summary>Small labelled drop-down for the ribbon.</summary>
    public static StackPanel Keuze(string label, IEnumerable<string> items, string start, Action<string> zet, string tip, double breedte = 120)
    {
        var cb = new ComboBox { ItemsSource = items.ToList(), SelectedItem = start, Width = breedte, Margin = new Thickness(0, 1, 0, 0), ToolTip = tip };
        if (cb.SelectedItem is null) cb.SelectedIndex = 0;
        cb.SelectionChanged += (_, _) => { if (cb.SelectedItem is string s) zet(s); };
        var sp = new StackPanel { Margin = new Thickness(4, 2, 4, 2), VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = TekstZacht });
        sp.Children.Add(cb);
        return sp;
    }

    public static Border Kaart(UIElement inhoud, Brush? achtergrond = null, Brush? rand = null) => new()
    {
        Child = inhoud, Background = achtergrond ?? Paneel, BorderBrush = rand ?? Rand, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 6),
    };

    public static TextBlock Kop(string tekst, double grootte = 14) => new()
    {
        Text = tekst, FontSize = grootte, FontWeight = FontWeights.SemiBold, Foreground = Kleuren.Tekst, Margin = new Thickness(0, 0, 0, 6),
    };

    public static TextBlock Zacht(string tekst) => new()
    {
        Text = tekst, Foreground = TekstZacht, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4),
    };

    /// <summary>Section header for side panels: small caps title with a line.</summary>
    public static UIElement Sectie(string titel)
    {
        var dp = new DockPanel { Margin = new Thickness(0, 8, 0, 6) };
        var t = new TextBlock { Text = titel.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = TekstZacht, Margin = new Thickness(0, 0, 8, 0) };
        dp.Children.Add(t);
        dp.Children.Add(new Border { Height = 1, Background = Rand, VerticalAlignment = VerticalAlignment.Center });
        return dp;
    }

    /// <summary>Small coloured label (badge).</summary>
    public static Border Badge(string tekst, Brush voor, Brush achter) => new()
    {
        Child = new TextBlock { Text = tekst, Foreground = voor, FontSize = 11, FontWeight = FontWeights.SemiBold },
        Background = achter, CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(0, 0, 4, 0),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Window-wide defaults (tabs, lists, inputs) as implicit styles.</summary>
    public static void Toepassen(FrameworkElement root)
    {
        var tab = new Style(typeof(TabItem));
        tab.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 4, 10, 4)));
        root.Resources[typeof(TabItem)] = tab;
        var tb = new Style(typeof(TextBox));
        tb.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(5, 3, 5, 3)));
        tb.Setters.Add(new Setter(Control.BorderBrushProperty, Rand));
        root.Resources[typeof(TextBox)] = tb;
        var lv = new Style(typeof(ListViewItem));
        lv.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(2, 3, 2, 3)));
        root.Resources[typeof(ListViewItem)] = lv;
    }
}
