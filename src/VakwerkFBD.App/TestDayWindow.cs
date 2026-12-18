using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>Test-day prediction (<see cref="TestDay"/>): what the test will show, without safety factor. The failure load as a range over
/// built copies (Monte Carlo), the deflection with bolt slip against the limit, the governing design check, αcr, the weak spot and the
/// requirements of the brief.</summary>
public sealed class TestDayWindow : Window
{
    readonly Truss _t;
    readonly Materiaal _mat;
    readonly AnalysisSettings _as;
    readonly SheetSettings _sheets;
    readonly TextBlock _oordeel = new() { FontSize = 22, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _sub = new() { TextWrapping = TextWrapping.Wrap, Foreground = Stijl.TekstZacht, Margin = new Thickness(0, 4, 0, 0) };
    readonly WrapPanel _last = new() { Margin = new Thickness(0, 6, 0, 0) };
    readonly WrapPanel _doorbuiging = new() { Margin = new Thickness(0, 6, 0, 0) };
    readonly StackPanel _toetsen = new();
    readonly StackPanel _eisen = new();
    readonly TextBlock _opmerkingen = new() { TextWrapping = TextWrapping.Wrap, Foreground = Stijl.TekstZacht, FontSize = 11.5 };
    TestDayResult? _r;

    public TestDayWindow(Window owner, Truss t, Materiaal mat, AnalysisSettings a, SheetSettings sheets)
    {
        Owner = owner;
        _t = t; _mat = mat; _as = a; _sheets = sheets;
        Title = Lang.T("Test day prediction");
        Width = 1100;
        Height = 860;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        Icon = AppInfo.Icoon;
        Stijl.Toepassen(this);

        var kop = new StackPanel();
        kop.Children.Add(_oordeel);
        kop.Children.Add(_sub);
        var knoppen = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Calculate again"), Bereken, true, 140));
        knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Copy summary"), Kopieer, false, 140));
        kop.Children.Add(knoppen);

        var inhoud = new StackPanel();
        inhoud.Children.Add(Kaartje(kop));
        inhoud.Children.Add(Kaartje(Sectie(Lang.T("Failure load (without safety factor)"),
            Lang.T("The design is built 200 times with realistic deviations (material, thickness, crooked strips, joints). 19 of 20 built copies carry at least the 5 % value."), _last)));
        inhoud.Children.Add(Kaartje(Sectie(Lang.T("Deflection at the test load"),
            Lang.T("Elastic, with the bolts in the middle of their holes, and the worst case with all bolt slip taken up. Tighten the bolts well."), _doorbuiging)));
        inhoud.Children.Add(Kaartje(Sectie(Lang.T("Design checks (with safety factor)"), null, _toetsen)));
        inhoud.Children.Add(Kaartje(Sectie(Lang.T("Requirements of the brief"), null, _eisen)));
        inhoud.Children.Add(Kaartje(Sectie(Lang.T("Remarks"), null, _opmerkingen)));
        Content = new ScrollViewer { Content = inhoud, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(10) };
        Loaded += (_, _) => Bereken();
    }

    static Border Kaartje(UIElement inhoud) => new()
    {
        Child = inhoud, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 0, 0, 8),
    };

    static StackPanel Sectie(string titel, string? uitleg, UIElement inhoud)
    {
        var sp = new StackPanel();
        sp.Children.Add(Stijl.Kop(titel, 14));
        if (uitleg is not null) sp.Children.Add(Stijl.Zacht(uitleg));
        sp.Children.Add(inhoud);
        return sp;
    }

