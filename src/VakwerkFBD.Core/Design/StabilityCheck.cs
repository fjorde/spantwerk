using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Stability of one member: buckling length from the model and the utilisations of the three methods.</summary>
public record StabilityMemberEval(Member Member, string Label, double NEd, double? Ncr, double? BetaModel, int? Mode,
                                 double UtilBeta1, double UtilModel, double? UtilSecondOrder, double N2, double M2, string Governing, bool HasProfile)
{
    /// <summary>The verdict of this member: the second-order check when it ran, otherwise first order with the model buckling length.</summary>
    public double Util => UtilSecondOrder ?? UtilModel;
    public bool Ok => HasProfile && Util <= 1.0 + 1e-9;
}

public class StabilityResult
{
    public BucklingResult Buckling { get; init; } = null!;
    public SecondOrderResult? SecondOrder { get; init; }
    public string? SecondOrderError { get; init; }
    public JointType Joints { get; init; }
    public IReadOnlyDictionary<Member, string>? Labels { get; init; }
    /// <summary>Load factor of the analysed load: the design load = (applied x dynamic + self-weight) x safety factor.</summary>
    public double LoadFactor { get; init; }
    /// <summary>The load combination analysed ("" = the loads of the model). Its factors are in the loads then.</summary>
    public string Combination { get; set; } = "";
    public List<StabilityMemberEval> Members { get; } = new();
    public StabilityMemberEval? Critical { get; set; }
    public double MaxUtil { get; set; }
    public double AlphaCr => Buckling.AlphaCr;
    public double AlphaCrGlobal => Buckling.AlphaCrGlobal;
    public bool Stable => AlphaCr > 1.0 && SecondOrderError is null;
    public bool Ok => Stable && Members.All(m => m.Ok);
    /// <summary>Buckling length factors from the model, for the member checks (Solve, report).</summary>
    public Dictionary<Member, double> Betas { get; } = new();

    /// <summary>EN 1993-1-1 5.2.1: what αcr says about the analysis that is needed.</summary>
    public string Classification
    {
        get
        {
            double a = AlphaCrGlobal;
            string s = double.IsPositiveInfinity(a)
                ? "No global buckling mode among the lowest modes: only members buckle between their nodes, which the buckling check (χ) covers."
                : a <= 1 ? $"αcr = {a:0.00} ≤ 1: the structure buckles under the design load. Add bracing or stiffer members."
                : a < 3 ? $"αcr = {a:0.00} < 3: very sensitive to sway; the second-order results govern, but better add bracing."
                : a < 10 ? $"3 ≤ αcr = {a:0.00} < 10: second-order effects count (amplification 1/(1 − 1/αcr) = {1 / (1 - 1 / a):0.00}); the second-order results govern (EN 1993-1-1 5.2.2)."
                : $"αcr = {a:0.0} ≥ 10: second-order effects are small (EN 1993-1-1 5.2.1(3)); the check below still includes the imperfection.";
            if (Buckling.FirstLocal is BucklingMode l && l.Main is Member m)
                s += $" Lowest member mode: λ = {l.Lambda:0.00} ({(Labels is not null && Labels.TryGetValue(m, out var lb) ? lb : m.ToString())}).";
            return s;
        }
    }
}

