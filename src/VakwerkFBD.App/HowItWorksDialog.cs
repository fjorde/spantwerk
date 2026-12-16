using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VakwerkFBD.App;

/// <summary>"How it works" pop-up: a short guide that can be closed, with a check box to stop showing it at start-up.</summary>
public class HowItWorksDialog : Window
{
    public HowItWorksDialog(Window owner)
    {
        Owner = owner;
        Title = "How it works";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.Height;
        Width = 600;
        ResizeMode = ResizeMode.NoResize;
        Background = Stijl.Paneel;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        var sp = new StackPanel { Margin = new Thickness(26, 20, 26, 18) };
        var kop = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        kop.Children.Add(new TextBlock { Text = Stijl.IInfo, FontFamily = Stijl.Iconen, FontSize = 22, Foreground = Stijl.Accent, Margin = new Thickness(0, 2, 10, 0) });
        kop.Children.Add(new TextBlock { Text = $"How {AppInfo.Naam} works", FontSize = 20, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(kop);
        sp.Children.Add(new TextBlock { Text = "From an idea to the lightest truss that carries the test load, in five steps.", Foreground = Stijl.TekstZacht, Margin = new Thickness(0, 0, 0, 14), TextWrapping = TextWrapping.Wrap });
        foreach (var (nr, titel, tekst) in new[]
                 {
                     ("1", "Start", "Pick a project template (KUBO, Octatube, Mammoet) or a truss generator on the start screen, or draw yourself: Node, then Member. " +
                                    "Symmetry (M) mirrors everything you draw; Auto members (A) connects your nodes."),
                     ("2", "Supports and load", "Choose Support or Load and click a node. Analysis > Test load puts the 70 kg on the load point."),
                     ("3", "Solve (F5)", "Member forces, reactions and deflection. Colour by Utilisation shows a heat map from green (easy) to red (critical), with a legend."),
                     ("4", "Optimize (F6)", "Every member gets the lightest profile in steel or aluminium: flat strip, L, U, box, 2L or 2U, with safety factor, buckling, bolts " +
                                            "and the available sheets taken into account. Click a member to change its profile yourself."),
                     ("5", "Check and build", "Requirements shows what the project demands. Cutting plan nests the strips on the sheets; Report makes the calculation report, " +
                                              "bill of materials, cutting list and a SolidWorks export."),
                 })
        {
            var rij = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var bol = new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Stijl.AccentZacht, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = nr, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Stijl.Accent, FontWeight = FontWeights.Bold },
            };
            DockPanel.SetDock(bol, Dock.Left);
            rij.Children.Add(bol);
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = titel, FontWeight = FontWeights.SemiBold });
            t.Children.Add(new TextBlock { Text = tekst, TextWrapping = TextWrapping.Wrap, Foreground = Kleuren.Tekst });
            rij.Children.Add(t);
            sp.Children.Add(rij);
        }
        sp.Children.Add(new TextBlock { Text = "Mouse: wheel = zoom, right-drag = pan; in 3D left-drag = rotate.  Shortcuts: Report > Shortcuts.", Foreground = Stijl.TekstZacht, FontSize = 12, Margin = new Thickness(0, 2, 0, 14), TextWrapping = TextWrapping.Wrap });
        var onder = new DockPanel();
        var vink = new CheckBox { Content = "Don't show this again at start-up", IsChecked = !AppSettings.Current.ShowHowItWorks, VerticalAlignment = VerticalAlignment.Center };
        var ok = Stijl.Tekstknop("Got it", () => Close(), accent: true, breedte: 110);
        ok.IsDefault = true;
        ok.IsCancel = true;
        DockPanel.SetDock(ok, Dock.Right);
        onder.Children.Add(ok);
        onder.Children.Add(vink);
        sp.Children.Add(onder);
        Content = sp;
        Closed += (_, _) =>
        {
            AppSettings.Current.ShowHowItWorks = vink.IsChecked != true;
            AppSettings.Current.Save();
        };
    }
}
