using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;

namespace VakwerkFBD.Core.Design;

/// <summary>Hand check of one member force with the method of sections (Ritter): a cut through three members separates the truss in
/// two parts; for the part <see cref="Side"/> the moment about the Ritter point (where the lines of the two other cut members cross)
/// gives the member force directly: N = −M_ext / arm. When the two other members are parallel there is no Ritter point and the
/// force balance across them is used instead (<see cref="Point"/> null).</summary>
/// <param name="Cut">The three cut members; the first is <see cref="Member"/>.</param>
/// <param name="Side">Nodes of the part that is looked at (the smaller one).</param>
/// <param name="Point">Ritter point [m], or null for parallel members.</param>
/// <param name="Arm">Lever arm of the member force about the Ritter point [m] (signed), or the projection for parallel members.</param>
/// <param name="MomentExt">Moment of the loads and support reactions on the part about the Ritter point [kNm], or their force across.</param>
/// <param name="N">Member force from the section [kN, tension positive].</param>
/// <param name="SolverN">Member force from the solver [kN].</param>
public sealed record RitterCut(Member Member, IReadOnlyList<Member> Cut, IReadOnlyList<string> Side, Vec3? Point, double Arm,
                               double MomentExt, double N, double SolverN)
{
    public double Difference => Math.Abs(N - SolverN);
    /// <summary>"Ritter point", "parallel members" or "two-member cut" (equilibrium of the forces on the part, as the method of joints).</summary>
    public string Method { get; init; } = "Ritter point";
}

/// <summary>Statics check of a 2D truss with the method of sections. For every member a cut through it and two other members is
/// searched that splits the truss in two parts (connected, each with at least one node); the cut with the largest lever arm is used,
/// and the smaller part is the free body. Without a three-member cut a two-member cut is tried (a node with two members, as the method
/// of joints). Members that no such cut separates (some K and subdivided trusses) get no check.</summary>
public static class Ritter
{
    public static RitterCut? Cut(Truss t, TrussResult r, Member m)
    {
        if (t.Dim != 2 || !t.Members.Contains(m)) return null;
        var others = t.Members.Where(x => x != m).ToList();
        RitterCut? best = null;
        for (int i = 0; i < others.Count; i++)
            for (int j = i + 1; j < others.Count; j++)
            {
                var cut = new[] { m, others[i], others[j] };
                var side = Split(t, cut);
                if (side is null) continue;
                var c = Solve(t, r, cut, side);
                if (c is null) continue;
                if (best is null || Math.Abs(c.Arm) > Math.Abs(best.Arm) + 1e-12) best = c;
            }
        if (best is not null) return best;
        // no three-member cut: a cut through two members (e.g. around a support node with two members), solved with the forces
        foreach (var o in others)
        {
            var cut = new[] { m, o };
            var side = Split(t, cut);
            if (side is null) continue;
            var c = Solve2(t, r, cut, side);
            if (c is not null && (best is null || Math.Abs(c.Arm) > Math.Abs(best.Arm))) best = c;
        }
        return best;
    }

    /// <summary>Every member that has a three-member cut.</summary>
    public static List<RitterCut> CheckAll(Truss t, TrussResult r) =>
        t.Members.Select(m => Cut(t, r, m)).Where(c => c is not null).Select(c => c!).ToList();

    /// <summary>The smaller part when removing <paramref name="cut"/> splits the truss in exactly two parts with every cut member
    /// running from one part to the other; null otherwise.</summary>
    static HashSet<string>? Split(Truss t, Member[] cut)
    {
        var rest = t.Members.Where(x => !cut.Contains(x)).ToList();
        var nodes = t.Members.SelectMany(x => new[] { x.A, x.B }).Distinct().ToList();
        if (nodes.Count < 2) return null;
        var adj = nodes.ToDictionary(n => n, _ => new List<string>());
        foreach (var x in rest) { adj[x.A].Add(x.B); adj[x.B].Add(x.A); }
        var part = new HashSet<string> { nodes[0] };
        var queue = new Queue<string>(part);
        while (queue.Count > 0)
            foreach (var nb in adj[queue.Dequeue()])
                if (part.Add(nb)) queue.Enqueue(nb);
        if (part.Count == nodes.Count) return null;
        var other = nodes.Where(n => !part.Contains(n)).ToHashSet();
        // the other part must be connected too
        var p2 = new HashSet<string> { other.First() };
        queue = new Queue<string>(p2);
        while (queue.Count > 0)
            foreach (var nb in adj[queue.Dequeue()])
                if (p2.Add(nb)) queue.Enqueue(nb);
        if (p2.Count != other.Count) return null;
        if (!cut.All(x => part.Contains(x.A) != part.Contains(x.B))) return null;
        return part.Count <= other.Count ? part : other;
    }

