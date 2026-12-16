using VakwerkFBD.Core.Model;

namespace VakwerkFBD.Core.Design;

/// <summary>Torsion from an off-centre load. With a static load the test mass is assumed to hang exactly midway between the
/// truss planes, so the structure is not twisted. In reality the load can hang off-centre (the heating element or the carabiner
/// shifted, a swinging load): the structure then gets a twisting moment M_t = F × e that the bracing between the planes must
/// carry. In a pin-jointed 3D truss this is modelled exactly by sharing the load unequally between the two planes:
/// F_near = F/2 + F·e/s and F_far = F/2 − F·e/s (s = distance between the planes). Above e = s/2 the far plane is lifted.</summary>
public static class Torsion
{
    /// <summary>Pairs of load nodes at the same (x, z) in different planes.</summary>
    static List<(string a, string b)> Paren(Truss t)
    {
        var uit = new List<(string, string)>();
        var gebruikt = new HashSet<string>();
        foreach (var g in t.Loads.Keys.Where(t.HasNode).GroupBy(n => (Math.Round(t.P(n).X, 6), Math.Round(t.P(n).Z, 6))))
        {
            var l = g.OrderBy(n => t.P(n).Y).ToList();
            if (l.Count >= 2) uit.Add((l[0], l[^1]));
        }
        return uit;
    }

    /// <summary>True if the load can be shifted between planes (3D model with loads in two planes).</summary>
    public static bool Possible(Truss t) => t.Dim == 3 && Paren(t).Count > 0;

    /// <summary>Copy of <paramref name="t"/> with the load shifted <paramref name="eMm"/> mm (in y, towards the plane with the larger y)
    /// from the centre between the planes. e = 0 gives the centred (static) load again; the total load stays the same.</summary>
    public static Truss Apply(Truss t, double eMm)
    {
        var c = t.Clone();
        if (c.Dim != 3) return c;
        double e = eMm / 1000.0;
        foreach (var (a, b) in Paren(c))
        {
            var fa = c.Loads[a];
            var fb = c.Loads[b];
            var tot = fa + fb;
            double s = Math.Abs(c.P(b).Y - c.P(a).Y);
            if (s < 1e-9) continue;
            double k = e / s;                                  // share moved from plane a to plane b
            c.Loads[a] = tot * (0.5 - k);
            c.Loads[b] = tot * (0.5 + k);
        }
        return c;
    }

    /// <summary>Twisting moment [N·m] about the length axis for an eccentricity e [mm].</summary>
    public static double Moment(Truss t, double eMm) => t.Loads.Values.Sum(v => v.Length) * 1000.0 * eMm / 1000.0;
}