    static Border Tegel(string titel, string waarde, string sub, Brush kleur, Brush achter) => new()
    {
        Background = achter, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 6, 12, 8), Margin = new Thickness(0, 0, 8, 6), MinWidth = 150,
        Child = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = titel, FontWeight = FontWeights.SemiBold },
                new TextBlock { Text = waarde, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = kleur },
                new TextBlock { Text = sub, Foreground = Stijl.TekstZacht, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, MaxWidth = 190 },
            },
        },
    };

    static string Kg(double v) => double.IsInfinity(v) ? "∞" : $"{v:0} kg";
    static string Mm(double v) => $"{Math.Abs(v):0.0} mm";

    async void Bereken()
    {
        if (_t.Members.Count == 0 || _t.Loads.Count == 0) { Fout(Lang.T("Draw a truss with a load first.")); return; }
        if (_t.Members.Any(m => DesignCheck.ProfileOf(_t, m) is null)) { Fout(Lang.T("Every member needs a profile first (Optimize, F6).")); return; }
        _oordeel.Text = Lang.T("Calculating (200 built copies) ...");
        _oordeel.Foreground = Stijl.TekstZacht;
        Cursor = Cursors.Wait;
        var t = _t.Clone();
        try
        {
            var r = await Task.Run(() => TestDay.Run(t, _mat, _as, _sheets));
            Toon(r);
        }
        catch (InvalidOperationException ex) { Fout(ex.Message); }
        finally { Cursor = null; }
    }

    void Fout(string tekst)
    {
        _r = null;
        _oordeel.Text = tekst;
        _oordeel.Foreground = Stijl.Fout;
        _sub.Text = "";
        _last.Children.Clear(); _doorbuiging.Children.Clear(); _toetsen.Children.Clear(); _eisen.Children.Clear();
        _opmerkingen.Text = "";
    }

    void Toon(TestDayResult r)
    {
        _r = r;
        var ci = CultureInfo.CurrentCulture;
        double nodig = r.RequiredKg > 0 ? r.RequiredKg : r.AppliedKg;
        bool draagt = r.P5Kg >= nodig - 1e-9;
        bool goed = draagt && r.DeflectionOk && r.ChecksOk;
        _oordeel.Text = Lang.T(goed ? "Expected to pass the test" : draagt ? "Carries the load, but not every check passes" : "Risk of failing the test");
        _oordeel.Foreground = goed ? Stijl.Goed : draagt ? Stijl.Let : Stijl.Fout;
        _sub.Text = string.Format(ci, Lang.T("19 of 20 built copies carry {0:0} kg; the test asks {1:0} kg. Chance that a copy fails below the test load: {2:0.#} %."),
                                  r.P5Kg, nodig, r.ChanceBelowLoad * 100);

        _last.Children.Clear();
        _last.Children.Add(Tegel(Lang.T("5 % value"), Kg(r.P5Kg), Lang.T("19 of 20 copies carry this"), draagt ? Stijl.Goed : Stijl.Fout, draagt ? Stijl.GoedZacht : Stijl.FoutZacht));
        _last.Children.Add(Tegel(Lang.T("Typical (50 %)"), Kg(r.P50Kg), Lang.T("first member fails"), Kleuren.Tekst, Stijl.PaneelZacht));
        _last.Children.Add(Tegel(Lang.T("Collapse (50 %)"), Kg(r.CollapseP50Kg), Lang.T("after the forces redistribute"), Kleuren.Tekst, Stijl.PaneelZacht));
        _last.Children.Add(Tegel(Lang.T("As drawn"), Kg(r.NominalKg), Lang.T("exact sizes, minimum strengths"), Kleuren.Tekst, Stijl.PaneelZacht));
        _last.Children.Add(Tegel(Lang.T("Test load"), Kg(nodig), r.RequiredKg > 0 ? Lang.T("required by the brief") : Lang.T("load on the drawing"), Stijl.Accent, Stijl.AccentZacht));
        if (r.WeakSpot != "")
            _last.Children.Add(Tegel(Lang.T("Weak spot"), r.WeakSpot, Lang.T(r.WeakMode), Stijl.Let, Stijl.LetZacht));

        _doorbuiging.Children.Clear();
        Brush K(double v) => r.LimitMm > 0 && Math.Abs(v) > r.LimitMm ? Stijl.Fout : Stijl.Goed;
        Brush KZ(double v) => r.LimitMm > 0 && Math.Abs(v) > r.LimitMm ? Stijl.FoutZacht : Stijl.GoedZacht;
        _doorbuiging.Children.Add(Tegel(Lang.T("Elastic"), Mm(r.ElasticMm), Lang.T("bolts fit exactly"), K(r.ElasticMm), KZ(r.ElasticMm)));
        _doorbuiging.Children.Add(Tegel(Lang.T("With bolt slip"), Mm(r.WithSlipMm), Lang.T("bolts in the middle of the holes"), K(r.WithSlipMm), KZ(r.WithSlipMm)));
        _doorbuiging.Children.Add(Tegel(Lang.T("Worst case"), Mm(r.WorstSlipMm), Lang.T("all slip taken up"), K(r.WorstSlipMm), KZ(r.WorstSlipMm)));
        _doorbuiging.Children.Add(Tegel(Lang.T("With joint flexibility"), Mm(r.WithJointsMm), Lang.T("slip and flexible bolted ends"), K(r.WithJointsMm), KZ(r.WithJointsMm)));
        if (r.LimitMm > 0) _doorbuiging.Children.Add(Tegel(Lang.T("Limit"), $"{r.LimitMm:0} mm", r.DeflectionNode == "" ? "" : Lang.T("at node") + " " + r.DeflectionNode, Stijl.Accent, Stijl.AccentZacht));

        _toetsen.Children.Clear();
        var oordeel = new TextBlock { Text = Lang.T(r.ChecksOk ? "All checks pass." : "Not every check passes: see Analysis > Checks."), FontWeight = FontWeights.SemiBold, Foreground = r.ChecksOk ? Stijl.Goed : Stijl.Fout, Margin = new Thickness(0, 4, 0, 2) };
        _toetsen.Children.Add(oordeel);
        if (r.Governing is CheckRow g)
            _toetsen.Children.Add(new TextBlock
            {
                Text = Lang.T("Governing") + $": {Lang.T(g.Group)} · {Lang.T(g.Item)} · {(g.Group == CheckReport.Member ? Tr.Governing(g.Check) : Lang.T(g.Check))}  ({Math.Min(g.Util, 9.99) * 100:0} %)",
                TextWrapping = TextWrapping.Wrap,
            });
        if (r.AlphaCr is double acr)
            _toetsen.Children.Add(new TextBlock
            {
                Text = string.Format(ci, Lang.T("αcr of the whole truss: {0:0.00}"), acr) + "  ·  " +
                       Lang.T(acr <= 1 ? "buckles as a whole below the design load" : acr < 3 ? "sensitive to sway (second order decides)" : "stiff enough, first order is fine"),
                Foreground = acr <= 1 ? Stijl.Fout : acr < 3 ? Stijl.Let : Stijl.Goed, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0),
            });

        _eisen.Children.Clear();
        if (r.Requirements.Count == 0) _eisen.Children.Add(Stijl.Zacht(Lang.T("This model has no project brief.")));
        foreach (var e in r.Requirements)
        {
            var rij = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var b = Stijl.Badge(Lang.T(e.Ok ? "meets" : e.IsWarning ? "attention" : "does not meet"), e.Ok ? Stijl.Goed : e.IsWarning ? Stijl.Let : Stijl.Fout,
                                e.Ok ? Stijl.GoedZacht : e.IsWarning ? Stijl.LetZacht : Stijl.FoutZacht);
            b.Width = 110;
            DockPanel.SetDock(b, Dock.Left);
            rij.Children.Add(b);
            rij.Children.Add(new TextBlock { Text = $"{Tr.Requirement(e.Name)}: {Lang.T(e.Text)}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            _eisen.Children.Add(rij);
        }
        _opmerkingen.Text = r.Notes.Count == 0 ? "" : "· " + string.Join("\n· ", r.Notes.Distinct().Select(Lang.T));
    }

    void Kopieer()
    {
        if (_r is not { } r) return;
        var sb = new StringBuilder();
        sb.AppendLine(_oordeel.Text);
        sb.AppendLine(_sub.Text);
        sb.AppendLine($"{Lang.T("5 % value")}: {Kg(r.P5Kg)}; {Lang.T("Typical (50 %)")}: {Kg(r.P50Kg)}; {Lang.T("Collapse (50 %)")}: {Kg(r.CollapseP50Kg)}; {Lang.T("As drawn")}: {Kg(r.NominalKg)}");
        sb.AppendLine($"{Lang.T("Deflection at the test load")}: {Lang.T("Elastic")} {Mm(r.ElasticMm)}, {Lang.T("With bolt slip")} {Mm(r.WithSlipMm)}, {Lang.T("Worst case")} {Mm(r.WorstSlipMm)}" +
                      (r.LimitMm > 0 ? $", {Lang.T("Limit")} {r.LimitMm:0} mm" : ""));
        if (r.Governing is CheckRow g) sb.AppendLine($"{Lang.T("Governing")}: {Lang.T(g.Group)} {g.Item} {g.Util * 100:0} %");
        if (r.AlphaCr is double acr) sb.AppendLine($"αcr {acr:0.00}");
        foreach (var e in r.Requirements) sb.AppendLine($"{Tr.Requirement(e.Name)}: {(e.Ok ? "OK" : "-")} {Lang.T(e.Text)}");
        try { Clipboard.SetText(sb.ToString()); _sub.Text += "  ·  " + Lang.T("copied"); }
        catch (System.Runtime.InteropServices.COMException) { }
    }
}
