using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Available sheets (project: one steel and one aluminium sheet of 1000 x 500 mm).</summary>
public class SheetSettings
{
    public double SteelLength { get; set; } = 1000;
    public double SteelWidth { get; set; } = 500;
    public int SteelSheets { get; set; } = 1;
    public double AluLength { get; set; } = 1000;
    public double AluWidth { get; set; } = 500;
    public int AluSheets { get; set; } = 1;
    /// <summary>Saw / shear loss between strips [mm].</summary>
    public double Kerf { get; set; } = 2;
    /// <summary>Longest strip [mm]. Booklet (step 17): strips can be at most 50 cm long; longer members consist of 2 or more parts.</summary>
    public double MaxStrip { get; set; } = 500;
    /// <summary>Overlap for a spliced member [mm].</summary>
    public double SpliceOverlap { get; set; } = 40;
    /// <summary>Cut the gusset plates from the same sheets (they take sheet area too).</summary>
    public bool IncludeGussets { get; set; } = true;
    /// <summary>Name of the preset the sizes came from (see <see cref="SheetPresets"/>), or "Custom".</summary>
    public string Preset { get; set; } = SheetPresets.Booklet;

    public SheetSettings Clone() => (SheetSettings)MemberwiseClone();
    public (double L, double W, int N) For(bool alu) => alu ? (AluLength, AluWidth, AluSheets) : (SteelLength, SteelWidth, SteelSheets);
}

/// <summary>Sheet material of the project booklet (SEM1 2026-2027): per group one steel and one aluminium sheet (possibly a third),
/// 1000 × 500 mm ± 10 mm; steel DC01 1 or 1.5 mm, aluminium 1050A-H14 1, 1.5 or 2 mm.</summary>
public static class SheetPresets
{
    public const string Booklet = "Booklet: 1 steel + 1 aluminium sheet, 1000 × 500 mm";
    public const string BookletMin = "Booklet, smallest within tolerance: 990 × 490 mm";
    public const string ThirdSteel = "Booklet + third sheet (steel)";
    public const string ThirdAlu = "Booklet + third sheet (aluminium)";
    public const string Custom = "Custom sizes";
    public static readonly string[] Names = { Booklet, BookletMin, ThirdSteel, ThirdAlu, Custom };
    public static readonly double[] SteelThicknesses = { 1.0, 1.5 };
    public static readonly double[] AluThicknesses = { 1.0, 1.5, 2.0 };

    /// <summary>Apply a preset to the sheet sizes and counts (not to Custom).</summary>
    public static void Apply(SheetSettings s, string name)
    {
        s.Preset = name;
        if (name == Custom) return;
        double L = name == BookletMin ? 990 : 1000, W = name == BookletMin ? 490 : 500;
        s.SteelLength = s.AluLength = L;
        s.SteelWidth = s.AluWidth = W;
        s.SteelSheets = name == ThirdSteel ? 2 : 1;
        s.AluSheets = name == ThirdAlu ? 2 : 1;
    }

    /// <summary>Mass of one sheet [kg].</summary>
    public static double SheetMass(SheetSettings s, bool alu, double t) =>
        alu ? s.AluLength * s.AluWidth * t * 1e-9 * 2705 : s.SteelLength * s.SteelWidth * t * 1e-9 * 7850;
}

/// <summary>A flat strip to cut: width = developed (unfolded) width, length along the member.</summary>
public record CutPiece(string Id, string Member, string Profile, string Shape, bool Alu, double Width, double Length, bool Spliced);

/// <summary>Placed piece; Rotated = turned 90° (its length runs across the sheet).</summary>
public record PlacedPiece(CutPiece Piece, double X, double Y, bool Rotated = false)
{
    public double SizeX => Rotated ? Piece.Width : Piece.Length;
    public double SizeY => Rotated ? Piece.Length : Piece.Width;
}

public class SheetLayout
{
    public bool Alu { get; init; }
    public int Index { get; init; }
    public double Length { get; init; }
    public double Width { get; init; }
    public bool Extra { get; init; }                     // more sheets than available
    public List<PlacedPiece> Pieces { get; } = new();
    public double UsedArea => Pieces.Sum(p => p.Piece.Width * p.Piece.Length);
    public double Utilisation => UsedArea / (Length * Width);
}

