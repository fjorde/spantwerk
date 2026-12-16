using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Axial flexibility of the bolted member ends (EN 1993-1-8 table 6.11, components 11 and 12), for the deflection:
/// <list type="bullet">
/// <item>bolts in shear: k = 16 · n_b · d² · f_ub / d_M16 per shear plane [N/mm], d_M16 = 16 mm;</item>
/// <item>bearing: k = 24 · n_b · k_b · k_t · d · f_u [N/mm], k_b = min(0.25 e1/d + 0.5, 0.25 p1/d + 0.375) ≤ 1.25 (p1 only with 2+ bolts),
/// k_t = 1.5 t / d_M16 ≤ 2.5; once in the member wall(s) and once in the part it is bolted to (taken as the same wall).</item>
/// </list>
/// The three springs act in series at each end; with the member: L/EA_eff = L/EA + 2/k_end. The bolt slip in the holes is not in
/// this (see <see cref="BoltSlip"/>). Table 6.11 is written for joints of hot-rolled sections; for 1 to 2 mm sheet and M5 it is an
/// estimate, but it gives the right order: a few percent to tens of percent extra deflection for short members.</summary>
public static class JointStiffness
{
    const double DM16 = 16.0;

    /// <summary>Axial stiffness of one member end [N/mm = kN/m].</summary>
    public static double EndStiffness(Profiel p, Materiaal mat, ConnectionSettings c)
    {
        int n = Math.Max(1, c.BoltsPerEnd), planes = p.Pieces >= 2 ? 2 : 1;
        double d = c.BoltDiameter;
        double kShear = n * planes * 16.0 * d * d * c.BoltFub / DM16;
        double kb = Math.Min(1.25, 0.25 * Manufacture.EndDistance(c) / d + 0.5);
        if (n >= 2) kb = Math.Min(kb, Math.Min(1.25, 0.25 * Manufacture.Pitch(c) / d + 0.375));
        double kt = Math.Min(2.5, 1.5 * p.T / DM16);
        double kBearingMember = 24.0 * n * kb * kt * d * mat.Fu * Math.Max(1, p.Pieces);
        double kBearingOther = 24.0 * n * kb * kt * d * mat.Fu;
        return 1.0 / (1.0 / kShear + 1.0 / kBearingMember + 1.0 / kBearingOther);
    }

    /// <summary>Effective axial stiffness EA [kN] of each member with both bolted ends as springs (sheet profiles only; others as
    /// <see cref="DesignCheck.EA"/>).</summary>
    public static Func<Member, double> EA(Truss t, Materiaal fallback, ConnectionSettings c)
    {
        var ea = DesignCheck.EA(t, fallback);
        return m =>
        {
            var p = DesignCheck.ProfileOf(t, m);
            double e0 = ea(m);
            if (p is null || !p.Project) return e0;
            double L = t.Length(m), k = EndStiffness(p, DesignCheck.MaterialOf(p, fallback), c);
            return L / (L / e0 + 2.0 / k);
        };
    }
}
