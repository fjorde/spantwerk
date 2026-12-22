using VakwerkFBD.Core.IO;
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
    /// <summary>From a tensile test of the own sheet (<see cref="TestRecord"/>): mean and scatter of (measured / assumed minimum strength)
    /// per metal. Null: <see cref="StrengthMean"/> and <see cref="StrengthCov"/>.</summary>
    public double? SteelStrengthMean { get; set; }
    public double? SteelStrengthCov { get; set; }
    public double? AluStrengthMean { get; set; }
    public double? AluStrengthCov { get; set; }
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
    /// <summary>Also follow the failure sequence: take a failed member out, solve again, and go on until the truss is a mechanism.</summary>
    public bool Progressive { get; set; } = true;
    /// <summary>Count the one bolt per node of the bolted model (no gusset plates, 2D) in the weakest link.</summary>
    public bool NodeBolts { get; set; } = true;
    /// <summary>Cap every copy at the elastic buckling load of the whole truss (lowest global mode of StabilityCheck, semi-rigid
    /// joints, scaled with the copy's Young's modulus). Members buckling between their nodes are already in the member check, so
    /// only a global mode counts. Solved with one element per member (StabilityCheck.AlphaCrGlobal).</summary>
    public bool GlobalBuckling { get; set; } = true;
    /// <summary>Above this many members global buckling is left out (it is solved for every design of the robust ranking).
    /// TestDay lifts it.</summary>
    public int GlobalBucklingMaxMembers { get; set; } = 200;
    /// <summary>αcr,global already known for this design (semi-rigid joints, e.g. from the check report), so it is not solved again;
    /// +∞ = no global mode. Null = solve it.</summary>
    public double? KnownAlphaCrGlobal { get; set; }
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

    /// <summary>Collapse load per copy [kg] when the failure sequence is followed (RobustSettings.Progressive): after the first
    /// member fails it is taken out and the truss is solved again; the load can rise further as long as the rest carries it. Equal to
    /// <see cref="FailureKg"/> for a statically determinate truss (it is a mechanism as soon as one member fails). Empty when off.</summary>
    public List<double> CollapseKg { get; } = new();
    public double CollapseP5 => Pct(CollapseKg, 0.05);
    public double CollapseP50 => Pct(CollapseKg, 0.50);
    /// <summary>What was not included and why (e.g. node bolts when the bolted model cannot be made).</summary>
    public List<string> Notes { get; } = new();
    /// <summary>αcr of the lowest global buckling mode under the design load, when it was included (RobustSettings.GlobalBuckling).</summary>
    public double? AlphaCrGlobal { get; set; }
    /// <summary>Failure sequence ("D3 > U2 > ...") -> share of the copies, most frequent first.</summary>
    public Dictionary<string, double> Sequences { get; } = new();

    static double Pct(List<double> v, double p)
    {
        if (v.Count == 0) return 0;
        var s = v.OrderBy(x => x).ToList();
        double i = p * (s.Count - 1);
        int lo = (int)Math.Floor(i), hi = (int)Math.Ceiling(i);
        return s[lo] + (s[hi] - s[lo]) * (i - lo);
    }
}

