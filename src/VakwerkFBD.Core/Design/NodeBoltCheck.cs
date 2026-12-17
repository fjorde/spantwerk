using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Shear in one shear plane of a node bolt, between two layers of the stack.</summary>
public sealed record BoltPlane(double Z, string Below, string Above, double ShearKN);

/// <summary>Bearing of one member on the node bolt.</summary>
public sealed record BoltBearing(Member Member, double ForceKN, double CapacityKN, double Util, string Rule);

/// <summary>Check of the one bolt in a node that clamps every member meeting there.</summary>
public sealed record NodeBoltResult(string Node, List<BoltPlane> Planes, List<BoltBearing> Bearings, double FillerMm, double BetaP,
                                    double ShearCapacityKN, double MaxShearKN, double UtilShear, double UtilBearing, List<string> Notes)
{
    public double Util => Math.Max(UtilShear, UtilBearing);
    public string Governing => UtilShear >= UtilBearing ? "bolt shear" : "bearing";
}

/// <summary>Checks the bolted model of <see cref="BoltedAssembly"/>: one bolt per node clamps all members, stacked in layers with
/// filler washers in the gaps. Per node:
/// <list type="bullet">
/// <item>every member pushes on the bolt with N · e (tension positive, e = unit vector from the node to the member's other end);</item>
/// <item>the shear in a plane between two layers is the vector sum of the member forces on one side of it. Where the node load and
///   the support reaction enter the stack is not known, so both ends are tried (all at the bottom, all at the top) and the worse
///   one is used;</item>
/// <item>shear resistance per plane alpha_v · fub · As / gM2 (EN 1993-1-8 table 3.4), times the packing factor
///   beta_p = 9d / (8d + 3 t_p) ≤ 1 (EN 1993-1-8 3.6.1(12)) when the filler washers in the stack are thicker than d/3;</item>
/// <item>bearing of each member on the bolt with <see cref="Connections.EndCapacity"/> for one bolt (EN 1993-1-3 below 3 mm).</item>
/// </list>
/// The bolt is assumed to carry shear through its threaded part (As). Bending of the bolt over a high stack is not checked.</summary>
public static class NodeBoltCheck
{
    const double GammaM2 = 1.25;

    /// <summary>Packing reduction factor beta_p of EN 1993-1-8 3.6.1(12) for packing thickness tp [mm].</summary>
    public static double BetaP(double d, double tp) => tp > d / 3.0 ? Math.Min(1.0, 9.0 * d / (8.0 * d + 3.0 * tp)) : 1.0;

    public static List<NodeBoltResult> Run(Truss t, BoltedModel model, IReadOnlyDictionary<Member, double> forces,
                                           ConnectionSettings c, Materiaal fallback, double safetyFactor = 1.0)
    {
        var one = c.Clone();
        one.BoltsPerEnd = 1;
        one.BoltDiameter = model.Bolt.D;
        var res = new List<NodeBoltResult>();
        foreach (var st in model.Stacks)
        {
            var notes = new List<string>();
            var layers = st.Layers.OrderBy(l => l.z0).ToList();
            var members = layers.Where(l => l.Member is not null).Select(l => l.Member!).ToList();
            if (members.Count == 0) continue;

            // force of each member on the bolt, in stack order (bottom to top)
            var push = new List<(BoltedMember bm, Vec3 f)>();
            foreach (var bm in members)
            {
                double n = forces.TryGetValue(bm.Mem, out var x) ? x * safetyFactor : 0;
                var e = (t.P(bm.Mem.Other(st.Node)) - t.P(st.Node)).Normalized();
                push.Add((bm, e * n));
            }
            var sum = push.Aggregate(new Vec3(0, 0, 0), (a, p) => a + p.f);
            var external = sum * -1.0;                                  // node load + reaction, in balance with the members

            // planes between consecutive members; external at the bottom or at the top
            List<BoltPlane> Planes(bool extAtBottom)
            {
                var list = new List<BoltPlane>();
                var acc = extAtBottom ? external : new Vec3(0, 0, 0);
                for (int i = 0; i < push.Count - 1; i++)
                {
                    acc += push[i].f;
                    list.Add(new BoltPlane(push[i].bm.Level, push[i].bm.Mem.ToString(), push[i + 1].bm.Mem.ToString(), acc.Length));
                }
                // with the external force at an end there is one more plane between it and the end member
                if (external.Length > 1e-9)
                    list.Insert(extAtBottom ? 0 : list.Count, new BoltPlane(extAtBottom ? -1 : push[^1].bm.Level,
                        extAtBottom ? "load / support" : push[^1].bm.Mem.ToString(), extAtBottom ? push[0].bm.Mem.ToString() : "load / support",
                        external.Length));
                return list;
            }
            var pb = Planes(true); var pt = Planes(false);
            double mb = pb.Count == 0 ? 0 : pb.Max(p => p.ShearKN), mt = pt.Count == 0 ? 0 : pt.Max(p => p.ShearKN);
            var planes = mb >= mt ? pb : pt;
            double maxShear = Math.Max(mb, mt);

            double filler = layers.Where(l => l.Member is null).Sum(l => l.z1 - l.z0);
            double betaP = BetaP(model.Bolt.D, filler);
            if (betaP < 1) notes.Add($"filler washers {filler:0.#} mm > d/3: packing factor beta_p = {betaP:0.000}");
            double fv = one.AlphaV * one.BoltFub * Connections.StressArea(model.Bolt.D) / GammaM2 / 1000.0 * betaP;
            if (st.Height > 5 * model.Bolt.D) notes.Add($"stack {st.Height:0.#} mm is higher than 5d: bolt bending is not checked");

            var bearings = new List<BoltBearing>();
            foreach (var (bm, f) in push)
            {
                var p = DesignCheck.ProfileOf(t, bm.Mem);
                if (p is null) continue;
                var mat = DesignCheck.MaterialOf(p, fallback);
                var cc = Connections.EndCapacity(p, mat, one);
                bearings.Add(new BoltBearing(bm.Mem, f.Length, cc.Bearing, f.Length / Math.Max(cc.Bearing, 1e-9), cc.Rule));
                foreach (var n in cc.Notes) if (!notes.Contains(n)) notes.Add(n);
            }
            double ub = bearings.Count == 0 ? 0 : bearings.Max(b => b.Util);
            res.Add(new NodeBoltResult(st.Node, planes, bearings, filler, betaP, fv, maxShear, maxShear / Math.Max(fv, 1e-9), ub, notes));
        }
        return res;
    }
}
