using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>A rectangle cut away from the flat strip [mm]: x along the length, y across the developed width.</summary>
public readonly record struct Cutout(double X0, double X1, double Y0, double Y1);

/// <summary>Workshop drawing of one kind of piece: the flat strip as cut (developed width × length) with the fold lines, the holes
/// and the notches, and how many of it are needed. x runs along the piece from the left end, y across from the first edge.</summary>
public sealed class PartDrawing
{
    public string Id { get; init; } = "";
    /// <summary>"member", "part" (a part of a spliced member) or "splice" (splice plate).</summary>
    public string Kind { get; init; } = "member";
    public List<string> Members { get; } = new();
    public int Count { get; set; }
    public string Profile { get; init; } = "";
    public string Shape { get; init; } = "";
    public bool Alu { get; init; }
    public double Thickness { get; init; }
    public double Width { get; init; }
    public double Length { get; init; }
    /// <summary>Fold lines across the width (y [mm] from the first edge), all 90°.</summary>
    public List<double> Folds { get; } = new();
    /// <summary>Flat faces between the folds, from the first edge [mm].</summary>
    public List<double> Faces { get; } = new();
    public List<(double X, double Y)> Holes { get; } = new();
    public double HoleDiameter { get; init; }
    public List<Cutout> Cutouts { get; } = new();
    public List<string> Notes { get; } = new();
    /// <summary>Same piece: profile, sizes, holes and notches equal (to 0.1 mm).</summary>
    public string Key => string.Join("|", Kind == "splice" ? "S" : "M", Profile, Shape, $"{Width:0.0}", $"{Length:0.0}", $"{Thickness:0.0}",
        string.Join(";", Holes.OrderBy(h => h.X).ThenBy(h => h.Y).Select(h => $"{h.X:0.0},{h.Y:0.0}")),
        string.Join(";", Cutouts.Select(c => $"{c.X0:0.0},{c.X1:0.0},{c.Y0:0.0},{c.Y1:0.0}")));
}

/// <summary>Workshop drawings without SolidWorks (README backlog: "werktekeningen A3 zonder SolidWorks"). Per kind of piece the
/// flat strip to cut from the project sheet, with:
/// <list type="bullet">
/// <item>the developed width with inner bend radius r = t and K-factor 0.5 (as SolidWorks unfolds the bolted model), and the fold
///   lines in the middle of each bend (angle: 2 faces, channel: 3, box: 4 with the seam at the edges);</item>
/// <item>the holes on the middle of the bolt face: in the bolted model (<see cref="BoltedAssembly"/>) one hole at each node with the
///   overhang past it and the notches of the standing leg; otherwise the bolt group of each member end at end distance and pitch;</item>
/// <item>long members in parts with the splice holes, and the splice plates as separate pieces (<see cref="Splice"/>).</item>
/// </list>
/// Identical pieces are drawn once with their number.</summary>
public static class WorkshopDrawings
{
    public static List<PartDrawing> Run(Truss t, Materiaal fallback, ConnectionSettings connections, SheetSettings? sheets = null)
    {
        sheets ??= new SheetSettings();
        var c = connections.For(t);
        var labels = Naming.MemberLabels(t);
        double d0 = Manufacture.HoleDiameter(c), e1 = Manufacture.EndDistance(c), pitch = Manufacture.Pitch(c);
        int nb = Math.Max(1, c.BoltsPerEnd);

        Dictionary<Member, BoltedMember>? bolted = null;
        if (t.Dim == 2 && !c.GussetPlates && t.Members.Count > 0)
        {
            var bm = BoltedAssembly.Plan(t, new BoltSpec(c.BoltDiameter), c);
            if (bm.Problems.Count == 0) bolted = bm.Members.ToDictionary(x => x.Mem);
        }

        var all = new List<PartDrawing>();
        foreach (var m in t.Members)
        {
            var p = DesignCheck.ProfileOf(t, m);
            if (p is null || !p.Project) continue;
            var mat = DesignCheck.MaterialOf(p, fallback);
            string lab = labels.TryGetValue(m, out var l) ? l : m.ToString();
            var faces = Faces(p);
            int bolt = BoltFace(p.Vorm, faces);
            double yHole = faces.Take(bolt).Sum() + faces[bolt] / 2;
            double L = t.Length(m) * 1000;

            // the member as one piece: hole positions and notches along x over the whole length
            double total, over;
            var holesX = new List<double>();
            var cuts = new List<Cutout>();
            if (bolted is not null && bolted.TryGetValue(m, out var b))
            {
                over = b.Overhang;
                total = b.Cut;
                holesX.Add(over); holesX.Add(over + b.L);
                // notches: the standing leg (all faces except the bolt face) cut back to the cope length past the hole
                double legY0 = bolt == 0 ? faces[0] : 0, legY1 = bolt == 0 ? faces.Sum() : faces[0];
                if (faces.Count > 1)
                {
                    if (b.CopeStart > 0) cuts.Add(new Cutout(0, over + b.CopeStart, legY0, legY1));
                    if (b.CopeEnd > 0) cuts.Add(new Cutout(total - over - b.CopeEnd, total, legY0, legY1));
                }
            }
            else
            {
                over = 0;
                total = L;
                for (int k = 0; k < nb; k++) { holesX.Add(e1 + k * pitch); holesX.Add(L - e1 - k * pitch); }
            }

            var sp = Splice.Plan(p, L, sheets, c);
            var parts = new List<(double x0, double x1)>();
            if (sp is null) parts.Add((0, total));
            else
            {
                double x = 0;
                for (int j = 0; j < sp.Parts; j++)
                {
                    double len = sp.PartLengths[j] + (j == 0 ? over : 0) + (j == sp.Parts - 1 ? over : 0);
                    parts.Add((x, x + len)); x += len;
                }
                // splice holes on both sides of each joint
                foreach (double xs in parts.Take(parts.Count - 1).Select(q => q.x1))
                    for (int k = 0; k < sp.BoltsEachSide; k++) { holesX.Add(xs - sp.EndDistance - k * sp.Pitch); holesX.Add(xs + sp.EndDistance + k * sp.Pitch); }
            }

            for (int piece = 0; piece < p.Pieces; piece++)
                for (int j = 0; j < parts.Count; j++)
                {
                    var (x0, x1) = parts[j];
                    string id = lab + (p.Pieces > 1 ? (piece == 0 ? "a" : "b") : "") + (parts.Count > 1 ? $".{j + 1}" : "");
                    var dr = new PartDrawing
                    {
                        Id = id, Kind = parts.Count > 1 ? "part" : "member", Profile = p.Naam, Shape = p.Vorm, Alu = mat.IsAlu, Thickness = p.T,
                        Width = faces.Sum(), Length = x1 - x0, HoleDiameter = d0, Count = 1,
                    };
                    dr.Members.Add(id);
                    dr.Faces.AddRange(faces);
                    double s = 0;
                    for (int f = 0; f < faces.Count - 1; f++) { s += faces[f]; dr.Folds.Add(s); }
                    foreach (double hx in holesX.Where(h => h > x0 - 1e-6 && h < x1 + 1e-6).OrderBy(h => h)) dr.Holes.Add((hx - x0, yHole));
                    foreach (var cu in cuts)
                    {
                        double a = Math.Max(cu.X0, x0), z = Math.Min(cu.X1, x1);
                        if (z > a + 1e-6) dr.Cutouts.Add(new Cutout(a - x0, z - x0, cu.Y0, cu.Y1));
                    }
                    if (p.Vorm == "koker") dr.Notes.Add("Closed box: the two long edges meet at the seam; join them as in the design (folded lap or rivets).");
                    all.Add(dr);
                }

            if (sp is not null)
                for (int piece = 0; piece < p.Pieces; piece++)
                    for (int j = 0; j < sp.Splices; j++)
                    {
                        var dr = new PartDrawing
                        {
                            Id = $"S-{lab}{(p.Pieces > 1 ? (piece == 0 ? "a" : "b") : "")}{(sp.Splices > 1 ? $".{j + 1}" : "")}", Kind = "splice",
                            Profile = "splice plate", Shape = "strip", Alu = mat.IsAlu, Thickness = sp.PlateThickness, Width = sp.PlateWidth,
                            Length = sp.PlateLength, HoleDiameter = d0, Count = 1,
                        };
                        dr.Members.Add(dr.Id);
                        dr.Faces.Add(sp.PlateWidth);
                        double mid = sp.PlateLength / 2;
                        for (int k = 0; k < sp.BoltsEachSide; k++)
                        {
                            dr.Holes.Add((mid - sp.EndDistance - k * sp.Pitch, sp.PlateWidth / 2));
                            dr.Holes.Add((mid + sp.EndDistance + k * sp.Pitch, sp.PlateWidth / 2));
                        }
                        dr.Holes.Sort();
                        all.Add(dr);
                    }
        }

        // identical pieces once, with their number
        var uit = new List<PartDrawing>();
        foreach (var g in all.GroupBy(d => d.Key))
        {
            var first = g.First();
            first.Count = g.Count();
            first.Members.Clear();
            first.Members.AddRange(g.Select(d => d.Id).OrderBy(x => x, Naming.Natural));
            uit.Add(first);
        }
        return uit.OrderBy(d => d.Kind == "splice" ? 1 : 0).ThenBy(d => d.Id, Naming.Natural).ToList();
    }

