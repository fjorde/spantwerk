using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

public record SnijRij(string Stuk, string Staaf, string Profiel, string Metaal, string Strook, string Lengte, string Zetten);

/// <summary>Cutting plan: the strips nested on the steel and aluminium sheets (to scale), with the cutting and folding list.</summary>
public class NestingWindow : Window
{
    public NestingWindow(Window owner, NestingResult n, SheetSettings s, string titel)
    {
        Owner = owner;
        Title = $"Cutting plan - {titel}";
        Width = 1180;
        Height = 780;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;
        var grid = new Grid { Margin = new Thickness(10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var links = new StackPanel();
        var kop = new TextBlock
        {
            Text = n.Fits ? "✔  All strips fit on the available sheets" : "✖  The strips do NOT fit on the available sheets",
            FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = n.Fits ? Stijl.Goed : Stijl.Fout, Margin = new Thickness(4, 0, 0, 4),
        };
        links.Children.Add(kop);
        links.Children.Add(Stijl.Zacht($"Steel: {n.Area(false) / 1e4:0} cm² in {n.SheetsNeeded(false)} sheet(s) of {s.SteelLength:0} × {s.SteelWidth:0} (available {s.SteelSheets}).   " +
                                       $"Aluminium: {n.Area(true) / 1e4:0} cm² in {n.SheetsNeeded(true)} sheet(s) of {s.AluLength:0} × {s.AluWidth:0} (available {s.AluSheets}).   " +
                                       $"Cutting loss {s.Kerf:0.#} mm between strips; strips longer than {s.MaxStrip:0} mm are made of two parts."));
        if (n.TooLarge.Count > 0)
            links.Children.Add(new TextBlock { Text = "Too large for a sheet: " + string.Join(", ", n.TooLarge.Select(p => p.Id)), Foreground = Stijl.Fout, TextWrapping = TextWrapping.Wrap });
        foreach (var sheet in n.Sheets.OrderBy(x => x.Alu).ThenBy(x => x.Index))
            links.Children.Add(Plaat(sheet));
        if (n.Sheets.Count == 0) links.Children.Add(Stijl.Zacht("No sheet profiles."));
        var sv = new ScrollViewer { Content = links, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 10, 0) };
        grid.Children.Add(sv);

        var rechts = new DockPanel();
        var knoppen = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        knoppen.Children.Add(Stijl.Knop(Stijl.IOpslaan, "Save cutting list (CSV)", "Strips to cut and fold, for Excel", () =>
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "CSV for Excel (*.csv)|*.csv", FileName = "cutting list.csv" };
            if (dlg.ShowDialog(this) == true) System.IO.File.WriteAllText(dlg.FileName, CuttingListCsv(n.Pieces, n.Pieces.Count > 0 ? (Profielen.Zoek(n.Pieces[0].Profile)?.T ?? 2) : 2), new UTF8Encoding(true));
        }, groot: false));
        DockPanel.SetDock(knoppen, Dock.Top);
        rechts.Children.Add(knoppen);
        var gv = new GridView();
        foreach (var (k, p, w) in new[] { ("Piece", "Stuk", 64.0), ("Member", "Staaf", 56.0), ("Profile", "Profiel", 120.0), ("Metal", "Metaal", 72.0),
                                          ("Strip width", "Strook", 74.0), ("Length", "Lengte", 64.0), ("Folding", "Zetten", 220.0) })
            gv.Columns.Add(new GridViewColumn { Header = k, DisplayMemberBinding = new Binding(p), Width = w });
        var lijst = new ListView { View = gv, ItemsSource = n.Pieces.OrderBy(p => p.Alu).ThenBy(p => p.Id, StringComparer.Ordinal).Select(Rij).ToList() };
        rechts.Children.Add(lijst);
        Grid.SetColumn(rechts, 1);
        grid.Children.Add(rechts);
        Content = grid;
    }

    static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Folding instruction: which bends to make, from the developed (unfolded) strip.</summary>
    public static string Folding(CutPiece c)
    {
        if (c.Shape == "splice") return "flat splice plate: no bends, drill / punch the bolt holes";
        if (c.Shape == "plate") return "flat gusset plate: no bends";
        var p = Profielen.Zoek(c.Profile);
        if (p is null) return "";
        double t = p.T;
        return p.Vorm switch
        {
            "strip" => "no bends (flat)",
            "hoek" or "2L" => $"1 × 90° in the middle: legs {F(p.H)} + {F(p.H)}",
            "U" => $"2 × 90°: flanges {F(p.B)}, web {F(p.H)}",
            "2U" => $"2 × 90°: flanges {F((p.B - Profielen.GapBackToBack) / 2)}, web {F(p.H)}",
            "koker" => $"3 × 90° + closing seam: {F(p.H)} × {F(p.B)} outside",
            _ => "",
        } + (c.Spliced ? "  (part of a spliced member: butt joint + splice plate)" : "") + (t > 0 ? "" : "");
    }

    static SnijRij Rij(CutPiece c) => new(c.Id, c.Member, Tr.Profile(c.Profile), c.Alu ? "Aluminium" : "Steel", $"{F(c.Width)} mm", $"{F(c.Length)} mm", Folding(c));

    public static string CuttingListCsv(IEnumerable<CutPiece> pieces, double t)
    {
        var sb = new StringBuilder("sep=;\r\nPiece;Member;Profile;Metal;Strip width [mm];Length [mm];Thickness [mm];Folding\r\n");
        foreach (var c in pieces.OrderBy(p => p.Alu).ThenBy(p => p.Id, StringComparer.Ordinal))
            sb.Append($"{c.Id};{c.Member};{Tr.Profile(c.Profile)};{(c.Alu ? "Aluminium" : "Steel")};{F(c.Width)};{F(c.Length)};{F(t)};{Folding(c)}\r\n");
        return sb.ToString();
    }

    static UIElement Plaat(SheetLayout s)
    {
        double schaal = 0.6;               // px per mm
        var c = new Canvas { Width = s.Length * schaal, Height = s.Width * schaal, Background = s.Alu ? Kleuren.B("#eef1f4") : Kleuren.B("#e8eef7"), ClipToBounds = true };
        var kleur = s.Alu ? Kleuren.C(Kleuren.AluHex) : Kleuren.C(Kleuren.SteelHex);
        foreach (var p in s.Pieces)
        {
            var r = new Border
            {
                Width = Math.Max(1, p.SizeX * schaal), Height = Math.Max(1, p.SizeY * schaal), Background = Kleuren.B(kleur, s.Alu ? 0.85 : 0.75),
                BorderBrush = Kleuren.B(Kleuren.Darker(kleur, 0.5)), BorderThickness = new Thickness(0.8),
                ToolTip = $"{p.Piece.Id}: {Tr.Profile(p.Piece.Profile)}, strip {F(p.Piece.Width)} × {F(p.Piece.Length)} mm\n{Folding(p.Piece)}",
                Child = new TextBlock
                {
                    Text = $"{p.Piece.Id}  {F(p.Piece.Width)}×{F(p.Piece.Length)}", FontSize = 10, Foreground = s.Alu ? Kleuren.Tekst : Brushes.White,
                    Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                },
            };
            Canvas.SetLeft(r, p.X * schaal);
            Canvas.SetTop(r, p.Y * schaal);
            c.Children.Add(r);
        }
        var sp = new StackPanel { Margin = new Thickness(4, 10, 4, 6) };
        sp.Children.Add(new TextBlock
        {
            Text = $"{(s.Alu ? "Aluminium" : "Steel")} sheet {s.Index}  ·  {s.Length:0} × {s.Width:0} mm  ·  used {s.Utilisation * 100:0} %" + (s.Extra ? "  ·  EXTRA SHEET (not available!)" : ""),
            FontWeight = FontWeights.SemiBold, Foreground = s.Extra ? Stijl.Fout : Kleuren.Tekst, Margin = new Thickness(0, 0, 0, 4),
        });
        sp.Children.Add(new Border { Child = c, BorderBrush = s.Extra ? Stijl.Fout : Stijl.Rand, BorderThickness = new Thickness(s.Extra ? 2 : 1), HorizontalAlignment = HorizontalAlignment.Left });
        return sp;
    }
}
