using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.IO;

/// <summary>Bolt set of the SolidWorks model: hexagon head bolt ISO 4017, nut ISO 4032, washers ISO 7089 (sizes in mm).</summary>
public sealed record BoltSpec(int D = 5, string Grade = "10.9", double Length = 16, double MaxLength = 40)
{
    public static readonly double[] StandardLengths = { 6, 8, 10, 12, 16, 20, 25, 30, 35, 40, 45, 50, 55, 60 };
    /// <summary>Head: across flats s, height k (ISO 4017).</summary>
    public (double s, double k) Head => D switch { 3 => (5.5, 2.0), 4 => (7, 2.8), 5 => (8, 3.5), 6 => (10, 4.0), 8 => (13, 5.3), _ => (1.6 * D, 0.7 * D) };
    /// <summary>Nut: across flats s, height m (ISO 4032).</summary>
    public (double s, double m) Nut => D switch { 3 => (5.5, 2.4), 4 => (7, 3.2), 5 => (8, 4.7), 6 => (10, 5.2), 8 => (13, 6.8), _ => (1.6 * D, 0.85 * D) };
    /// <summary>Washer: inner d1, outer d2, thickness h (ISO 7089).</summary>
    public (double d1, double d2, double h) Washer => D switch { 3 => (3.2, 7, 0.5), 4 => (4.3, 9, 0.8), 5 => (5.3, 10, 1.0), 6 => (6.4, 12, 1.6), 8 => (8.4, 16, 1.6), _ => (D + 0.3, 2 * D, 0.16 * D) };
    /// <summary>Coarse thread pitch (ISO 261).</summary>
    public double Pitch => D switch { 3 => 0.5, 4 => 0.7, 5 => 0.8, 6 => 1.0, 8 => 1.25, _ => 0.15 * D };
    public string BoltName => $"Bolt ISO 4017 M{D}x{Length:0.#} - {Grade}";
    public string NutName => $"Nut ISO 4032 M{D} - {(Grade == "10.9" ? "10" : Grade == "8.8" ? "8" : Grade)}";
    public string WasherName => $"Washer ISO 7089 - {D} - 200 HV";
    /// <summary>Clamp length the bolt can take: length minus both washers, the nut and two threads sticking out.</summary>
    public double MaxStack(double length) => length - 2 * Washer.h - Nut.m - 2 * Pitch;
}

/// <summary>One angle (or strip) of the bolted model, in SolidWorks assembly coordinates [mm]: the truss lies in the XY plane,
/// layers are stacked along Z. Part frame: X along the member from the start node (hole 1 at x = 0, hole 2 at x = L),
/// flat leg z = 0..T with the heel at -Y, the standing leg on +Z; the part is placed with <see cref="Origin"/> and the axes.</summary>
public sealed record BoltedMember(Member Mem, string Start, string End, string Profile, string Shape, double H, double T, double L, double Overhang,
                                  double CopeStart, double CopeEnd, int Level, Vec3 Origin, Vec3 AxisX, Vec3 AxisY, Vec3 AxisZ, bool Alu)
{
    /// <summary>Width of the flat leg in the part (Y from -(H+T)/2 for an angle, symmetric for a strip).</summary>
    public (double y0, double y1) FlatY => Shape == "strip" ? (-H / 2, H / 2) : (-(H + T) / 2, (H - T) / 2);
    public bool HasLeg => Shape != "strip";
    /// <summary>Total length of the piece.</summary>
    public double Cut => L + 2 * Overhang;
    /// <summary>Key of identical parts: same profile, length and copes.</summary>
    public string Key => $"{Profile}|{L:0.00}|{Overhang:0.0}|{CopeStart:0.0}|{CopeEnd:0.0}";
}

/// <summary>What one bolt clamps at a node, from bottom to top: members (with their bottom z) and filler washers.</summary>
public sealed record BoltStack(string Node, Vec3 Centre, List<(double z0, double z1, BoltedMember? Member)> Layers)
{
    public double Bottom => Layers.Count == 0 ? 0 : Layers.Min(l => l.z0);
    public double Top => Layers.Count == 0 ? 0 : Layers.Max(l => l.z1);
    public double Height => Top - Bottom;
    public int Fillers => Layers.Count(l => l.Member is null);
}

