using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Prices for the cost estimate (CASTA: "technically and financially optimal"). Defaults are rough Dutch prices for a
/// school workshop at the end of 2026, meant to compare designs, not to quote: change them to your own.</summary>
public sealed class CostSettings
{
    /// <summary>DC01 steel sheet [€/kg].</summary>
    public double SteelPerKg { get; set; } = 3.0;
    /// <summary>1050A aluminium sheet [€/kg].</summary>
    public double AluPerKg { get; set; } = 8.0;
    /// <summary>One cut of a strip from the sheet (shear) [€].</summary>
    public double PerCut { get; set; } = 0.30;
    /// <summary>One fold (press brake) [€].</summary>
    public double PerFold { get; set; } = 0.40;
    /// <summary>One hole drilled or punched [€].</summary>
    public double PerHole { get; set; } = 0.15;
    /// <summary>One notch cut out [€].</summary>
    public double PerNotch { get; set; } = 0.30;
    /// <summary>One bolt set (bolt, nut, two washers) [€], bought.</summary>
    public double PerBolt { get; set; } = 0.25;
    /// <summary>Assembly per bolt (place, tighten) [€].</summary>
    public double AssemblyPerBolt { get; set; } = 0.20;

    public CostSettings Clone() => (CostSettings)MemberwiseClone();
}

/// <summary>Cost of one design, per item.</summary>
public sealed record CostResult(double Steel, double Aluminium, int Cuts, int Folds, int Holes, int Notches, int Bolts,
                                double Material, double Workshop, double BoltsCost, double Assembly)
{
    public double Total => Material + Workshop + BoltsCost + Assembly;
}

/// <summary>Cost estimate from the workshop drawings (what is actually cut, folded and drilled) and the assembly guide (bolts):
/// material = member mass × price per kg of its metal; workshop = cuts, folds, holes and notches of every piece; bolts bought and
/// assembled. Gusset plates are not priced separately (their cutting is in the workshop drawings when they are drawn).</summary>
public static class CostEstimate
{
    public static CostResult Run(Truss t, Materiaal fallback, AnalysisSettings a, CostSettings p, SheetSettings? sheets = null)
    {
        var d = DesignCheck.Run(t, fallback, a, null, sheets);
        double staal = 0, alu = 0;
        foreach (var m in d.Members)
        {
            if (m.Material is null) continue;
            if (m.Material.IsAlu) alu += m.Mass; else staal += m.Mass;
        }
        int cuts = 0, folds = 0, holes = 0, notches = 0;
        foreach (var pd in WorkshopDrawings.Run(t, fallback, a.Connections, sheets))
        {
            int n = Math.Max(1, pd.Count);
            cuts += n;
            folds += n * pd.Folds.Count;
            holes += n * pd.Holes.Count;
            notches += n * pd.Cutouts.Count;
        }
        int bolts = AssemblyGuide.Run(t, fallback, a, sheets).Bolts;
        double mat = staal * p.SteelPerKg + alu * p.AluPerKg;
        double work = cuts * p.PerCut + folds * p.PerFold + holes * p.PerHole + notches * p.PerNotch;
        return new CostResult(staal, alu, cuts, folds, holes, notches, bolts, mat, work, bolts * p.PerBolt, bolts * p.AssemblyPerBolt);
    }
}
