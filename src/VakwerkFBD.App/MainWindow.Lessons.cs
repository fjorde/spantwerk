using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VakwerkFBD.App;

/// <summary>Learning, a part of its own (the Learn tab and the start screen): the lesson material "How it is calculated", practice,
/// the practice test with a grade and the guided tour.</summary>
public partial class MainWindow
{
    TabControl? _lint;
    TourWindow? _tour;

    void DlgLesstof()
    {
        if (_t.Members.Count > 0 && _r is null) Oplossen(true);
        new LessonWindow(this, _t, _r, _design, _as, _labels).Show();
    }

    void DlgOefenen() => new PracticeWindow(this).Show();

    void DlgOefentoets() => new PracticeWindow(this, toets: true).Show();

    void DlgFaq() => new FaqWindow(this).Show();

    void Rondleiding()
    {
        if (_tour is { IsLoaded: true }) { _tour.Activate(); return; }
        _tour = new TourWindow(this, TourStappen());
        _tour.Show();
    }

    internal void ToonTab(int i) { if (_lint is not null && i >= 0 && i < _lint.Items.Count) _lint.SelectedIndex = i; }

    List<TourWindow.Stap> TourStappen()
    {
        static string T(string en, string nl) => Lang.Dutch ? nl : en;
        return new()
        {
            new(T("Welcome", "Welkom"), T("This tour shows the way from an idea to a built truss, in ten steps. Each step opens the right tab of the ribbon; 'Do it for me' does the step on the open model.",
                                       "Deze rondleiding laat in tien stappen de weg zien van een idee naar een gebouwd spant. Elke stap opent het goede tabblad van het lint; 'Doe het voor mij' voert de stap uit op het open model."),
                0, T("Open the KUBO template", "Open het KUBO-sjabloon"), () => NieuwProject("KUBO")),
            new(T("Draw", "Tekenen"), T("Design tab: Node places nodes, Member connects two nodes. Symmetry (M) mirrors what you draw, Auto members (A) connects the nodes for you. Right-drag pans, the wheel zooms.",
                                     "Tabblad Vakwerk: Knoop zet knopen, Staaf verbindt twee knopen. Symmetrie (M) spiegelt wat je tekent, Automatische staven (A) verbindt de knopen voor je. Rechts slepen schuift, het wiel zoomt."),
                0, null, null),
            new(T("Supports and load", "Opleggingen en last"), T("Choose Support or Load and click a node. Analysis > Test load puts the test load of the project (70 kg for KUBO) on the load point.",
                                                              "Kies Oplegging of Last en klik een knoop. Berekenen > Testlast zet de testlast van het project (70 kg bij KUBO) op het lastpunt."),
                1, T("Test load", "Testlast"), DlgTestlast),
            new(T("Solve (F5)", "Oplossen (F5)"), T("The member forces (red tension, blue compression), the support reactions and the deflection. Model check tells whether the truss is statically determinate.",
                                                 "De staafkrachten (rood trek, blauw druk), de oplegreacties en de doorbuiging. Modelcontrole zegt of het vakwerk statisch bepaald is."),
                1, T("Solve", "Oplossen"), () => Oplossen()),
            new(T("Optimize (F6)", "Optimaliseren (F6)"), T("Every member gets the lightest profile in steel or aluminium that passes all checks with the safety factor: yielding, buckling, plate buckling, bolts and the length of the sheet.",
                                                         "Elke staaf krijgt het lichtste profiel in staal of aluminium dat alle toetsen haalt met de veiligheidsfactor: vloeien, knik, plooien, bouten en de lengte van de plaat."),
                2, T("Optimize", "Optimaliseren"), DlgOptimaliseer),
            new(T("Look at it", "Bekijken"), T("View tab: colour by utilisation shows a heat map from green (easy) to red (critical). 3D shows the profiles at their real size.",
                                            "Tabblad Beeld: kleuren naar benutting geeft een warmtekaart van groen (makkelijk) tot rood (kritiek). 3D toont de profielen op ware grootte."),
                3, null, null),
            new(T("Checks", "Toetsen"), T("Analysis > Checks: every check in one overview, with the governing one first: members, member ends, splices, node bolts, deflection with bolt slip and stability.",
                                       "Berekenen > Toetsen: alle toetsen in één overzicht, de maatgevende eerst: staven, staafeinden, verlengingen, knoopbouten, doorbuiging met boutspeling en stabiliteit."),
                1, T("Open the checks", "Open de toetsen"), DlgToetsen),
            new(T("Test day", "Testdag"), T("Analysis > Test day: what the test will show. The failure load as a range over 200 built copies, the deflection with bolt slip and the requirements. After the test you enter the result and your tensile tests there.",
                                         "Berekenen > Testdag: wat de test zal laten zien. De bezwijklast als bandbreedte over 200 gebouwde exemplaren, de doorbuiging met boutspeling en de eisen. Na de test vul je daar het resultaat en je trekproeven in."),
                1, T("Open test day", "Open de testdag"), DlgTestdag),
            new(T("Build it", "Bouwen"), T("Report tab: the calculation report, the bill of materials and cutting list, the assembly guide with the measuring plan, workshop drawings A3 and, on a PC with SolidWorks, the bolted SolidWorks model.",
                                        "Tabblad Rapport: het rekenverslag, de stuklijst en snijlijst, de montagehandleiding met het meetplan, werktekeningen A3 en, op een pc met SolidWorks, het geboute SolidWorks-model."),
                4, T("Assembly guide", "Montagehandleiding"), Montagehandleiding),
            new(T("Learn", "Leren"), T("Learn tab: 'How it is calculated' explains the theory with numbers from your own design, Practice gives exercises with hints and worked solutions, and the Practice test asks ten questions and gives a grade. Good luck!",
                                    "Tabblad Leren: 'Zo wordt er gerekend' legt de theorie uit met getallen uit je eigen ontwerp, Oefenen geeft opgaven met hints en uitwerkingen, en de Oefentoets stelt tien vragen en geeft een cijfer. Succes!"),
                5, T("Start practising", "Begin met oefenen"), DlgOefenen),
        };
    }
}