/// <summary>Stability check of a design (EN 1993-1-1 5.2, 5.3, 6.3 / EN 1999-1-1 5.2, 5.3, 6.3) under the design load
/// (applied load x dynamic factor + self-weight, all x safety factor):
/// 1. linear buckling analysis: αcr, buckling modes and per compressed member N_cr = λ·N_Ed of the lowest mode it takes part in,
///    so the buckling length factor β = π·√(E·I_min / N_cr) / L comes from the model (in 2D the out-of-plane buckling with β = 1 still counts);
/// 2. second-order analysis with an imperfection in the shape of the lowest global mode (sway φ0 = h/200);
///    no imperfection when there is no global mode; the members are then checked for N + M with β = 1 (EN 1993-1-1 5.2.2(7)b).</summary>
public static class StabilityCheck
{
    /// <summary>Only the linear buckling analysis under the design load (no second order, no member checks): αcr of the lowest
    /// global mode, +∞ when the lowest modes are all member modes. For the Monte Carlo and quick screening.</summary>
    /// <param name="nsub">Elements per member. 1 (default) is 10 to 100 times faster and gives the global modes within a few
    /// per cent (Octatube 2D: 2.79 against 2.63; the 3D models the same), but cannot show a member buckling between its nodes,
    /// which the member check covers. 0 = as the full stability check.</param>
    public static double AlphaCrGlobal(Truss t, Materiaal fallback, AnalysisSettings s, JointType joints, int nsub = 1)
    {
        s = s.For(t);
        var c = FrameCheck.Loaded(t, fallback, s, joints, Math.Max(s.SafetyFactor, 1e-9), out var o);
        return StabilitySolver.Buckling(c, o, 12, nsub).AlphaCrGlobal;
    }

    /// <summary>Failing results first, then the unstable ones, the highest utilisation and the lowest αcr.</summary>
    public static readonly IComparer<StabilityResult> WorstFirst = Comparer<StabilityResult>.Create((x, y) =>
    {
        static double U(StabilityResult r) => r.Stable ? r.MaxUtil : double.PositiveInfinity;
        int c = x.Ok.CompareTo(y.Ok);
        if (c == 0) c = U(y).CompareTo(U(x));
        return c != 0 ? c : x.AlphaCr.CompareTo(y.AlphaCr);
    });

    /// <summary>The check for every strength combination of the load cases, worst first
    /// (an unstable combination on top).</summary>
    public static List<(Combination Combination, StabilityResult Result)> RunCombinations(Truss t, Materiaal fallback, AnalysisSettings s, JointType joints,
        LoadSet set, IReadOnlyDictionary<Member, string>? labels = null, Func<string, bool>? only = null)
    {
        labels ??= Naming.MemberLabels(t);
        try
        {
            return set.Combinations(t, s.SafetyFactor, fallback, s).Where(c => c.Uls && (only is null || only(c.Name))).AsParallel().AsOrdered()
                  .Select(c => (c, r: Run(LoadSet.Loaded(t, c), fallback, LoadSet.SettingsFor(s, c), joints, labels)))
                  .Select(x => { x.r.Combination = x.c.Name; return x; })
                  .ToList().OrderBy(x => x.r, WorstFirst).ToList();
        }
        catch (AggregateException ex) when (ex.InnerException is InvalidOperationException i) { throw new InvalidOperationException(i.Message, i); }
    }

    /// <summary>Everything the design must stay stable under: with active load cases every strength combination (the test load is one
    /// of them), worst first; otherwise only the loads of the model. <paramref name="only"/>: leave out combinations by name.</summary>
    public static List<StabilityResult> RunAll(Truss t, Materiaal fallback, AnalysisSettings s, JointType joints, IReadOnlyDictionary<Member, string>? labels = null, Func<string, bool>? only = null)
        => LoadSet.Of(t) is { HasCases: true } set ? RunCombinations(t, fallback, s, joints, set, labels, only).Select(x => x.Result).ToList()
                                                   : new List<StabilityResult> { Run(t, fallback, s, joints, labels) };

    /// <summary>The worst of <see cref="RunAll"/>.</summary>
    public static StabilityResult RunWorst(Truss t, Materiaal fallback, AnalysisSettings s, JointType joints, IReadOnlyDictionary<Member, string>? labels = null)
        => RunAll(t, fallback, s, joints, labels)[0];