    /// <summary>Inner bend radius as a factor of the thickness, and the K-factor (place of the neutral line in the bend), as the
    /// SolidWorks sheet-metal default the bolted builder uses: r = t, K = 0.5.</summary>
    public const double BendRadiusFactor = 1.0, KFactor = 0.5;

    /// <summary>Faces of the flat strip from the first edge [mm], fold line to fold line. Each face is its outer dimension minus
    /// (r + t) at every bend next to it, plus half the bend allowance π/2 · (r + K·t) of that bend, so the strip folds to the outer
    /// dimensions of the profile (the same flat pattern SolidWorks unfolds).</summary>
    public static List<double> Faces(Profiel p)
    {
        var outer = p.Vorm switch
        {
            "strip" => new List<double> { p.Strook },
            "hoek" or "2L" => new List<double> { p.H, p.H },
            "U" => new List<double> { p.B, p.H, p.B },
            "2U" => new List<double> { (p.B - Profielen.GapBackToBack) / 2, p.H, (p.B - Profielen.GapBackToBack) / 2 },
            "koker" => new List<double> { p.B, p.H, p.B, p.H },
            _ => new List<double> { p.Strook },
        };
        if (outer.Count == 1) return outer;
        double r = BendRadiusFactor * p.T, half = Math.PI / 4 * (r + KFactor * p.T);
        var uit = new List<double>();
        for (int i = 0; i < outer.Count; i++)
        {
            int bochten = (i > 0 ? 1 : 0) + (i < outer.Count - 1 ? 1 : 0);
            uit.Add(outer[i] - bochten * (r + p.T) + bochten * half);
        }
        return uit;
    }

    /// <summary>Index of the face the bolts go through: the first leg of an angle, the web of a channel, the wider face of a box.</summary>
    static int BoltFace(string vorm, List<double> faces) => vorm switch
    {
        "U" or "2U" => 1,
        "koker" => faces[1] >= faces[0] ? 1 : 0,
        _ => 0,
    };
}
