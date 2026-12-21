using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;

namespace VakwerkFBD.Core.Design;

/// <summary>Check of one support: the reaction (design value) and the anchor bolt(s) that hold the foot on the base plate.</summary>
public sealed record SupportResult(string Node, Vec3 Reaction, double Vertical, double Shear, double Uplift,
                                   double TensionRd, double ShearRd, double Util, List<string> Notes)
{
    /// <summary>The support pulls the structure down: the anchor is in tension (it would lift off without it).</summary>
    public bool Lifts => Uplift > 1e-9;
}

/// <summary>Supports and anchors (EN 1993-1-8 table 3.4). The project booklets bolt the structure to a base plate with M10 bolts
/// (Octatube, Mammoet; KUBO on the outer pallet bolts). Per support node:
/// <list type="bullet">
/// <item>the reaction is the vector sum of the support forces under the design load (test load × safety factor);</item>
/// <item>the upward axis is y in 2D and z in 3D. A downward reaction is uplift: the anchors are in tension
///   F_t,Ed = uplift / n;</item>
/// <item>the horizontal part is shear in the anchors F_v,Ed = shear / n;</item>
/// <item>resistance per anchor F_t,Rd = k2 · fub · As / γM2 (k2 = 0.9) and F_v,Rd = α_v · fub · As / γM2;</item>
/// <item>combined F_v,Ed / F_v,Rd + F_t,Ed / (1.4 F_t,Rd) ≤ 1.</item>
/// </list>
/// Not checked: the base plate and the ground (they are given by the project), and the bearing of the foot member on the anchor
/// (the foot members are checked on their node bolt).</summary>
public static class SupportCheck
{
    const double GammaM2 = 1.25;

    public static List<SupportResult> Run(Truss t, TrussResult r, ConnectionSettings c, double safetyFactor = 1.0)
    {
        int d = Math.Max(3, c.AnchorDiameter), n = Math.Max(1, c.AnchorsPerSupport);
        double As = Connections.StressArea(d);
        double alphaV = c.AnchorFub >= 1000 ? 0.5 : 0.6;
        double ftRd = 0.9 * c.AnchorFub * As / GammaM2 / 1000.0;
        double fvRd = alphaV * c.AnchorFub * As / GammaM2 / 1000.0;
        var res = new List<SupportResult>();
        foreach (var g in r.Reactions.GroupBy(x => x.Node).OrderBy(g => g.Key, Naming.Natural))
        {
            var R = g.Aggregate(new Vec3(0, 0, 0), (acc, x) => acc + x.Direction * (x.Value * safetyFactor));
            double up = t.Dim == 2 ? R.Y : R.Z;
            double horiz = t.Dim == 2 ? Math.Abs(R.X) : Math.Sqrt(R.X * R.X + R.Y * R.Y);
            double uplift = Math.Max(0, -up);
            double util = horiz / n / fvRd + uplift / n / (1.4 * ftRd);
            var notes = new List<string>();
            if (uplift > 1e-9) notes.Add($"the support pulls down ({uplift:0.00} kN): the anchor must be tightened, the foot cannot just rest on the plate");
            res.Add(new SupportResult(g.Key, R, up, horiz, uplift, ftRd * n, fvRd * n, util, notes));
        }
        return res;
    }
}