/// <summary>Robustness of a design (Monte Carlo): the design is 'built' many times with random but realistic deviations — material
/// strength and stiffness per sheet, sheet thickness, crookedness of the strips, imperfect joints (extra eccentricity, weaker bolt groups)
/// and node position errors, and the load a little beside its place or pulling askew (<see cref="SkewLoad"/>, when set). For every copy the failure load is calculated; the 5 % lower bound shows what you can count on, and the
/// list of weak spots shows where it goes wrong first.
/// <para>Per copy the weakest link counts: members, member-end bolts, splices, gusset plates and (without gusset plates, in 2D) the one
/// bolt per node of the bolted model. The node bolt is checked with the forces of the applied load and of the self-weight apart,
/// λ = (q − u_self) / u_load, which is on the safe side. With <see cref="RobustSettings.Progressive"/> the failure sequence is
/// followed as well (<see cref="RobustResult.CollapseKg"/>): a failed member is taken out (no residual strength) and the truss is
/// solved again; a failed node bolt ends the sequence (all members at that node come loose).</para></summary>
public static class Robustness
{
    /// <summary>Weak-spot name when the whole truss buckles first (RobustSettings.GlobalBuckling).</summary>
    public const string WholeTruss = "whole truss";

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
        Dictionary<string, Vec3>? zelfLast = null;
        if (a.IncludeSelfWeight)
        {
            var sl = DesignCheck.SelfWeightLoads(t, fallback, nominaal.ConnectionMass);
            zelfLast = sl.Count > 0 ? sl.ToDictionary(kv => kv.Key, kv => kv.Value) : null;
            if (sl.Count > 0)
            {
                var c = t.Clone();
                c.Loads.Clear();
                foreach (var kv in sl) c.AddLoad(kv.Key, kv.Value.X, kv.Value.Y, kv.Value.Z);
                foreach (var kv in DesignCheck.Solve(c, DesignCheck.EA(t, fallback)).Forces) zelf[kv.Key] = kv.Value;
            }
        }
        double dyn = Math.Max(a.DynamicFactor, 1e-9);
        // the bolted model for the node bolt check (one bolt per node, no gusset plates, 2D)
        BoltedModel? boutModel = null;
        if (r.NodeBolts && a.CheckConnections && !a.Connections.GussetPlates && t.Dim == 2)
        {
            var bm = BoltedAssembly.Plan(t, new BoltSpec(a.Connections.BoltDiameter), a.Connections);
            if (bm.Problems.Count == 0) boutModel = bm;
            else res.Notes.Add("Node bolts not included: " + string.Join(" ", bm.Problems.Take(3)) + (bm.Problems.Count > 3 ? $" (+{bm.Problems.Count - 3} more)" : ""));
        }
        // global buckling of the whole truss: load factor on the applied load, λ_cr ≈ αcr,global · safety factor (the self-weight is
        // scaled with it, a little on the safe side)
        double lamCr = double.PositiveInfinity;
        if (r.GlobalBuckling && t.Loads.Count > 0)
        {
            if (r.KnownAlphaCrGlobal is double known)
            {
                if (!double.IsPositiveInfinity(known)) { res.AlphaCrGlobal = known; lamCr = known * Math.Max(a.SafetyFactor, 1e-9); }
            }
            else if (t.Members.Count > r.GlobalBucklingMaxMembers)
                res.Notes.Add($"Global buckling not included: {t.Members.Count} members (above {r.GlobalBucklingMaxMembers}); run the stability check separately.");
            else
            {
                try
                {
                    double ag = StabilityCheck.AlphaCrGlobal(t, fallback, a, JointType.SemiRigid);
                    if (!double.IsPositiveInfinity(ag))
                    {
                        res.AlphaCrGlobal = ag;
                        lamCr = ag * Math.Max(a.SafetyFactor, 1e-9);
                    }
                }
                catch (InvalidOperationException ex) { res.Notes.Add("Global buckling not included: " + ex.Message); }
            }
        }
        // the load a little beside its place and pulling askew, different in every copy (only when set in the analysis settings)
        var scheef = SkewLoad.Changes(t, a);
        var volgorde = new string?[r.Samples];
        var instort = new double[r.Samples];
        var uitkomst = new (double kg, string? zwak, string? mode)[r.Samples];
        int klaar = 0;
        Parallel.For(0, r.Samples, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
        {
            var rng = new Random(r.Seed + 7919 * i);
            // one draw per sheet (steel / aluminium): strength, stiffness, thickness deviation
            var vel = new Dictionary<bool, (double s, double e, double dt)>();
            foreach (bool alu in new[] { false, true })
            {
                double sm = (alu ? r.AluStrengthMean : r.SteelStrengthMean) ?? r.StrengthMean;      // a tensile test of the own sheet, if any
                double sc = (alu ? r.AluStrengthCov : r.SteelStrengthCov) ?? r.StrengthCov;
                vel[alu] = (Math.Max(0.7, sm * (1 + sc * Normaal(rng))), Math.Max(0.85, 1 + r.StiffnessCov * Normaal(rng)),
                            r.ThicknessTolerance / 2 * Normaal(rng));
            }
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
            // random joint properties, drawn once per member / node so every stage of the sequence uses the same copy
            var exc = t.Members.ToDictionary(m => m, _ => r.JointEccentricity * rng.NextDouble());
            var kwal = t.Members.ToDictionary(m => m, _ => r.JointQuality + (1 - r.JointQuality) * rng.NextDouble());
            var kwalKnoop = t.NodeNames.ToDictionary(n => n, _ => r.JointQuality + (1 - r.JointQuality) * rng.NextDouble());
            if (scheef.Count > 0)                                              // drawn last: the other deviations stay the same as without it
                foreach (var (n, f) in SkewLoad.Draw(t, scheef, rng)) tb.Loads[n] = f;
            var gat = (Materiaal mat) => StaafToets.GatStandaard(mat);
            // gusset plate in the most used metal of this sample (so its strength varies with the sheet it is cut from)
            var plaatMat = a.CheckConnections && a.Connections.GussetPlates && prof.Count > 0
                ? prof.Values.Select(v => v.m).GroupBy(x => x.IsAlu).OrderByDescending(g => g.Count()).First().First() : null;
            var capCache = new Dictionary<(Member, int), (double cap, string mode)>();
            (double cap, string mode) Cap(Member m, int sign)
            {
                if (capCache.TryGetValue((m, sign), out var c0)) return c0;
                var (p, mat) = prof[m];
                double L = tb.Length(m);
                var chk = StaafToets.Toets(p, mat, sign, L, a.Beta, gat(mat), a.Connections.BoltsPerEnd, a.Connections.BoltDiameter,
                                           exc[m], a.Connections.HoleClearance);
                double cap = chk.Cap;
                string md = chk.Maatgevend;
                if (a.CheckConnections && p.Project)
                {
                    double q = kwal[m];
                    double cc = Connections.EndCapacity(p, mat, a.Connections).Capacity * q;
                    if (cc < cap) { cap = cc; md = "joint"; }
                    if (Splice.Plan(p, L * 1000, sheets, a.Connections) is SplicePlan sp)
                    {
                        double sc = Splice.Capacity(sp, p, mat, a.Connections).cap * q;
                        if (sc < cap) { cap = sc; md = "splice"; }
                    }
                    if (plaatMat is not null && GussetCheck.ForMember(tb, m, p, plaatMat, a.Connections, sign) is { } g)
                    {
                        double gc = g.Capacity * q;
                        if (gc < cap) { cap = gc; md = "gusset"; }
                    }
                }
                return capCache[(m, sign)] = (cap, md);
            }
            // one stage: the truss without the members in 'weg'; load factor of the first failure and what fails (member or node)
            (double lam, Member? m, string? node, string? mode)? Stap(HashSet<Member> weg)
            {
                var ts = tb.Clone();
                foreach (var m in weg) ts.RemoveMember(m);
                TrussResult opg;
                Dictionary<Member, double> ns = zelf;
                try
                {
                    opg = DesignCheck.Solve(ts, m => prof[m].m.E * prof[m].p.A / 1000.0);
                    if (weg.Count > 0 && zelfLast is not null)
                    {
                        var zs = ts.Clone();
                        zs.Loads.Clear();
                        foreach (var kv in zelfLast) zs.AddLoad(kv.Key, kv.Value.X, kv.Value.Y, kv.Value.Z);
                        ns = DesignCheck.Solve(zs, m => prof[m].m.E * prof[m].p.A / 1000.0).Forces;
                    }
                }
                catch (InvalidOperationException) { return null; }
                if (opg.Forces.Values.Any(f => double.IsNaN(f) || Math.Abs(f) > 1e6)) return null;    // (near) mechanism
                double best = double.PositiveInfinity;
                Member? wm = null; string? wn = null, wmode = null;
                foreach (var m in ts.Members)
                {
                    double na = opg.Forces.TryGetValue(m, out var x) ? x : 0;
                    if (Math.Abs(na) < 1e-12) continue;
                    double nsm = ns.TryGetValue(m, out var y) ? y : 0;
                    var (cap, md) = Cap(m, Math.Sign(na));
                    double l = Math.Max(0, (cap - Math.Sign(na) * nsm) / (Math.Abs(na) * dyn));
                    if (l < best) { best = l; wm = m; wmode = md; }
                }
                if (boutModel is not null)
                {
                    var fa = opg.Forces.ToDictionary(kv => kv.Key, kv => kv.Value * dyn);
                    var la = NodeBoltCheck.Run(t, boutModel, fa, a.Connections, fallback).ToDictionary(x => x.Node);
                    var lz = ns.Count > 0 ? NodeBoltCheck.Run(t, boutModel, ns, a.Connections, fallback).ToDictionary(x => x.Node) : null;
                    foreach (var (n, ra) in la)
                    {
                        if (ra.Util < 1e-12) continue;
                        double uz = lz is not null && lz.TryGetValue(n, out var rz) ? rz.Util : 0;
                        double l = Math.Max(0, (kwalKnoop[n] - uz) / ra.Util);
                        if (l < best) { best = l; wm = null; wn = n; wmode = "node bolt"; }
                    }
                }
                return double.IsInfinity(best) ? null : (best, wm, wn, wmode);
            }
            var eerste = Stap(new HashSet<Member>());
            if (eerste is null) { uitkomst[i] = (0, null, null); instort[i] = 0; return; }
            var (lam, zm, zn, mode) = eerste.Value;
            string Naam(Member? m, string? n) => m is Member mm ? (labels.TryGetValue(mm, out var lb) ? lb : mm.ToString()) : "node " + n;
            string zwak = Naam(zm, zn);
            // elastic buckling of the whole truss, with the Young's modulus of this copy (the metal most used)
            double lamCrS = lamCr;
            if (!double.IsPositiveInfinity(lamCr))
            {
                bool alu = prof.Values.Count(v => v.m.IsAlu) * 2 > prof.Count;
                lamCrS = lamCr * vel[alu].e;
            }
            bool globaal = lamCrS < lam;
            if (globaal) { lam = lamCrS; zm = null; zn = null; zwak = WholeTruss; mode = "global buckling"; }
            uitkomst[i] = (lam * nominaal.AppliedLoadKg, zwak, mode);
            double hoogste = lam;
            var reeks = new List<string> { zwak };
            if (r.Progressive && zm is not null && !globaal)
            {
                var weg = new HashSet<Member> { zm.Value };
                for (int stap = 0; stap < t.Members.Count; stap++)
                {
                    var v = Stap(weg);
                    if (v is null) break;                                       // mechanism: collapse
                    var (l2, m2, n2, _) = v.Value;
                    hoogste = Math.Max(hoogste, l2);
                    reeks.Add(Naam(m2, n2));
                    if (m2 is null) break;                                      // a node bolt failed: the node comes loose
                    weg.Add(m2.Value);
                }
            }
            instort[i] = Math.Min(hoogste, lamCrS) * nominaal.AppliedLoadKg;     // the intact truss buckles at λ_cr; fewer members only lower it
            volgorde[i] = string.Join(" > ", reeks);
            int k = Interlocked.Increment(ref klaar);
            if (k % 25 == 0) progress?.Report(k);
        });
        foreach (var (kg, _, _) in uitkomst) res.FailureKg.Add(kg);
        if (r.Progressive)
        {
            res.CollapseKg.AddRange(instort);
            foreach (var g in volgorde.Where(v => v is not null).GroupBy(v => v!).OrderByDescending(g => g.Count()))
                res.Sequences[g.Key] = g.Count() / (double)r.Samples;
        }
        foreach (var g in uitkomst.Where(u => u.zwak is not null).GroupBy(u => u.zwak!).OrderByDescending(g => g.Count()))
        {
            res.WeakSpots[g.Key] = g.Count() / (double)r.Samples;
            res.WeakModes[g.Key] = g.GroupBy(u => u.mode).OrderByDescending(x => x.Count()).First().Key ?? "";
        }
        return res;
    }
}
