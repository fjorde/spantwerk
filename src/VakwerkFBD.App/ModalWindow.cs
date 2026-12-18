using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>Natural frequencies (<see cref="Modal"/>): the lowest vibration modes of the pin-jointed truss with lumped masses, with or
/// without the mass of the test load. A low frequency with the load attached means a swinging load can give a dynamic factor above 1.</summary>
public sealed class ModalWindow : Window
{
    public sealed record Rij(string Nr, string F, string T, string Knoop, string Richting);

    readonly Truss _t;
    readonly Materiaal _mat;
    readonly AnalysisSettings _as;
    readonly CheckBox _metLast = new() { Content = Lang.T("Include the mass of the test load"), IsChecked = true, Margin = new Thickness(0, 6, 0, 6) };
    readonly TextBlock _eerste = new() { FontSize = 22, FontWeight = FontWeights.SemiBold };
    readonly TextBlock _sub = new() { TextWrapping = TextWrapping.Wrap, Foreground = Stijl.TekstZacht };
    readonly ListView _lijst = new() { BorderThickness = new Thickness(0) };
    readonly TextBlock _opm = new() { TextWrapping = TextWrapping.Wrap, Foreground = Stijl.TekstZacht, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 0) };

    public ModalWindow(Window owner, Truss t, Materiaal mat, AnalysisSettings a)
    {
        Owner = owner;
        _t = t; _mat = mat; _as = a;
        Title = Lang.T("Natural frequencies");
        Width = 760;
        Height = 620;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        Icon = AppInfo.Icoon;
        Stijl.Toepassen(this);

        var gv = new GridView();
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Mode"), DisplayMemberBinding = new Binding("Nr"), Width = 60 });
        gv.Columns.Add(new GridViewColumn { Header = "f [Hz]", DisplayMemberBinding = new Binding("F"), Width = 90 });
        gv.Columns.Add(new GridViewColumn { Header = "T [s]", DisplayMemberBinding = new Binding("T"), Width = 90 });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Moves most at node"), DisplayMemberBinding = new Binding("Knoop"), Width = 160 });
        gv.Columns.Add(new GridViewColumn { Header = Lang.T("Direction"), DisplayMemberBinding = new Binding("Richting"), Width = 160 });
        _lijst.View = gv;
        _metLast.Checked += (_, _) => Bereken();
        _metLast.Unchecked += (_, _) => Bereken();

        var kop = new StackPanel();
        kop.Children.Add(Stijl.Kop(Lang.T("Natural frequencies"), 16));
        kop.Children.Add(Stijl.Zacht(Lang.T("Free vibration of the pin-jointed truss: half of each member's mass at each end node, the bolts and plates spread over the nodes, and the test load as a mass at its node. K φ = ω² M φ, f = ω / 2π.")));
        kop.Children.Add(_metLast);
        kop.Children.Add(_eerste);
        kop.Children.Add(_sub);

        var root = new DockPanel { Margin = new Thickness(10) };
        var k = Kaartje(kop, new Thickness(0, 0, 0, 8));
        DockPanel.SetDock(k, Dock.Top);
        root.Children.Add(k);
        var onder = new DockPanel();
        DockPanel.SetDock(_opm, Dock.Bottom);
        onder.Children.Add(_opm);
        onder.Children.Add(_lijst);
        root.Children.Add(Kaartje(onder, new Thickness(0)));
        Content = root;
        Loaded += (_, _) => Bereken();
    }

    static Border Kaartje(UIElement inhoud, Thickness marge) => new()
    {
        Child = inhoud, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14, 10, 14, 10), Margin = marge,
    };

    static string Richting(Vec3 v, int dim)
    {
        double ax = Math.Abs(v.X), ay = Math.Abs(v.Y), az = Math.Abs(v.Z);
        if (dim == 2) return Lang.T(ay >= ax ? "vertical" : "horizontal");
        // 3D: x along the span, y across (between the truss planes), z up
        return ay >= ax && ay >= az ? Lang.T("sideways (out of plane)") : Lang.T(az >= ax ? "vertical" : "horizontal (along the span)");
    }

    async void Bereken()
    {
        if (_t.Members.Count == 0) { _eerste.Text = Lang.T("Draw a truss first (at least 2 nodes and 1 member)"); return; }
        bool last = _metLast.IsChecked == true;
        _eerste.Text = Lang.T("Calculating ...");
        _eerste.Foreground = Stijl.TekstZacht;
        Cursor = Cursors.Wait;
        var t = _t.Clone();
        ModalResult r;
        try { r = await Task.Run(() => Modal.Run(t, _mat, _as, 6, last)); }
        catch (InvalidOperationException ex) { _eerste.Text = ex.Message; _eerste.Foreground = Stijl.Fout; return; }
        finally { Cursor = null; }

        var ci = CultureInfo.CurrentCulture;
        if (r.Modes.Count == 0) { _eerste.Text = Lang.T("No vibration modes (is the truss stable?)"); _eerste.Foreground = Stijl.Fout; _lijst.ItemsSource = null; return; }
        double f1 = r.FirstHz;
        _eerste.Text = string.Format(ci, Lang.T("Lowest frequency {0:0.0} Hz"), f1);
        _eerste.Foreground = f1 < 5 ? Stijl.Let : Stijl.Goed;
        _sub.Text = string.Format(ci, Lang.T("Mass {0:0.000} kg."), r.MassKg) + " " +
                    Lang.T(f1 < 5 ? "Low: the structure is soft, a load that swings or is set down with a jolt can make it vibrate (dynamic factor above 1)."
                                  : "Well above the rhythm of a swinging or bumped load: a static calculation is fine.");
        _lijst.ItemsSource = r.Modes.Select(m => new Rij(m.Number.ToString(CultureInfo.InvariantCulture), m.FrequencyHz.ToString("0.00", ci),
                                                          m.FrequencyHz > 0 ? (1 / m.FrequencyHz).ToString("0.000", ci) : "-", m.MaxNode,
                                                          Richting(m.Shape[m.MaxNode], _t.Dim))).ToList();
        _opm.Text = string.Join(" ", r.Notes.Select(Lang.T).Append(_t.Dim == 2 ? Lang.T("A 2D truss only vibrates in its own plane here; sideways modes need the 3D model.") : ""));
    }
}