/// <summary>Guided tour: a small window next to the main window that walks through the program step by step.</summary>
public sealed class TourWindow : Window
{
    public sealed record Stap(string Titel, string Tekst, int Tab, string? Actie, Action? Doe);

    readonly MainWindow _hoofd;
    readonly List<Stap> _stappen;
    readonly TextBlock _nr = new() { Foreground = Stijl.TekstZacht, FontSize = 12 };
    readonly TextBlock _titel = new() { FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
    readonly TextBlock _tekst = new() { TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
    readonly Button _doe;
    readonly Button _vorige, _volgende;
    readonly StackPanel _bolletjes = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 8) };
    int _i;

    static string T(string en, string nl) => Lang.Dutch ? nl : en;

    public TourWindow(MainWindow owner, List<Stap> stappen)
    {
        Owner = owner;
        _hoofd = owner;
        _stappen = stappen;
        Title = T("Tour", "Rondleiding");
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = Stijl.Paneel;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13.5;
        Icon = AppInfo.Icoon;
        _doe = Stijl.Tekstknop("", () => { try { _stappen[_i].Doe?.Invoke(); } catch (Exception) { /* the step's own window reports problems */ } }, breedte: 200);
        _vorige = Stijl.Tekstknop(T("Previous", "Vorige"), () => Ga(_i - 1), breedte: 90);
        _volgende = Stijl.Tekstknop(T("Next", "Volgende"), () => { if (_i < _stappen.Count - 1) Ga(_i + 1); else Close(); }, accent: true, breedte: 90);

        var sp = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
        sp.Children.Add(_nr);
        sp.Children.Add(_titel);
        sp.Children.Add(_tekst);
        sp.Children.Add(_bolletjes);
        var doeRij = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        doeRij.Children.Add(_doe);
        sp.Children.Add(doeRij);
        var onder = new DockPanel();
        var nav = new StackPanel { Orientation = Orientation.Horizontal };
        nav.Children.Add(_vorige);
        nav.Children.Add(new Border { Width = 8 });
        nav.Children.Add(_volgende);
        DockPanel.SetDock(nav, Dock.Right);
        onder.Children.Add(nav);
        onder.Children.Add(Stijl.Tekstknop(T("Close", "Sluiten"), Close, breedte: 90));
        sp.Children.Add(onder);
        Content = sp;
        Stijl.Toepassen(this);
        Loaded += (_, _) =>
        {
            // bottom right of the main window, out of the way of the drawing
            Left = owner.Left + Math.Max(0, owner.ActualWidth - ActualWidth - 30);
            Top = owner.Top + Math.Max(0, owner.ActualHeight - ActualHeight - 50);
            Ga(0);
        };
    }

    void Ga(int i)
    {
        _i = Math.Clamp(i, 0, _stappen.Count - 1);
        var s = _stappen[_i];
        _nr.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, T("Step {0} of {1}", "Stap {0} van {1}"), _i + 1, _stappen.Count);
        _titel.Text = s.Titel;
        _tekst.Text = s.Tekst;
        _doe.Content = s.Actie is null ? "" : T("Do it for me: ", "Doe het voor mij: ") + s.Actie;
        _doe.Visibility = s.Actie is null ? Visibility.Collapsed : Visibility.Visible;
        if (_doe.Visibility == Visibility.Visible) _doe.Width = double.NaN;
        _vorige.IsEnabled = _i > 0;
        _volgende.Content = _i == _stappen.Count - 1 ? T("Finish", "Klaar") : T("Next", "Volgende");
        _bolletjes.Children.Clear();
        for (int k = 0; k < _stappen.Count; k++)
            _bolletjes.Children.Add(new Border { Width = k == _i ? 18 : 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 5, 0), Background = k <= _i ? Stijl.Accent : Stijl.Rand });
        _hoofd.ToonTab(s.Tab);
    }
}
