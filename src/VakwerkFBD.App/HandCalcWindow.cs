using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;

namespace VakwerkFBD.App;

/// <summary>Hand calculation per member (<see cref="HandCalc"/>: the member check written out with the real numbers) and, for a 2D truss,
/// the statics check with the method of sections (<see cref="Ritter"/>): the member force from a cut, against the solver.</summary>
public sealed class HandCalcWindow : Window
{
    sealed record Item(Member M, string Label, string Tekst) { public override string ToString() => Tekst; }

    static readonly FontFamily Mono = new("Consolas, Cascadia Mono, Courier New");
    readonly Truss _t;
    readonly TrussResult _r;
    readonly DesignResult? _d;
    readonly AnalysisSettings _as;
    readonly IReadOnlyDictionary<Member, string> _labels;
    readonly ListBox _lijst = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent };
    readonly StackPanel _stappen = new();
    readonly StackPanel _ritter = new();
    readonly TextBlock _samenvatting = new() { TextWrapping = TextWrapping.Wrap, Foreground = Stijl.TekstZacht, Margin = new Thickness(0, 6, 0, 0) };
    string _tekst = "";

    public HandCalcWindow(Window owner, Truss t, TrussResult r, DesignResult? d, AnalysisSettings a, IReadOnlyDictionary<Member, string> labels, Member? start)
    {
        Owner = owner;
        _t = t; _r = r; _d = d; _as = a; _labels = labels;
        Title = Lang.T("Hand calculation");
        Width = 1180;
        Height = 820;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        Icon = AppInfo.Icoon;
        Stijl.Toepassen(this);

        string L(Member m) => labels.TryGetValue(m, out var l) ? l : m.ToString();
        foreach (var m in t.Members.OrderBy(L, StringComparer.Ordinal))
        {
            double N = r.Forces.TryGetValue(m, out var n) ? n : 0;
            var me = d?.Members.FirstOrDefault(x => x.Member == m);
            _lijst.Items.Add(new Item(m, L(m), $"{L(m),-6}  {N,8:+0.000;-0.000;0.000} kN" + (me is { HasProfile: true } ? $"   {me.Util * 100,3:0} %" : "")));
        }
        _lijst.FontFamily = Mono;
        _lijst.SelectionChanged += (_, _) => Toon();

        var links = new DockPanel();
        var kopL = Stijl.Kop(Lang.T("Members"), 13);
        DockPanel.SetDock(kopL, Dock.Top);
        links.Children.Add(kopL);
        var ritterAlles = Stijl.Tekstknop(Lang.T("Check all (Ritter)"), RitterAlles, false, 180);
        ritterAlles.Margin = new Thickness(0, 6, 0, 0);
        DockPanel.SetDock(ritterAlles, Dock.Bottom);
        DockPanel.SetDock(_samenvatting, Dock.Bottom);
        links.Children.Add(ritterAlles);
        links.Children.Add(_samenvatting);
        links.Children.Add(_lijst);
        if (t.Dim != 2) ritterAlles.IsEnabled = false;

        var rechts = new StackPanel();
        rechts.Children.Add(Stijl.Kop(Lang.T("Member check by hand"), 15));
        rechts.Children.Add(Stijl.Zacht(Lang.T("The same numbers as the program: design force × safety factor, cross-section, tension or buckling, bolts and gusset plate. Use it to check one member by hand in the report.")));
        rechts.Children.Add(_stappen);
        rechts.Children.Add(new Border { Height = 1, Background = Stijl.Rand, Margin = new Thickness(0, 12, 0, 10) });
        rechts.Children.Add(Stijl.Kop(Lang.T("Statics check: method of sections (Ritter)"), 15));
        rechts.Children.Add(Stijl.Zacht(Lang.T("Cut the truss through this member and two others. Moment equilibrium of one part about the point where the other two members meet gives the member force directly: N = M_ext / arm.")));
        rechts.Children.Add(_ritter);
        var knop = Stijl.Tekstknop(Lang.T("Copy"), () => { try { Clipboard.SetText(_tekst); } catch (System.Runtime.InteropServices.COMException) { } }, false, 110);
        knop.HorizontalAlignment = HorizontalAlignment.Left;
        knop.Margin = new Thickness(0, 12, 0, 0);
        rechts.Children.Add(knop);

        var grid = new Grid { Margin = new Thickness(10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(Kaartje(links, new Thickness(0, 0, 4, 0)));
        var r2 = Kaartje(new ScrollViewer { Content = rechts, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, new Thickness(4, 0, 0, 0));
        Grid.SetColumn(r2, 1);
        grid.Children.Add(r2);
        Content = grid;

        var eerste = _lijst.Items.Cast<Item>().FirstOrDefault(x => start is Member s && x.M == s)
                     ?? _lijst.Items.Cast<Item>().OrderByDescending(x => d?.Members.FirstOrDefault(y => y.Member == x.M)?.Util ?? 0).FirstOrDefault();
        _lijst.SelectedItem = eerste;
    }

    static Border Kaartje(UIElement inhoud, Thickness marge) => new()
    {
        Child = inhoud, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14, 10, 14, 10), Margin = marge,
    };

    static UIElement Stap(int n, HandCalcStep s)
    {
        var g = new Grid { Margin = new Thickness(0, 6, 0, 2) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(new Border
        {
            Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Stijl.AccentZacht, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock { Text = n.ToString(CultureInfo.InvariantCulture), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Stijl.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = Lang.T(s.Title), FontWeight = FontWeights.SemiBold });
        if (s.Formula != "") sp.Children.Add(new TextBlock { Text = s.Formula, FontFamily = Mono, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        if (s.Result != "") sp.Children.Add(new TextBlock { Text = "= " + s.Result, FontFamily = Mono, Foreground = Stijl.Accent, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(sp, 1);
        g.Children.Add(sp);
        return g;
    }

    string L(Member m) => _labels.TryGetValue(m, out var l) ? l : m.ToString();

    void Toon()
    {
        _stappen.Children.Clear();
        _ritter.Children.Clear();
        if (_lijst.SelectedItem is not Item it) return;
        var sb = new StringBuilder();
        sb.AppendLine($"{Lang.T("Member")} {it.Label} ({it.M.A}-{it.M.B})");

        var me = _d?.Members.FirstOrDefault(x => x.Member == it.M);
        if (me is null)
            _stappen.Children.Add(Stijl.Zacht(Lang.T("Every member needs a profile first (Optimize, F6).")));
        else
        {
            var stappen = HandCalc.Member(me, _as, _t);
            int i = 1;
            foreach (var s in stappen) _stappen.Children.Add(Stap(i++, s));
            sb.AppendLine(HandCalc.Text(stappen));
        }

        if (_t.Dim != 2) { _ritter.Children.Add(Stijl.Zacht(Lang.T("Only for 2D trusses."))); _tekst = sb.ToString(); return; }
        RitterCut? c = null;
        try { c = Ritter.Cut(_t, _r, it.M); } catch (InvalidOperationException) { }
        if (c is null) { _ritter.Children.Add(Stijl.Zacht(Lang.T("No cut through three members separates the truss here (e.g. K-truss): check this member with the method of joints."))); _tekst = sb.ToString(); return; }

        var ci = CultureInfo.CurrentCulture;
        var regels = new List<HandCalcStep>
        {
            new(Lang.T("Cut"), string.Join(", ", c.Cut.Select(L)), Lang.T("free body") + ": " + string.Join(", ", c.Side)),
        };
        if (c.Method == "Ritter point" && c.Point is Vec3 p)
        {
            regels.Add(new(Lang.T("Ritter point"), string.Format(ci, Lang.T("where {0} meet: x = {1:0} mm, y = {2:0} mm"), string.Join(" and ", c.Cut.Skip(1).Select(L)), p.X * 1000, p.Y * 1000), ""));
            regels.Add(new(Lang.T("Moment of the loads and reactions on the free body"), "Σ M_ext", string.Format(ci, "{0:0.0000} kNm", c.MomentExt)));
            regels.Add(new(Lang.T("Lever arm of the member force"), "a", string.Format(ci, "{0:0.0} mm", c.Arm * 1000)));
            regels.Add(new(Lang.T("Member force"), string.Format(ci, "N = Σ M_ext / a = {0:0.0000} / {1:0.0000}", c.MomentExt, c.Arm), string.Format(ci, "{0:+0.000;-0.000;0.000} kN", c.N)));
        }
        else
        {
            regels.Add(new(Lang.T(c.Method), Lang.T("equilibrium of the forces on the free body"), string.Format(ci, "{0:0.0000} kN", c.MomentExt)));
            regels.Add(new(Lang.T("Member force"), "N", string.Format(ci, "{0:+0.000;-0.000;0.000} kN", c.N)));
        }
        bool ok = c.Difference <= 1e-6 + 1e-6 * Math.Abs(c.SolverN);
        regels.Add(new(Lang.T("Solver"), string.Format(ci, "N = {0:+0.000;-0.000;0.000} kN", c.SolverN),
                       Lang.T(ok ? "the same: the analysis is correct" : "different: check the model") + string.Format(ci, " (Δ = {0:0.000000} kN)", c.Difference)));
        int k = 1;
        foreach (var s in regels) _ritter.Children.Add(Stap(k++, s));
        sb.AppendLine(Lang.T("Statics check: method of sections (Ritter)"));
        sb.AppendLine(HandCalc.Text(regels));
        _tekst = sb.ToString();
    }

    void RitterAlles()
    {
        List<RitterCut> alles;
        try { alles = Ritter.CheckAll(_t, _r); } catch (InvalidOperationException ex) { _samenvatting.Text = ex.Message; return; }
        int goed = alles.Count(c => c.Difference <= 1e-6 + 1e-6 * Math.Abs(c.SolverN));
        _samenvatting.Text = string.Format(CultureInfo.CurrentCulture, Lang.T("{0} of {1} members checked with a cut; {2} agree with the solver."), alles.Count, _t.Members.Count, goed);
        _samenvatting.Foreground = goed == alles.Count ? Stijl.Goed : Stijl.Fout;
    }
}
