using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Contribution of one load to the deflection (superposition).</summary>
public record DeflectionLoadPart(string Name, string Node, Vec3 Load, double DeltaMm);

/// <summary>Contribution of one member to the deflection (unit-load method): δ_m = N·n·L / (E·A).</summary>
public record DeflectionMemberPart(Member Member, string Label, double N, double n, double L, double EA, double DeltaMm);

public class DeflectionBreakdownResult
{
    public string Node { get; init; } = "";
    /// <summary>Unit vector of the deflection that is broken down (the direction the node moves, or straight down).</summary>
    public Vec3 Direction { get; init; }
    /// <summary>Deflection of the node in that direction [mm] straight from the stiffness method.</summary>
    public double TotalMm { get; init; }
    public double DynamicFactor { get; init; }
    public double SelfWeightFactor { get; init; }
    public List<DeflectionLoadPart> Loads { get; } = new();
    public List<DeflectionMemberPart> Members { get; } = new();
    public double SuperpositionMm => Loads.Sum(x => x.DeltaMm);
    public double UnitLoadMm => Members.Sum(x => x.DeltaMm);
    public double LimitMm { get; init; }
    public bool Ok => Math.Abs(TotalMm) <= LimitMm + 1e-9;
    /// <summary>Members without a profile were calculated with the default EA (results are then only indicative).</summary>
    public int WithoutProfile { get; init; }
}

/// <summary>Deflection of one node broken down two ways, as a hand check of the stiffness method:
/// 1. superposition: the deflection from every load on its own (× dynamic factor) plus self-weight; their sum is the total;
/// 2. unit-load method (virtual work): a unit force at the node in the direction of the deflection gives member forces n;
///    δ = Σ N·n·L / (E·A), so every member's share shows where the deflection comes from (stiffen those members first).</summary>
public static class DeflectionBreakdown
{
    public static DeflectionBreakdownResult Run(Truss t, Materiaal fallback, AnalysisSettings s, string? node = null,
                                                IReadOnlyDictionary<Member, string>? labels = null)
    {
        s = s.For(t);
        labels ??= Naming.MemberLabels(t);
        var ea = DesignCheck.EA(t, fallback);
        var applied = DesignCheck.Solve(t, ea);
        double dyn = s.DynamicFactor, gsw = s.SelfWeightFactor;
        TrussResult? self = null;
        if (s.IncludeSelfWeight)
        {
            var sl = DesignCheck.SelfWeightLoads(t, fallback, DesignCheck.MassConnections(t, fallback, s));
            if (sl.Count > 0) self = DesignCheck.Solve(Met(t, sl), ea);
        }
        Vec3 U(TrussResult? r, string n) => r?.Displacements is not null && r.Displacements.TryGetValue(n, out var u) ? u : Vec3.Zero;
        Vec3 Tot(string n) => U(applied, n) * dyn + U(self, n) * gsw;

        node ??= t.Loads.Where(kv => kv.Value.Length > 1e-12).OrderByDescending(kv => kv.Value.Length).Select(kv => kv.Key).FirstOrDefault()
                 ?? t.NodeNames.OrderByDescending(n => Tot(n).Length).First();
        var ut = Tot(node);
        var d = ut.Length > 1e-15 ? ut * (1.0 / ut.Length) : DesignCheck.Down(t, 1.0);
        var res = new DeflectionBreakdownResult
        {
            Node = node, Direction = d, TotalMm = Dot(ut, d) * 1000, DynamicFactor = dyn, SelfWeightFactor = gsw, LimitMm = s.MaxDeflectionMm,
            WithoutProfile = t.Members.Count(m => DesignCheck.ProfileOf(t, m) is null),
        };

        // 1. superposition: every load on its own
        foreach (var kv in t.Loads.Where(kv => kv.Value.Length > 1e-12).OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var r = DesignCheck.Solve(Met(t, new Dictionary<string, Vec3> { [kv.Key] = kv.Value }), ea);
            res.Loads.Add(new DeflectionLoadPart($"load on {kv.Key}", kv.Key, kv.Value * dyn, Dot(U(r, node), d) * dyn * 1000));
        }
        if (self is not null) res.Loads.Add(new DeflectionLoadPart("self-weight (members and joints)", "", Vec3.Zero, Dot(U(self, node), d) * gsw * 1000));

        // 2. unit-load method: unit force at the node in direction d
        var unit = DesignCheck.Solve(Met(t, new Dictionary<string, Vec3> { [node] = d }), ea);
        foreach (var m in t.Members)
        {
            double N = (applied.Forces.TryGetValue(m, out var a) ? a : 0) * dyn + (self is not null && self.Forces.TryGetValue(m, out var b) ? b : 0) * gsw;
            double n = unit.Forces.TryGetValue(m, out var c) ? c : 0;
            double L = t.Length(m), EA = ea(m);
            res.Members.Add(new DeflectionMemberPart(m, labels.TryGetValue(m, out var lb) ? lb : m.ToString(), N, n, L, EA, N * n * L / EA * 1000));
        }
        res.Members.Sort((x, y) => Math.Abs(y.DeltaMm).CompareTo(Math.Abs(x.DeltaMm)));
        return res;
    }

    static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    static Truss Met(Truss t, IReadOnlyDictionary<string, Vec3> loads)
    {
        var c = t.Clone();
        c.Loads.Clear();
        foreach (var kv in loads) c.AddLoad(kv.Key, kv.Value.X, kv.Value.Y, kv.Value.Z);
        return c;
    }
}
