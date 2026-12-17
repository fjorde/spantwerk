using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Ashby material index of one material for one member: lower is lighter for the same job.</summary>
/// <param name="Criterion">"strength (tension)", "buckling (compression)" or "stiffness".</param>
/// <param name="Index">ρ/f_y, ρ/√E or ρ/E (in kg/m³ per N/mm², per √(N/mm²) or per N/mm²).</param>
/// <param name="MassPerMetre">Mass per metre needed for this member's force with this material [kg/m] (ideal section, no rounding to sheet sizes).</param>
public sealed record MaterialScore(Materiaal Material, string Criterion, double Index, double MassPerMetre);

/// <summary>Which metal is lighter for a member (Ashby, "Materials Selection in Mechanical Design"; TU Delft Materiaalkunde 1):
/// <list type="bullet">
/// <item>tension, sized on strength: A = N / f_y, so m/L = ρ · N / f_y: index ρ / f_y;</item>
/// <item>compression, sized on Euler buckling with the same section shape (I = c·A²): N = π² E c A² / L², so
/// m/L = ρ · L · √(N / (π² c E)): index ρ / √E (here with c = 1/(4π) as for a solid round bar, to give a mass);</item>
/// <item>stiffness (deflection): A = N L / (E · δ), index ρ / E.</item>
/// </list>
/// The program's optimizer decides on real profiles and sheet thicknesses; this explains the choice in the report: for a tie
/// steel DC01 and aluminium 1050A are compared on ρ/f_y, for a strut on ρ/√E, where aluminium does relatively better.</summary>
public static class MaterialIndex
{
    /// <summary>Scores of the materials for a member with design force N [kN, tension positive] and length L [m], lightest first.</summary>
    public static List<MaterialScore> For(double N, double L, IEnumerable<Materiaal> materials)
    {
        double Nn = Math.Abs(N) * 1000;                     // N
        double Lmm = L * 1000;
        bool tension = N > 0;
        var res = new List<MaterialScore>();
        foreach (var m in materials)
        {
            double rho = m.Rho * 1e-9;                      // kg/mm³
            if (tension)
                res.Add(new MaterialScore(m, "strength (tension)", m.Rho / m.Fy, rho * Nn / m.Fy * 1000));
            else
            {
                const double c = 1.0 / (4 * Math.PI);       // I = A² / (4π) for a solid round bar
                double A = Lmm * Math.Sqrt(Nn / (Math.PI * Math.PI * c * m.E));
                A = Math.Max(A, Nn / m.Fy);                 // never less than squashing
                res.Add(new MaterialScore(m, "buckling (compression)", m.Rho / Math.Sqrt(m.E), rho * A * 1000));
            }
        }
        return res.OrderBy(x => x.MassPerMetre).ToList();
    }

    /// <summary>Stiffness index ρ/E per material, lightest first (for the deflection limit).</summary>
    public static List<MaterialScore> Stiffness(IEnumerable<Materiaal> materials) =>
        materials.Select(m => new MaterialScore(m, "stiffness", m.Rho / m.E, 0)).OrderBy(x => x.Index).ToList();
}
