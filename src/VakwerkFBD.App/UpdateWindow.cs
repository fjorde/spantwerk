using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VakwerkFBD.App;

/// <summary>The "update available" window: a header with the versions, what is new as a list, and the buttons. After "Update now"
/// the same window shows the download progress; the caller does the work through <see cref="Download"/>.</summary>
public sealed class UpdateWindow : Window
{
    public enum Choice { Later, Skip, Install }
    public Choice Result { get; private set; } = Choice.Later;

    /// <summary>Called after "Update now": downloads with the given progress (0..1, text); true = ready to install.</summary>
    public Func<IProgress<(double frac, string text)>, Task<bool>>? Download { get; set; }
    /// <summary>Called first after "Update now": asks to save unsaved work; false = stay.</summary>
    public Func<bool>? MaySave { get; set; }

    readonly StackPanel _knoppen = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    readonly Button _overslaan;
    readonly Border _voortgang;
    readonly ProgressBar _balk = new() { Height = 8, Minimum = 0, Maximum = 1, Foreground = Stijl.Accent, Background = Stijl.Hover, BorderThickness = new Thickness(0) };
    readonly TextBlock _voortgangTekst = new() { Foreground = Stijl.TekstZacht, FontSize = 12, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };

    static string L(string en, string nl) => Lang.Dutch ? nl : en;

