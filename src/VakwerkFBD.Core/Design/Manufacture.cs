using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Workshop rules for bolted sheet-metal trusses: is a profile wide enough for its bolts, is a member long enough for
/// the bolt groups at both ends, and which member ends need a bent tab at a 3D node.</summary>
public static class Manufacture
{
    public static double HoleDiameter(ConnectionSettings c) => c.BoltDiameter + c.HoleClearance;

    /// <summary>Edge distance across the load e2 = 1.2 d0 (EN 1993-1-8 minimum).</summary>
    public static double EdgeDistance(ConnectionSettings c) => 1.2 * HoleDiameter(c);

    public static double Pitch(ConnectionSettings c) => Math.Max(2.2 * HoleDiameter(c), 3.0 * c.BoltDiameter);

    public static double EndDistance(ConnectionSettings c) => Math.Max(c.EndDistance, 1.2 * HoleDiameter(c));

    /// <summary>Flat width [mm] of the face the bolts go through: the leg of an angle, the web of a channel, the wider face of a box,
    /// the full width of a strip (bend radius ≈ thickness).</summary>
    public static double BoltFace(Profiel p) => p.Vorm switch
    {
        "strip" => p.H,
        "hoek" or "2L" => p.H - p.T,
        "U" or "2U" => p.H - 2 * p.T,
        "koker" => Math.Max(p.H, p.B) - 2 * p.T,
        _ => double.PositiveInfinity,
    };

    /// <summary>Smallest flat width that takes the hole with the minimum edge distance on both sides (2 × 1.2 d0), and the washer.</summary>
    public static double MinBoltFace(ConnectionSettings c)
    {
        double ring = c.BoltDiameter switch { 3 => 7, 4 => 9, 5 => 10, 6 => 12, _ => 2.0 * c.BoltDiameter };
        return Math.Max(2 * EdgeDistance(c), ring);
    }

    public static bool FaceOk(Profiel p, ConnectionSettings c) => !p.Project || BoltFace(p) >= MinBoltFace(c) - 1e-9;

    /// <summary>Clear distance from the node centre to the member end so the members of a joint do not touch [mm].</summary>
    public static double NodeClearance(int membersAtNode) => 8 + 2.5 * membersAtNode;

    /// <summary>Shortest member [mm] that takes the bolt group at both ends with at least one pitch between the groups.</summary>
    public static double MinLength(ConnectionSettings c, int membersAtA, int membersAtB)
    {
        int nb = Math.Max(1, c.BoltsPerEnd);
        double groep = EndDistance(c) + (nb - 1) * Pitch(c);
        return NodeClearance(membersAtA) + NodeClearance(membersAtB) + 2 * groep + Pitch(c);
    }

    public static double MinLength(Truss t, Member m, ConnectionSettings c) =>
        MinLength(c, t.Members.Count(x => x.Has(m.A)), t.Members.Count(x => x.Has(m.B)));

    /// <summary>The members that are too short for their bolts.</summary>
    public static List<Member> TooShort(Truss t, ConnectionSettings c) =>
        t.Members.Where(m => t.Length(m) * 1000 < MinLength(t, m, c) - 1e-6).ToList();

    /// <summary>3D: a member that leaves the truss plane (purlin, bracing) cannot be bolted flat to the gusset plate in that plane;
    /// each of its ends gets a bent tab (a small plate from the sheet, folded to the member's angle).</summary>
    public static bool NeedsTabs(Truss t, Member m) => t.Dim == 3 && Math.Abs(t.P(m.A).Y - t.P(m.B).Y) > 1e-6;

    /// <summary>Size of one bent tab [mm]: wide enough for the hole and edge distances, long enough for the bolt group plus the fold.</summary>
    public static (double width, double length) TabSize(ConnectionSettings c, double t)
    {
        int nb = Math.Max(1, c.BoltsPerEnd);
        double w = MinBoltFace(c) + 2 * t;
        double l = 2 * EndDistance(c) + (nb - 1) * Pitch(c) + 10 + 2 * t;      // bolt group + fold
        return (w, l);
    }

    /// <summary>Why a member cannot be built as drawn, or null.</summary>
    public static string? Problem(Truss t, Member m, Profiel? p, ConnectionSettings c)
    {
        if (p is not null && !FaceOk(p, c))
            return $"too narrow for M{c.BoltDiameter} bolts (flat {BoltFace(p):0.#} mm, needs {MinBoltFace(c):0.#} mm)";
        double L = t.Length(m) * 1000, min = MinLength(t, m, c);
        if (L < min - 1e-6) return $"too short for its bolts ({L:0} mm, needs {min:0} mm)";
        return null;
    }
}
