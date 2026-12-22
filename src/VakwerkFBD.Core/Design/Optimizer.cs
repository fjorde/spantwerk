using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Settings for the lightest-design optimizer.</summary>
public class OptimizerSettings
{
    public bool UseSteel { get; set; } = true;
    public bool UseAluminium { get; set; } = true;
    /// <summary>Allowed shapes: strip, hoek (L), U, koker (box), 2L, 2U.</summary>
    public HashSet<string> Shapes { get; set; } = new() { "strip", "hoek", "U", "koker", "2L", "2U" };
    /// <summary>Default thickness for profiles you assign by hand [mm].</summary>
    public double Thickness { get; set; } = 1.5;
    /// <summary>Thicknesses the steel sheet can be ordered in (booklet: DC01 1 or 1.5 mm). The whole steel sheet has one thickness,
    /// so the optimizer tries each and keeps the lightest valid combination.</summary>
    public double[] SteelThicknesses { get; set; } = { 1.0, 1.5 };
    /// <summary>Thicknesses of the aluminium sheet (booklet: 1050A 1, 1.5 or 2 mm).</summary>
    public double[] AluThicknesses { get; set; } = { 1.0, 1.5, 2.0 };
    public double MinSize { get; set; } = 10;
    public double MaxSize { get; set; } = 60;
    public double Step { get; set; } = 5;
    /// <summary>Up to this size [mm] the sizes go in steps of 1 mm (a 12 x 12 angle already takes an M4 bolt; 15 x 15 is 25 % heavier).</summary>
    public double FineUpTo { get; set; } = 20;
    /// <summary>Try the design with 1 bolt per member end first (a true hinge); keep it when every joint is strong enough.</summary>
    public bool SingleBoltIfPossible { get; set; } = true;
    /// <summary>Maximum utilisation (with safety factor) a member may have.</summary>
    public double MaxUtil { get; set; } = 1.0;
    /// <summary>Keep the design within the available sheets (moves members to the other material if a sheet is full).</summary>
    public bool RespectSheets { get; set; } = true;
    public int Iterations { get; set; } = 6;
    /// <summary>Most members the sheet repair may move to the other metal (0 = no limit).</summary>
    public int MaxSheetMoves { get; set; }
    /// <summary>Most different profiles in one design (0 = no limit): fewer sizes to cut, fold and keep apart in the workshop.</summary>
    public int MaxProfileTypes { get; set; } = 4;
    public SheetSettings Sheets { get; set; } = new();
    /// <summary>Members that share one profile (CASTA: "optimise per component"): none, mirror images, per role
    /// (top chord, bottom chord, diagonals, verticals, legs ...) or all members the same.</summary>
    public MemberGroups Groups { get; set; } = MemberGroups.None;
    /// <summary>Optimize only these members (one component of the truss, CASTA: "optimise per component"); every other member keeps
    /// its profile, even when it does not pass yet. Null = all members. A member without a profile is always optimized.</summary>
    public IReadOnlyCollection<Member>? OnlyMembers { get; set; }
    /// <summary>Choose the profiles on the estimated cost (material, cut, folds, holes) with these prices; null = on mass.</summary>
    public CostSettings? Costs { get; set; }
    /// <summary>The design must contain both steel and aluminium members (also switched on by the project: KUBO).</summary>
    public bool RequireBothMetals { get; set; }
    /// <summary>Fewest members of each metal when both metals are required.</summary>
    public int MinMembersPerMetal { get; set; } = 2;
    /// <summary>When both metals are required: smallest share of the total member length in each metal (0.3 = 30 %).</summary>
    public double MinMetalShare { get; set; } = 0.3;

    public OptimizerSettings Clone()
    {
        var c = (OptimizerSettings)MemberwiseClone();
        c.Shapes = new HashSet<string>(Shapes);
        c.Sheets = Sheets.Clone();
        c.Costs = Costs?.Clone();
        c.SteelThicknesses = (double[])SteelThicknesses.Clone();
        c.AluThicknesses = (double[])AluThicknesses.Clone();
        return c;
    }
}

public record Candidate(Profiel Profile, Materiaal Material, double MassPerM);

/// <summary>Which members share one profile in the optimizer.</summary>
public enum MemberGroups { None, Mirror, Role, All }

/// <summary>A member that was given the other metal by the optimizer.</summary>
public sealed record MetalMove(string Label, bool ToAlu, bool ForSheets);

public class OptimizerResult
{
    internal void Warn(string s) { Log.Add(s); Warnings.Add(s); }

    /// <summary>Writes the moves as one log line per kind (instead of a line per member).</summary>
    internal void LogMoves()
    {
        foreach (var g in Moves.GroupBy(x => (x.ToAlu, x.ForSheets)))
            Log.Add($"{g.Count()} member(s) moved to {(g.Key.ToAlu ? "aluminium" : "steel")} " +
                    (g.Key.ForSheets ? "to fit the sheets" : "because the project must use both metals") + ": " + string.Join(", ", g.Select(x => x.Label)) + ".");
    }

    public Truss Model { get; init; } = null!;
    /// <summary>Estimated cost [€], when the profiles were chosen on cost (<see cref="OptimizerSettings.Costs"/>).</summary>
    public double? Cost { get; set; }
    public DesignResult? Design { get; set; }
    public NestingResult? Nesting { get; set; }
    public List<string> Log { get; } = new();
    /// <summary>The problems among the log lines (also in <see cref="Log"/>): shown as warnings.</summary>
    public List<string> Warnings { get; } = new();
    /// <summary>Members the optimizer gave the other metal: to fit the sheets, or because the project needs both metals.</summary>
    public List<MetalMove> Moves { get; } = new();
    /// <summary>1 or 2 bolts per member end compared: chosen number and the mass of both designs [kg] (null = not compared).</summary>
    public (int Chosen, int More, double MassOne, double MassMore)? BoltChoice { get; set; }
    /// <summary>Number of sheet-thickness combinations compared.</summary>
    public int ThicknessCombos { get; set; }
    public List<Member> NoSolution { get; } = new();
    /// <summary>Chosen sheet thicknesses [mm] (0 = metal not used).</summary>
    public double SteelThickness { get; set; }
    public double AluThickness { get; set; }
    /// <summary>The design had to fit on the available sheets (optimizer setting).</summary>
    public bool SheetsRequired { get; set; }
    public bool FitsSheets => Nesting?.Fits ?? true;
    /// <summary>The design had to use both steel and aluminium (project requirement, e.g. KUBO).</summary>
    public bool BothMetalsRequired { get; set; }
    public bool UsesSteel => Design?.Members.Any(m => m.Material is { IsAlu: false }) == true;
    public bool UsesAluminium => Design?.Members.Any(m => m.Material is { IsAlu: true }) == true;
    /// <summary>Required smallest share of the member length per metal (with BothMetalsRequired).</summary>
    public double MinMetalShare { get; set; }
    /// <summary>Share of the total member length in steel (0..1).</summary>
    public double SteelShare
    {
        get
        {
            if (Design is null) return 0;
            double s = Design.Members.Where(m => m.Material is { IsAlu: false }).Sum(m => m.L), tot = Design.Members.Where(m => m.Material is not null).Sum(m => m.L);
            return tot > 0 ? s / tot : 0;
        }
    }
    public bool MetalsOk => !BothMetalsRequired || (UsesSteel && UsesAluminium && Math.Min(SteelShare, 1 - SteelShare) >= MinMetalShare - 0.02);
    /// <summary>All load combinations (only when the model has load cases): strength per combination and deflection.</summary>
    public EnvelopeResult? Envelope { get; set; }
    public bool CombinationsOk => Envelope?.Ok ?? true;
    /// <summary>Highest member use with the load beside its place or pulling askew (<see cref="SkewLoad"/>); null when switched off.</summary>
    public double? SkewUtil { get; set; }
    public bool SkewOk => !(SkewUtil > 1.0 + 1e-6);
    public bool Valid => Design is not null && NoSolution.Count == 0 && Design.StrengthOk && SkewOk && (!SheetsRequired || FitsSheets) && MetalsOk && CombinationsOk;
    public int Iterations { get; set; }
    public int Candidates { get; set; }
}

