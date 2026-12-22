using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Load and safety settings for the design verification.</summary>
public class AnalysisSettings
{
    /// <summary>Safety factor on the loads for the strength check (forces x SF must be below the capacity).</summary>
    public double SafetyFactor { get; set; } = 1.5;
    /// <summary>Dynamic load factor on the applied loads (1.0 = static).</summary>
    public double DynamicFactor { get; set; } = 1.0;
    /// <summary>Include the weight of members (and connections) as nodal loads.</summary>
    public bool IncludeSelfWeight { get; set; } = true;
    /// <summary>Factor on the self-weight forces (load combinations: γG = 1.35 or 1.0; the booklet check uses 1.0 with the safety factor on top).</summary>
    public double SelfWeightFactor { get; set; } = 1.0;
    /// <summary>Buckling length factor (1.0 = pinned ends).</summary>
    public double Beta { get; set; } = 1.0;
    /// <summary>Buckling length factors per member from the stability analysis (4.3); members not in it use Beta.</summary>
    public Dictionary<Member, double>? BetaPerMember { get; set; }
    public double BetaFor(Member m) => BetaPerMember is not null && BetaPerMember.TryGetValue(m, out var b) ? b : Beta;
    /// <summary>Allowed deflection at the test load [mm] (project rule: failure above 80 mm).</summary>
    public double MaxDeflectionMm { get; set; } = 80;
    /// <summary>Deflection with bolt slip: also count the elastic flexibility of the bolted member ends (JointStiffness,
    /// EN 1993-1-8 table 6.11). Off by default; the strength checks never use it.</summary>
    public bool JointFlexibility { get; set; }
    /// <summary>Design allowance for imperfect joints [mm]: compression members are checked as if the force enters this far off
    /// the axis (extra bending about the weak axis, as <see cref="StaafToets.Toets"/> extraExc). Default 1 mm (project choice):
    /// the Monte Carlo (RobustSettings.JointEccentricity, 0 to 2 mm) shows that small sheet profiles lose a lot of buckling
    /// capacity this way, and 1 mm lifts its P5 to the required load. 0 = none, as the Python version. Not an EN rule.</summary>
    public double JointEccentricityMm { get; set; } = 1.0;
    /// <summary>The test load hangs this far [mm] beside its drawn place (SkewLoad); 0 = off. Checked and designed for next to the
    /// centred load; the failure load and the deflection stay those of the centred load.</summary>
    public double SkewMm { get; set; }
    /// <summary>The test load pulls this many degrees off the vertical (SkewLoad); 0 = off.</summary>
    public double SkewDegrees { get; set; }
    /// <summary>Check bolts (shear, bearing) at the member ends.</summary>
    public bool CheckConnections { get; set; } = true;
    public ConnectionSettings Connections { get; set; } = new();
    public const double G = 9.81;

    public AnalysisSettings Clone()
    {
        var c = (AnalysisSettings)MemberwiseClone();
        c.Connections = Connections.Clone();
        return c;
    }
}

/// <summary>Verification of one member.</summary>
public record MemberEval(Member Member, string Label, double N, double L, Profiel? Profile, Materiaal? Material, ToetsResultaat? Check,
                         ConnectionCheck? Connection, double UtilMember, double UtilConnection, double Util, string Governing,
                         double Mass, double LoadFactor)
{
    /// <summary>Parts and splice plates when the member is longer than one strip (null = one piece).</summary>
    public SplicePlan? Splice { get; init; }
    public double UtilSplice { get; init; }
    /// <summary>Gusset plate check at the governing member end (null = no gusset plate at either end, or gussets off).</summary>
    public GussetEndCheck? Gusset { get; init; }
    public double UtilGusset { get; init; }
    /// <summary>Why the member cannot be built as drawn (bolt face too narrow, too short for its bolts), or null.</summary>
    public string? Problem { get; init; }
    public bool Buildable => Problem is null;
    public bool HasProfile => Profile is not null;
    public bool SlenderOk => Check?.LamOk ?? true;
    public bool Ok => HasProfile && Util <= 1.0 + 1e-9 && SlenderOk && (Check?.Toegestaan ?? true) && Buildable;
    /// <summary>Compressed member whose own check is governed by buckling (flexural, torsional or local plate buckling: χ &lt; 1),
    /// not by the bolts or a splice.</summary>
    public bool BucklingGoverns => Check is { Trek: false } c && c.Chi < 1.0 - 1e-9 && UtilMember >= Math.Max(UtilConnection, UtilSplice) - 1e-12;
    /// <summary>The member buckles under the design load: buckling governs and the utilisation is over 100 %, or it is too slender.</summary>
    public bool Buckles => HasProfile && Check is { Trek: false } && ((BucklingGoverns && Util > 1.0 + 1e-9) || !SlenderOk);
}

