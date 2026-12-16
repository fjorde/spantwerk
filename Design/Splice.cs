using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>How a member that is longer than one strip of the sheet is made: <see cref="Parts"/> butt-jointed parts, joined at each
/// splice by a splice plate (from the same sheet) with <see cref="BoltsEachSide"/> bolts on either side of the joint.</summary>
public record SplicePlan(int Parts, IReadOnlyList<double> PartLengths, IReadOnlyList<double> Positions, double PlateLength, double PlateWidth,
                         double PlateThickness, int BoltsEachSide, double Pitch, double EndDistance)
{
    public int Splices => Parts - 1;
}

/// <summary>Splices of long members (booklet: a strip can be at most as long as the sheet; longer members consist of 2 or more parts).
/// The parts are as long as possible (fewest splices), the last part is the short one so the splice sits near a node, where a
/// compression member bends least. Each splice: a flat splice plate on the largest flat face, bolted with the same bolts as the member
/// ends (end distance and pitch as EN 1993-1-8).</summary>
public static class Splice
{
    /// <summary>Splice plan for a member of length L [mm], or null when one strip is long enough.</summary>
    public static SplicePlan? Plan(Profiel p, double Lmm, SheetSettings s, ConnectionSettings c)
    {
        double max = Math.Max(100, s.MaxStrip);
        if (Lmm <= max + 1e-6) return null;
        int delen = (int)Math.Ceiling(Lmm / max);
        var lengtes = new List<double>();
        for (int j = 0; j < delen; j++) lengtes.Add(j < delen - 1 ? max : Lmm - (delen - 1) * max);
        const double minDeel = 150;                       // a very short last part is hard to bolt: shift the joint
        if (lengtes[^1] < minDeel) { double t = minDeel - lengtes[^1]; lengtes[^1] += t; lengtes[^2] -= t; }
        var pos = new List<double>();
        double som = 0;
        for (int j = 0; j < delen - 1; j++) { som += lengtes[j]; pos.Add(som); }
        int d = Math.Max(3, c.BoltDiameter);
        double d0 = d + c.HoleClearance;
        double pitch = Math.Max(2.2 * d0, 3.0 * d);
        double e1 = Math.Max(c.EndDistance, 1.2 * d0);
        int nb = Math.Max(1, c.BoltsPerEnd);
        double lengte = 2 * (2 * e1 + (nb - 1) * pitch);
        double breedte = p.Vorm switch { "koker" => Math.Max(p.H, p.B), "2U" => p.H, _ => p.H };
        return new SplicePlan(delen, lengtes, pos, lengte, breedte, p.T, nb, pitch, e1);
    }

    /// <summary>Capacity [kN] of one splice: bolts (single shear) and bearing in the member wall, and the splice plate
    /// (yielding of the gross plate, net section through the bolt holes). Two plates for back-to-back pairs (2L, 2U).</summary>
    public static (double cap, string mode) Capacity(SplicePlan sp, Profiel p, Materiaal mat, ConnectionSettings c)
    {
        var bouten = Connections.EndCapacity(p, mat, c);
        double d0 = c.BoltDiameter + c.HoleClearance;
        int platen = Math.Max(1, p.Pieces);
        double vloei = platen * sp.PlateWidth * sp.PlateThickness * mat.Fy / 1000.0;
        double netto = platen * 0.9 * Math.Max(sp.PlateWidth - d0, 0) * sp.PlateThickness * mat.Fu / 1.25 / 1000.0;
        var opties = new[] { (bouten.Capacity, "splice: " + bouten.Mode), (vloei, "splice plate yielding"), (netto, "splice plate net section") };
        var min = opties.OrderBy(x => x.Item1).First();
        return (min.Item1, min.Item2);
    }

    /// <summary>Extra mass [kg] of all splices of a member: splice plates and bolt sets.</summary>
    public static double Mass(SplicePlan sp, Profiel p, Materiaal mat, ConnectionSettings c) =>
        sp.Splices * (Math.Max(1, p.Pieces) * sp.PlateLength * sp.PlateWidth * sp.PlateThickness * 1e-9 * mat.Rho
                      + 2 * sp.BoltsEachSide * Connections.BoltSetMass(c.BoltDiameter));
}