public class NestingResult
{
    public List<CutPiece> Pieces { get; init; } = new();
    public List<SheetLayout> Sheets { get; } = new();
    public List<CutPiece> TooLarge { get; } = new();
    public bool Fits => TooLarge.Count == 0 && Sheets.All(s => !s.Extra);
    public int SheetsNeeded(bool alu) => Sheets.Count(s => s.Alu == alu);
    public double Area(bool alu) => Pieces.Where(p => p.Alu == alu).Sum(p => p.Width * p.Length);
}

/// <summary>Cutting list and a simple shelf nesting of the strips on the available sheets.</summary>
public static class Nesting
{
    public static List<CutPiece> Pieces(Truss t, Materiaal fallback, IReadOnlyDictionary<Member, string> labels, SheetSettings s,
                                        ConnectionSettings? connections = null)
    {
        var uit = new List<CutPiece>();
        connections = connections?.For(t);
        foreach (var m in t.Members)
        {
            var p = DesignCheck.ProfileOf(t, m);
            if (p is null || !p.Project) continue;
            var mat = DesignCheck.MaterialOf(p, fallback);
            double L = t.Length(m) * 1000.0;
            string lab = labels.TryGetValue(m, out var l) ? l : m.ToString();
            // longer than one strip: butt-jointed parts (as long as possible) plus a bolted splice plate per joint
            var sp = Splice.Plan(p, L, s, connections ?? new ConnectionSettings());
            var lengtes = sp is null ? new List<double> { L } : sp.PartLengths.ToList();
            int delen = lengtes.Count;
            for (int k = 0; k < p.Pieces; k++)
            {
                for (int j = 0; j < delen; j++)
                {
                    string id = lab + (p.Pieces > 1 ? (k == 0 ? "a" : "b") : "") + (delen > 1 ? $".{j + 1}" : "");
                    uit.Add(new CutPiece(id, lab, p.Naam, p.Vorm, mat.IsAlu, p.Strook, lengtes[j], delen > 1));
                }
                if (sp is not null)
                    for (int j = 0; j < sp.Splices; j++)
                        uit.Add(new CutPiece($"S-{lab}{(p.Pieces > 1 ? (k == 0 ? "a" : "b") : "")}{(sp.Splices > 1 ? $".{j + 1}" : "")}", lab, "splice plate", "splice",
                                             mat.IsAlu, sp.PlateWidth, sp.PlateLength, false));
            }
        }
        if (s.IncludeGussets && connections is { GussetPlates: true } && uit.Count > 0)
        {
            // gusset plates (nodes with 3 or more members) from the sheet of the metal most members use, as in the mass estimate
            bool alu = uit.Count(x => x.Alu) > uit.Count(x => !x.Alu);
            foreach (var n in t.NodeNames)
            {
                int k = t.Members.Count(m => m.Has(n) && !Manufacture.NeedsTabs(t, m));
                if (k < 3) continue;
                double zijde = Math.Ceiling(Math.Sqrt(k * connections.GussetAreaPerEnd) / 5) * 5;
                uit.Add(new CutPiece($"G-{n}", n, "gusset plate", "plate", alu, zijde, zijde, false));
            }
            // tab width as in the mass estimate and the 3D view: at the sheet thickness that exists for the plate metal
            var (tw, tl) = Manufacture.TabSize(connections, GussetCheck.Thickness(connections, alu ? Optimizer.Aluminium : Optimizer.Steel));
            foreach (var m in t.Members.Where(m => Manufacture.NeedsTabs(t, m)))
            {
                string lab = labels.TryGetValue(m, out var l) ? l : m.ToString();
                uit.Add(new CutPiece($"T-{lab}.1", lab, "bent tab", "tab", alu, Math.Round(tw), Math.Round(tl), false));
                uit.Add(new CutPiece($"T-{lab}.2", lab, "bent tab", "tab", alu, Math.Round(tw), Math.Round(tl), false));
            }
        }
        return uit;
    }

    class Shelf { public double Y, H, X; }