/// <summary>Finds the lightest manufacturable profile for every member: it compares steel and aluminium and all
/// shapes (flat strip, L, U, box, 2L, 2U) and sizes, re-analyses with the new stiffness and self-weight until the
/// choice is stable, and then makes the design fit on the available sheets.</summary>
public static class Optimizer
{
    public static Materiaal Steel => Materialen.Get(Materialen.StaalProject);
    public static Materiaal Aluminium => Materialen.Get(Materialen.AluProject);

    static IEnumerable<double> Range(double a, double b, double st)
    {
        for (double x = a; x <= b + 1e-9; x += st) yield return Math.Round(x, 3);
    }

    /// <summary>Candidates with one thickness per metal (0 = that metal is not used). Without arguments: the first allowed thickness.</summary>
    public static List<Candidate> Candidates(OptimizerSettings o, double? steelT = null, double? aluT = null)
    {
        var mats = new List<(Materiaal mat, double t)>();
        double ts = steelT ?? (o.SteelThicknesses.Length > 0 ? o.SteelThicknesses[0] : o.Thickness);
        double ta = aluT ?? (o.AluThicknesses.Length > 0 ? o.AluThicknesses[0] : o.Thickness);
        if (o.UseSteel && ts > 0) mats.Add((Steel, ts));
        if (o.UseAluminium && ta > 0) mats.Add((Aluminium, ta));
        var uit = new List<Candidate>();
        foreach (var (mat, t) in mats)
        {
            double st = Math.Max(o.Step, 1), van = Math.Max(o.MinSize, 4 * t);
            // heights: 1 mm steps up to FineUpTo, then the normal step; widths of U / box / 2U: the normal steps only (keeps the list short)
            var grof = Range(van, o.MaxSize, st).ToList();
            var sizes = Range(van, Math.Min(o.FineUpTo, o.MaxSize), 1).Concat(grof).Distinct().OrderBy(x => x).ToList();
            var (_, sheetW, _) = o.Sheets.For(mat.IsAlu);
            var ps = new List<Profiel>();
            foreach (var h in sizes)
            {
                if (o.Shapes.Contains("strip")) ps.Add(Profielen.Maak("strip", h, h, t, mat));
                if (o.Shapes.Contains("hoek")) ps.Add(Profielen.Maak("hoek", h, h, t, mat));
                if (o.Shapes.Contains("2L") && h <= 45) ps.Add(Profielen.Maak("2L", h, h, t, mat));
                foreach (var b in grof.Append(h).Distinct().Where(b => b <= h))
                {
                    if (o.Shapes.Contains("koker") && h > 2 * t + 2 && b > 2 * t + 2) ps.Add(Profielen.Maak("koker", h, b, t, mat));
                    if (o.Shapes.Contains("U") && b <= 35) ps.Add(Profielen.Maak("U", h, b, t, mat));
                    if (o.Shapes.Contains("2U") && b <= 30 && h <= 50) ps.Add(Profielen.Maak("2U", h, b, t, mat));
                }
            }
            foreach (var p in ps.Where(p => p.Strook <= sheetW + 1e-9).GroupBy(p => p.Naam).Select(g => g.First()))
                uit.Add(new Candidate(p, mat, p.A * 1e-6 * mat.Rho));
        }
        return uit.OrderBy(c => c.MassPerM).ThenBy(c => c.Profile.Naam, StringComparer.Ordinal).ToList();
    }

    /// <summary>True if candidate c can carry N [kN] over length L [m] with the safety factor.</summary>
    public static bool Fits(Candidate c, double N, double L, AnalysisSettings a, double maxUtil, SheetSettings? sheets = null)
    {
        if (!Manufacture.FaceOk(c.Profile, a.Connections)) return false;          // the bolts must fit in the flat face
        if (sheets is not null && c.Profile.Project && Splice.Plan(c.Profile, L * 1000, sheets, a.Connections) is SplicePlan sp
            && Math.Abs(N) * a.SafetyFactor > maxUtil * Splice.Capacity(sp, c.Profile, c.Material, a.Connections).cap) return false;
        var gat = StaafToets.GatStandaard(c.Material);
        var chk = StaafToets.Toets(c.Profile, c.Material, N * a.SafetyFactor, L, a.Beta, gat, a.Connections.BoltsPerEnd, a.Connections.BoltDiameter, a.JointEccentricityMm, a.Connections.HoleClearance);
        if (!(chk.Util <= maxUtil && chk.LamOk && chk.Toegestaan)) return false;
        if (!a.CheckConnections) return true;
        var con = Connections.EndCapacity(c.Profile, c.Material, a.Connections);
        return Math.Abs(N) * a.SafetyFactor <= maxUtil * con.Capacity;
    }

    /// <summary>Member forces of one loading: applied loads × dynamic factor + self-weight × its factor (no safety factor).</summary>
    static Dictionary<Member, double> Forces(Truss t, Materiaal fallback, AnalysisSettings a)
    {
        var ea = DesignCheck.EA(t, fallback);
        var applied = DesignCheck.Solve(t, ea);
        var N = applied.Forces.ToDictionary(kv => kv.Key, kv => kv.Value * a.DynamicFactor);
        if (a.IncludeSelfWeight)
        {
            var sl = DesignCheck.SelfWeightLoads(t, fallback, DesignCheck.MassConnections(t, fallback, a));
            if (sl.Count > 0)
            {
                var c = t.Clone();
                c.Loads.Clear();
                foreach (var kv in sl) c.AddLoad(kv.Key, kv.Value.X, kv.Value.Y, kv.Value.Z);
                foreach (var kv in TrussSolver.SolveStiffness(c, ea).Forces)
                    N[kv.Key] = (N.TryGetValue(kv.Key, out var v) ? v : 0) + a.SelfWeightFactor * kv.Value;
            }
        }
        return N;
    }

    /// <summary>Design forces of every member: the largest tension and the largest compression over the booklet test
    /// (× safety factor) and every strength combination of the model's load cases.</summary>
    sealed class Krachten
    {
        public readonly Dictionary<Member, (double t, double c)> D = new();
        public AnalysisSettings A1 = null!;                       // the settings with safety factor 1 (forces are design values)
        /// <summary>The bolted model (2D, no gusset plates): every member end hangs on the one bolt of its node, so the member must
        /// also carry its force in bearing on one bolt (the same check as the node bolts in CheckReport / NodeBoltCheck).</summary>
        public ConnectionSettings? NodeBolt;
        /// <summary>With gusset plates: the plate material, so the plate at each member end is checked as in DesignCheck
        /// (bearing, Whitmore yield, net section, tear-out, buckling of the free strip); a wider member gives a wider plate strip.</summary>
        public Materiaal? Plate;
        public Truss T = null!;

        public void Voeg(Member m, double nEd)
        {
            var (t, c) = D.TryGetValue(m, out var x) ? x : (0.0, 0.0);
            D[m] = (Math.Max(t, nEd), Math.Min(c, nEd));
        }

        /// <summary>The candidate carries both the governing tension and the governing compression of the member.</summary>
        public bool Fits(Candidate c, Member m, double L, double maxUtil, SheetSettings? sheets)
        {
            var (nt, nc) = D.TryGetValue(m, out var x) ? x : (0.0, 0.0);
            bool trek = nt > 1e-12, druk = nc < -1e-12;
            if (trek && !Optimizer.Fits(c, nt, L, A1, maxUtil, sheets)) return false;
            if (druk && !Optimizer.Fits(c, nc, L, A1, maxUtil, sheets)) return false;
            if (Plate is not null && c.Profile.Project)
            {
                if (trek && GussetCheck.ForMember(T, m, c.Profile, Plate, A1.Connections, 1) is { } gt && nt > maxUtil * gt.Capacity) return false;
                if (druk && GussetCheck.ForMember(T, m, c.Profile, Plate, A1.Connections, -1) is { } gc && -nc > maxUtil * gc.Capacity) return false;
            }
            if (NodeBolt is not null && (trek || druk) && c.Profile.Vorm is "hoek" or "strip"
                && Math.Max(nt, -nc) > maxUtil * Connections.EndCapacity(c.Profile, c.Material, NodeBolt).Bearing) return false;
            return trek || druk || Optimizer.Fits(c, 0, L, A1, maxUtil, sheets);
        }
    }