/// <summary>Outcome of the design verification of the whole structure.</summary>
public class DesignResult
{
    /// <summary>Forces, reactions and displacements under the service load (applied x dynamic factor + self-weight).</summary>
    public TrussResult Result { get; init; } = null!;
    public List<MemberEval> Members { get; } = new();
    public double MemberMass { get; set; }
    public double ConnectionMass { get; set; }
    public double TotalMass => MemberMass + ConnectionMass;
    /// <summary>Highest utilisation (with safety factor).</summary>
    public double MaxUtil { get; set; }
    public MemberEval? Critical { get; set; }
    /// <summary>Factor on the applied load at which the first member or connection fails (no safety factor).</summary>
    public double LoadFactor { get; set; } = double.PositiveInfinity;
    public MemberEval? FirstToFail { get; set; }
    public double AppliedLoadKg { get; set; }
    public double FailureLoadKg => double.IsInfinity(LoadFactor) ? double.PositiveInfinity : AppliedLoadKg * LoadFactor;
    /// <summary>Permitted working load [kg] = failure load / safety factor.</summary>
    public double WorkingLoadKg => FailureLoadKg / Math.Max(Settings.SafetyFactor, 1e-9);
    /// <summary>Carried load / own weight: the competition score.</summary>
    public double Efficiency => TotalMass > 0 && !double.IsInfinity(FailureLoadKg) ? FailureLoadKg / TotalMass : 0;
    public double MaxDeflectionMm { get; set; }
    public string? MaxDeflectionNode { get; set; }
    public double LoadPointDeflectionMm { get; set; }
    public string? LoadPointNode { get; set; }
    public AnalysisSettings Settings { get; init; } = new();
    public bool AllProfiles => Members.All(m => m.HasProfile);
    public bool StrengthOk => AllProfiles && Members.All(m => m.Ok);
    public bool DeflectionOk => LoadPointDeflectionMm <= Settings.MaxDeflectionMm;
    public bool Ok => StrengthOk && DeflectionOk;
}

/// <summary>Design verification: linear stiffness analysis with the real axial stiffness EA of every profile,
/// self-weight, a dynamic factor, a safety factor, member checks (yielding, net section, flexural, torsional and
/// flexural-torsional buckling, local plate buckling, joint eccentricity), bolt checks, failure load and deflection.</summary>
public static class DesignCheck
{
    public static Profiel? ProfileOf(Truss t, Member m) => t.Profiles.TryGetValue(m, out var n) ? Profielen.Zoek(n) : null;

    public static Materiaal MaterialOf(Profiel? p, Materiaal fallback) => p is null ? fallback : MateriaalAdvies.MateriaalVan(p, fallback);

    /// <summary>Axial stiffness EA [kN] of a member: from its profile, otherwise the solver default.</summary>
    public static Func<Member, double> EA(Truss t, Materiaal fallback) => m =>
    {
        var p = ProfileOf(t, m);
        return p is null ? TrussSolver.DefaultEA : MaterialOf(p, fallback).E * p.A / 1000.0;
    };

    public static Vec3 Down(Truss t, double kN) => t.Dim == 2 ? new Vec3(0, -kN, 0) : new Vec3(0, 0, -kN);

    /// <summary>Self-weight of the members as nodal loads [kN] (half of each member to each end).</summary>
    public static Dictionary<string, Vec3> SelfWeightLoads(Truss t, Materiaal fallback, double connectionMass = 0)
    {
        var loads = new Dictionary<string, Vec3>();
        void Add(string n, double kN) => loads[n] = (loads.TryGetValue(n, out var v) ? v : Vec3.Zero) + Down(t, kN);
        foreach (var m in t.Members)
        {
            var p = ProfileOf(t, m);
            if (p is null) continue;
            double kg = p.A * 1e-6 * MaterialOf(p, fallback).Rho * t.Length(m);
            Add(m.A, kg * AnalysisSettings.G / 2000.0);
            Add(m.B, kg * AnalysisSettings.G / 2000.0);
        }
        if (connectionMass > 0 && t.NodeCount > 0)
            foreach (var n in t.NodeNames) Add(n, connectionMass / t.NodeCount * AnalysisSettings.G / 1000.0);
        return loads;
    }

