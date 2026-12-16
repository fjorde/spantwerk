using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VakwerkFBD.App;

/// <summary>Segmented EN | NL switch. Choosing the other language restarts the program with the open model.</summary>
public static class TaalKnop
{
    /// <summary>Called with "en" or "nl" when the user picks the other language.</summary>
    public static Action<string>? Wissel { get; set; }

    public static Border Maak(bool donker)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (code, tekst, tip) in new[] { ("en", "EN", "English"), ("nl", "NL", "Nederlands") })
        {
            bool actief = AppSettings.Current.Language == code;
            var b = new Button
            {
                Content = new TextBlock
                {
                    Text = tekst, FontWeight = FontWeights.SemiBold, FontSize = 12,
                    Foreground = actief ? Brushes.White : donker ? Stijl.KopbalkTekst : Kleuren.Tekst,
                },
                ToolTip = tip, Padding = new Thickness(10, 3, 10, 3), BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand,
                Background = actief ? Stijl.Accent : Brushes.Transparent,
                Template = Sjabloon(),
            };
            b.Click += (_, _) => { if (!actief) Wissel?.Invoke(code); };
            sp.Children.Add(b);
        }
        return new Border
        {
            Child = sp, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), Padding = new Thickness(2),
            BorderBrush = donker ? Kleuren.B("#ffffff", 0.3) : Stijl.Rand, Background = donker ? Kleuren.B("#ffffff", 0.06) : Stijl.Paneel,
            VerticalAlignment = VerticalAlignment.Center, ToolTip = "Language / Taal",
        };
    }

    static ControlTemplate Sjabloon()
    {
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        bd.AppendChild(cp);
        return new ControlTemplate(typeof(Button)) { VisualTree = bd };
    }
}

/// <summary>Message boxes in the chosen language.</summary>
public static class Dlg
{
    public static MessageBoxResult Show(Window owner, string tekst, string titel, MessageBoxButton knoppen = MessageBoxButton.OK, MessageBoxImage icoon = MessageBoxImage.None)
        => MessageBox.Show(owner, Vertaal(tekst), Lang.T(titel), knoppen, icoon);

    /// <summary>Messages are often several sentences or blocks: translate every line / paragraph.</summary>
    static string Vertaal(string s)
    {
        if (!Lang.Dutch) return s;
        var t = Lang.T(s);
        if (t != s) return t;
        return string.Join("\n", s.Split('\n').Select(r => Lang.T(r)));
    }
}
