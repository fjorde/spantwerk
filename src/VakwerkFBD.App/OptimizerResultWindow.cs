using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VakwerkFBD.Core.Design;

namespace VakwerkFBD.App;

/// <summary>Result of the optimizer as a short overview: key figures as cards, then materials and sheets, the members that
/// were given the other metal (grouped, as chips) and the warnings. Replaces the long message box with a line per member.</summary>
public sealed class OptimizerResultWindow : Window
{
    public OptimizerResultWindow(Window owner, OptimizerResult res, AnalysisSettings a, OptimizerSettings o, Action? snijplan, StabilityResult? stab = null, int verstijfd = 0, double extraKg = 0)
    {
        Owner = owner;
        Title = Lang.T("Optimize: result");
        Width = 720;
        SizeToContent = SizeToContent.Height;
        MaxHeight = SystemParameters.WorkArea.Height - 40;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        Icon = AppInfo.Icoon;
        Stijl.Toepassen(this);

        var d = res.Design;
        var sp = new StackPanel { Margin = new Thickness(16, 14, 16, 8) };
        bool ok = res.Warnings.Count == 0 && res.NoSolution.Count == 0 && res.FitsSheets && (d?.MaxUtil ?? 2) <= 1.0 + 1e-9 && stab is not { Ok: false };

        // header with a status badge
        var kop = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var badge = ok ? Stijl.Badge(Lang.T("everything OK"), Stijl.Goed, Stijl.GoedZacht) : Stijl.Badge(Lang.T("check the warnings"), Stijl.Fout, Stijl.FoutZacht);
        DockPanel.SetDock(badge, Dock.Right);
        kop.Children.Add(badge);
        kop.Children.Add(new TextBlock { Text = Lang.T("Optimize: result"), FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(kop);

        if (d is not null)
        {
            var kaarten = new UniformGrid4();
            kaarten.Add(Lang.T("Total mass"), Gram(d.TotalMass),
                        string.Format(CultureInfo.CurrentCulture, Lang.T("members {0} · joints {1}"), Gram(d.MemberMass), Gram(d.ConnectionMass)), Kleuren.Tekst);
            kaarten.Add(Lang.T("Failure load"), double.IsInfinity(d.FailureLoadKg) ? "-" : $"{d.FailureLoadKg:0} kg",
                        string.Format(CultureInfo.CurrentCulture, Lang.T("efficiency {0:0}× own weight"), d.Efficiency), Stijl.Accent);
            kaarten.Add(Lang.T("Highest utilisation"), $"{d.MaxUtil * 100:0} %",
                        string.Format(CultureInfo.CurrentCulture, Lang.T("with safety factor {0:0.##}"), a.SafetyFactor), d.MaxUtil <= 1.0 + 1e-9 ? Stijl.Goed : Stijl.Fout);
            bool dOk = d.DeflectionOk;
            kaarten.Add(Lang.T("Deflection at the load"), $"{d.LoadPointDeflectionMm:0.00} mm",
                        string.Format(CultureInfo.CurrentCulture, Lang.T("limit {0:0} mm"), d.Settings.MaxDeflectionMm), dOk ? Stijl.Goed : Stijl.Fout);
            sp.Children.Add(kaarten.Grid);
        }

        // materials and sheets
        var mat = new StackPanel();
        if (d is not null)
        {
            int st = d.Members.Count(m => m.Material is { IsAlu: false }), al = d.Members.Count(m => m.Material is { IsAlu: true });
            Regel(mat, Lang.T("Members"), string.Format(CultureInfo.CurrentCulture, Lang.T("{0} steel, {1} aluminium"), st, al));
        }
        if (res.SteelThickness > 0 || res.AluThickness > 0)
            Regel(mat, Lang.T("Sheet thickness"),
                  string.Join(", ", new[] { res.SteelThickness > 0 ? $"{Lang.T("steel")} {res.SteelThickness:0.#} mm" : null,
                                            res.AluThickness > 0 ? $"{Lang.T("aluminium")} {res.AluThickness:0.#} mm" : null }.Where(x => x is not null))
                  + (res.ThicknessCombos > 1 ? "  " + string.Format(CultureInfo.CurrentCulture, Lang.T("(best of {0} combinations)"), res.ThicknessCombos) : ""));
        if (res.Nesting is NestingResult n)
        {
            string Gebruik(bool alu)
            {
                int nodig = n.Sheets.Count(s => s.Alu == alu);
                var (_, _, beschikbaar) = o.Sheets.For(alu);
                return string.Format(CultureInfo.CurrentCulture, Lang.T(beschikbaar == 1 ? "{0} {1:0} cm² on {2} of {3} sheet" : "{0} {1:0} cm² on {2} of {3} sheets"), Lang.T(alu ? "aluminium" : "steel"), n.Area(alu) / 1e4, nodig, beschikbaar);
            }
            var delen = new List<string>();
            if (n.Area(false) > 0) delen.Add(Gebruik(false));
            if (n.Area(true) > 0) delen.Add(Gebruik(true));
            var r = Regel(mat, Lang.T("Sheets"), (n.Fits ? Lang.T("fits") : Lang.T("does NOT fit")) + "  ·  " + string.Join("  ·  ", delen));
            r.Foreground = n.Fits ? Stijl.Goed : Stijl.Fout;
        }
        if (res.BoltChoice is var (gekozen, meer, m1, m2))
            Regel(mat, Lang.T("Bolts per member end"),
                  string.Format(CultureInfo.CurrentCulture, Lang.T("{0}  (1 bolt: {1}, {2} bolts: {3})"), gekozen, Gram(m1), meer, Gram(m2)));
        if (res.Cost is double prijs)
            Regel(mat, Lang.T("Estimated cost"), string.Format(CultureInfo.CurrentCulture, Lang.T("€ {0:0.00} (profiles chosen on cost; prices under Report > Cost)"), prijs));
        sp.Children.Add(Blok(Lang.T("Material and sheets"), mat));

        // stability of the whole truss (the worst load combination)
        var sb = new StackPanel();
        if (stab is null) Regel(sb, Lang.T("Result"), Lang.T("not checked; see Analysis > Stability"));
        else
        {
            var u = Regel(sb, Lang.T("Result"), Lang.T(stab.Ok ? "passes" : "does NOT pass") + $"  ·  αcr = {stab.AlphaCr:0.00}" +
                          (stab.Stable && stab.Critical is { } c ? "  ·  " + Lang.T("highest utilisation") + $" {stab.MaxUtil * 100:0} % ({c.Label})" : ""));
            u.Foreground = stab.Ok ? Stijl.Goed : Stijl.Fout;
            if (stab.Combination != "") Regel(sb, Lang.T("Worst combination"), Lang.T(stab.Combination));
            if (verstijfd > 0) Regel(sb, Lang.T("Made stiffer"), string.Format(CultureInfo.CurrentCulture, Lang.T(verstijfd == 1 ? "1 member, {1:+0;-0;0} g" : "{0} members, {1:+0;-0;0} g"), verstijfd, extraKg * 1000));
        }
        sp.Children.Add(Blok(Lang.T("Stability"), sb));

        // members given the other metal, grouped
        foreach (var g in res.Moves.GroupBy(x => (x.ToAlu, x.ForSheets)))
        {
            var blok = new StackPanel();
            blok.Children.Add(Stijl.Zacht(g.Key.ForSheets
                ? Lang.T(g.Key.ToAlu ? "These members were made of aluminium so that the steel parts fit on the steel sheet." : "These members were made of steel so that the aluminium parts fit on the aluminium sheet.")
                : Lang.T(g.Key.ToAlu ? "These members were made of aluminium because the project must use both metals." : "These members were made of steel because the project must use both metals.")));
            var chips = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            foreach (var x in g.OrderBy(x => x.Label, LabelVolgorde.Instance))
                chips.Children.Add(new Border
                {
                    Child = new TextBlock { Text = x.Label, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = g.Key.ToAlu ? Kleuren.B("#1d4f91") : Kleuren.B("#3d4652") },
                    Background = g.Key.ToAlu ? Kleuren.B("#e1ecfa") : Kleuren.B("#e9ecf0"), CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(7, 2, 7, 3), Margin = new Thickness(0, 0, 5, 5),
                });
            blok.Children.Add(chips);
            sp.Children.Add(Blok(string.Format(CultureInfo.CurrentCulture, Lang.T(g.Count() == 1 ? g.Key.ToAlu ? "1 member to aluminium" : "1 member to steel" : g.Key.ToAlu ? "{0} member(s) to aluminium" : "{0} member(s) to steel"), g.Count()), blok));
        }

        // warnings
        var waarsch = res.Warnings.ToList();
        if (d is not null && d.MaxUtil > 1.0 + 1e-9 && res.NoSolution.Count == 0)
            waarsch.Add(string.Format(CultureInfo.CurrentCulture, Lang.T("Highest utilisation {0:0} %: not every member is strong enough."), d.MaxUtil * 100));
        if (waarsch.Count > 0)
        {
            var w = new StackPanel();
            foreach (var x in waarsch) Bullet(w, Lang.T(x), Stijl.Fout);
            sp.Children.Add(Stijl.Kaart(new StackPanel { Children = { Stijl.Kop(Lang.T("Warnings")), w } }, Stijl.FoutZacht, Kleuren.B("#f0c4bd")));
        }

        sp.Children.Add(new TextBlock
        {
            Text = string.Format(CultureInfo.CurrentCulture, Lang.T("{0} candidate profiles compared, {1} analysis iterations."), res.Candidates, res.Iterations),
            Foreground = Stijl.TekstZacht, FontSize = 11, Margin = new Thickness(2, 4, 0, 0),
        });

        var knoppen = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16, 6, 16, 14) };
        if (snijplan is not null && res.Nesting is not null)
            knoppen.Children.Add(Stijl.Tekstknop(Lang.T("Cutting plan"), () => { Close(); snijplan(); }, breedte: 110));
        var okKnop = Stijl.Tekstknop("OK", Close, accent: true);
        okKnop.IsDefault = true; okKnop.IsCancel = true;
        knoppen.Children.Add(okKnop);

        var dp = new DockPanel();
        DockPanel.SetDock(knoppen, Dock.Bottom);
        dp.Children.Add(knoppen);
        dp.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = dp;
    }

