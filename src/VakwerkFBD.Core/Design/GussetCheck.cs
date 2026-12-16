using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Check of the gusset plate at one member end [kN, without safety factor; tension positive].</summary>
/// <param name="Capacity">The smallest of the checks below for the direction of the force.</param>
/// <param name="Mode">Which check governs.</param>
/// <param name="Bearing">Bearing of the bolts in the plate (EN 1993-1-3 table 8.4 for t &lt; 3 mm, else EN 1993-1-8 table 3.4).</param>
/// <param name="TearOut">Tension: shear tear-out of the plate between the holes and the plate edge (EN 1993-1-8 3.10.2, one bolt row).</param>
/// <param name="WhitmoreYield">Gross yielding of the effective (Whitmore) width.</param>
/// <param name="WhitmoreNet">Tension: net section of the effective width across the hole.</param>
/// <param name="SingleHole">Tension with 1 bolt: plate geometry rule of EN 1993-1-8 table 3.9 (a and c around the hole).</param>
/// <param name="Buckling">Compression: the plate strip between node and bolt as a column (Thornton).</param>
public record GussetEndCheck(double Capacity, string Mode, double Bearing, double TearOut, double WhitmoreYield, double WhitmoreNet,
                             double SingleHole, double Buckling)
{
    /// <summary>Effective width [mm], plate end distance used for the bearing [mm] and free length for buckling [mm].</summary>
    public double Width { get; init; }
    public double EndDistance { get; init; }
    public double FreeLength { get; init; }
    /// <summary>Plate thickness used [mm] (see <see cref="GussetCheck.Thickness"/>).</summary>
    public double Thickness { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
}

/// <summary>Gusset plate per member end, with the plate as Spantwerk draws and nests it: at nodes with 3 or more members in the truss
/// plane, a plate in the most used sheet material, in the thickness of <see cref="Thickness"/>, around each member end a strip as wide as the
/// member (at least the washer + 4 mm) from the node to one end distance past the outer bolt. The bolts sit on the member axis at
/// NodeClearance + e1 + i·p1 from the node centre.
/// <para>Checks, for the direction of the member force:</para>
/// <list type="bullet">
/// <item>bearing of the bolts in the plate, with the plate end distance (tension: e1 to the plate edge; compression: the bolts push
/// towards the node, where the plate continues);</item>
/// <item>tension: tear-out along the bolt row, fy·Anv/(√3·γM0) with Anv = 2·t·(e1 + (n−1)p1 − (n − 0.5)d0) (EN 1993-1-8 3.10.2,
/// a single row so Ant = 0);</item>
/// <item>effective width: Whitmore, 2·(n−1)·p1·tan 30°, but never more than this member's plate strip (so 1 bolt: the strip);
/// gross yielding b·t·fy/γM0 and, in tension, net section 0.9·(b − d0)·t·fu/γM2;</item>
/// <item>tension with 1 bolt: EN 1993-1-8 table 3.9, F ≤ 2·t·fy/γM0 · min(a − 2d0/3, c − d0/3), with a and c measured from the hole edge;</item>
/// <item>compression: buckling of the plate strip from the node to the first bolt as a column of width b, K = BucklingK (0.65 after
/// Thornton, AISC Design Guide 29), with the buckling curve of the plate material.</item>
/// </list>
/// Not included: the plate between two members (the connection of the strips), interaction with other members' holes,
/// and bolt tilting.</summary>
public static class GussetCheck
{
    /// <summary>Effective length factor of the free plate strip in compression (Thornton 0.65; use 1.2 for a plate that can sway).</summary>
    public const double BucklingK = 0.65;

    const double Tan30 = 0.57735026918962573;

    /// <summary>Outer washer diameter [mm] (DIN 125), as in the 3D drawing.</summary>
    static double Washer(int d) => d switch { 3 => 7, 4 => 9, 5 => 10, 6 => 12, _ => 2.0 * d };

    /// <summary>The plate material: the metal most members use (as in the 3D drawing and the cutting plan).</summary>
    public static Materiaal PlateMaterial(Truss t, Materiaal fallback)
    {
        var mats = t.Members.Select(m => DesignCheck.MaterialOf(DesignCheck.ProfileOf(t, m), fallback)).ToList();
        return mats.GroupBy(x => x.IsAlu).OrderByDescending(g => g.Count()).FirstOrDefault()?.First() ?? fallback;
    }

    /// <summary>The plate thickness that is used [mm]: GussetThickness when the plate material comes in that thickness; otherwise the
    /// thickest sheet of that material that is not thicker (e.g. DC01 only comes in 1 and 1.5 mm, so 2 mm becomes 1.5 mm), or the
    /// thinnest one when all are thicker. Materials without a list of thicknesses (not project sheet) keep GussetThickness.</summary>
    public static double Thickness(ConnectionSettings c, Materiaal plate)
    {
        var d = plate.Diktes;
        if (d is null || d.Length == 0) return c.GussetThickness;
        var fit = d.Where(x => x <= c.GussetThickness + 1e-9).ToList();
        return fit.Count > 0 ? fit.Max() : d.Min();
    }

    /// <summary>Number of members at node n that are bolted to its gusset plate (members leaving the truss plane get bent tabs).</summary>
    public static int PlateMembers(Truss t, string n) => t.Members.Count(m => m.Has(n) && !Manufacture.NeedsTabs(t, m));

    /// <summary>true when node n has a gusset plate with these settings.</summary>
    public static bool HasPlate(Truss t, string n, ConnectionSettings c) => c.GussetPlates && PlateMembers(t, n) >= 3;

    /// <summary>Gusset capacity [kN] at one member end for a force of sign <paramref name="sign"/> (+1 tension, −1 compression).</summary>
    /// <param name="memberDepth">Size of the member in the plate plane [mm] (profile height H).</param>
    /// <param name="membersAtNode">Members at the node (sets the clear distance from the node centre).</param>
    public static GussetEndCheck End(ConnectionSettings c, Materiaal plate, int sign, double memberDepth, int membersAtNode)
    {
        int d = c.BoltDiameter, n = Math.Max(1, c.BoltsPerEnd);
        double t = Thickness(c, plate), d0 = Manufacture.HoleDiameter(c), p1 = Manufacture.Pitch(c), e1 = Manufacture.EndDistance(c);
        double r0 = Manufacture.NodeClearance(membersAtNode);
        double hb = Math.Max(memberDepth / 2, Washer(d) / 2 + 2);       // half width of this member's plate strip
        bool tension = sign > 0;
        double fy = plate.Fy, fu = plate.Fu;
        var notes = new List<string>();
        if (Math.Abs(t - c.GussetThickness) > 1e-9)
            notes.Add($"{plate.Naam} does not come in {c.GussetThickness:0.##} mm: the plate is checked as {t:0.##} mm");

        // bearing in the plate
        double ePlate = tension ? e1 : r0 + e1;
        var ps = c.Clone();
        ps.EndDistance = ePlate;
        var bear = Connections.EndCapacity(new Profiel { Naam = "gusset plate", Vorm = "strip", T = t, H = 2 * hb, A = 2 * hb * t, Project = true }, plate, ps);
        double bearing = bear.Bearing;
        notes.AddRange(bear.Notes.Select(x => "plate: " + x));

        // effective width: Whitmore, capped by this member's strip
        double whitmore = n >= 2 ? 2 * (n - 1) * p1 * Tan30 : double.PositiveInfinity;
        double b = Math.Min(whitmore, 2 * hb);
        double yield = b * t * fy / StaafToets.GammaM0 / 1000.0;

        double inf = double.PositiveInfinity, tear = inf, net = inf, single = inf, buck = inf, Lfree = 0;
        if (tension)
        {
            double anv = 2 * t * Math.Max(e1 + (n - 1) * p1 - (n - 0.5) * d0, 0);
            tear = fy * anv / (Math.Sqrt(3) * StaafToets.GammaM0) / 1000.0;
            net = 0.9 * Math.Max(b - d0, 0) * t * fu / StaafToets.GammaM2 / 1000.0;
            if (n == 1)
            {
                double a = e1 - d0 / 2, cc = hb - d0 / 2;
                single = 2 * t * fy / StaafToets.GammaM0 * Math.Max(Math.Min(a - 2 * d0 / 3, cc - d0 / 3), 0) / 1000.0;
            }
        }
        else
        {
            // the free plate strip from the node centre to the first bolt as a column
            Lfree = r0 + e1;
            double i = t / Math.Sqrt(12);
            double lam = BucklingK * Lfree / i;
            double lamBar = lam / (Math.PI * Math.Sqrt(plate.E / Math.Max(fy, 1e-9)));
            double chi = StaafToets.BucklingChi(lamBar, plate.Alpha, plate.Lam0);
            buck = chi * b * t * fy / StaafToets.GammaM1 / 1000.0;
        }

        var all = new (double v, string m)[]
        {
            (bearing, "gusset bearing"), (tear, "gusset tear-out"), (yield, "gusset yield (Whitmore)"), (net, "gusset net section"),
            (single, "gusset around the hole (EN 1993-1-8 table 3.9)"), (buck, "gusset buckling"),
        };
        var gov = all.MinBy(x => x.v);
        return new GussetEndCheck(gov.v, gov.m, bearing, tear, yield, net, single, buck)
        {
            Width = b, EndDistance = ePlate, FreeLength = Lfree, Thickness = t, Notes = notes,
        };
    }

    /// <summary>The governing gusset check of member m (over its ends that have a plate) for a force of sign
    /// <paramref name="sign"/>, or null when neither end has a gusset plate.</summary>
    public static GussetEndCheck? ForMember(Truss t, Member m, Profiel p, Materiaal plate, ConnectionSettings c, int sign)
    {
        if (!c.GussetPlates || Manufacture.NeedsTabs(t, m)) return null;
        GussetEndCheck? best = null;
        foreach (var n in new[] { m.A, m.B })
        {
            int k = PlateMembers(t, n);
            if (k < 3) continue;
            var e = End(c, plate, sign >= 0 ? 1 : -1, p.H, t.Members.Count(x => x.Has(n)));
            if (best is null || e.Capacity < best.Capacity) best = e;
        }
        return best;
    }
}