    public static StabilityResult Run(Truss t, Materiaal fallback, AnalysisSettings s, JointType joints,
                                      IReadOnlyDictionary<Member, string>? labels = null)
    {
        s = s.For(t);
        labels ??= Naming.MemberLabels(t);
        double sf = Math.Max(s.SafetyFactor, 1e-9);
        var c = FrameCheck.Loaded(t, fallback, s, joints, sf, out var o);
        var b = StabilitySolver.Buckling(c, o);

        SecondOrderResult? so = null;
        string? err = null;
        // EN 1993-1-1 5.2.2(7)b: second order with the global (sway) imperfection; the members are then checked with χ for their own
        // buckling, so a member bow is not added as well (that would count member buckling twice)
        var mode = b.FirstGlobal;
        double amp = 0;
        string text = "no global buckling mode: no sway imperfection; member buckling is covered by the χ check";
        if (mode is not null)
        {
            var bb = t.BBox();
            double h = Math.Max(t.Dim == 2 ? bb.y1 - bb.y0 : bb.z1 - bb.z0, 0.1);
            amp = h / 200;
            text = $"lowest global mode, sway φ0·h = h/200 = {amp * 1000:0.0} mm (EN 1993-1-1 5.3.2)";
        }
        try { so = StabilitySolver.SecondOrder(c, o, mode, amp, text, b.Subdivisions); }
        catch (InvalidOperationException ex) { err = ex.Message; }

        var res = new StabilityResult { Buckling = b, SecondOrder = so, SecondOrderError = err, Joints = joints, LoadFactor = sf, Labels = labels };
        foreach (var m in t.Members)
        {
            string lab = labels.TryGetValue(m, out var lb) ? lb : m.ToString();
            double NEd = b.N.TryGetValue(m, out var nn) ? nn : 0;
            var p = DesignCheck.ProfileOf(t, m);
            if (p is null)
            {
                res.Members.Add(new StabilityMemberEval(m, lab, NEd, null, null, null, 0, 0, null, 0, 0, "no profile", false));
                continue;
            }
            var mat = DesignCheck.MaterialOf(p, fallback);
            double L = t.Length(m);
            double? ncr = b.Ncr.TryGetValue(m, out var x) ? x : null;
            double? beta = null;
            if (ncr is double nc && nc > 0)
            {
                double eff = nc;
                if (t.Dim == 2) eff = Math.Min(eff, Math.PI * Math.PI * mat.E * p.Iz * 1e-9 / (L * L));   // out of the drawing plane: β = 1
                beta = Math.Max(0.5, Math.PI * Math.Sqrt(mat.E * p.Imin * 1e-9 / eff) / L);
                res.Betas[m] = beta.Value;
            }
            int nb = Math.Max(1, s.Connections.BoltsPerEnd);
            var gat = StaafToets.GatStandaard(mat);
            double u1 = StaafToets.Toets(p, mat, NEd, L, s.Beta, gat, nb, s.Connections.BoltDiameter, s.JointEccentricityMm, s.Connections.HoleClearance).Util;
            var cm = StaafToets.Toets(p, mat, NEd, L, beta ?? s.Beta, gat, nb, s.Connections.BoltDiameter, s.JointEccentricityMm, s.Connections.HoleClearance);
            double? u2 = null;
            double n2 = 0, m2 = 0;
            string gov = cm.Maatgevend;
            if (so is not null)
            {
                n2 = so.N(m);
                double my = so.MaxMy(m), mz = so.MaxMz(m);
                m2 = Math.Max(my, mz);
                var r = FrameCheck.CheckMember(p, mat, n2, my, mz, so.EndMoment(m), L, s, 1.0, 1.0, secondOrder: true);
                u2 = r.util;
                gov = "2nd order: " + r.gov;
            }
            res.Members.Add(new StabilityMemberEval(m, lab, NEd, ncr, beta, b.ModeOf.TryGetValue(m, out var mi) ? mi : null,
                                                    u1, cm.Util, u2, n2, m2, gov, true));
        }
        foreach (var e in res.Members.Where(e => e.HasProfile))
            if (res.Critical is null || e.Util > res.Critical.Util) res.Critical = e;
        res.MaxUtil = res.Critical?.Util ?? 0;
        return res;
    }
}
