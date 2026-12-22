using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace VakwerkFBD.App;

/// <summary>Input field: a text box, a drop-down (Keuzes) or a check box (Keuzes = <see cref="Veld.JaNee"/>).</summary>
public record Veld(string Key, string Label, string Default, string[]? Keuzes = null)
{
    public static readonly string[] JaNee = { "yes", "no" };
}

/// <summary>Simple input dialog: one row per field.</summary>
public class InvoerVenster : Window
{
    readonly Dictionary<string, Control> _inv = new();
    public Dictionary<string, string>? Result { get; private set; }

    InvoerVenster(Window? owner, string titel, IReadOnlyList<Veld> velden, string? uitleg)
    {
        Title = titel;
        Owner = owner;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        MaxHeight = 820;
        Background = Stijl.Paneel;
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
        FontSize = 12.5;
        Stijl.Toepassen(this);
        var buiten = new StackPanel { Margin = new Thickness(18, 16, 18, 14) };
        buiten.Children.Add(new TextBlock { Text = titel, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        if (!string.IsNullOrWhiteSpace(uitleg))
            buiten.Children.Add(new TextBlock { Text = uitleg, TextWrapping = TextWrapping.Wrap, MaxWidth = 500, Foreground = Kleuren.TekstZacht, Margin = new Thickness(0, 0, 0, 12) });
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 240, MaxWidth = 460 });   // wide enough for long choices
        for (int i = 0; i < velden.Count; i++)
        {
            var v = velden[i];
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var lab = new TextBlock { Text = v.Label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 12, 4), MaxWidth = 300, TextWrapping = TextWrapping.Wrap };
            var hulp = Hulp.Voor(v.Label);
            FrameworkElement links = lab;
            if (hulp is not null)
            {
                // a small question mark: point at it (or at the field) for what the value means
                var vraag = new Border
                {
                    Child = new TextBlock { Text = "?", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Stijl.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    Width = 16, Height = 16, CornerRadius = new CornerRadius(8), BorderBrush = Stijl.Accent, BorderThickness = new Thickness(1), Background = Stijl.Paneel,
                    Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = System.Windows.Input.Cursors.Help, ToolTip = Tip(hulp),
                };
                ToolTipService.SetInitialShowDelay(vraag, 100);
                ToolTipService.SetShowDuration(vraag, 60000);
                lab.Margin = new Thickness(0, 4, 6, 4);
                var rij = new DockPanel();
                DockPanel.SetDock(vraag, Dock.Right);
                rij.Children.Add(vraag);
                rij.Children.Add(lab);
                links = rij;
            }
            Grid.SetRow(links, i);
            grid.Children.Add(links);
            Control c;
            if (v.Keuzes == Veld.JaNee)
                c = new CheckBox { IsChecked = v.Default == "yes", Margin = new Thickness(0, 5, 0, 5), VerticalAlignment = VerticalAlignment.Center };
            else if (v.Keuzes is not null)
            {
                var cb = new ComboBox { ItemsSource = v.Keuzes, SelectedItem = v.Default, Margin = new Thickness(0, 3, 0, 3) };
                if (cb.SelectedItem is null && v.Keuzes.Length > 0) cb.SelectedIndex = 0;
                c = cb;
            }
            else c = new TextBox { Text = v.Default, Margin = new Thickness(0, 3, 0, 3) };
            if (hulp is not null)
            {
                c.ToolTip = Tip(hulp);
                ToolTipService.SetShowDuration(c, 60000);
            }
            Grid.SetRow(c, i);
            Grid.SetColumn(c, 1);
            grid.Children.Add(c);
            _inv[v.Key] = c;
        }
        var sv = new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 600 };
        buiten.Children.Add(sv);
        var knoppen = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var ok = Stijl.Tekstknop("OK", () =>
        {
            Result = _inv.ToDictionary(kv => kv.Key, kv => kv.Value switch
            {
                ComboBox cb => cb.SelectedItem?.ToString() ?? "",
                CheckBox ch => ch.IsChecked == true ? "yes" : "no",
                TextBox tb => tb.Text,
                _ => "",
            });
            DialogResult = true;
        }, accent: true);
        ok.IsDefault = true;
        var annuleer = Stijl.Tekstknop("Cancel", () => DialogResult = false);
        annuleer.IsCancel = true;
        knoppen.Children.Add(annuleer);
        knoppen.Children.Add(ok);
        buiten.Children.Add(knoppen);
        Content = buiten;
        Loaded += (_, _) => { if (_inv.Count > 0) _inv.Values.First().Focus(); };
    }

    static ToolTip Tip(string tekst) => new() { Content = new TextBlock { Text = tekst, TextWrapping = TextWrapping.Wrap, MaxWidth = 360 } };

    public static Dictionary<string, string>? Vraag(Window? owner, string titel, IReadOnlyList<Veld> velden, string? uitleg = null)
    {
        var w = new InvoerVenster(owner, titel, velden, uitleg);
        return w.ShowDialog() == true ? w.Result : null;
    }

    /// <summary>Read a number with a point or a comma as the decimal separator.</summary>
    public static double Getal(string s)
    {
        s = s.Trim().Replace(',', '.');
        return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    public static string Tekst(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
}