    /// <summary>Shelf nesting: rows across the sheet; a piece goes into the lowest row it fits in, turned 90° if that fits
    /// better, otherwise a new row is started (or a new sheet).</summary>
    static NestingResult NestShelf(List<CutPiece> pieces, SheetSettings s)
    {
        var res = new NestingResult { Pieces = pieces };
        foreach (bool alu in new[] { false, true })
        {
            var (SL, SW, beschikbaar) = s.For(alu);
            var lijst = pieces.Where(p => p.Alu == alu).OrderByDescending(p => Math.Min(p.Width, p.Length) > 0 && p.Length > SW ? 1 : 0)
                              .ThenByDescending(p => p.Width).ThenByDescending(p => p.Length).ToList();
            var platen = new List<(SheetLayout sheet, List<Shelf> shelves)>();
            foreach (var p in lijst)
            {
                var standen = new List<(double lx, double ly, bool rot)>();
                if (p.Length <= SL + 1e-9 && p.Width <= SW + 1e-9) standen.Add((p.Length, p.Width, false));
                if (p.Width <= SL + 1e-9 && p.Length <= SW + 1e-9 && Math.Abs(p.Width - p.Length) > 1e-9) standen.Add((p.Width, p.Length, true));
                if (standen.Count == 0) { res.TooLarge.Add(p); continue; }
                bool geplaatst = false;
                foreach (var (sheet, shelves) in platen)
                {
                    // best fitting existing row (least wasted height)
                    Shelf? beste = null;
                    (double lx, double ly, bool rot) bs = default;
                    foreach (var sh in shelves)
                        foreach (var st in standen)
                            if (sh.H >= st.ly - 1e-9 && sh.X + st.lx <= SL + 1e-9 && (beste is null || sh.H - st.ly < beste.H - bs.ly))
                            { beste = sh; bs = st; }
                    if (beste is not null)
                    {
                        sheet.Pieces.Add(new PlacedPiece(p, beste.X, beste.Y, bs.rot));
                        beste.X += bs.lx + s.Kerf;
                        geplaatst = true;
                        break;
                    }
                    double yTop = shelves.Count == 0 ? 0 : shelves.Max(x => x.Y + x.H) + s.Kerf;
                    foreach (var st in standen.OrderBy(x => x.ly))
                        if (yTop + st.ly <= SW + 1e-9)
                        {
                            shelves.Add(new Shelf { Y = yTop, H = st.ly, X = st.lx + s.Kerf });
                            sheet.Pieces.Add(new PlacedPiece(p, 0, yTop, st.rot));
                            geplaatst = true;
                            break;
                        }
                    if (geplaatst) break;
                }
                if (!geplaatst)
                {
                    var st = standen.OrderBy(x => x.ly).First();
                    var sheet = new SheetLayout { Alu = alu, Index = platen.Count + 1, Length = SL, Width = SW, Extra = platen.Count >= beschikbaar };
                    var shelves = new List<Shelf> { new() { Y = 0, H = st.ly, X = st.lx + s.Kerf } };
                    sheet.Pieces.Add(new PlacedPiece(p, 0, 0, st.rot));
                    platen.Add((sheet, shelves));
                }
            }
            res.Sheets.AddRange(platen.Select(x => x.sheet));
        }
        return res;
    }

    /// <summary>Cutting plan: per metal several packing methods are tried (rows, and MaxRects with four piece orders, pieces may turn
    /// 90°) and the one that needs the fewest sheets is kept.</summary>
    public static NestingResult Nest(List<CutPiece> pieces, SheetSettings s)
    {
        var res = new NestingResult { Pieces = pieces };
        foreach (bool alu in new[] { false, true })
        {
            var deel = pieces.Where(p => p.Alu == alu).ToList();
            if (deel.Count == 0) continue;
            var opties = new List<(List<SheetLayout> sheets, List<CutPiece> teGroot)>();
            var rijen = NestShelf(deel, s);
            opties.Add((rijen.Sheets, rijen.TooLarge));
            foreach (var sleutel in new Func<CutPiece, double>[] { p => p.Width * p.Length, p => Math.Max(p.Width, p.Length), p => p.Width, p => p.Length })
                opties.Add(MaxRects(deel, s, alu, sleutel));
            var beste = opties.OrderBy(o => o.teGroot.Count).ThenBy(o => o.sheets.Count)
                              .ThenBy(o => o.sheets.Count == 0 ? 0 : o.sheets[^1].Utilisation).First();
            res.Sheets.AddRange(beste.sheets);
            res.TooLarge.AddRange(beste.teGroot);
        }
        return res;
    }

    readonly record struct Vrij(double X, double Y, double W, double H)
    {
        public double R => X + W;
        public double B => Y + H;
        public bool Bevat(Vrij o) => o.X >= X - 1e-9 && o.Y >= Y - 1e-9 && o.R <= R + 1e-9 && o.B <= B + 1e-9;
    }