    static Truss WithLoads(Truss t, IReadOnlyDictionary<string, Vec3> loads)
    {
        var c = t.Clone();
        c.Loads.Clear();
        foreach (var kv in loads) c.AddLoad(kv.Key, kv.Value.X, kv.Value.Y, kv.Value.Z);
        return c;
    }

    /// <summary>Stiffness method with real EA; a clear message for mechanisms.</summary>
    public static TrussResult Solve(Truss t, Func<Member, double> ea)
    {
        try { return TrussSolver.SolveStiffness(t, ea); }
        catch (InvalidOperationException)
        {
            TrussSolver.SolveEquilibrium(t);           // throws the more informative mechanism message
            throw;
        }
    }

    static TrussResult Combine(Truss t, TrussResult a, double fa, TrussResult? b)
    {
        var r = new TrussResult { Method = a.Method, Determinacy = a.Determinacy, Residual = a.Residual, MillisecondsUsed = a.MillisecondsUsed + (b?.MillisecondsUsed ?? 0) };
        foreach (var kv in a.Forces) r.Forces[kv.Key] = fa * kv.Value + (b is not null && b.Forces.TryGetValue(kv.Key, out var x) ? x : 0);
        var rb = b?.Reactions.ToDictionary(x => x.Label, x => x.Value);
        foreach (var x in a.Reactions) r.Reactions.Add(x with { Value = fa * x.Value + (rb is not null && rb.TryGetValue(x.Label, out var v) ? v : 0) });
        if (a.Displacements is not null)
        {
            r.Displacements = new Dictionary<string, Vec3>();
            foreach (var kv in a.Displacements)
                r.Displacements[kv.Key] = kv.Value * fa + (b?.Displacements is not null && b.Displacements.TryGetValue(kv.Key, out var u) ? u : Vec3.Zero);
        }
        return r;
    }