    static Krachten DesignForces(Truss t, Materiaal fallback, AnalysisSettings a)
    {
        var k = new Krachten { A1 = a.Clone(), T = t };
        k.A1.SafetyFactor = 1.0;
        if (a.CheckConnections && a.Connections.GussetPlates) k.Plate = GussetCheck.PlateMaterial(t, fallback);
        if (t.Dim == 2 && !a.Connections.GussetPlates && a.CheckConnections)
        {
            k.NodeBolt = a.Connections.Clone();
            k.NodeBolt.BoltsPerEnd = 1;
        }
        var midden = Forces(t, fallback, a);
        foreach (var kv in midden) k.Voeg(kv.Key, kv.Value * a.SafetyFactor);
        // the load beside its place or pulling askew: one solve per pair of opposite positions (superposition, SkewLoad.Positions)
        var standen = SkewLoad.Positions(t, a);
        for (int i = 0; i < standen.Count; i += 2)
            foreach (var kv in Forces(standen[i].Model, fallback, a))
            {
                k.Voeg(kv.Key, kv.Value * a.SafetyFactor);
                k.Voeg(kv.Key, (2 * midden[kv.Key] - kv.Value) * a.SafetyFactor);
            }
        if (LoadSet.Of(t) is { HasCases: true } set)
            foreach (var c in set.Combinations(t, a.SafetyFactor, fallback, a).Where(c => c.Uls && !c.Booklet))
                foreach (var kv in Forces(LoadSet.Loaded(t, c), fallback, LoadSet.SettingsFor(a, c))) k.Voeg(kv.Key, kv.Value);
        return k;
    }

    /// <summary>Shapes that can be bolted flat onto each other: with the members bolted directly together (no gusset plates) a 2L, 2U,
    /// U or box cannot be joined at a node (BoltedAssembly), so only angles and strips are left.</summary>
    public static readonly string[] FlatBolted = { "strip", "hoek" };

    /// <summary>The settings with only the shapes that can be built with the joints of <paramref name="a"/>: without gusset plates
    /// the allowed shapes are narrowed to angles and strips (unchanged when none of those is allowed, or with gusset plates).</summary>
    public static OptimizerSettings ForJoints(OptimizerSettings o, AnalysisSettings a)
    {
        if (a.Connections.GussetPlates) return o;
        var s = o.Shapes.Where(v => FlatBolted.Contains(v)).ToHashSet();
        if (s.Count == 0 || s.SetEquals(o.Shapes)) return o;
        var c = o.Clone();
        c.Shapes = s;
        return c;
    }

    /// <summary>Candidate lists for every combination of steel and aluminium sheet thickness.</summary>
    public static List<(double steel, double alu, List<Candidate> cands)> ThicknessCombos(OptimizerSettings o)
    {
        var st = o.UseSteel && o.SteelThicknesses.Length > 0 ? o.SteelThicknesses : new[] { 0.0 };
        var al = o.UseAluminium && o.AluThicknesses.Length > 0 ? o.AluThicknesses : new[] { 0.0 };
        var uit = new List<(double, double, List<Candidate>)>();
        foreach (var s in st)
            foreach (var a in al)
            {
                var c = Candidates(o, s, a);
                if (c.Count > 0) uit.Add((s, a, c));
            }
        return uit;
    }