    /// <summary>MaxRects bin packing (best short side fit): keeps a list of all maximal free rectangles on each sheet.</summary>
    static (List<SheetLayout>, List<CutPiece>) MaxRects(List<CutPiece> deel, SheetSettings s, bool alu, Func<CutPiece, double> sleutel)
    {
        var (SL, SW, beschikbaar) = s.For(alu);
        double k = s.Kerf;
        var platen = new List<(SheetLayout sheet, List<Vrij> vrij)>();
        var teGroot = new List<CutPiece>();
        foreach (var p in deel.OrderByDescending(sleutel).ThenByDescending(p => p.Length))
        {
            var standen = new List<(double w, double h, bool rot)>();
            if (p.Length <= SL + 1e-9 && p.Width <= SW + 1e-9) standen.Add((p.Length + k, p.Width + k, false));
            if (p.Width <= SL + 1e-9 && p.Length <= SW + 1e-9 && Math.Abs(p.Width - p.Length) > 1e-9) standen.Add((p.Width + k, p.Length + k, true));
            if (standen.Count == 0) { teGroot.Add(p); continue; }
            bool geplaatst = false;
            foreach (var plaat in platen)
            {
                if (Plaats(plaat.sheet, plaat.vrij, p, standen)) { geplaatst = true; break; }
            }
            if (!geplaatst)
            {
                var sheet = new SheetLayout { Alu = alu, Index = platen.Count + 1, Length = SL, Width = SW, Extra = platen.Count >= beschikbaar };
                var vrij = new List<Vrij> { new(0, 0, SL + k, SW + k) };          // the kerf is not needed along the sheet edges
                Plaats(sheet, vrij, p, standen);
                platen.Add((sheet, vrij));
            }
        }
        return (platen.Select(x => x.sheet).ToList(), teGroot);
    }

    static bool Plaats(SheetLayout sheet, List<Vrij> vrij, CutPiece p, List<(double w, double h, bool rot)> standen)
    {
        double besteKort = double.PositiveInfinity, besteLang = double.PositiveInfinity;
        Vrij? doel = null;
        (double w, double h, bool rot) stand = default;
        foreach (var f in vrij)
            foreach (var st in standen)
                if (st.w <= f.W + 1e-9 && st.h <= f.H + 1e-9)
                {
                    double dx = f.W - st.w, dy = f.H - st.h, kort = Math.Min(dx, dy), lang = Math.Max(dx, dy);
                    if (kort < besteKort - 1e-9 || (Math.Abs(kort - besteKort) < 1e-9 && lang < besteLang))
                    { besteKort = kort; besteLang = lang; doel = f; stand = st; }
                }
        if (doel is not Vrij d) return false;
        var geplaatst = new Vrij(d.X, d.Y, stand.w, stand.h);
        sheet.Pieces.Add(new PlacedPiece(p, d.X, d.Y, stand.rot));
        var nieuw = new List<Vrij>();
        foreach (var f in vrij)
        {
            bool raakt = geplaatst.X < f.R - 1e-9 && geplaatst.R > f.X + 1e-9 && geplaatst.Y < f.B - 1e-9 && geplaatst.B > f.Y + 1e-9;
            if (!raakt) { nieuw.Add(f); continue; }
            if (geplaatst.X > f.X + 1e-9) nieuw.Add(new Vrij(f.X, f.Y, geplaatst.X - f.X, f.H));
            if (geplaatst.R < f.R - 1e-9) nieuw.Add(new Vrij(geplaatst.R, f.Y, f.R - geplaatst.R, f.H));
            if (geplaatst.Y > f.Y + 1e-9) nieuw.Add(new Vrij(f.X, f.Y, f.W, geplaatst.Y - f.Y));
            if (geplaatst.B < f.B - 1e-9) nieuw.Add(new Vrij(f.X, geplaatst.B, f.W, f.B - geplaatst.B));
        }
        vrij.Clear();
        for (int i = 0; i < nieuw.Count; i++)
        {
            bool binnen = false;
            for (int j = 0; j < nieuw.Count && !binnen; j++)
                if (i != j && nieuw[j].Bevat(nieuw[i]) && !(nieuw[i].Bevat(nieuw[j]) && i < j)) binnen = true;
            if (!binnen) vrij.Add(nieuw[i]);
        }
        return true;
    }
}