using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using VakwerkFBD.Core.Learning;
using VakwerkFBD.Core.Model;

namespace VakwerkFBD.App;

/// <summary>Practice for the test (<see cref="Exercises"/>): a random small truss with a question, checked answer, hints one by one and
/// the worked solution; the score is kept while the window is open.</summary>
public sealed class PracticeWindow : Window
{
    static readonly (string Label, ExerciseKind? Kind)[] Soorten =
    {
        ("Mixed", null), ("Support reaction", ExerciseKind.Reaction), ("Member force", ExerciseKind.MemberForce),
        ("Tension or compression", ExerciseKind.TensionOrCompression), ("Stress", ExerciseKind.Stress), ("Buckling (Euler)", ExerciseKind.Buckling),
    };

    readonly Random _rng = new();
    readonly Canvas _tekening = new() { ClipToBounds = true, Background = Stijl.PaneelZacht };
    readonly TextBlock _titel = new() { FontSize = 18, FontWeight = FontWeights.SemiBold };
    readonly TextBlock _vraag = new() { TextWrapping = TextWrapping.Wrap, FontSize = 14, Margin = new Thickness(0, 4, 0, 6) };
    readonly StackPanel _gegeven = new();
    readonly TextBox _antwoord = new() { Width = 130, FontSize = 14, Padding = new Thickness(4, 2, 4, 2), VerticalContentAlignment = VerticalAlignment.Center };
    readonly TextBlock _eenheid = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), FontSize = 14 };
    readonly StackPanel _keuzes = new();
    readonly StackPanel _invoer = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) };
    readonly Border _uitslag = new() { CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 4, 0, 4), Visibility = Visibility.Collapsed };
    readonly TextBlock _uitslagTekst = new() { TextWrapping = TextWrapping.Wrap };
    readonly StackPanel _hints = new();
    readonly StackPanel _uitwerking = new();
    readonly TextBlock _score = new() { Foreground = Stijl.TekstZacht, VerticalAlignment = VerticalAlignment.Center };
    readonly ComboBox _soort = new() { Width = 190 };
    Exercise _e = null!;
    int _hint, _goed, _gedaan;
    bool _beantwoord;

    public PracticeWindow(Window owner)
    {
        Owner = owner;
        Title = Lang.T("Practice for the test");
        Width = 1080;
        Height = 700;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        Icon = AppInfo.Icoon;

        foreach (var (l, _) in Soorten) _soort.Items.Add(Lang.T(l));
        _soort.SelectedIndex = 0;
        _soort.SelectionChanged += (_, _) => Nieuw();
        _antwoord.KeyDown += (_, a) => { if (a.Key == Key.Enter) Controleer(); };
        _uitslag.Child = _uitslagTekst;

        var rechts = new StackPanel();
        var boven = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var nieuw = Stijl.Tekstknop(Lang.T("New exercise"), Nieuw, breedte: 120);
        DockPanel.SetDock(nieuw, Dock.Right);
        boven.Children.Add(nieuw);
        var kies = new StackPanel { Orientation = Orientation.Horizontal };
        kies.Children.Add(new TextBlock { Text = Lang.T("Kind") + ": ", VerticalAlignment = VerticalAlignment.Center });
        kies.Children.Add(_soort);
        kies.Children.Add(new Border { Width = 14 });
        kies.Children.Add(_score);
        boven.Children.Add(kies);
        rechts.Children.Add(boven);
        rechts.Children.Add(_titel);
        rechts.Children.Add(_vraag);
        rechts.Children.Add(_gegeven);
        _invoer.Children.Add(_antwoord);
        _invoer.Children.Add(_eenheid);
        rechts.Children.Add(_invoer);
        rechts.Children.Add(_keuzes);
        var knoppen = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 4) };
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Check answer"), Controleer, accent: true, breedte: 100));
        knoppen.Children.Add(new Border { Width = 8 });
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Hint"), Hint, breedte: 90));
        knoppen.Children.Add(new Border { Width = 8 });
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Show solution"), () => Uitwerking(true), breedte: 130));
        rechts.Children.Add(knoppen);
        rechts.Children.Add(_uitslag);
        rechts.Children.Add(_hints);
        rechts.Children.Add(_uitwerking);

        var grid = new Grid { Margin = new Thickness(10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var links = Kaart(_tekening);
        grid.Children.Add(links);
        var r = Kaart(new ScrollViewer { Content = rechts, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Grid.SetColumn(r, 2);
        grid.Children.Add(r);
        Content = grid;
        Stijl.Toepassen(this);
        _tekening.SizeChanged += (_, _) => Teken();
        Loaded += (_, _) => Nieuw();
    }

    static Border Kaart(UIElement inhoud) => new()
    {
        Child = inhoud, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14, 10, 14, 10),
    };

    void Nieuw()
    {
        var soort = Soorten[Math.Max(0, _soort.SelectedIndex)].Kind ?? (ExerciseKind)_rng.Next(Enum.GetValues<ExerciseKind>().Length);
        _e = Exercises.Generate(_rng.Next(1, int.MaxValue), soort, Lang.Dutch);
        _hint = 0;
        _beantwoord = false;
        _titel.Text = _e.Title;
        _vraag.Text = _e.Question;
        _gegeven.Children.Clear();
        foreach (var g in _e.Given) _gegeven.Children.Add(new TextBlock { Text = g, Foreground = Stijl.TekstZacht, TextWrapping = TextWrapping.Wrap });
        _keuzes.Children.Clear();
        bool keuze = _e.Choices is not null;
        _invoer.Visibility = keuze ? Visibility.Collapsed : Visibility.Visible;
        if (keuze)
            for (int i = 0; i < _e.Choices!.Count; i++)
                _keuzes.Children.Add(new RadioButton { Content = _e.Choices[i], Tag = i, GroupName = "k", Margin = new Thickness(0, 3, 0, 3), FontSize = 14 });
        _antwoord.Text = "";
        _eenheid.Text = _e.Unit;
        _uitslag.Visibility = Visibility.Collapsed;
        _hints.Children.Clear();
        _uitwerking.Children.Clear();
        Score();
        Teken();
        if (!keuze) _antwoord.Focus();
    }

    void Controleer()
    {
        string invoer = _e.Choices is null ? _antwoord.Text
            : _keuzes.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag?.ToString() ?? "";
        if (invoer.Trim() == "" || (_e.Choices is null && !Exercises.TryNumber(invoer, out _)))
        {
            Melding(Lang.T(_e.Choices is null ? "Type a number (a comma or a point both work)." : "Choose an answer."), Stijl.Let, Stijl.LetZacht);
            return;
        }
        bool ok = Exercises.Check(_e, invoer);
        if (!_beantwoord) { _gedaan++; if (ok) _goed++; _beantwoord = true; }
        Score();
        if (ok) Melding(Lang.T("Right!") + "  " + _e.AnswerText, Stijl.Goed, Stijl.GoedZacht);
        else
        {
            string tip = "";
            if (_e.Choices is null && Exercises.TryNumber(invoer, out double v) && Math.Abs(v + _e.Answer) <= Math.Max(0.02 * Math.Abs(_e.Answer), _e.AbsTolerance) && Math.Abs(_e.Answer) > 1e-9)
                tip = "  " + Lang.T("The size is right, the sign is not: tension or compression?");
            else if (_e.Choices is null && Exercises.TryNumber(invoer, out double w) && Math.Abs(_e.Answer) > 1e-9 &&
                     new[] { 1000.0, 0.001 }.Any(f => Math.Abs(w - _e.Answer * f) <= 0.02 * Math.Abs(_e.Answer * f)))
                tip = "  " + Lang.T("A factor 1000 off: check the units.");
            Melding(Lang.T("Not right yet.") + tip + "  " + Lang.T("Try again, take a hint or look at the solution."), Stijl.Fout, Stijl.FoutZacht);
        }
    }

    void Melding(string tekst, Brush voor, Brush achter)
    {
        _uitslagTekst.Text = tekst;
        _uitslagTekst.Foreground = voor;
        _uitslag.Background = achter;
        _uitslag.Visibility = Visibility.Visible;
    }

    void Hint()
    {
        if (_hint >= _e.Hints.Count) { Uitwerking(false); return; }
        if (_hint == 0) _hints.Children.Add(Stijl.Sectie(Lang.T("Hints")));
        _hints.Children.Add(new TextBlock { Text = $"{_hint + 1}. {_e.Hints[_hint]}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
        _hint++;
    }

    void Uitwerking(bool telt)
    {
        if (_uitwerking.Children.Count > 0) return;
        if (telt && !_beantwoord) { _gedaan++; _beantwoord = true; Score(); }
        _uitwerking.Children.Add(Stijl.Sectie(Lang.T("Worked solution")));
        foreach (var s in _e.Solution)
            _uitwerking.Children.Add(new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12.5, Margin = new Thickness(0, 2, 0, 2) });
        _uitwerking.Children.Add(new TextBlock { Text = Lang.T("Answer") + ": " + _e.AnswerText, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
    }

    void Score() => _score.Text = string.Format(CultureInfo.InvariantCulture, Lang.T("{0} of {1} right"), _goed, _gedaan);

    /// <summary>The truss with node names, supports, loads in kN and the sizes; the asked member or node in orange.</summary>
    void Teken()
    {
        _tekening.Children.Clear();
        if (_e is null || _tekening.ActualWidth < 50) return;
        var t = _e.Truss;
        var pts = t.NodeNames.ToDictionary(n => n, n => t.P(n));
        double x0 = pts.Values.Min(p => p.X), x1 = pts.Values.Max(p => p.X), y0 = pts.Values.Min(p => p.Y), y1 = pts.Values.Max(p => p.Y);
        double w = _tekening.ActualWidth, h = _tekening.ActualHeight;
        double s = Math.Min((w - 120) / Math.Max(x1 - x0, 1e-6), (h - 170) / Math.Max(y1 - y0, 1e-6));
        Point P(Vec3 p) => new(60 + (p.X - x0) * s + (w - 120 - (x1 - x0) * s) / 2, h - 80 - (p.Y - y0) * s);
        var oranje = Kleuren.B("#e67e22");
        var inkt = Kleuren.B("#2c3e50");
        var ci = CultureInfo.InvariantCulture;
        void Tekst(string txt, double x, double y, Brush b, double fs = 13, bool vet = false)
        {
            var tb = new TextBlock { Text = txt, Foreground = b, FontSize = fs, FontWeight = vet ? FontWeights.SemiBold : FontWeights.Normal };
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(tb, x - tb.DesiredSize.Width / 2); Canvas.SetTop(tb, y - tb.DesiredSize.Height / 2);
            _tekening.Children.Add(tb);
        }
        foreach (var m in t.Members)
        {
            var a = P(pts[m.A]); var b = P(pts[m.B]);
            bool doel = _e.Member == m;
            _tekening.Children.Add(new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = doel ? oranje : inkt, StrokeThickness = doel ? 5 : 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        }
        foreach (var (n, p) in pts)
        {
            var q = P(p);
            if (t.SupportsByNode.TryGetValue(n, out var soort))
            {
                var drie = new Polygon { Points = new PointCollection { new(q.X, q.Y + 4), new(q.X - 11, q.Y + 22), new(q.X + 11, q.Y + 22) }, Fill = Kleuren.B("#9aa5b1"), Stroke = Kleuren.B("#4d5a66") };
                _tekening.Children.Add(drie);
                if (soort.StartsWith("rol"))
                    foreach (double dx in new[] { -6.0, 6.0 })
                    {
                        var wiel = new Ellipse { Width = 6, Height = 6, Stroke = Kleuren.B("#4d5a66"), Fill = Brushes.White };
                        Canvas.SetLeft(wiel, q.X + dx - 3); Canvas.SetTop(wiel, q.Y + 23); _tekening.Children.Add(wiel);
                    }
                else _tekening.Children.Add(new Line { X1 = q.X - 15, Y1 = q.Y + 23, X2 = q.X + 15, Y2 = q.Y + 23, Stroke = Kleuren.B("#4d5a66"), StrokeThickness = 2 });
            }
            if (t.Loads.TryGetValue(n, out var f) && f.Length > 1e-9)
            {
                _tekening.Children.Add(new Line { X1 = q.X, Y1 = q.Y - 60, X2 = q.X, Y2 = q.Y - 10, Stroke = Kleuren.B("#c0392b"), StrokeThickness = 2.5 });
                _tekening.Children.Add(new Polygon { Points = new PointCollection { new(q.X - 6, q.Y - 16), new(q.X + 6, q.Y - 16), new(q.X, q.Y - 6) }, Fill = Kleuren.B("#c0392b") });
                Tekst($"{(-f.Y).ToString("0.##", ci)} kN", q.X, q.Y - 70, Kleuren.B("#c0392b"), 13, true);
            }
            bool doel = _e.Node == n;
            var bol = new Ellipse { Width = doel ? 14 : 10, Height = doel ? 14 : 10, Fill = Brushes.White, Stroke = doel ? oranje : inkt, StrokeThickness = doel ? 3 : 1.6 };
            Canvas.SetLeft(bol, q.X - bol.Width / 2); Canvas.SetTop(bol, q.Y - bol.Height / 2);
            _tekening.Children.Add(bol);
            bool onderin = Math.Abs(p.Y - y0) < 1e-9;
            Tekst(n, q.X + (onderin ? -14 : 14), q.Y + (onderin ? 14 : -14), inkt, 14, true);
        }
        // sizes: the x positions of the nodes along the bottom, the height on the right
        var xs = pts.Values.Select(p => Math.Round(p.X, 6)).Distinct().OrderBy(x => x).ToList();
        double ym = h - 34;
        for (int i = 0; i + 1 < xs.Count; i++)
        {
            double a = P(new Vec3(xs[i], y0, 0)).X, b = P(new Vec3(xs[i + 1], y0, 0)).X;
            _tekening.Children.Add(new Line { X1 = a, Y1 = ym, X2 = b, Y2 = ym, Stroke = Stijl.TekstZacht, StrokeThickness = 1 });
            foreach (double x in new[] { a, b }) _tekening.Children.Add(new Line { X1 = x, Y1 = ym - 5, X2 = x, Y2 = ym + 5, Stroke = Stijl.TekstZacht, StrokeThickness = 1 });
            Tekst($"{(xs[i + 1] - xs[i]).ToString("0.##", ci)} m", (a + b) / 2, ym - 10, Stijl.TekstZacht, 12);
        }
        if (y1 - y0 > 1e-9)
        {
            double xr = w - 30, a = P(new Vec3(x0, y0, 0)).Y, b = P(new Vec3(x0, y1, 0)).Y;
            _tekening.Children.Add(new Line { X1 = xr, Y1 = a, X2 = xr, Y2 = b, Stroke = Stijl.TekstZacht, StrokeThickness = 1 });
            Tekst($"{(y1 - y0).ToString("0.##", ci)} m", xr - 4, (a + b) / 2 - 10, Stijl.TekstZacht, 12);
        }
    }
}