    static string Gram(double kg) => kg < 10 ? $"{kg * 1000:0} g" : $"{kg:0.0} kg";

    static Border Blok(string titel, UIElement inhoud) => Stijl.Kaart(new StackPanel { Children = { Stijl.Kop(titel), inhoud } });

    static TextBlock Regel(Panel p, string sleutel, string waarde)
    {
        var g = new Grid { Margin = new Thickness(0, 1, 0, 3) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(new TextBlock { Text = sleutel, Foreground = Stijl.TekstZacht });
        var w = new TextBlock { Text = waarde, TextWrapping = TextWrapping.Wrap, Foreground = Kleuren.Tekst };
        Grid.SetColumn(w, 1);
        g.Children.Add(w);
        p.Children.Add(g);
        return w;
    }

    static void Bullet(Panel p, string tekst, Brush kleur)
    {
        var g = new Grid { Margin = new Thickness(0, 1, 0, 3) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(new TextBlock { Text = "•", Foreground = kleur });
        var t = new TextBlock { Text = tekst, TextWrapping = TextWrapping.Wrap, Foreground = kleur };
        Grid.SetColumn(t, 1);
        g.Children.Add(t);
        p.Children.Add(g);
    }

    /// <summary>Four key-figure cards side by side.</summary>
    sealed class UniformGrid4
    {
        public readonly System.Windows.Controls.Primitives.UniformGrid Grid = new() { Columns = 4, Margin = new Thickness(-3, 0, -3, 4) };
        public void Add(string titel, string waarde, string sub, Brush kleur)
        {
            var s = new StackPanel();
            s.Children.Add(new TextBlock { Text = titel, Foreground = Stijl.TekstZacht, FontSize = 11.5 });
            s.Children.Add(new TextBlock { Text = waarde, FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = kleur, Margin = new Thickness(0, 1, 0, 1) });
            s.Children.Add(new TextBlock { Text = sub, Foreground = Stijl.TekstZacht, FontSize = 11, TextWrapping = TextWrapping.Wrap });
            var k = Stijl.Kaart(s);
            k.Margin = new Thickness(3, 0, 3, 6);
            Grid.Children.Add(k);
        }
    }

    /// <summary>Member labels in natural order: D2 before D10.</summary>
    sealed class LabelVolgorde : IComparer<string>
    {
        public static readonly LabelVolgorde Instance = new();
        public int Compare(string? x, string? y)
        {
            static (string, int) Deel(string s)
            {
                int i = s.Length;
                while (i > 0 && char.IsDigit(s[i - 1])) i--;
                return (s[..i], i < s.Length && int.TryParse(s[i..], out var n) ? n : -1);
            }
            var (ax, an) = Deel(x ?? ""); var (bx, bn) = Deel(y ?? "");
            int c = string.CompareOrdinal(ax, bx);
            return c != 0 ? c : an.CompareTo(bn);
        }
    }
}