    public static DesignResult Run(Truss t, Materiaal fallback, AnalysisSettings s, IReadOnlyDictionary<Member, string>? labels = null,
                                   SheetSettings? sheets = null)
    {
        sheets ??= new SheetSettings();
        s = s.For(t);                                  // the bolt count of this design (1 or 2 per member end)
        var ea = EA(t, fallback);
        var applied = Solve(t, ea);
        double connMass = MassConnections(t, fallback, s);
        TrussResult? self = null;
        if (s.IncludeSelfWeight)
        {
            var sl = SelfWeightLoads(t, fallback, connMass);
            if (sl.Count > 0) self = Solve(WithLoads(t, sl), ea);
        }
        double gsw = s.SelfWeightFactor;
        if (self is not null && Math.Abs(gsw - 1.0) > 1e-12) self = Combine(t, self, gsw, null);
        var res = new DesignResult { Result = Combine(t, applied, s.DynamicFactor, self), Settings = s };
        res.ConnectionMass = connMass;
        labels ??= Naming.MemberLabels(t);
        double sf = Math.Max(s.SafetyFactor, 1e-9), dyn = Math.Max(s.DynamicFactor, 1e-9);
        var plateMat = s.CheckConnections && s.Connections.GussetPlates ? GussetCheck.PlateMaterial(t, fallback) : null;
        foreach (var m in t.Members)
        {
            double L = t.Length(m);
            double na = applied.Forces.TryGetValue(m, out var x) ? x : 0;
            double ns = self is not null && self.Forces.TryGetValue(m, out var y) ? y : 0;
            double N = dyn * na + ns;
            string lab = labels.TryGetValue(m, out var lb) ? lb : m.ToString();
            var p = ProfileOf(t, m);
            if (p is null)
            {
                res.Members.Add(new MemberEval(m, lab, N, L, null, null, null, null, 0, 0, 0, "no profile", 0, double.PositiveInfinity));
                continue;
            }
            var mat = MaterialOf(p, fallback);
            var gat = StaafToets.GatStandaard(mat);
            var chk = StaafToets.Toets(p, mat, N * sf, L, s.BetaFor(m), gat, s.Connections.BoltsPerEnd, s.Connections.BoltDiameter, s.JointEccentricityMm, s.Connections.HoleClearance);
            ConnectionCheck? con = s.CheckConnections && p.Project ? Connections.EndCapacity(p, mat, s.Connections) : null;
            double uc = con is null ? 0 : Math.Abs(N) * sf / Math.Max(con.Capacity, 1e-9);
            double um = chk.Util;
            // members longer than one strip: parts joined by bolted splice plates
            var sp = p.Project ? Splice.Plan(p, L * 1000, sheets, s.Connections) : null;
            var spCap = sp is null ? ((double cap, string mode)?)null : Splice.Capacity(sp, p, mat, s.Connections);
            double us = spCap is null ? 0 : Math.Abs(N) * sf / Math.Max(spCap.Value.cap, 1e-9);
            // gusset plate at the member ends (only with gusset plates on); a zero member counts as compression
            var gus = plateMat is null || !p.Project ? null : GussetCheck.ForMember(t, m, p, plateMat, s.Connections, N > 0 ? 1 : -1);
            double ug = gus is null ? 0 : Math.Abs(N) * sf / Math.Max(gus.Capacity, 1e-9);
            double u = Math.Max(Math.Max(um, uc), Math.Max(us, ug));
            string gov = ug > Math.Max(Math.Max(um, uc), us) + 1e-9 ? gus!.Mode
                       : us > Math.Max(um, uc) + 1e-9 ? spCap!.Value.mode : uc > um ? con!.Mode : chk.Maatgevend;
            // failure load factor (no safety factor): capacity in the direction the applied load pushes the member
            double lf = double.PositiveInfinity;
            if (Math.Abs(na) > 1e-12)
            {
                var c1 = StaafToets.Toets(p, mat, Math.Sign(na), L, s.BetaFor(m), gat, s.Connections.BoltsPerEnd, s.Connections.BoltDiameter, s.JointEccentricityMm, s.Connections.HoleClearance);
                double cap = c1.Cap;
                if (con is not null) cap = Math.Min(cap, con.Capacity);
                if (spCap is not null) cap = Math.Min(cap, spCap.Value.cap);
                if (plateMat is not null && p.Project && GussetCheck.ForMember(t, m, p, plateMat, s.Connections, Math.Sign(na)) is { } g1)
                    cap = Math.Min(cap, g1.Capacity);
                lf = Math.Max(0, (cap - Math.Sign(na) * ns) / (Math.Abs(na) * dyn));
            }
            double kg = p.A * 1e-6 * mat.Rho * L + (sp is null ? 0 : Splice.Mass(sp, p, mat, s.Connections));
            res.MemberMass += kg;
            res.Members.Add(new MemberEval(m, lab, N, L, p, mat, chk, con, um, uc, u, gov, kg, lf) { Splice = sp, UtilSplice = us, Gusset = gus, UtilGusset = ug, Problem = Manufacture.Problem(t, m, p, s.Connections)
                ?? (t.Eisen is { MaxStaaf: > 0 } eis && L > eis.MaxStaaf + 1e-9
                    ? $"{L * 1000:0} mm is longer than one strip of {eis.MaxStaaf * 1000:0} mm: add a node (no splices)" : null) });
        }
        foreach (var me in res.Members.Where(e => e.HasProfile))
        {
            if (res.Critical is null || me.Util > res.Critical.Util) res.Critical = me;
            if (me.LoadFactor < res.LoadFactor) { res.LoadFactor = me.LoadFactor; res.FirstToFail = me; }
        }
        res.MaxUtil = res.Critical?.Util ?? 0;
        res.AppliedLoadKg = t.Loads.Values.Sum(v => v.Length) * 1000.0 / AnalysisSettings.G;
        if (res.Result.Displacements is { Count: > 0 } u2)
        {
            var mx = u2.OrderByDescending(kv => kv.Value.Length).First();
            res.MaxDeflectionMm = mx.Value.Length * 1000;
            res.MaxDeflectionNode = mx.Key;
            if (t.Loads.Count > 0)
            {
                var lp = t.Loads.OrderByDescending(kv => kv.Value.Length).First().Key;
                res.LoadPointNode = lp;
                res.LoadPointDeflectionMm = u2.TryGetValue(lp, out var ul) ? ul.Length * 1000 : 0;
            }
        }
        return res;
    }

    /// <summary>Connection mass; gussets in the most used sheet material.</summary>
    public static double MassConnections(Truss t, Materiaal fallback, AnalysisSettings s)
    {
        if (!s.Connections.IncludeMass || t.Members.Count == 0) return 0;
        var mats = t.Members.Select(m => MaterialOf(ProfileOf(t, m), fallback)).GroupBy(x => x.Rho).OrderByDescending(g => g.Count()).First().Key;
        double tp = GussetCheck.Thickness(s.Connections, GussetCheck.PlateMaterial(t, fallback));
        return Connections.Mass(t, s.Connections, mats, tp);
    }
}