    static double Cross(Vec3 a, Vec3 b) => a.X * b.Y - a.Y * b.X;

    static List<(Vec3 at, Vec3 f)> External(Truss t, TrussResult r, HashSet<string> side)
    {
        var ext = new List<(Vec3 at, Vec3 f)>();
        foreach (var kv in t.Loads) if (side.Contains(kv.Key)) ext.Add((t.P(kv.Key), kv.Value));
        foreach (var rc in r.Reactions) if (side.Contains(rc.Node)) ext.Add((t.P(rc.Node), rc.Direction * rc.Value));
        return ext;
    }

    static (Vec3 at, Vec3 e) Direction(Truss t, HashSet<string> side, Member x)
    {
        string near = side.Contains(x.A) ? x.A : x.B, far = x.Other(near);
        var v = t.P(far) - t.P(near);
        v = new Vec3(v.X, v.Y, 0);
        return (t.P(near), v * (1 / v.Length));
    }

    /// <summary>Two cut members: N_m e_m + N_o e_o + F = 0; the cross product with e_o gives N_m = cross(e_o, F) / cross(e_m, e_o).</summary>
    static RitterCut? Solve2(Truss t, TrussResult r, Member[] cut, HashSet<string> side)
    {
        var F = External(t, r, side).Aggregate(Vec3.Zero, (acc, x) => acc + x.f);
        var (_, em) = Direction(t, side, cut[0]);
        var (_, eo) = Direction(t, side, cut[1]);
        double den = Cross(em, eo);
        if (Math.Abs(den) < 1e-9) return null;
        double N = Cross(eo, F) / den;                      // from N em + No eo = -F, crossed with eo
        double solverN = r.Forces.TryGetValue(cut[0], out var sn) ? sn : 0;
        return new RitterCut(cut[0], cut, side.OrderBy(x => x, StringComparer.Ordinal).ToList(), null, den, Cross(eo, F), N, solverN)
        { Method = "two-member cut" };
    }

    static RitterCut? Solve(Truss t, TrussResult r, Member[] cut, HashSet<string> side)
    {
        // external forces on the part: loads and support reactions at its nodes; each cut member pulls the part's node towards its
        // other end (tension positive)
        var ext = External(t, r, side);
        (Vec3 at, Vec3 e) Dir(Member x) => Direction(t, side, x);
        var (am, em) = Dir(cut[0]);
        var (a1, e1) = Dir(cut[1]);
        var (a2, e2) = Dir(cut[2]);
        double solverN = r.Forces.TryGetValue(cut[0], out var sn) ? sn : 0;
        double den = Cross(e1, e2);
        if (Math.Abs(den) > 1e-9)
        {
            // Ritter point: crossing of the lines of the two other members
            double s = Cross(a2 - a1, e2) / den;
            var P = a1 + e1 * s;
            double arm = Cross(am - P, em);
            if (Math.Abs(arm) < 1e-6) return null;          // the member also passes through the point
            double M = ext.Sum(x => Cross(x.at - P, x.f));
            return new RitterCut(cut[0], cut, side.OrderBy(x => x, StringComparer.Ordinal).ToList(), P, arm, M, -M / arm, solverN);
        }
        // the two others are parallel: balance the forces across them
        var n = new Vec3(-e1.Y, e1.X, 0);
        double proj = em.X * n.X + em.Y * n.Y;
        if (Math.Abs(proj) < 1e-6) return null;
        double F = ext.Sum(x => x.f.X * n.X + x.f.Y * n.Y);
        return new RitterCut(cut[0], cut, side.OrderBy(x => x, StringComparer.Ordinal).ToList(), null, proj, F, -F / proj, solverN)
        { Method = "parallel members" };
    }
}