    public UpdateWindow(Window? owner, string huidig, string nieuw, string notes)
    {
        Title = L("Update available", "Update beschikbaar");
        Width = 520; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = owner is not null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        if (owner is not null && owner.IsLoaded) Owner = owner;
        Background = Stijl.Paneel;
        if (AppInfo.Icoon is ImageSource ic) Icon = ic;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;

        var root = new DockPanel();

        // ---- header: icon, title, versions
        var kop = new Grid { Background = Stijl.Kopbalk };
        kop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        kop.ColumnDefinitions.Add(new ColumnDefinition());
        var icoon = new Border
        {
            Width = 48, Height = 48, CornerRadius = new CornerRadius(10), Background = Stijl.Accent, Margin = new Thickness(22, 20, 14, 20),
            Child = new TextBlock { Text = "", FontFamily = Stijl.Iconen, FontSize = 24, Foreground = Brushes.White,
                                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        if (AppInfo.Icoon is ImageSource logo) icoon.Child = new Image { Source = logo, Width = 34, Height = 34 };
        kop.Children.Add(icoon);
        var titels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0) };
        titels.Children.Add(new TextBlock { Text = L($"Spantwerk {nieuw} is available", $"Spantwerk {nieuw} is beschikbaar"),
                                            FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
        var versies = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        versies.Children.Add(Stijl.Badge(L("you have ", "jij hebt ") + huidig, Stijl.KopbalkTekst, Kleuren.B("#ffffff", 0.12)));
        versies.Children.Add(new TextBlock { Text = "", FontFamily = Stijl.Iconen, FontSize = 12, Foreground = Stijl.KopbalkTekst,
                                             VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0) });
        versies.Children.Add(Stijl.Badge(L("new ", "nieuw ") + nieuw, Brushes.White, Stijl.Accent));
        titels.Children.Add(versies);
        Grid.SetColumn(titels, 1);
        kop.Children.Add(titels);
        DockPanel.SetDock(kop, Dock.Top);
        root.Children.Add(kop);

        // ---- buttons
        var onder = new Grid { Background = Stijl.PaneelZacht };
        var lijn = new Border { BorderBrush = Stijl.Rand, BorderThickness = new Thickness(0, 1, 0, 0) };
        onder.Children.Add(lijn);
        var knoprij = new DockPanel { Margin = new Thickness(18, 12, 18, 12), LastChildFill = false };
        _overslaan = new Button
        {
            Content = new TextBlock { Text = L("Skip this version", "Deze versie overslaan"), Foreground = Stijl.TekstZacht, TextDecorations = TextDecorations.Underline },
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand, Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center, Template = KaleKnop(),
        };
        _overslaan.Click += (_, _) => { Result = Choice.Skip; Close(); };
        DockPanel.SetDock(_overslaan, Dock.Left);
        knoprij.Children.Add(_overslaan);
        _knoppen.Children.Add(Stijl.Tekstknop(L("Later", "Later"), () => { Result = Choice.Later; Close(); }, false, 90));
        _knoppen.Children.Add(Stijl.Tekstknop(L("Update now", "Nu bijwerken"), Bijwerken, true, 130));
        DockPanel.SetDock(_knoppen, Dock.Right);
        knoprij.Children.Add(_knoppen);
        onder.Children.Add(knoprij);
        DockPanel.SetDock(onder, Dock.Bottom);
        root.Children.Add(onder);

        // ---- body: what is new, reassurance, progress
        var body = new StackPanel { Margin = new Thickness(22, 16, 22, 14) };
        body.Children.Add(Stijl.Sectie(L("What's new", "Wat is er nieuw")));
        var punten = Punten(notes);
        var lijst = new StackPanel();
        foreach (var p in punten)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(new TextBlock { Text = "", FontFamily = Stijl.Iconen, FontSize = 12, Foreground = Stijl.Goed, Margin = new Thickness(0, 3, 0, 0) });
            var t = new TextBlock { Text = p, TextWrapping = TextWrapping.Wrap, Foreground = Kleuren.Tekst, LineHeight = 19 };
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            lijst.Children.Add(g);
        }
        if (punten.Count == 0) lijst.Children.Add(Stijl.Zacht(L("Improvements and fixes.", "Verbeteringen en oplossingen.")));
        body.Children.Add(new ScrollViewer { Content = lijst, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var info = new Border
        {
            Background = Stijl.AccentZacht, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 10, 0, 0),
            Child = Rij("", L("Spantwerk closes, installs the new version and starts again. Your projects and settings are kept.",
                                   "Spantwerk sluit, installeert de nieuwe versie en start opnieuw. Je projecten en instellingen blijven bewaard."), Stijl.AccentDonker),
        };
        body.Children.Add(info);

        var vsp = new StackPanel();
        vsp.Children.Add(_balk);
        vsp.Children.Add(_voortgangTekst);
        _voortgang = new Border { Child = vsp, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
        body.Children.Add(_voortgang);
        root.Children.Add(body);

        Content = root;
    }

    static UIElement Rij(string glyph, string tekst, Brush kleur)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(new TextBlock { Text = glyph, FontFamily = Stijl.Iconen, FontSize = 13, Foreground = kleur, Margin = new Thickness(0, 2, 0, 0) });
        var t = new TextBlock { Text = tekst, TextWrapping = TextWrapping.Wrap, Foreground = kleur, FontSize = 12.5 };
        Grid.SetColumn(t, 1);
        g.Children.Add(t);
        return g;
    }

    static ControlTemplate KaleKnop()
    {
        var t = new ControlTemplate(typeof(Button));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        t.VisualTree = cp;
        return t;
    }

    /// <summary>The release text as a list: "- " lines are items (indented lines continue them). With "## English" and
    /// "## Nederlands" sections the one in the interface language is shown; a "New in ..." line is left out.</summary>
    public static List<string> Punten(string notes)
    {
        var regels = notes.Replace("\r", "").Split('\n').ToList();
        // pick the language section when there are several
        var koppen = regels.Select((r, i) => (r, i)).Where(x => x.r.TrimStart().StartsWith("## ")).ToList();
        if (koppen.Count > 1)
        {
            bool IsNl(string k) => k.Contains("Nederlands", StringComparison.OrdinalIgnoreCase) || k.Trim().EndsWith(" NL", StringComparison.OrdinalIgnoreCase);
            var kies = koppen.FirstOrDefault(k => IsNl(k.r) == Lang.Dutch);
            if (kies.r is not null)
            {
                int eind = koppen.Where(k => k.i > kies.i).Select(k => k.i).DefaultIfEmpty(regels.Count).First();
                regels = regels.Skip(kies.i + 1).Take(eind - kies.i - 1).ToList();
            }
        }
        var uit = new List<string>();
        foreach (var r0 in regels)
        {
            var r = r0.TrimEnd();
            var t = r.Trim();
            if (t.Length == 0 || t.StartsWith("## ")) continue;
            if (t.StartsWith("- ") || t.StartsWith("* ")) uit.Add(t[2..].Trim());
            else if (uit.Count > 0 && r.StartsWith(" ")) uit[^1] += " " + t;
            else if (!t.StartsWith("New in", StringComparison.OrdinalIgnoreCase) && !t.StartsWith("Nieuw in", StringComparison.OrdinalIgnoreCase)) uit.Add(t);
        }
        return uit;
    }

    async void Bijwerken()
    {
        if (MaySave is not null && !MaySave()) return;
        if (Download is null) { Result = Choice.Install; Close(); return; }
        foreach (UIElement k in _knoppen.Children) k.IsEnabled = false;
        _overslaan.IsEnabled = false;
        _voortgang.Visibility = Visibility.Visible;
        _voortgangTekst.Foreground = Stijl.TekstZacht;
        _balk.Foreground = Stijl.Accent;
        _balk.IsIndeterminate = true;
        var p = new Progress<(double frac, string text)>(x =>
        {
            _balk.IsIndeterminate = x.frac <= 0;
            _balk.Value = Math.Clamp(x.frac, 0, 1);
            _voortgangTekst.Text = x.text;
        });
        bool ok;
        try { ok = await Download(p); }
        catch (Exception) { ok = false; }
        if (ok) { Result = Choice.Install; Close(); return; }
        foreach (UIElement k in _knoppen.Children) k.IsEnabled = true;
        _overslaan.IsEnabled = true;
        _balk.IsIndeterminate = false;
        _balk.Value = 0;
        _balk.Foreground = Stijl.Fout;
    }

    /// <summary>Shows an error under the progress bar (the buttons are back so the user can try again or close).</summary>
    public void Fout(string tekst)
    {
        _voortgang.Visibility = Visibility.Visible;
        _voortgangTekst.Text = tekst;
        _voortgangTekst.Foreground = Stijl.Fout;
    }
}
