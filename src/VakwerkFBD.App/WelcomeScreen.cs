using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;

namespace VakwerkFBD.App;

/// <summary>Start screen (in the style of a CAD welcome dialog): create, project templates, simulations, truss types, recent files.</summary>
public class WelcomeScreen : Grid
{
    public event Action<int>? NewModel;
    public event Action<string>? Template;
    public event Action<string?>? Generator;
    public event Action? OpenFile;
    public event Action<string>? OpenRecent;
    public event Action<string?>? SimulationLab;
    /// <summary>Learn part: "lesson", "practice", "test", "tour" or "faq".</summary>
    public event Action<string>? Learn;
    public event Action? Close;

    readonly StackPanel _recent = new();

    public WelcomeScreen()
    {
        Background = Stijl.Venster;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });

        // ------------------------------------------------ sidebar
        var zij = new DockPanel { Background = Stijl.Kopbalk };
        var top = new StackPanel { Margin = new Thickness(22, 26, 18, 10) };
        top.Children.Add(new Image { Source = AppInfo.Icoon, Width = 64, Height = 64, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) });
        top.Children.Add(new TextBlock { Text = AppInfo.Naam, Foreground = Brushes.White, FontSize = 26, FontWeight = FontWeights.SemiBold });
        top.Children.Add(new TextBlock { Text = AppInfo.Ondertitel, Foreground = Stijl.KopbalkTekst, Opacity = 0.75, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        top.Children.Add(new TextBlock { Text = "Version " + AppInfo.Versie, Foreground = Stijl.KopbalkTekst, Opacity = 0.5, FontSize = 11, Margin = new Thickness(0, 6, 0, 24) });
        top.Children.Add(Zijknop(Stijl.INieuw, "New 2D truss", () => NewModel?.Invoke(2)));
        top.Children.Add(Zijknop(Stijl.I3D, "New 3D truss", () => NewModel?.Invoke(3)));
        top.Children.Add(Zijknop(Stijl.IOpenen, "Open project...", () => OpenFile?.Invoke()));
        top.Children.Add(Zijknop(Stijl.ILab, "Simulation lab", () => SimulationLab?.Invoke(null)));
        top.Children.Add(Zijknop(Stijl.IInfo, "How it works", () => new HowItWorksDialog(Window.GetWindow(this)!).ShowDialog()));
        DockPanel.SetDock(top, Dock.Top);
        zij.Children.Add(top);
        var vink = new CheckBox
        {
            Content = new TextBlock { Text = "Show this screen at start-up", Foreground = Stijl.KopbalkTekst },
            IsChecked = AppSettings.Current.ShowWelcome, Margin = new Thickness(22, 0, 12, 18), VerticalAlignment = VerticalAlignment.Bottom,
        };
        vink.Click += (_, _) => { AppSettings.Current.ShowWelcome = vink.IsChecked == true; AppSettings.Current.Save(); };
        DockPanel.SetDock(vink, Dock.Bottom);
        zij.Children.Add(vink);
        var taalRij = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(22, 0, 12, 14) };
        taalRij.Children.Add(new TextBlock { Text = "Language", Foreground = Stijl.KopbalkTekst, Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        taalRij.Children.Add(TaalKnop.Maak(donker: true));
        DockPanel.SetDock(taalRij, Dock.Bottom);
        zij.Children.Add(taalRij);
        zij.Children.Add(new Border());
        Children.Add(zij);

        // ------------------------------------------------ main content
        var inhoud = new StackPanel { Margin = new Thickness(36, 26, 24, 26) };
        var kop = new DockPanel();
        var sluit = Stijl.Tekstknop("Go to the editor  →", () => Close?.Invoke(), accent: true, breedte: 150);
        DockPanel.SetDock(sluit, Dock.Right);
        kop.Children.Add(sluit);
        var titels = new StackPanel();
        titels.Children.Add(new TextBlock { Text = "Welcome", FontSize = 28, FontWeight = FontWeights.SemiBold, Foreground = Kleuren.Tekst });
        titels.Children.Add(new TextBlock { Text = "Design, calculate and optimize the lightest truss for your project.", Foreground = Stijl.TekstZacht, FontSize = 14 });
        kop.Children.Add(titels);
        inhoud.Children.Add(kop);

        inhoud.Children.Add(Kop("Create"));
        var maak = new WrapPanel();
        maak.Children.Add(Tegel(Stijl.IStaaf, "Build your own truss", "Empty 2D drawing: place nodes, connect members, use symmetry and auto members.", () => NewModel?.Invoke(2)));
        maak.Children.Add(Tegel(Stijl.I3D, "3D truss", "Empty 3D model; or draw in 2D and use '2D to 3D'.", () => NewModel?.Invoke(3)));
        maak.Children.Add(Tegel(Stijl.IGenerator, "Truss generator", "Warren, Pratt, Howe, K-truss, Fink or arch with your own span and height.", () => Generator?.Invoke(null)));
        maak.Children.Add(Tegel(Stijl.IOpenen, "Open a project", "A .vwp file from Spantwerk or VakwerkFBD.", () => OpenFile?.Invoke()));
        inhoud.Children.Add(maak);

        inhoud.Children.Add(Kop("Learn  (theory, practice and a practice test with a grade)"));
        var leer = new WrapPanel();
        leer.Children.Add(Tegel(Stijl.IInfo, "How it is calculated", "The theory in chapters: equilibrium, method of joints and sections, stress, buckling, bolts.", () => Learn?.Invoke("lesson")));
        leer.Children.Add(Tegel(Stijl.IRekenen, "Practice", "A new small truss each time with a question, hints and the worked solution.", () => Learn?.Invoke("practice")));
        leer.Children.Add(Tegel(Stijl.IRapport, "Practice test", "Ten questions, no hints, then your score, a grade and the worked solutions.", () => Learn?.Invoke("test")));
        leer.Children.Add(Tegel(Stijl.IPlay, "Tour", "From an idea to a built truss in ten steps, on the KUBO template.", () => Learn?.Invoke("tour")));
        leer.Children.Add(Tegel(Stijl.IInfo, "Questions", "Frequently asked questions with a search box: getting started, calculation, F6, joints, making it.", () => Learn?.Invoke("faq")));
        inhoud.Children.Add(leer);

        inhoud.Children.Add(Kop("Build from a project template  (SEM1, with the requirements of the project booklet)"));
        var proj = new WrapPanel();
        foreach (var (naam, tekst) in new[]
                 {
                     ("KUBO", "Greenhouse roof truss over a 900 × 700 mm free space, heating element of 70 kg in the middle."),
                     ("Octatube", "Roof with a cantilever; 70 kg hangs from a carabiner at the tip."),
                     ("Mammoet", "Quay crane that lifts 70 kg over the water; the base plate is the only support."),
                 })
            proj.Children.Add(Projectkaart(naam, tekst, "Open template", () => Template?.Invoke(naam)));
        inhoud.Children.Add(proj);

        inhoud.Children.Add(Kop("Simulations  (test profiles, search the lightest layout)"));
        var sim = new WrapPanel();
        foreach (var naam in Requirements.ProjectNames)
            sim.Children.Add(Projectkaart(naam + " simulation", "Load the project truss with strip, L, U, box, 2L or 2U profiles in steel or aluminium, compare mass, " +
                                                              "failure load and efficiency, or let the lab search all layouts.", "Open in the lab", () => SimulationLab?.Invoke(naam), naam, simulatie: true));
        inhoud.Children.Add(sim);

        inhoud.Children.Add(Kop("Truss types"));
        var chips = new WrapPanel();
        foreach (var t in Generators.Types)
        {
            var b = Stijl.Tekstknop(t, () => Generator?.Invoke(t), breedte: 0);
            b.Margin = new Thickness(0, 0, 6, 6);
            chips.Children.Add(b);
        }
        inhoud.Children.Add(chips);
        var sv = new ScrollViewer { Content = inhoud, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        SetColumn(sv, 1);
        Children.Add(sv);

        // ------------------------------------------------ recent files
        var rechts = new Border { Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1, 0, 0, 0) };
        var rsp = new StackPanel { Margin = new Thickness(20, 28, 20, 20) };
        rsp.Children.Add(new TextBlock { Text = "Recent", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
        rsp.Children.Add(_recent);
        rsp.Children.Add(new Border { Height = 1, Background = Stijl.Rand, Margin = new Thickness(0, 16, 0, 12) });
        rsp.Children.Add(new TextBlock { Text = "Tips", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        foreach (var tip in new[]
                 {
                     "Press M to switch the symmetry line on: everything you draw is mirrored.",
                     "Place a few nodes and press A (Auto members) to connect them.",
                     "Colour by Utilisation shows where the weak spots are.",
                     "Optimize (F6) compares steel and aluminium for every member.",
                     "Analysis > Show deflection animates how far the truss bends.",
                 })
            rsp.Children.Add(new TextBlock { Text = "•  " + tip, TextWrapping = TextWrapping.Wrap, Foreground = Stijl.TekstZacht, Margin = new Thickness(0, 0, 0, 6) });
        rechts.Child = new ScrollViewer { Content = rsp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        SetColumn(rechts, 2);
        Children.Add(rechts);
        Refresh();
    }

    public void Refresh()
    {
        _recent.Children.Clear();
        var lijst = AppSettings.Current.RecentFiles.Where(System.IO.File.Exists).Take(8).ToList();
        if (lijst.Count == 0)
        {
            _recent.Children.Add(new TextBlock { Text = "No recent projects yet. Saved projects appear here.", Foreground = Stijl.TekstZacht, TextWrapping = TextWrapping.Wrap });
            return;
        }
        foreach (var p in lijst)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = System.IO.Path.GetFileNameWithoutExtension(p), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = System.IO.Path.GetDirectoryName(p), Foreground = Stijl.TekstZacht, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
            var b = Stijl.Tekstknop("", () => OpenRecent?.Invoke(p), breedte: 0);
            b.Content = sp;
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Background = Brushes.Transparent;
            b.BorderBrush = Brushes.Transparent;
            b.Margin = new Thickness(-8, 0, 0, 2);
            b.ToolTip = p;
            _recent.Children.Add(b);
        }
    }

    static TextBlock Kop(string t) => new() { Text = t, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Kleuren.Tekst, Margin = new Thickness(0, 24, 0, 10) };

    static Button Zijknop(string glyph, string tekst, Action a)
    {
        var b = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock { Text = glyph, FontFamily = Stijl.Iconen, Foreground = Brushes.White, FontSize = 15, Width = 26, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = tekst, Foreground = Brushes.White, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center },
                },
            },
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(-10, 0, 0, 2),
            HorizontalContentAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand, Template = HoverTemplate(Kleuren.B("#ffffff", 0.1)),
        };
        b.Click += (_, _) => a();
        return b;
    }

    static ControlTemplate HoverTemplate(Brush hover, Brush? rand = null)
    {
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetBinding(FrameworkElement.HorizontalAlignmentProperty, new System.Windows.Data.Binding("HorizontalContentAlignment") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        bd.AppendChild(cp);
        var tpl = new ControlTemplate(typeof(Button)) { VisualTree = bd };
        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Border.BackgroundProperty, hover, "bd"));
        if (rand is not null) over.Setters.Add(new Setter(Border.BorderBrushProperty, rand, "bd"));
        tpl.Triggers.Add(over);
        return tpl;
    }

    static Button Kaartknop(UIElement inhoud, Action a, double breedte)
    {
        var b = new Button
        {
            Content = inhoud, Width = breedte, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(0, 0, 12, 12), Cursor = Cursors.Hand,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Template = HoverTemplate(Kleuren.B("#f5f8ff"), Stijl.Accent),
        };
        b.Click += (_, _) => a();
        return b;
    }

    static Button Tegel(string glyph, string titel, string tekst, Action a)
    {
        var sp = new StackPanel();
        sp.Children.Add(new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Background = Stijl.AccentZacht, HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock { Text = glyph, FontFamily = Stijl.Iconen, FontSize = 20, Foreground = Stijl.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        sp.Children.Add(new TextBlock { Text = titel, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 10, 0, 2) });
        sp.Children.Add(new TextBlock { Text = tekst, Foreground = Stijl.TekstZacht, TextWrapping = TextWrapping.Wrap, FontSize = 12 });
        return Kaartknop(sp, a, 210);
    }

    static Button Projectkaart(string titel, string tekst, string actie, Action a, string? project = null, bool simulatie = false)
    {
        var sp = new StackPanel();
        project ??= titel;
        var beeld = new Border
        {
            Height = 120, CornerRadius = new CornerRadius(8), Background = simulatie ? new LinearGradientBrush(Kleuren.C("#0f1f3d"), Kleuren.C("#23407a"), 90) : Kleuren.Achtergrond,
            BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 10), ClipToBounds = true,
            Child = new Image { Source = Voorbeeld(project, simulatie), Margin = new Thickness(8), Stretch = Stretch.Uniform },
        };
        sp.Children.Add(beeld);
        var kop = new StackPanel { Orientation = Orientation.Horizontal };
        kop.Children.Add(new TextBlock { Text = titel, FontWeight = FontWeights.SemiBold, FontSize = 14 });
        if (simulatie) kop.Children.Add(new Border { Margin = new Thickness(8, 0, 0, 0), Child = Stijl.Badge("LAB", Stijl.Accent, Stijl.AccentZacht) });
        sp.Children.Add(kop);
        sp.Children.Add(new TextBlock { Text = tekst, Foreground = Stijl.TekstZacht, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 2, 0, 8), Height = 48 });
        sp.Children.Add(new TextBlock { Text = actie + "  →", Foreground = Stijl.Accent, FontWeight = FontWeights.SemiBold });
        return Kaartknop(sp, a, 260);
    }

    /// <summary>Small drawing of the project template (simulation: coloured as a utilisation heat map).</summary>
    static ImageSource? Voorbeeld(string project, bool simulatie)
    {
        try
        {
            var t = Templates.Project(project);
            var e = t.Eisen!;
            var g = new DrawingGroup();
            using (var dc = g.Open())
            {
                double S(double v) => v * 100;
                Point P(Vec3 p) => new(S(p.X), -S(p.Y));
                dc.DrawRectangle(Kleuren.B("#e2bb6f"), null, new Rect(0, S(0.012), S(e.Pallet.Breedte), S(0.05)));
                foreach (var r in e.VrijeRuimtes)
                    dc.DrawRectangle(r.Y1 <= 1e-9 ? Kleuren.B("#7cc4ef", 0.6) : Kleuren.B("#2e86de", simulatie ? 0.25 : 0.15), null, new Rect(new Point(S(r.X0), -S(r.Y0)), new Point(S(r.X1), -S(r.Y1))));
                foreach (var c in e.Cirkels) dc.DrawEllipse(Kleuren.B("#f5d0c5", 0.8), null, new Point(S(c.X), -S(c.Y)), S(c.D / 2), S(c.D / 2));
                Dictionary<Member, double>? f = null;
                try { f = VakwerkFBD.Core.Solver.TrussSolver.SolveAuto(t).Forces; } catch (InvalidOperationException) { }
                double fmax = f is null || f.Count == 0 ? 1 : Math.Max(f.Values.Max(Math.Abs), 1e-9);
                foreach (var m in t.Members)
                {
                    var kleur = simulatie && f is not null ? Kleuren.Sample(Kleuren.UtilScale, Math.Abs(f[m]) / fmax) : Kleuren.C("#34495e");
                    dc.DrawLine(new Pen(Kleuren.B(kleur), simulatie ? 2.2 : 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, P(t.P(m.A)), P(t.P(m.B)));
                }
                foreach (var kv in t.Loads)
                {
                    var p = P(t.P(kv.Key));
                    dc.DrawLine(Kleuren.P(Kleuren.B("#ef6c00"), 2), new Point(p.X, p.Y - 16), p);
                }
            }
            g.Freeze();
            var img = new DrawingImage(g);
            img.Freeze();
            return img;
        }
        catch (Exception) { return null; }
    }
}