public sealed record BoltedModel(List<BoltedMember> Members, List<BoltStack> Stacks, BoltSpec Bolt, double LayerPitch, List<string> Problems)
{
    public double Z0(BoltedMember m) => m.Level * LayerPitch;
}

/// <summary>Plans the bolted model the way it is built: one bolt in every node centre clamping all angles that meet there, stacked flat
/// in the truss plane. Every member gets one layer for its whole length (it is a flat piece); at a node the layers must differ, and a
/// missing layer between them is filled with washers. A standing leg that would run through another member near a node is notched
/// (coped) back to just past that member.</summary>
public static class BoltedAssembly
{
    public const double Gap = 1.0;            // clearance at a cope [mm]

    public static BoltedModel Plan(Truss t, BoltSpec bolt, ConnectionSettings c)
    {
        var problems = new List<string>();
        if (t.Dim != 2) problems.Add("Only 2D trusses can be built as a bolted SolidWorks model.");
        var P = t.Nodes.ToDictionary(kv => kv.Key, kv => new Vec3(kv.Value.X * 1000, kv.Value.Y * 1000, 0));
        var mems = t.Members.Where(m => P.ContainsKey(m.A) && P.ContainsKey(m.B) && (P[m.B] - P[m.A]).Length > 1e-6).ToList();
        var prof = new Dictionary<Member, Profiel>();
        foreach (var m in mems)
        {
            var p = DesignCheck.ProfileOf(t, m);
            if (p is null) problems.Add($"{m.A}-{m.B}: no profile chosen.");
            else if (p.Vorm is not ("hoek" or "strip")) problems.Add($"{m.A}-{m.B}: {p.Naam} is not an angle or strip; only those can be bolted flat on each other.");
            else prof[m] = p;
        }
        double d0 = bolt.D + c.HoleClearance;
        double over = Math.Max(c.EndDistance, 1.2 * d0);
        double pitch = prof.Count == 0 ? 1 : prof.Values.Max(p => p.T);
        if (problems.Count > 0) return new BoltedModel(new(), new(), bolt, pitch, problems);

        // ---- layers: distinct at every node, as few gaps and as low stacks as possible
        var atNode = t.NodeNames.ToDictionary(n => n, n => mems.Where(m => m.Has(n)).ToList());
        var level = Levels(mems, atNode);

        // ---- leg direction and heel side
        var ctr = new Vec3(P.Values.Average(p => p.X), P.Values.Average(p => p.Y), 0);
        var Zh = new Vec3(0, 0, 1);
        var plan = new List<(Member m, Vec3 a, Vec3 e, Vec3 w, double L, bool up, int heel)>();
        foreach (var m in mems)
        {
            var a = P[m.A]; var v = P[m.B] - a; double L = v.Length; var e = v * (1 / L);
            var w = Zh.Cross(e);
            var buren = m.A == m.B ? new List<int>() : atNode[m.A].Concat(atNode[m.B]).Where(x => x != m).Select(x => level[x]).ToList();
            bool up = buren.Count == 0 || level[m] >= buren.Average();
            var mid = a + v * 0.5;
            int heel = (mid - ctr).Dot(w) >= 0 ? 1 : -1;          // heel (and standing leg) on the outside of the truss
            plan.Add((m, a, e, w, L, up, heel));
        }

        // footprint of a member in the plane: flat leg band (w from wf0 to wf1) and leg strip (wl0..wl1), along s = -over..L+over
        (double f0, double f1, double l0, double l1) Bands(Profiel p, int heel)
        {
            double H = p.H, T = p.T;
            if (p.Vorm == "strip") return (-H / 2, H / 2, 0, 0);
            // heel at the heel side: the flat leg spans from the heel outer face to the free edge, the hole on the axis
            double outer = (H + T) / 2, inner = (H - T) / 2;
            return heel > 0 ? (-inner, outer, inner, outer) : (-outer, inner, -outer, -inner);
        }
        double Zb(Member m) => level[m] * pitch;
        (double z0, double z1) FlatZ(Member m) => (Zb(m), Zb(m) + prof[m].T);
        (double z0, double z1) LegZ(Member m, bool up) => prof[m].Vorm == "strip" ? (0, 0) : up ? (Zb(m) + prof[m].T, Zb(m) + prof[m].H) : (Zb(m) + prof[m].T - prof[m].H, Zb(m));
        var info = plan.ToDictionary(x => x.m);

        static bool Overlap(double a0, double a1, double b0, double b1) => Math.Min(a1, b1) - Math.Max(a0, b0) > 1e-6;
        // is point q (plane) inside the band [w0,w1] x [s0,s1] of member o?
        bool InBand(Vec3 q, (Member m, Vec3 a, Vec3 e, Vec3 w, double L, bool up, int heel) o, double w0, double w1)
        {
            var d = q - o.a; double s = d.Dot(o.e), ww = d.Dot(o.w);
            return s > -over - 1e-6 && s < o.L + over + 1e-6 && ww > w0 - 1e-6 && ww < w1 + 1e-6;
        }
        // cope of member x's leg at node n: farthest s from the node where the leg meets another member at that node (+ gap)
        double Cope((Member m, Vec3 a, Vec3 e, Vec3 w, double L, bool up, int heel) x, string n)
        {
            if (prof[x.m].Vorm == "strip") return 0;
            var (_, _, l0, l1) = Bands(prof[x.m], x.heel);
            var lz = LegZ(x.m, x.up);
            bool atA = n == x.m.A;
            double best = 0;
            foreach (var om in atNode[n])
            {
                if (om == x.m) continue;
                var o = info[om];
                var (f0, f1, ol0, ol1) = Bands(prof[om], o.heel);
                var fz = FlatZ(om); var olz = LegZ(om, o.up);
                bool hitFlat = Overlap(lz.z0, lz.z1, fz.z0, fz.z1);
                bool hitLeg = prof[om].Vorm != "strip" && Overlap(lz.z0, lz.z1, olz.z0, olz.z1);
                if (!hitFlat && !hitLeg) continue;
                // walk along the leg from the member end inwards, 0.25 mm steps, up to half the member
                for (double u = 0; u <= x.L / 2 + over; u += 0.25)
                {
                    double s = atA ? -over + u : x.L + over - u;
                    bool hit = false;
                    for (int k = 0; k <= 4 && !hit; k++)
                    {
                        var q = x.a + x.e * s + x.w * (l0 + (l1 - l0) * k / 4.0);
                        if (hitFlat && InBand(q, o, f0, f1)) hit = true;
                        else if (hitLeg && InBand(q, o, ol0, ol1)) hit = true;
                    }
                    if (hit) best = Math.Max(best, u + 0.25);
                }
            }
            return best > 0 ? Math.Ceiling((best + Gap) * 2) / 2 : 0;     // to 0.5 mm
        }

        var res = new List<BoltedMember>();
        foreach (var x in plan)
        {
            var p = prof[x.m];
            double cA = Cope(x, x.m.A), cB = Cope(x, x.m.B);
            // part frame: heel at part -Y, leg on part +Z. Global leg direction +-Z; part Y = -heel side; X = Y x Z.
            var Zp = x.up ? Zh : Zh * -1;
            var Yp = x.w * (p.Vorm == "strip" ? 1 : -x.heel);
            var Xp = Yp.Cross(Zp);
            bool fwd = Xp.Dot(x.e) > 0;               // part X runs A->B or B->A
            string s0 = fwd ? x.m.A : x.m.B, s1 = fwd ? x.m.B : x.m.A;
            double c0 = fwd ? cA : cB, c1 = fwd ? cB : cA;
            var org = P[s0] + Zh * (x.up ? Zb(x.m) : Zb(x.m) + p.T);
            // canonical copes: a part and its copy turned end for end are the same piece only when the copes match, keep as is
            res.Add(new BoltedMember(x.m, s0, s1, p.Naam, p.Vorm, p.H, p.T, x.L, over, c0, c1, level[x.m], org, Xp, Yp, Zp,
                                     DesignCheck.MaterialOf(p, Materialen.Alle[0]).IsAlu));
        }

        // ---- bolt stacks
        var stacks = new List<BoltStack>();
        var byMem = res.ToDictionary(r => r.Mem);
        foreach (var n in t.NodeNames)
        {
            var here = atNode[n].Select(m => byMem[m]).OrderBy(r => r.Level).ToList();
            if (here.Count == 0) continue;
            var lagen = new List<(double, double, BoltedMember?)>();
            double top = double.NaN;
            foreach (var r in here)
            {
                double z0 = r.Level * pitch, z1 = z0 + r.T;
                if (!double.IsNaN(top) && z0 > top + 1e-6) lagen.Add((top, z0, null));
                lagen.Add((z0, z1, r));
                top = z1;
            }
            stacks.Add(new BoltStack(n, P[n], lagen));
        }

        // ---- bolt length: one fixed length; the shortest standard one that clamps the highest stack, at most MaxLength
        double hoogste = stacks.Count == 0 ? 0 : stacks.Max(s => s.Height);
        double len = bolt.Length;
        if (bolt.MaxStack(len) < hoogste - 1e-6)
        {
            var past = BoltSpec.StandardLengths.Where(l => l <= bolt.MaxLength + 1e-9 && bolt.MaxStack(l) >= hoogste - 1e-6).Cast<double?>().FirstOrDefault();
            if (past is double l2) len = l2;
            else problems.Add($"The highest bolt stack is {hoogste:0.#} mm: no M{bolt.D} bolt up to {bolt.MaxLength:0} mm clamps it with washers, nut and two threads.");
        }
        return new BoltedModel(res, stacks, bolt with { Length = len }, pitch, problems);
    }

