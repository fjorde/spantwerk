using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Share of one member in the extra deflection from bolt slip: δ = n · e_slip (unit-load method).</summary>
public sealed record SlipMemberPart(Member Member, string Label, double N, double n, double SlipMm, double DeltaMm);

public sealed class SlipDeflectionResult
{
    public string Node { get; init; } = "";
    public Vec3 Direction { get; init; }
    /// <summary>Deflection without slip [mm] (stiffness method, loads × dynamic factor, plus self-weight when on).</summary>
    public double ElasticMm { get; init; }
    /// <summary>Deflection with every loaded joint slipped [mm].</summary>
    public double WithSlipMm { get; init; }
    public double ExtraMm => WithSlipMm - ElasticMm;
    /// <summary>Slip that one loaded member gets over its length [mm] (both end holes together).</summary>
    public double SlipPerMemberMm { get; init; }
    public double LimitMm { get; init; }
    public bool Ok => Math.Abs(WithSlipMm) <= LimitMm + 1e-9;
    public int Iterations { get; init; }
    public List<SlipMemberPart> Members { get; } = new();
    public List<string> Notes { get; } = new();
}

/// <summary>Deflection including slip of the bolts in their holes (bearing-type joints that are not preloaded).
/// A bolt in a hole of d0 = d + clearance can move up to the clearance before it bears. Once a member carries load, each of its two
/// end holes slips in the direction of the force, so a member in tension gets longer and one in compression shorter by
/// e = 2 · fraction · clearance. fraction = 0.5 is a bolt that sits in the middle of its hole (the expected case), 1.0 the worst case
/// and 0 no slip. Research on bolted lattice towers shows slip hardly changes the forces of a statically determinate truss but
/// adds a lot of deflection, which matters for a deflection limit such as the 80 mm of the test day.
/// <para>Method: the slip is an imposed elongation (like a temperature strain) on every member with |N| above the threshold, in the
/// direction of N. Its equivalent nodal forces ±(EA/L)·e are added to the loads and the stiffness method is solved again; the real
/// member force is (EA/L)·(ΔL − e). Every member has a state: slipped open (+e), slipped closed (−e) or slack (|ΔL| &lt; e, the
/// bolts float in their holes and the member carries no force). The states are updated until none changes. This also holds for
/// statically indeterminate trusses, where slip does redistribute the forces.</para></summary>
public static class BoltSlip
{
    public static SlipDeflectionResult Run(Truss t, Materiaal fallback, AnalysisSettings s, double fraction = 0.5,
                                           double thresholdKN = 0.01, string? node = null, IReadOnlyDictionary<Member, string>? labels = null)
    {
        s = s.For(t);
        labels ??= Naming.MemberLabels(t);
        var ea = s.JointFlexibility ? JointStiffness.EA(t, fallback, s.Connections) : DesignCheck.EA(t, fallback);
        double clearance = Math.Max(s.Connections.HoleClearance, 0);
        double slip = 2.0 * Math.Clamp(fraction, 0, 1) * clearance / 1000.0;          // m per member

        // loads as in the deflection check: applied × dynamic factor, plus self-weight
        var loads = new Dictionary<string, Vec3>();
        void Add(string n, Vec3 v) => loads[n] = loads.TryGetValue(n, out var o) ? o + v : v;
        foreach (var kv in t.Loads) Add(kv.Key, kv.Value * s.DynamicFactor);
        if (s.IncludeSelfWeight)
            foreach (var kv in DesignCheck.SelfWeightLoads(t, fallback, DesignCheck.MassConnections(t, fallback, s)))
                Add(kv.Key, kv.Value * s.SelfWeightFactor);

        var elastic = TrussSolver.SolveStiffness(With(t, loads), ea);
        node ??= t.Loads.Where(kv => kv.Value.Length > 1e-12).OrderByDescending(kv => kv.Value.Length).Select(kv => kv.Key).FirstOrDefault()
                 ?? t.NodeNames.OrderByDescending(n => U(elastic, n).Length).First();
        var ue = U(elastic, node);
        var dir = ue.Length > 1e-15 ? ue * (1.0 / ue.Length) : DesignCheck.Down(t, 1.0);

        // active set per member: +1 slipped open (tension), -1 slipped closed (compression), 0 slack (the bolts float in their
        // holes, no force; a very soft spring keeps the stiffness matrix regular)
        // In a statically determinate truss every member is needed for stability; there 1e-6 counts as zero for the solver, so the
        // factor is raised (up to 1 %) only when the solve finds a mechanism.
        double soft = 1e-6;
        var state = t.Members.ToDictionary(m => m, m => Sgn(elastic.Forces.GetValueOrDefault(m), thresholdKN));
        TrussResult res = elastic;
        var N = new Dictionary<Member, double>(elastic.Forces);
        var gap = t.Members.ToDictionary(m => m, _ => 0.0);
        var seen = new HashSet<string>();
        int it = 0, maxIt = 50 + 10 * t.Members.Count;
        bool settled = false;
        // One state change per step: the member that violates its state most (a slack member whose gap has closed, or an active
        // one whose force has the wrong sign). Changing all of them at once makes the states swing to and fro and can stop on a
        // state that is a mechanism. If the states do not settle, the step with the smallest violation is kept.
        TrussResult? best = null;
        Dictionary<Member, int>? bestState = null;
        double bestViol = double.PositiveInfinity;
        for (; it < maxIt; it++)
        {
            var l2 = new Dictionary<string, Vec3>(loads);
            void Add2(string n, Vec3 v) => l2[n] = l2.TryGetValue(n, out var o) ? o + v : v;
            foreach (var m in t.Members)
            {
                if (state[m] == 0) continue;
                double k = ea(m) / t.Length(m), e = state[m] * slip;
                var u = Unit(t, m);
                Add2(m.A, u * (-k * e));
                Add2(m.B, u * (k * e));
            }
            var tl = With(t, l2);
            while (true)
            {
                try { res = TrussSolver.SolveStiffness(tl, m => state[m] == 0 ? ea(m) * soft : ea(m)); break; }
                catch (InvalidOperationException) when (soft < 1e-2 && state.Values.Any(v => v == 0)) { soft *= 10; }
            }
            Member? flip = null;
            int flipTo = 0;
            double viol = 0;
            foreach (var m in t.Members)
            {
                double k = ea(m) / t.Length(m);
                double dL = Elongation(t, res, m);
                double v;
                int to;
                if (state[m] == 0) { v = Math.Abs(dL) - slip - 1e-12; to = Math.Sign(dL); }
                else
                {
                    double nm = k * (dL - state[m] * slip);
                    v = Math.Sign(nm) == -state[m] && Math.Abs(nm) > thresholdKN ? Math.Abs(nm) / k : 0;
                    to = 0;
                }
                if (v > viol) { viol = v; flip = m; flipTo = to; }
            }
            if (viol < bestViol) { bestViol = viol; best = res; bestState = new Dictionary<Member, int>(state); }
            if (flip is not Member f) { settled = true; break; }
            state[f] = flipTo;
            if (!seen.Add(string.Concat(t.Members.Select(m => state[m] + 1)))) break;   // cycle
        }
        if (!settled && best is not null && bestState is not null) { res = best; state = bestState; }
        foreach (var m in t.Members)
        {
            double k = ea(m) / t.Length(m);
            double dL = Elongation(t, res, m);
            if (state[m] == 0) { N[m] = 0; gap[m] = dL; }                       // all elongation is slip
            else { N[m] = k * (dL - state[m] * slip); gap[m] = state[m] * slip; }
        }

        var result = new SlipDeflectionResult
        {
            Node = node, Direction = dir, ElasticMm = Dot(ue, dir) * 1000, WithSlipMm = Dot(U(res, node), dir) * 1000,
            SlipPerMemberMm = slip * 1000, LimitMm = s.MaxDeflectionMm, Iterations = Math.Min(it + 1, maxIt),
        };
        if (!settled) result.Notes.Add(bestViol > slip
            ? "the slip states did not settle and the truss works as a mechanism in the slip model; the deflection is not reliable"
            : "the slip states did not settle; the result is approximate");
        int slack = state.Values.Count(v => v == 0);
        if (slack > 0) result.Notes.Add($"{slack} member(s) carry no force: their bolts float in the holes");
        if (soft > 1e-6) result.Notes.Add($"slack members kept at {soft * 100:0.#####} % of their stiffness, else the truss is a mechanism in the slip model");
        if (clearance <= 0) result.Notes.Add("hole clearance is 0: no slip");
        if (t.Dim == 3) result.Notes.Add("3D: slip is taken along every member axis only");

        // unit-load breakdown of the slip part: δ_slip = Σ n · e
        var unit = TrussSolver.SolveStiffness(With(t, new Dictionary<string, Vec3> { [node] = dir }), ea);
        foreach (var m in t.Members)
        {
            double n = unit.Forces.GetValueOrDefault(m), e = gap[m];
            result.Members.Add(new SlipMemberPart(m, labels.TryGetValue(m, out var lb) ? lb : m.ToString(), N[m], n, e * 1000, n * e * 1000));
        }
        result.Members.Sort((x, y) => Math.Abs(y.DeltaMm).CompareTo(Math.Abs(x.DeltaMm)));
        return result;
    }

    /// <summary>Change of length of member m [m] from the node displacements.</summary>
    static double Elongation(Truss t, TrussResult r, Member m) => (U(r, m.B) - U(r, m.A)).Dot(Unit(t, m));

    static int Sgn(double v, double thr) => Math.Abs(v) <= thr ? 0 : Math.Sign(v);
    static Vec3 U(TrussResult r, string n) => r.Displacements is not null && r.Displacements.TryGetValue(n, out var u) ? u : Vec3.Zero;
    static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    static Vec3 Unit(Truss t, Member m)
    {
        var v = t.P(m.B) - t.P(m.A);
        if (t.Dim == 2) v = new Vec3(v.X, v.Y, 0);
        return v.Normalized();
    }

    static Truss With(Truss t, IReadOnlyDictionary<string, Vec3> loads)
    {
        var c = t.Clone();
        c.Loads.Clear();
        foreach (var kv in loads) c.AddLoad(kv.Key, kv.Value.X, kv.Value.Y, kv.Value.Z);
        return c;
    }
}