    /// <summary>Lightest design: one thickness per sheet (steel and aluminium), every combination is tried
    /// and the lightest valid one is kept. Pass <paramref name="candidates"/> to use one fixed list instead.</summary>
    public static OptimizerResult Run(Truss t, Materiaal fallback, AnalysisSettings a, OptimizerSettings o,
                                      CancellationToken ct = default, IProgress<string>? progress = null, List<Candidate>? candidates = null,
                                      List<(double steel, double alu, List<Candidate> cands)>? combos = null)
    {
        // members bolted directly onto each other: only angles and strips (a 2L or U cannot be joined at a node without a gusset plate)
        if (candidates is null && ForJoints(o, a) is var oj && !ReferenceEquals(oj, o))
        {
            var cj = combos?.Select(k => (k.steel, k.alu, k.cands.Where(c => oj.Shapes.Contains(c.Profile.Vorm)).ToList())).Where(k => k.Item3.Count > 0).ToList();
            var rj = Run(t, fallback, a, oj, ct, progress, null, cj);
            rj.Log.Insert(0, "Only angles and strips: the members are bolted directly onto each other (no gusset plates), so " +
                             string.Join(", ", o.Shapes.Except(oj.Shapes).Select(v => v == "koker" ? "box" : v)) + " cannot be joined at the nodes.");
            return rj;
        }
        // 1 or 2 bolts per member end: 1 bolt saves the bolts (a quarter of the mass of a light truss), but an angle on one bolt is
        // loaded more off-centre and can need a bigger profile - so both are optimized and the lighter valid design is kept
        // (not when only some members are optimized: the bolts of the others stay as they are)
        if (o.SingleBoltIfPossible && Locked(t, o).Count == 0 && t.BoltsPerEnd() is null && a.Connections.BoltsPerEnd > 1)
        {
            var t1 = t.Clone();
            t1.SetBoltsPerEnd(1);
            var t2 = t.Clone();
            t2.SetBoltsPerEnd(a.Connections.BoltsPerEnd);
            var r1 = Run(t1, fallback, a, o, ct, progress, candidates, combos);
            var r2 = Run(t2, fallback, a, o, ct, progress, candidates, combos);
            var lichtst = Better(r1, r2) ? r1 : r2;
            lichtst.BoltChoice = (lichtst.Model.BoltsPerEnd() ?? (lichtst == r1 ? 1 : a.Connections.BoltsPerEnd), a.Connections.BoltsPerEnd,
                                  r1.Design?.TotalMass ?? 0, r2.Design?.TotalMass ?? 0);
            lichtst.Log.Insert(0, $"{lichtst.Model.BoltsPerEnd()} bolt(s) per member end: lighter than {(lichtst == r1 ? a.Connections.BoltsPerEnd : 1)} " +
                                $"({(r1.Design?.TotalMass ?? 0) * 1000:0} g with 1 bolt, {(r2.Design?.TotalMass ?? 0) * 1000:0} g with {a.Connections.BoltsPerEnd}).");
            return lichtst;
        }
        a = a.For(t);
        if (candidates is not null) return RunFixed(t, fallback, a, o, ct, progress, candidates);
        combos ??= ThicknessCombos(o);
        // the members that keep their profile fix the sheet thickness of their metal
        foreach (var p in Locked(t, o).Select(m => DesignCheck.ProfileOf(t, m)!).Where(p => p.Project).DistinctBy(p => (p.T, DesignCheck.MaterialOf(p, fallback).IsAlu)))
        {
            bool alu = DesignCheck.MaterialOf(p, fallback).IsAlu;
            var zelfde = combos.Where(k => Math.Abs((alu ? k.alu : k.steel) - p.T) < 1e-9).ToList();
            if (zelfde.Count > 0) combos = zelfde;
        }
        if (combos.Count == 0) return RunFixed(t, fallback, a, o, ct, progress, new List<Candidate>());
        OptimizerResult? beste = null;
        foreach (var (ts, ta, c) in combos)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report($"sheets steel {ts:0.#} mm / aluminium {ta:0.#} mm");
            var r = RunFixed(t, fallback, a, o, ct, null, c);
            r.SteelThickness = r.Design?.Members.Any(m => m.Material is { IsAlu: false }) == true ? ts : 0;
            r.AluThickness = r.Design?.Members.Any(m => m.Material is { IsAlu: true }) == true ? ta : 0;
            if (beste is null || Better(r, beste)) beste = r;
        }
        var b = beste!;
        b.ThicknessCombos = combos.Count;
        b.Log.Insert(0, "Sheets: " + (b.SteelThickness > 0 ? $"steel {b.SteelThickness:0.#} mm" : "no steel") + ", " +
                        (b.AluThickness > 0 ? $"aluminium {b.AluThickness:0.#} mm" : "no aluminium") + $" (best of {combos.Count} thickness combinations).");
        return b;
    }

    /// <summary>At most o.MaxProfileTypes different profiles: the profile used over the shortest total length is dropped and its
    /// members get the lightest remaining profile that still carries them (same rules as before), until the limit is reached.</summary>
    static void BeperkProfielen(Truss work, Materiaal fallback, AnalysisSettings a, OptimizerSettings o, List<Candidate> cands,
                                Dictionary<Member, bool> forced, OptimizerResult res, Dictionary<Member, List<Member>> groep, HashSet<Member> vast)
    {
        var perNaam = cands.GroupBy(c => c.Profile.Naam).ToDictionary(g => g.Key, g => g.First());
        for (int ronde = 0; ronde < 30; ronde++)
        {
            var soorten = work.Profiles.Values.Distinct().Where(perNaam.ContainsKey).ToList();
            if (soorten.Count <= o.MaxProfileTypes) return;
            var N = DesignForces(work, fallback, a);
            bool gelukt = false;
            foreach (var weg in soorten.OrderBy(n => work.Members.Where(m => work.Profiles.TryGetValue(m, out var x) && x == n).Sum(m => work.Length(m))))
            {
                if (vast.Any(m => work.Profiles.TryGetValue(m, out var x) && x == weg)) continue;      // a member that keeps its profile uses it
                double lg = work.Members.Where(m => work.Profiles.TryGetValue(m, out var x) && x == weg).Average(m => work.Length(m));
                var blijft = soorten.Where(n => n != weg).Select(n => perNaam[n]).OrderBy(c => PerM(c, lg, o)).ToList();
                var nieuw = new Dictionary<Member, string>();
                bool kan = true;
                // per group (members of one group share the profile, so they move together)
                foreach (var g in work.Members.Where(m => work.Profiles.TryGetValue(m, out var x) && x == weg).Select(m => groep[m]).Distinct())
                {
                    var c = blijft.FirstOrDefault(c => g.All(m => (!forced.TryGetValue(m, out var al) || c.Material.IsAlu == al) && N.Fits(c, m, work.Length(m), o.MaxUtil, o.Sheets)));
                    if (c is null) { kan = false; break; }
                    foreach (var m in g) nieuw[m] = c.Profile.Naam;
                }
                if (!kan) continue;
                foreach (var kv in nieuw) work.Profiles[kv.Key] = kv.Value;
                gelukt = true;
                break;
            }
            if (!gelukt) { res.Warn($"Could not bring the design back to {o.MaxProfileTypes} different profiles."); return; }
        }
    }

    /// <summary>The groups the optimizer works with: members that keep their profile are taken out of their group.</summary>
    static Dictionary<Member, List<Member>> Groups(Truss t, OptimizerSettings o, HashSet<Member> vast)
    {
        var g = GroupMap(t, o.Groups);
        if (vast.Count == 0) return g;
        var vrij = g.Values.Distinct().ToDictionary(l => l, l => l.Where(m => !vast.Contains(m)).ToList());
        return g.ToDictionary(kv => kv.Key, kv => vast.Contains(kv.Key) ? new List<Member> { kv.Key } : vrij[kv.Value]);
    }

    /// <summary>The group of every member (the member itself included): mirror images about the middle of the truss (x), the
    /// members with the same role, or all members. Without groups every member is its own group.</summary>
    public static Dictionary<Member, List<Member>> GroupMap(Truss t, MemberGroups g)
    {
        var uit = new Dictionary<Member, List<Member>>();
        switch (g)
        {
            case MemberGroups.All:
            {
                var alle = t.Members.ToList();
                foreach (var m in alle) uit[m] = alle;
                break;
            }
            case MemberGroups.Role:
            {
                var rollen = Naming.Roles(t);
                foreach (var grp in t.Members.GroupBy(m => rollen.TryGetValue(m, out var r) && r != "" ? r : "#" + m))
                {
                    var l = grp.ToList();
                    foreach (var m in l) uit[m] = l;
                }
                break;
            }
            case MemberGroups.Mirror:
            {
                var pts = t.NodeNames.ToDictionary(n => n, n => t.P(n));
                double xc = (pts.Values.Min(p => p.X) + pts.Values.Max(p => p.X)) / 2;
                string? Spiegel(string n)
                {
                    var p = pts[n];
                    var q = new Vec3(2 * xc - p.X, p.Y, p.Z);
                    return pts.FirstOrDefault(kv => (kv.Value - q).Length < 1e-6).Key;
                }
                foreach (var m in t.Members)
                {
                    if (uit.ContainsKey(m)) continue;
                    var a = Spiegel(m.A); var b = Spiegel(m.B);
                    Member? w = a is null || b is null ? null : t.Members.Where(x => x.Has(a) && x.Has(b) && x.Other(a) == b).Select(x => (Member?)x).FirstOrDefault();
                    var l = w is null || w.Value == m ? new List<Member> { m } : new List<Member> { m, w.Value };
                    foreach (var x in l) uit[x] = l;
                }
                break;
            }
            default:
                foreach (var m in t.Members) uit[m] = new List<Member> { m };
                break;
        }
        return uit;
    }

    /// <summary>Total member length [m] per metal (false = steel, true = aluminium).</summary>
    static (double staal, double alu) LengthPerMetal(Truss work, Materiaal fallback)
    {
        double s = 0, al = 0;
        foreach (var m in work.Members)
        {
            var p = DesignCheck.ProfileOf(work, m);
            if (p is null) continue;
            if (DesignCheck.MaterialOf(p, fallback).IsAlu) al += work.Length(m); else s += work.Length(m);
        }
        return (s, al);
    }

    /// <summary>Both metals required (KUBO): each metal must get at least o.MinMetalShare of the total member length (and at least
    /// o.MinMembersPerMetal members). Members are switched to the short metal where that costs the least extra mass per metre;
    /// members with the same cost (mirror images) are switched together so the truss stays symmetric.</summary>
    static void BeideMetalen(Truss work, Materiaal fallback, AnalysisSettings a, OptimizerSettings o, List<Candidate> cands,
                             Dictionary<Member, bool> forced, IReadOnlyDictionary<Member, string> labels, OptimizerResult res, Action<int> iterate, HashSet<Member> vast)
    {
        for (int ronde = 0; ronde < 4; ronde++)
        {
            var (ls, la) = LengthPerMetal(work, fallback);
            double totaal = ls + la;
            if (totaal <= 0) return;
            int nAlu = work.Members.Count(m => DesignCheck.ProfileOf(work, m) is Profiel p && DesignCheck.MaterialOf(p, fallback).IsAlu);
            int nStaal = work.Members.Count - nAlu;
            bool doelAlu = la < ls;                               // the metal that has too little
            double nodigL = Math.Clamp(o.MinMetalShare, 0, 0.5) * totaal - (doelAlu ? la : ls);
            int nodigN = Math.Max(1, o.MinMembersPerMetal) - (doelAlu ? nAlu : nStaal);
            if (nodigL <= 1e-6 && nodigN <= 0) return;
            var N = DesignForces(work, fallback, a);
            var opties = new List<(Member m, double kost, double L)>();
            foreach (var m in work.Members)
            {
                var p = DesignCheck.ProfileOf(work, m);
                if (p is null || vast.Contains(m) || forced.ContainsKey(m) || DesignCheck.MaterialOf(p, fallback).IsAlu == doelAlu) continue;
                double L = work.Length(m);
                var alt = Ranked(cands, L, o).FirstOrDefault(c => c.Material.IsAlu == doelAlu && N.Fits(c, m, L, o.MaxUtil, o.Sheets));
                if (alt is null) continue;
                opties.Add((m, PerM(alt, L, o) - PerM(p, DesignCheck.MaterialOf(p, fallback), L, o), L));   // extra kg (or €) per metre
            }
            if (opties.Count == 0) return;
            var volgorde = opties.OrderBy(x => Math.Round(x.kost, 6)).ThenBy(x => labels.TryGetValue(x.m, out var l) ? l : "", StringComparer.Ordinal).ToList();
            var gekozen = new List<(Member m, double kost, double L)>();
            double erbij = 0;
            foreach (var x in volgorde)
            {
                bool genoeg = erbij >= nodigL - 1e-6 && gekozen.Count >= nodigN;
                // stop once enough, but finish the group with the same cost and length (mirror images)
                if (genoeg && !(gekozen.Count > 0 && Math.Abs(x.kost - gekozen[^1].kost) < 1e-6 && Math.Abs(x.L - gekozen[^1].L) < 1e-6)) break;
                gekozen.Add(x);
                erbij += x.L;
            }
            foreach (var (m, _, _) in gekozen)
            {
                forced[m] = doelAlu;
                res.Moves.Add(new MetalMove(labels.TryGetValue(m, out var l) ? l : m.ToString(), doelAlu, false));
            }
            iterate(2);
        }
    }

    /// <summary>The members that keep their profile (OptimizerSettings.OnlyMembers).</summary>
    static HashSet<Member> Locked(Truss t, OptimizerSettings o) => o.OnlyMembers is null ? new()
        : t.Members.Where(m => !o.OnlyMembers.Contains(m) && DesignCheck.ProfileOf(t, m) is not null).ToHashSet();

    /// <summary>What a profile counts for per metre at member length L [m]: its mass, or with prices its cost (sheet, one cut and the
    /// folds of every piece, and the holes of both ends; the bolts are the same for every profile).</summary>
    static double PerM(Profiel p, Materiaal mat, double L, OptimizerSettings o)
    {
        double massa = p.A * 1e-6 * mat.Rho;
        if (o.Costs is not { } k) return massa;
        int vouwen = p.Vorm switch { "hoek" => 1, "2L" => 2, "U" => 2, "2U" => 4, "koker" => 4, _ => 0 };
        return massa * (mat.IsAlu ? k.AluPerKg : k.SteelPerKg) + (p.Pieces * (k.PerCut + 2 * k.PerHole) + vouwen * k.PerFold) / Math.Max(L, 1e-3);
    }

    static double PerM(Candidate c, double L, OptimizerSettings o) => o.Costs is null ? c.MassPerM : PerM(c.Profile, c.Material, L, o);

    /// <summary>The candidates, best first: lightest (their own order), or cheapest for a member of length L.</summary>
    static IEnumerable<Candidate> Ranked(List<Candidate> cands, double L, OptimizerSettings o) =>
        o.Costs is null ? cands : cands.OrderBy(c => PerM(c, L, o)).ThenBy(c => c.MassPerM);

    static bool Better(OptimizerResult r, OptimizerResult than)
    {
        if (r.Valid != than.Valid) return r.Valid;
        if (r.NoSolution.Count != than.NoSolution.Count) return r.NoSolution.Count < than.NoSolution.Count;
        if (r.Cost is double kr && than.Cost is double kt && Math.Abs(kr - kt) > 1e-9) return kr < kt;
        return (r.Design?.TotalMass ?? double.MaxValue) < (than.Design?.TotalMass ?? double.MaxValue);
    }

    static OptimizerResult RunFixed(Truss t, Materiaal fallback, AnalysisSettings a, OptimizerSettings o,
                                    CancellationToken ct, IProgress<string>? progress, List<Candidate> candidates)
    {
        var work = t.Clone();
        var res = new OptimizerResult { Model = work };
        var cands = candidates ?? Candidates(o);
        res.Candidates = cands.Count;
        if (cands.Count == 0) { res.Warn("No candidate profiles: allow at least one material and one shape."); return res; }
        var labels = Naming.MemberLabels(work);
        var forced = new Dictionary<Member, bool>();          // member -> must be aluminium (true) / steel (false)
        var vast = Locked(work, o);
        var groep = Groups(work, o, vast);
        // the order of the candidates per member length (only differs per length when the profiles are chosen on cost)
        var orde = new Dictionary<double, List<Candidate>>();
        List<Candidate> Orde(double L)
        {
            if (o.Costs is null) return cands;
            double k = Math.Round(L, 3);
            return orde.TryGetValue(k, out var l) ? l : orde[k] = Ranked(cands, k, o).ToList();
        }

        void Iterate(int max)
        {
            for (int it = 1; it <= max; it++)
            {
                ct.ThrowIfCancellationRequested();
                // a group has one metal: a member moved to the other metal takes its group along
                foreach (var kv in forced.ToList())
                    foreach (var g in groep[kv.Key]) forced.TryAdd(g, kv.Value);
                var N = DesignForces(work, fallback, a);
                int changed = 0;
                res.NoSolution.Clear();
                if (o.Groups != MemberGroups.None)
                {
                    foreach (var g in work.Members.Where(m => !vast.Contains(m)).Select(m => groep[m]).Distinct())
                    {
                        bool? alu = g.Select(m => forced.TryGetValue(m, out var al) ? al : (bool?)null).FirstOrDefault(x => x is not null);
                        var best = Orde(g.Average(m => work.Length(m))).FirstOrDefault(c => (alu is null || c.Material.IsAlu == alu) && g.All(m => N.Fits(c, m, work.Length(m), o.MaxUtil, o.Sheets)));
                        if (best is null)
                        {
                            res.NoSolution.AddRange(g);
                            best = cands.Where(c => alu is null || c.Material.IsAlu == alu).OrderByDescending(c => c.Profile.Imin).First();
                        }
                        foreach (var m in g)
                            if (!work.Profiles.TryGetValue(m, out var oud) || oud != best.Profile.Naam) { work.Profiles[m] = best.Profile.Naam; changed++; }
                    }
                    res.Iterations++;
                    progress?.Report($"Iteration {res.Iterations}: {changed} member(s) changed");
                    if (changed == 0) break;
                    continue;
                }
                foreach (var m in work.Members)
                {
                    if (vast.Contains(m)) continue;
                    double L = work.Length(m);
                    Candidate? best = null;
                    foreach (var c in Orde(L))
                    {
                        if (forced.TryGetValue(m, out var alu) && c.Material.IsAlu != alu) continue;
                        if (N.Fits(c, m, L, o.MaxUtil, o.Sheets)) { best = c; break; }
                    }
                    if (best is null)
                    {
                        res.NoSolution.Add(m);
                        best = cands.Where(c => !forced.TryGetValue(m, out var al) || c.Material.IsAlu == al).OrderByDescending(c => c.Profile.Imin).First();
                    }
                    if (!work.Profiles.TryGetValue(m, out var oud) || oud != best.Profile.Naam) { work.Profiles[m] = best.Profile.Naam; changed++; }
                }
                res.Iterations++;
                progress?.Report($"Iteration {res.Iterations}: {changed} member(s) changed");
                if (changed == 0) break;
            }
        }

        Iterate(o.Iterations);
        if (o.RespectSheets && o.UseSteel && o.UseAluminium)
        {
            int maxMoves = o.MaxSheetMoves > 0 ? Math.Min(o.MaxSheetMoves, work.Members.Count) : work.Members.Count;
            int verplaatst = 0;
            // a few rounds; each round moves as many members as needed to free the overflow area, then re-analyses once
            for (int ronde = 0; ronde < 6 && verplaatst < maxMoves; ronde++)
            {
                var stukken = Nesting.Pieces(work, fallback, labels, o.Sheets, a.Connections);
                var nest = Nesting.Nest(stukken, o.Sheets);
                var vol = new[] { false, true }.Where(alu => nest.Sheets.Any(s => s.Alu == alu && s.Extra)).ToList();
                if (vol.Count == 0) break;
                if (vol.Count == 2) { res.Warn("Both sheets are full: the design cannot be fitted by changing metals."); break; }
                bool alu0 = vol[0];
                double Capaciteit(bool alu) { var (L, W, n) = o.Sheets.For(alu); return L * W * n; }
                double Nodig(bool alu) => stukken.Where(x => x.Alu == alu).Sum(x => (x.Width + o.Sheets.Kerf) * (x.Length + o.Sheets.Kerf));
                // the total cannot fit on all sheets together: moving members does not help
                if (Nodig(false) + Nodig(true) > 0.92 * (Capaciteit(false) + Capaciteit(true))) { res.Warn("The strips and gusset plates need more area than the sheets have."); break; }
                double teVeel = Nodig(alu0) - 0.85 * Capaciteit(alu0);       // packing is never perfect
                var N = DesignForces(work, fallback, a);
                var opties = new List<(Member m, double kost, double vrij)>();
                foreach (var m in work.Members)
                {
                    var p = DesignCheck.ProfileOf(work, m);
                    if (p is null || DesignCheck.MaterialOf(p, fallback).IsAlu != alu0 || vast.Contains(m) || forced.ContainsKey(m)) continue;
                    double L = work.Length(m);
                    var alt = Orde(L).FirstOrDefault(c => c.Material.IsAlu != alu0 && N.Fits(c, m, L, o.MaxUtil, o.Sheets));
                    if (alt is null) continue;
                    double vrij = p.Strook * p.Pieces * L * 1000;              // sheet area freed [mm2]
                    double extra = (PerM(alt, L, o) - PerM(p, DesignCheck.MaterialOf(p, fallback), L, o)) * L;
                    opties.Add((m, extra / Math.Max(vrij, 1e-9), vrij));
                }
                if (opties.Count == 0) { res.Warn($"The {(alu0 ? "aluminium" : "steel")} sheet is full and no member can move to the other material."); break; }
                double vrijGemaakt = 0;
                foreach (var (m, _, vrij) in opties.OrderBy(x => x.kost))
                {
                    forced[m] = !alu0;
                    verplaatst++;
                    vrijGemaakt += vrij;
                    res.Moves.Add(new MetalMove(labels[m], !alu0, true));
                    if (vrijGemaakt >= teVeel || verplaatst >= maxMoves) break;
                }
                Iterate(2);
            }
        }
        bool beide = o.RequireBothMetals || t.Eisen?.BothMetals == true;
        if (beide && o.UseSteel && o.UseAluminium) BeideMetalen(work, fallback, a, o, cands, forced, labels, res, Iterate, vast);
        if (o.MaxProfileTypes > 0) BeperkProfielen(work, fallback, a, o, cands, forced, res, groep, vast);
        if (o.Groups != MemberGroups.None)
            res.Log.Add($"Member groups ({o.Groups}): {work.Members.Select(m => groep[m]).Distinct().Count()} group(s) with one profile each.");
        res.LogMoves();
        res.Design = DesignCheck.Run(work, fallback, a, labels, o.Sheets);
        if (vast.Count > 0)
        {
            res.Log.Add($"{work.Members.Count - vast.Count} member(s) optimized; the other {vast.Count} keep their profile.");
            var zwak = res.Design.Members.Where(m => vast.Contains(m.Member) && !m.Ok).Select(m => m.Label).ToList();
            if (zwak.Count > 0) res.Warn($"Not optimized and not strong enough yet: {string.Join(", ", zwak)}.");
        }
        if (o.Costs is { } prijzen) res.Cost = CostEstimate.Run(work, fallback, a, prijzen, o.Sheets).Total;
        res.SkewUtil = SkewLoad.MaxUtil(work, fallback, a, o.Sheets, labels);
        if (!res.SkewOk) res.Warn($"With the load beside its place or pulling askew a member is used {res.SkewUtil * 100:0} %.");
        if (LoadSet.Of(work) is { HasCases: true } set)
        {
            res.Envelope = LoadCombinations.Run(work, fallback, a, set, labels, o.Sheets);
            if (!res.Envelope.StrengthOk) res.Warn($"Not every load combination is carried: {res.Envelope.Critical?.Label} at {res.Envelope.Critical?.Util * 100:0} % in {res.Envelope.Critical?.Combination}.");
            if (!res.Envelope.DeflectionOk) res.Warn($"Deflection {res.Envelope.MaxDeflectionMm:0.0} mm in {res.Envelope.DeflectionCombination} (limit {res.Envelope.DeflectionLimitMm:0} mm).");
        }
        res.Nesting = Nesting.Nest(Nesting.Pieces(work, fallback, labels, o.Sheets, a.Connections), o.Sheets);
        res.SheetsRequired = o.RespectSheets;
        res.BothMetalsRequired = beide;
        res.MinMetalShare = Math.Clamp(o.MinMetalShare, 0, 0.5);
        if (beide && !res.MetalsOk)
            res.Warn(!o.UseSteel || !o.UseAluminium ? "This project must use both steel and aluminium: allow both metals."
                                                       : "This project must use both steel and aluminium, but no member could be given the other metal.");
        if (o.RespectSheets && !res.FitsSheets) res.Warn("The design does not fit on the available sheets (all cut pieces).");
        if (res.NoSolution.Count > 0)
            res.Warn($"{res.NoSolution.Count} member(s) have no profile that is strong enough: " + string.Join(", ", res.NoSolution.Select(m => labels[m])));
        if (res.NoSolution.Count > 0 && DesignForces(work, fallback, a) is { Plate: { } plaat } kp)
        {
            // which of them only fail on the gusset plate: a bigger profile does not help there
            kp.Plate = null;
            var zwak = res.NoSolution.Where(m => cands.Any(c => kp.Fits(c, m, work.Length(m), o.MaxUtil, o.Sheets))).Select(m => labels[m]).ToList();
            if (zwak.Count > 0)
                res.Warn($"{string.Join(", ", zwak)}: the gusset plate ({GussetCheck.Thickness(a.Connections, plaat):0.#} mm {plaat.Naam}) is too weak at these member ends. " +
                         "Use a thicker plate, more bolts per member end, or a layout with smaller forces in these members.");
        }
        if (res.NoSolution.Count > 0 && DesignForces(work, fallback, a) is { NodeBolt: { } nb } kn)
        {
            // which of them only fail on the bolt (bearing on the one node bolt, or on the bolts of the member end): those need
            // gusset plates, a bigger bolt or smaller forces, not a bigger profile
            kn.NodeBolt = null;
            kn.Plate = null;
            kn.A1 = kn.A1.Clone();
            kn.A1.CheckConnections = false;
            var bout = res.NoSolution.Where(m => cands.Any(c => kn.Fits(c, m, work.Length(m), o.MaxUtil, o.Sheets))).Select(m => labels[m]).ToList();
            if (bout.Count > 0)
                res.Warn($"{string.Join(", ", bout)}: no angle or strip can carry the force in bearing on the one M{nb.BoltDiameter} node bolt. " +
                         "Use gusset plates at these nodes (Loads & safety > Joints), a bigger bolt, or a layout with smaller forces in these members.");
        }
        return res;
    }

    /// <summary>Optimize and, when the truss as a whole does not pass the bending and stability check, make it stiffer and then as
    /// light as possible again (<see cref="Stabilize"/> with trimming). The stability is left out for models with more than
    /// <paramref name="maxMembers"/> members (null then).</summary>
    public static (OptimizerResult result, StabilityResult? stability, int changes) RunStable(Truss t, Materiaal fallback, AnalysisSettings a, OptimizerSettings o,
        Solver.JointType joints, int maxMembers = 400, CancellationToken ct = default, IProgress<string>? progress = null)
    {
        var r = Run(t, fallback, a, o, ct, progress);
        if (r.Design is null || r.Model.Members.Count > maxMembers) return (r, null, 0);
        progress?.Report("stability of the whole truss");
        try { return Stabilize(r, fallback, a, o, joints, ct: ct, trimRuns: 12); }
        catch (InvalidOperationException ex) { r.Warn("Stability: " + ex.Message); return (r, null, 0); }
    }

    /// <summary>Makes an optimized design pass the bending and stability check (frame analysis with the given joints, buckling
    /// modes, second order): each round the members that fail, and when the structure sways (αcr,global &lt; 3) the members that
    /// take part most in the lowest global buckling mode, get a stiffer profile of the same metal (I_min at least 25 % more,
    /// no smaller area). Members of one group change together, and members that keep their profile (OnlyMembers) are left alone.
    /// Stops when the check passes or after <paramref name="rounds"/> rounds. With <paramref name="trimRuns"/> &gt; 0 the design is
    /// made lighter again afterwards: the stiffer profiles are tried one by one as light as the check still allows, with at most that
    /// many stability analyses. Returns the new result (strength, sheets and metals re-checked), the last stability result and the
    /// number of members with another profile.</summary>
    public static (OptimizerResult result, StabilityResult stability, int changes) Stabilize(OptimizerResult r, Materiaal fallback, AnalysisSettings a,
        OptimizerSettings o, Solver.JointType joints, int rounds = 8, CancellationToken ct = default, int trimRuns = 0)
    {
        o = ForJoints(o, a);
        var work = r.Model.Clone();
        var alle = StabilityCheck.RunAll(work, fallback, a, joints);      // every load combination, worst first
        var st = alle[0];
        if (st.Ok) return (r, st, 0);
        var st0 = st;
        // the metal that the design does not use yet counts with its first thickness: only for a member without a stiff enough
        // profile in its own metal
        var cands = Candidates(o, r.SteelThickness > 0 ? r.SteelThickness : null, r.AluThickness > 0 ? r.AluThickness : null);
        // every combination counts, but in between only the ones that fail or come close are analysed again
        var let = alle.Where(s => !s.Ok || s.MaxUtil > 0.85).Select(s => s.Combination).ToHashSet();
        int aantal = alle.Count;
        List<StabilityResult> Rest(Truss t) => let.Count >= aantal ? new() : StabilityCheck.RunAll(t, fallback, a, joints, only: n => !let.Contains(n));
        bool PlaatEnMetaal(Truss t)
        {
            var proef = new OptimizerResult
            {
                Model = t, Design = DesignCheck.Run(t, fallback, a, null, o.Sheets), BothMetalsRequired = r.BothMetalsRequired, MinMetalShare = r.MinMetalShare,
                Nesting = r.SheetsRequired ? Nesting.Nest(Nesting.Pieces(t, fallback, Naming.MemberLabels(t), o.Sheets, a.For(t).Connections), o.Sheets) : null,
            };
            return (proef.FitsSheets || !r.FitsSheets) && (proef.MetalsOk || !r.MetalsOk);
        }
        var anderMetaal = new List<Member>();
        var aa = a.For(work);
        var vast = Locked(work, o);
        var groep = Groups(work, o, vast);
        int changes = 0, zonder = 0;
        double beste = st.Stable ? st.MaxUtil : double.PositiveInfinity;
        for (int ronde = 0; ronde < rounds && !st.Ok; ronde++)
        {
            // hopeless: two rounds in a row without at least 5 % less utilisation (or still buckling under the design load)
            double u = st.Stable ? st.MaxUtil : double.PositiveInfinity;
            if (ronde > 0)
            {
                if (u < 0.95 * beste) zonder = 0; else if (++zonder >= 2) break;
            }
            beste = Math.Min(beste, u);
            ct.ThrowIfCancellationRequested();
            var zwak = new HashSet<Member>();
            foreach (var s in alle.Where(s => !s.Ok))               // the weak members of every combination that fails
            {
                foreach (var x in s.Members.Where(x => x.HasProfile && x.Util > 0.97)) zwak.Add(x.Member);
                if ((!s.Stable || s.AlphaCrGlobal < 3) && s.Buckling.FirstGlobal is { } g && g.Participation.Count > 0)
                {
                    double pmax = g.Participation.Values.Max();
                    foreach (var kv in g.Participation.Where(kv => kv.Value >= 0.25 * pmax)) zwak.Add(kv.Key);
                }
                if (!s.Stable && s.Buckling.FirstGlobal is null && s.Buckling.Modes.FirstOrDefault()?.Main is Member mm) zwak.Add(mm);
            }
            int nu = 0;
            var N = DesignForces(work, fallback, aa);              // the stiffer profile must still pass every strength check
            foreach (var gr in zwak.Where(m => !vast.Contains(m)).Select(m => groep[m]).Distinct())
            {
                if (!work.Profiles.TryGetValue(gr[0], out var naam) || DesignCheck.ProfileOf(work, gr[0]) is not Profiel p) continue;
                var mat = DesignCheck.MaterialOf(p, fallback);
                bool alu = mat.IsAlu;
                Candidate? Stijver(bool metaal) => Ranked(cands, work.Length(gr[0]), o).FirstOrDefault(c => c.Material.IsAlu == metaal
                                                  && c.Material.E * c.Profile.Imin >= 1.25 * mat.E * p.Imin && c.Material.E * c.Profile.A >= mat.E * p.A * (1 - 1e-9)
                                                  && Manufacture.FaceOk(c.Profile, aa.Connections) && gr.All(m => N.Fits(c, m, work.Length(m), o.MaxUtil, o.Sheets)));
                var c = Stijver(alu);
                bool wissel = c is null;
                if (wissel) c = Stijver(!alu);
                if (c is null || c.Profile.Naam == naam) continue;
                foreach (var m in gr) work.Profiles[m] = c.Profile.Naam;
                if (wissel && !PlaatEnMetaal(work))
                {
                    foreach (var m in gr) work.Profiles[m] = naam;
                    continue;
                }
                if (wissel) anderMetaal.AddRange(gr);
                nu += gr.Count;
            }
            if (nu == 0) break;
            changes += nu;
            alle = StabilityCheck.RunAll(work, fallback, a, joints, only: let.Contains);
            if (alle.Count == 0 || alle[0].Ok)
            {
                var rest = Rest(work);
                foreach (var s in rest.Where(s => !s.Ok || s.MaxUtil > 0.85)) let.Add(s.Combination);
                alle = alle.Concat(rest).OrderBy(s => s, StabilityCheck.WorstFirst).ToList();
            }
            st = alle[0];
        }
        // the changes made it worse (the forces moved to other members): keep the design as it was
        if (!st.Ok && changes > 0 && st0.Stable && (!st.Stable || st.MaxUtil >= st0.MaxUtil))
        {
            r.Log.Add($"Stability: stiffer profiles did not help (max {st.MaxUtil * 100:0} % against {st0.MaxUtil * 100:0} %); the design is kept as it was.");
            return (r, st0, 0);
        }
        if (st.Ok && changes > 0 && trimRuns > 0)
        {
            var (voor, stVoor) = (new Dictionary<Member, string>(work.Profiles), st);
            st = Trim(work, r.Model, fallback, a, aa, o, joints, cands, groep, st, trimRuns, ct, let.Contains);
            if (!ReferenceEquals(st, stVoor))
            {
                var rest = Rest(work);
                if (rest.Any(s => !s.Ok))
                {
                    // a combination that was not watched fails now: back to the design before trimming
                    foreach (var kv in voor) work.Profiles[kv.Key] = kv.Value;
                    st = stVoor;
                }
                else st = rest.Append(st).OrderBy(s => s, StabilityCheck.WorstFirst).First();      // the worst of all combinations
            }
        }
        if (changes > 0) changes = work.Members.Count(m => work.Profiles.TryGetValue(m, out var x) && (!r.Model.Profiles.TryGetValue(m, out var y) || x != y));
        var labels = Naming.MemberLabels(work);
        // thickness of the sheet of a metal (0 = not used), also when a member got the other metal
        double Dikte(bool alu, double oud) => work.Members.Select(m => DesignCheck.ProfileOf(work, m)).FirstOrDefault(p => p is { Project: true } && DesignCheck.MaterialOf(p, fallback).IsAlu == alu) is Profiel p
            ? (oud > 0 ? oud : p.T) : 0;
        var res = new OptimizerResult
        {
            Model = work, SteelThickness = Dikte(false, r.SteelThickness), AluThickness = Dikte(true, r.AluThickness), SheetsRequired = r.SheetsRequired,
            BothMetalsRequired = r.BothMetalsRequired, MinMetalShare = r.MinMetalShare, Iterations = r.Iterations, Candidates = r.Candidates,
            BoltChoice = r.BoltChoice, ThicknessCombos = r.ThicknessCombos,
        };
        res.Log.AddRange(r.Log);
        res.Warnings.AddRange(r.Warnings);
        res.Moves.AddRange(r.Moves);
        res.NoSolution.AddRange(r.NoSolution);
        res.Design = DesignCheck.Run(work, fallback, aa, labels, o.Sheets);
        res.SkewUtil = SkewLoad.MaxUtil(work, fallback, aa, o.Sheets, labels);
        if (o.Costs is { } prijzen) res.Cost = CostEstimate.Run(work, fallback, aa, prijzen, o.Sheets).Total;
        if (LoadSet.Of(work) is { HasCases: true } set) res.Envelope = LoadCombinations.Run(work, fallback, aa, set, labels, o.Sheets);
        res.Nesting = Nesting.Nest(Nesting.Pieces(work, fallback, labels, o.Sheets, aa.Connections), o.Sheets);
        int soorten = work.Profiles.Values.Distinct().Count();
        if (changes > 0 && o.MaxProfileTypes > 0 && soorten > o.MaxProfileTypes) res.Log.Add($"Stability needs {soorten} different profiles (setting: {o.MaxProfileTypes}).");
        res.Log.Add(st.Ok ? $"Stability: {changes} profile change(s) to pass bending and stability ({joints} joints, αcr {st.AlphaCr:0.0})."
                          : $"Stability: not passed after {changes} profile change(s) (max {st.MaxUtil * 100:0} %, αcr {st.AlphaCr:0.0}).");
        var gewisseld = anderMetaal.Distinct().Where(m => DesignCheck.ProfileOf(work, m) is Profiel x && DesignCheck.ProfileOf(r.Model, m) is Profiel y
                                                          && DesignCheck.MaterialOf(x, fallback).IsAlu != DesignCheck.MaterialOf(y, fallback).IsAlu).Select(m => labels[m]).ToList();
        if (gewisseld.Count > 0) res.Log.Add($"Other metal for stability: {string.Join(", ", gewisseld)}.");
        if (st.Combination != "") res.Log.Add($"Stability checked for every load combination; worst: {st.Combination}.");
        return (res, st, changes);
    }

    /// <summary>Takes the extra mass of the stiffening rounds out again where it is not needed: per group that got another profile
    /// (most extra mass first) the lightest profile between the first design and the present one with which the strength and the
    /// stability check still pass, found by halving the list. Changes <paramref name="work"/>; returns its stability result.</summary>
    static StabilityResult Trim(Truss work, Truss eerst, Materiaal fallback, AnalysisSettings a, AnalysisSettings aa, OptimizerSettings o, Solver.JointType joints,
                                List<Candidate> cands, Dictionary<Member, List<Member>> groep, StabilityResult st, int runs, CancellationToken ct, Func<string, bool> only)
    {
        double M(Truss t, Member m) => DesignCheck.ProfileOf(t, m) is Profiel p ? PerM(p, DesignCheck.MaterialOf(p, fallback), t.Length(m), o) * t.Length(m) : 0;
        var volgorde = work.Members.Where(m => work.Profiles[m] != eerst.Profiles.GetValueOrDefault(m)).Select(m => groep[m]).Distinct()
                           .OrderByDescending(g => g.Sum(m => M(work, m) - M(eerst, m))).ToList();
        bool Past(Krachten k, Member m) => DesignCheck.ProfileOf(work, m) is not Profiel q
                                           || k.Fits(new Candidate(q, DesignCheck.MaterialOf(q, fallback), 0), m, work.Length(m), 1.0, o.Sheets);
        var n0 = DesignForces(work, fallback, aa);
        var moet = work.Members.Where(m => Past(n0, m)).ToList();      // not the members that already failed (kept profile, no solution)
        foreach (var g in volgorde)
        {
            string nu = work.Profiles[g[0]];
            var p = DesignCheck.ProfileOf(work, g[0])!;
            bool alu = DesignCheck.MaterialOf(p, fallback).IsAlu;
            double L = g.Average(m => work.Length(m)), hoog = PerM(p, DesignCheck.MaterialOf(p, fallback), L, o), laag = g.Average(m => M(eerst, m)) / L;
            var N = DesignForces(work, fallback, aa);
            var opties = Ranked(cands, L, o).Where(c => c.Material.IsAlu == alu && PerM(c, L, o) >= laag - 1e-9 && PerM(c, L, o) < hoog - 1e-9
                                                        && g.All(m => N.Fits(c, m, work.Length(m), o.MaxUtil, o.Sheets))).ToList();
            int lo = 0, hi = opties.Count;                          // hi = the present profile
            while (lo < hi && runs > 0)
            {
                ct.ThrowIfCancellationRequested();
                int mid = (lo + hi) / 2;
                foreach (var m in g) work.Profiles[m] = opties[mid].Profile.Naam;
                runs--;
                StabilityResult? s = null;
                try { s = StabilityCheck.RunAll(work, fallback, a, joints, only: only).FirstOrDefault(); } catch (InvalidOperationException) { }
                // the forces shift a little with the stiffness: every other member must stay strong enough too
                if (s is { Ok: true })
                {
                    var n2 = DesignForces(work, fallback, aa);
                    if (!moet.All(m => Past(n2, m))) s = null;
                }
                if (s is { Ok: true }) { hi = mid; nu = opties[mid].Profile.Naam; st = s; }
                else lo = mid + 1;
            }
            foreach (var m in g) work.Profiles[m] = nu;
            if (runs <= 0) break;
        }
        return st;
    }

    /// <summary>Layout search for a project ("simulations"): tries the parameter space of the project family (span, heights,
    /// number of panels, legs), optimizes the profiles of every layout on all processor cores and returns the lightest
    /// valid designs first.</summary>
    public static List<OptimizerResult> SearchLayouts(Requirements e, Materiaal fallback, AnalysisSettings a, OptimizerSettings o,
                                                      int thoroughness = 1, int keep = 10, CancellationToken ct = default, IProgress<string>? progress = null)
    {
        var quick = ForJoints(o, a).Clone();
        quick.Iterations = 4;
        quick.RespectSheets = false;
        var combos = ThicknessCombos(quick);
        var layouts = new List<(string naam, Truss t)>();
        foreach (var f in Templates.ProjectFamilies(e, thoroughness))
            foreach (var p in Templates.Combinations(f.Space))
            {
                Truss t;
                try { t = f.Build(p); } catch (InvalidOperationException) { continue; }
                t.Eisen = e.Clone();
                if (!e.GeometryOk(t)) continue;
                t.Title = $"{f.Name}: " + string.Join(", ", p.Select(kv => $"{kv.Key} {kv.Value:0.###}"));
                layouts.Add((f.Name, t));
            }
        var uit = new System.Collections.Concurrent.ConcurrentBag<OptimizerResult>();
        int klaar = 0;
        var po = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Environment.ProcessorCount };
        Parallel.ForEach(layouts, po, l =>
        {
            try
            {
                var r = Run(l.t, fallback, a, quick, ct, null, null, combos);
                if (r.Design is not null && r.NoSolution.Count == 0 && r.Design.StrengthOk) uit.Add(r);
            }
            catch (InvalidOperationException) { }
            int k = Interlocked.Increment(ref klaar);
            if (k % 8 == 0 || k == layouts.Count)
                progress?.Report($"{k} / {layouts.Count} layouts analysed on {po.MaxDegreeOfParallelism} cores, {uit.Count} valid");
        });
        return uit.OrderBy(x => x.Design!.TotalMass).Take(keep).ToList();
    }
}