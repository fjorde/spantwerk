using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>What to expect on the test day, in one place.</summary>
public sealed class TestDayResult
{
    /// <summary>The test load on the drawing [kg] and the required load of the brief [kg] (0 = no brief).</summary>
    public double AppliedKg { get; init; }
    public double RequiredKg { get; init; }
    /// <summary>Failure load of the design as drawn, without safety factor [kg].</summary>
    public double NominalKg { get; init; }
    /// <summary>Spread over built copies (Monte Carlo): first failure 5 % and 50 %, collapse 50 % (after redistribution).</summary>
    public double P5Kg { get; init; }
    public double P50Kg { get; init; }
    public double CollapseP50Kg { get; init; }
    /// <summary>Chance that a built copy fails below the test load.</summary>
    public double ChanceBelowLoad { get; init; }
    /// <summary>Where it fails first in most copies, and how.</summary>
    public string WeakSpot { get; init; } = "";
    public string WeakMode { get; init; } = "";
    /// <summary>Deflection at the test load [mm]: elastic, with the bolts centred in their holes, and worst case (all slip taken up).</summary>
    public double ElasticMm { get; init; }
    public double WithSlipMm { get; init; }
    public double WorstSlipMm { get; init; }
    /// <summary>With the bolts centred and the elastic flexibility of the bolted ends as well (JointStiffness) [mm].</summary>
    public double WithJointsMm { get; init; }
    public double LimitMm { get; init; }
    public string DeflectionNode { get; init; } = "";
    /// <summary>The design checks (with safety factor): governing row and whether all pass.</summary>
    public CheckRow? Governing { get; init; }
    public bool ChecksOk { get; init; }
    /// <summary>αcr of the whole truss under the design load: from the check report, or for a large model the global αcr of the
    /// Monte Carlo (null when neither ran or there is no global mode). Below 3 the truss is sensitive to sway; the second-order rows
    /// of the check report then decide.</summary>
    public double? AlphaCr { get; init; }
    /// <summary>The brief's rules, with the predicted load (5 % value) and the deflection with slip filled in.</summary>
    public List<RequirementCheck> Requirements { get; } = new();
    public List<string> Notes { get; } = new();
    public bool DeflectionOk => LimitMm <= 0 || Math.Abs(WithSlipMm) <= LimitMm + 1e-9;
}

/// <summary>Test-day summary (README item 1): the predicted failure load as a range rather than one number (Monte Carlo with node bolts
/// and failure sequence), the deflection with bolt slip against the limit (80 mm for KUBO), the governing design check and the
/// requirements of the brief. The prediction is without safety factor (what the test will show); the checks are with it.</summary>
public static class TestDay
{
    public static TestDayResult Run(Truss t, Materiaal fallback, AnalysisSettings a, SheetSettings? sheets = null, RobustSettings? r = null)
    {
        sheets ??= new SheetSettings();
        r ??= new RobustSettings { Samples = 200, GlobalBucklingMaxMembers = int.MaxValue };   // one design: worth the wait
        var rec = TestRecord.Of(t);
        if (rec is not null) r = rec.Apply(r);                // the strength from the own tensile tests
        var report = CheckReport.Run(t, fallback, a, sheets);
        if (report.Stability is { Joints: Solver.JointType.SemiRigid } st && r.GlobalBuckling && r.KnownAlphaCrGlobal is null)
        {
            r = r.Clone();
            r.KnownAlphaCrGlobal = st.AlphaCrGlobal;          // solved once, in the report
        }
        var rob = Robustness.Run(t, fallback, a, sheets, r);
        SlipDeflectionResult? mid = null, worst = null, joints = null;
        var notes = new List<string>();
        if (t.Loads.Count > 0)
        {
            try
            {
                mid = BoltSlip.Run(t, fallback, a, 0.5);
                worst = BoltSlip.Run(t, fallback, a, 1.0);
                var aj = a.Clone();
                aj.JointFlexibility = true;
                joints = BoltSlip.Run(t, fallback, aj, 0.5);
            }
            catch (InvalidOperationException ex) { notes.Add("Deflection: " + ex.Message); }
        }
        var weak = rob.WeakSpots.FirstOrDefault();
        var res = new TestDayResult
        {
            AppliedKg = rob.AppliedKg, RequiredKg = t.Eisen?.Massa ?? 0, NominalKg = rob.NominalKg,
            P5Kg = rob.P5, P50Kg = rob.P50, CollapseP50Kg = rob.CollapseKg.Count > 0 ? rob.CollapseP50 : rob.P50,
            ChanceBelowLoad = rob.ChanceBelowLoad,
            WeakSpot = weak.Key ?? "", WeakMode = weak.Key is not null && rob.WeakModes.TryGetValue(weak.Key, out var md) ? md : "",
            ElasticMm = mid?.ElasticMm ?? 0, WithSlipMm = mid?.WithSlipMm ?? 0, WorstSlipMm = worst?.WithSlipMm ?? 0, WithJointsMm = joints?.WithSlipMm ?? 0,
            LimitMm = t.Eisen?.DoorzakMax ?? mid?.LimitMm ?? 0, DeflectionNode = mid?.Node ?? "",
            Governing = report.Governing, ChecksOk = report.Ok, AlphaCr = report.Stability?.AlphaCr ?? rob.AlphaCrGlobal,
        };
        if (t.Eisen is { } e)
            res.Requirements.AddRange(e.Check(t, rob.P5 > 0 ? rob.P5 : null, mid?.WithSlipMm is double z ? Math.Abs(z) : null));
        res.Notes.AddRange(notes);
        if (rec is not null) res.Notes.AddRange(rec.StrengthNotes());
        if (res.AlphaCr is double acr && acr < 3)
            res.Notes.Add(acr <= 1
                ? $"Stability: αcr = {acr:0.00}, the truss buckles as a whole below the design load. Stiffer profiles alone may not help; change the layout (bracing, supports less steep)."
                : $"Stability: αcr = {acr:0.00} < 3, sensitive to sway; see the second-order rows (Optimizer.Stabilize can strengthen the members).");
        res.Notes.AddRange(rob.Notes);
        res.Notes.AddRange(report.Notes);
        if (mid is not null) res.Notes.AddRange(mid.Notes);
        if (rob.P5 > 0 && res.RequiredKg > 0 && rob.P5 < res.RequiredKg)
            res.Notes.Add($"1 in 20 built copies fails below {rob.P5:0} kg, which is less than the {res.RequiredKg:0} kg of the brief.");
        if (worst is not null && res.LimitMm > 0 && Math.Abs(worst.WithSlipMm) > res.LimitMm)
            res.Notes.Add($"With all bolt slip taken up the deflection is {Math.Abs(worst.WithSlipMm):0.0} mm, over the {res.LimitMm:0} mm limit: tighten the bolts well.");
        return res;
    }
}
