using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Scatter of everything the calculation assumes to be exact. Defaults: realistic for a student-built sheet-metal truss.</summary>
public class RobustSettings
{
    /// <summary>Mean of (real strength / assumed minimum strength): sheet usually somewhat stronger than the guaranteed minimum.</summary>
    public double StrengthMean { get; set; } = 1.05;
    /// <summary>Scatter of the strength (coefficient of variation), the same for the whole sheet.</summary>
    public double StrengthCov { get; set; } = 0.07;
    /// <summary>Scatter of the Young's modulus.</summary>
    public double StiffnessCov { get; set; } = 0.03;
    /// <summary>Sheet thickness tolerance [mm] (EN 10131 / EN 485: about ±0.08 mm at 1–2 mm); taken as 2 standard deviations.</summary>
    public double ThicknessTolerance { get; set; } = 0.08;
    /// <summary>Crookedness of folded strips: the buckling imperfection factor is multiplied by a random value in [1, this].</summary>
    public double Crookedness { get; set; } = 1.6;
    /// <summary>Extra joint eccentricity [mm], random in [0, this] per member (holes not on the centre line, bolts not tight).</summary>
    public double JointEccentricity { get; set; } = 2.0;
    /// <summary>Lowest bolt-group capacity factor (hole clearance, slip, edge distance a bit short), random in [this, 1] per joint.</summary>
    public double JointQuality { get; set; } = 0.8;
    /// <summary>Node position error [mm] (standard deviation) of the built truss.</summary>
    public double NodeTolerance { get; set; } = 1.5;
    public int Samples { get; set; } = 400;
    public int Seed { get; set; } = 12345;

    public RobustSettings Clone() => (RobustSettings)MemberwiseClone();
}

/// <summary>Outcome of the robustness analysis: the spread of the failure load and where it fails.</summary>
public class RobustResult
{
    public List<double> FailureKg { get; } = new();
    public double NominalKg { get; init; }
    public double AppliedKg { get; init; }
    public double SafetyFactor { get; init; }
    public double Mass { get; init; }
    public double Mean => FailureKg.Count == 0 ? 0 : FailureKg.Average();
    public double Percentile(double p)
    {
        if (FailureKg.Count == 0) return 0;
        var s = FailureKg.OrderBy(x => x).ToList();
        double i = p * (s.Count - 1);
        int lo = (int)Math.Floor(i), hi = (int)Math.Ceiling(i);
        return s[lo] + (s[hi] - s[lo]) * (i - lo);
    }
    /// <summary>5 % lower bound: 19 out of 20 built copies carry at least this.</summary>
    public double P5 => Percentile(0.05);
    public double P50 => Percentile(0.50);
    public double P95 => Percentile(0.95);
    /// <summary>Chance that a built copy does not carry the test load.</summary>
    public double ChanceBelowLoad => FailureKg.Count == 0 ? 0 : FailureKg.Count(x => x < AppliedKg) / (double)FailureKg.Count;
    /// <summary>Robust score: 5 % lower bound of the failure load / own weight.</summary>
    public double RobustScore => Mass > 0 ? P5 / Mass : 0;
    /// <summary>Member label -> share of the copies in which it failed first.</summary>
    public Dictionary<string, double> WeakSpots { get; } = new();
    /// <summary>Member label -> governing failure mode when it failed first (most frequent).</summary>
    public Dictionary<string, string> WeakModes { get; } = new();
}

/// <summary>Robustness of a design (Monte Carlo): the design is 'built' many times with random but realistic deviations — material
/// strength and stiffness per sheet, sheet thickness, crookedness of the strips, imperfect joints (extra eccentricity, weaker bolt groups)
/// and node position errors. For every copy the failure load is calculated; the 5 % lower bound shows what you can count on, and the
/// list of weak spots shows where it goes wrong first.</summary>
public static class Robustness
{
    static double Normaal(Random r)
    {
        double u1 = 1.0 - r.NextDouble(), u2 = r.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }

    static Materiaal Variant(Materiaal m, double sterkte, double stijf, double alphaFactor) => new()
    {
        Naam = m.Naam, Fy = m.Fy * sterkte, Fu = m.Fu * sterkte, E = m.E * stijf, Rho = m.Rho, Alpha = m.Alpha * alphaFactor, Lam0 = m.Lam0,
        Soort = m.Soort, Kleur = m.Kleur, Opmerking = m.Opmerking, Project = m.Project, Diktes = m.Diktes, Code = m.Code,
    };

    /// <summary>The same profile in another sheet thickness and material variant (sheet profiles only; standard sections unchanged).</summary>
    static Profiel Dikte(Profiel p, double t, Materiaal mat)
    {
        if (!p.Project || Math.Abs(t - p.T) < 1e-9) return p;
        double b = p.Vorm switch { "2U" => (p.B - Profielen.GapBackToBack) / 2, "strip" or "hoek" or "2L" => p.H, _ => p.B };
        return Profielen.MaakPlaat(p.Vorm, p.H, b, t, mat);
    }

    public static RobustResult Run(Truss t, Materiaal fallback, AnalysisSettings a, SheetSettings sheets, RobustSettings r,
                                   CancellationToken ct = default, IProgress<int>? progress = null)
    {
        a = a.For(t);
        var nominaal = DesignCheck.Run(t, fallback, a, Naming.MemberLabels(t), sheets);
        var labels = Naming.MemberLabels(t);
        var res = new RobustResult { NominalKg = nominaal.FailureLoadKg, AppliedKg = nominaal.AppliedLoadKg, SafetyFactor = a.SafetyFactor, Mass = nominaal.TotalMass };
        if (t.Members.Any(m => DesignCheck.ProfileOf(t, m) is null)) return res;
        // self-weight forces: nominal (their scatter is negligible next to the test load)
        var zelf = new Dictionary<Member, double>();
        if (a.IncludeSelfWeight)
        {
            var sl = DesignCheck.SelfWeightLoads(t, fallback, nominaal.ConnectionMass);
            if (sl.Count > 0)
            {
                var c = t.Clone();
                c.Loads.Clear();
                foreach (var kv in sl) c.AddLoad(kv.Key, kv.Value.X, kv.Value.Y, kv.Value.Z);
                foreach (var kv in DesignCheck.Solve(c, DesignCheck.EA(t, fallback)).Forces) zelf[kv.Key] = kv.Value;
            }
        }
        double dyn = Math.Max(a.DynamicFactor, 1e-9);
        var uitkomst = new (double kg, string? zwak, string? mode)[r.Samples];
        int klaar = 0;
        Parallel.For(0, r.Samples, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
        {
            var rng = new Random(r.Seed + 7919 * i);
            // one draw per sheet (steel / aluminium): strength, stiffness, thickness deviation
            var vel = new Dictionary<bool, (double s, double e, double dt)>();
            foreach (bool alu in new[] { false, true })
                vel[alu] = (Math.Max(0.7, r.StrengthMean * (1 + r.StrengthCov * Normaal(rng))), Math.Max(0.85, 1 + r.StiffnessCov * Normaal(rng)),
                            r.ThicknessTolerance / 2 * Normaal(rng));
            // the built geometry: nodes a little off (supports stay on the base plates)
            var tb = t.Clone();
            double sd = r.NodeTolerance / 1000.0;
            foreach (var kv in t.Nodes)
                if (!t.SupportsByNode.ContainsKey(kv.Key))
                    tb.MoveNode(kv.Key, kv.Value + (t.Dim == 2 ? new Vec3(sd * Normaal(rng), sd * Normaal(rng), 0)
                                                               : new Vec3(sd * Normaal(rng), sd * Normaal(rng), sd * Normaal(rng))));
            // members: profile in the real thickness, material variant with a random crookedness
            var prof = new Dictionary<Member, (Profiel p, Materiaal m)>();
            foreach (var m in t.Members)
            {
                var p0 = DesignCheck.ProfileOf(t, m)!;
                var m0 = DesignCheck.MaterialOf(p0, fallback);
                var (s, e, dt) = vel[m0.IsAlu];
                var mv = Variant(m0, s, e, 1 + (r.Crookedness - 1) * rng.NextDouble());
                prof[m] = (Dikte(p0, Math.Max(0.3, p0.T + dt), mv), mv);
            }
            TrussResult opgelost;
            try { opgelost = DesignCheck.Solve(tb, m => prof[m].m.E * prof[m].p.A / 1000.0); }
            catch (InvalidOperationException) { uitkomst[i] = (0, null, null); return; }
            double lam = double.PositiveInfinity;
            string? zwak = null, mode = null;
            var gat = (Materiaal mat) => StaafToets.GatStandaard(mat);
            // gusset plate in the most used metal of this sample (so its strength varies with the sheet it is cut from)
            var plaatMat = a.CheckConnections && a.Connections.GussetPlates && prof.Count > 0
                ? prof.Values.Select(v => v.m).GroupBy(x => x.IsAlu).OrderByDescending(g => g.Count()).First().First() : null;
            foreach (var m in t.Members)
            {
                double na = opgelost.Forces.TryGetValue(m, out var x) ? x : 0;
                if (Math.Abs(na) < 1e-12) continue;
                var (p, mat) = prof[m];
                double L = tb.Length(m), ns = zelf.TryGetValue(m, out var y) ? y : 0;
                var chk = StaafToets.Toets(p, mat, Math.Sign(na), L, a.Beta, gat(mat), a.Connections.BoltsPerEnd, a.Connections.BoltDiameter,
                                           r.JointEccentricity * rng.NextDouble(), a.Connections.HoleClearance);
                double cap = chk.Cap;
                string md = chk.Maatgevend;
                if (a.CheckConnections && p.Project)
                {
                    double q = r.JointQuality + (1 - r.JointQuality) * rng.NextDouble();
                    double cc = Connections.EndCapacity(p, mat, a.Connections).Capacity * q;
                    if (cc < cap) { cap = cc; md = "joint"; }
                    if (Splice.Plan(p, L * 1000, sheets, a.Connections) is SplicePlan sp)
                    {
                        double sc = Splice.Capacity(sp, p, mat, a.Connections).cap * q;
                        if (sc < cap) { cap = sc; md = "splice"; }
                    }
                    if (plaatMat is not null && GussetCheck.ForMember(tb, m, p, plaatMat, a.Connections, Math.Sign(na)) is { } g)
                    {
                        double gc = g.Capacity * q;
                        if (gc < cap) { cap = gc; md = "gusset"; }
                    }
                }
                double l = Math.Max(0, (cap - Math.Sign(na) * ns) / (Math.Abs(na) * dyn));
                if (l < lam) { lam = l; zwak = labels.TryGetValue(m, out var lb) ? lb : m.ToString(); mode = md; }
            }
            uitkomst[i] = (double.IsInfinity(lam) ? 0 : lam * nominaal.AppliedLoadKg, zwak, mode);
            int k = Interlocked.Increment(ref klaar);
            if (k % 25 == 0) progress?.Report(k);
        });
        foreach (var (kg, _, _) in uitkomst) res.FailureKg.Add(kg);
        foreach (var g in uitkomst.Where(u => u.zwak is not null).GroupBy(u => u.zwak!).OrderByDescending(g => g.Count()))
        {
            res.WeakSpots[g.Key] = g.Count() / (double)r.Samples;
            res.WeakModes[g.Key] = g.GroupBy(u => u.mode).OrderByDescending(x => x.Count()).First().Key ?? "";
        }
        return res;
    }
}