    /// <summary>Layer per member: different at every node, then a local search for few gaps and low stacks.</summary>
    static Dictionary<Member, int> Levels(List<Member> mems, Dictionary<string, List<Member>> atNode)
    {
        var lv = new Dictionary<Member, int>();
        // greedy: longest chains first (members with many neighbours), lowest free level at both nodes
        foreach (var m in mems.OrderByDescending(m => atNode[m.A].Count + atNode[m.B].Count).ThenBy(m => m.A).ThenBy(m => m.B))
        {
            var bezet = atNode[m.A].Concat(atNode[m.B]).Where(lv.ContainsKey).Select(x => lv[x]).ToHashSet();
            int k = 0;
            while (bezet.Contains(k)) k++;
            lv[m] = k;
        }
        double Cost(string n)
        {
            var ls = atNode[n].Select(x => lv[x]).ToList();
            if (ls.Count == 0) return 0;
            if (ls.Distinct().Count() < ls.Count) return 1e6;
            int span = ls.Max() - ls.Min() + 1;
            return 10.0 * (span - ls.Count) + span;              // gaps (fillers) count most, then stack height
        }
        double Totaal() => atNode.Keys.Sum(Cost);
        double huidig = Totaal();
        int maxLv = lv.Values.DefaultIfEmpty(0).Max() + 2;
        for (int ronde = 0; ronde < 30; ronde++)
        {
            bool beter = false;
            foreach (var m in mems)
            {
                int oud = lv[m];
                double lok = Cost(m.A) + Cost(m.B);
                int best = oud; double bestLok = lok;
                for (int k = 0; k <= maxLv; k++)
                {
                    if (k == oud) continue;
                    lv[m] = k;
                    double c = Cost(m.A) + Cost(m.B);
                    if (c < bestLok - 1e-9) { bestLok = c; best = k; }
                }
                lv[m] = best;
                if (best != oud) { beter = true; huidig += bestLok - lok; }
            }
            if (!beter) break;
        }
        // shift so the lowest layer is 0
        int min = lv.Values.DefaultIfEmpty(0).Min();
        foreach (var m in mems) lv[m] -= min;
        return lv;
    }
}
