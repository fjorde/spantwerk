using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Worst result of one item (member, node bolt, support) over the skewed positions of the test load.</summary>
/// <param name="Kind">CheckReport group of the check: member, node bolt or support.</param>
/// <param name="Position">The position of the load in which it is worst, e.g. "10 mm to the right".</param>
public sealed record SkewRow(string Kind, string Item, string Check, double Util, double CentredUtil, string Position);

/// <summary>The test load that does not hang exactly where it is drawn. The booklet check has the load in the middle; in the test the
/// tube or the carabiner lies a little to one side and the rope does not pull exactly straight down. Each effect is a load position
/// of its own (not added together), in both directions:
/// <list type="bullet">
/// <item>shifted <see cref="AnalysisSettings.SkewMm"/> along the truss: the share of the two load nodes beside each other changes by F·e/s;</item>
/// <item>the same between the truss planes (3D), as <see cref="Torsion"/>;</item>
/// <item>pulling <see cref="AnalysisSettings.SkewDegrees"/> off the vertical: a horizontal force F·tan φ, in x (and y in 3D).</item>
/// </list>
/// The load cannot hang outside the two nodes that carry it, so a shift is limited to the load on one node. Project choice, not an EN rule.</summary>
public static class SkewLoad
{
    public static bool Active(Truss t, AnalysisSettings a) => (a.SkewMm > 0 || a.SkewDegrees > 0) && t.Loads.Count > 0;

    /// <summary>The model with the load in each skewed position. The variants come in pairs (one direction, then the opposite one)
    /// with opposite changes of the loads, so by superposition N(second) = 2·N(centred) − N(first).</summary>
    public static List<(string Name, Truss Model)> Positions(Truss t, AnalysisSettings a)
    {
        var uit = new List<(string, Truss)>();
        if (!Active(t, a)) return uit;
        int op = t.Dim == 3 ? 2 : 1;
        var knopen = t.Loads.Where(kv => t.HasNode(kv.Key) && kv.Value.Length > 1e-12).Select(kv => kv.Key).ToList();
        string Mm = FormattableString.Invariant($"{a.SkewMm:0.#} mm"), Gr = FormattableString.Invariant($"{a.SkewDegrees:0.#}°");
        if (a.SkewMm > 0)
        {
            // pairs beside each other along the truss: same plane, same height; and pairs in the two planes: same x and height
            var langs = Pairs(knopen.GroupBy(n => (Math.Round(t.P(n).Y, 6), t.Dim == 3 ? Math.Round(t.P(n).Z, 6) : 0)), n => t.P(n).X);
            Schuif(langs, n => t.P(n).X, $"{Mm} to the right", $"{Mm} to the left");
            if (t.Dim == 3)
            {
                var dwars = Pairs(knopen.GroupBy(n => (Math.Round(t.P(n).X, 6), Math.Round(t.P(n).Z, 6))), n => t.P(n).Y);
                Schuif(dwars, n => t.P(n).Y, $"{Mm} to the back plane", $"{Mm} to the front plane");
            }
        }
        if (a.SkewDegrees > 0)
        {
            double tan = Math.Tan(a.SkewDegrees * Math.PI / 180);
            Trek(0, $"pulls {Gr} to the right", $"pulls {Gr} to the left");
            if (t.Dim == 3) Trek(1, $"pulls {Gr} to the back", $"pulls {Gr} to the front");

            void Trek(int as_, string plus, string min)
            {
                foreach (var (naam, s) in new[] { (plus, 1.0), (min, -1.0) })
                {
                    var c = t.Clone();
                    foreach (var n in knopen)
                    {
                        double h = s * Math.Abs(t.Loads[n][op]) * tan;
                        c.Loads[n] = t.Loads[n] + (as_ == 0 ? new Vec3(h, 0, 0) : new Vec3(0, h, 0));
                    }
                    uit.Add((naam, c));
                }
            }
        }
        return uit;

        static List<(string a, string b)> Pairs<T>(IEnumerable<IGrouping<T, string>> groepen, Func<string, double> x) =>
            groepen.Where(g => g.Count() == 2).Select(g => g.OrderBy(x).ToList()).Select(l => (l[0], l[1])).ToList();

        void Schuif(List<(string a, string b)> paren, Func<string, double> x, string plus, string min)
        {
            if (paren.Count == 0) return;
            foreach (var (naam, s) in new[] { (plus, 1.0), (min, -1.0) })
            {
                var c = t.Clone();
                foreach (var (p, q) in paren)
                {
                    Vec3 fp = t.Loads[p], fq = t.Loads[q], tot = fp + fq;
                    double totaal = Math.Abs(tot[op]);
                    if (totaal < 1e-12) continue;
                    // at most the whole load on one node; the same limit both ways keeps the pair opposite
                    double k = Math.Min(a.SkewMm / 1000 / (x(q) - x(p)), Math.Min(Math.Abs(fp[op]), Math.Abs(fq[op])) / totaal);
                    c.Loads[p] = fp + tot * (-s * k);
                    c.Loads[q] = fq + tot * (s * k);
                }
                uit.Add((naam, c));
            }
        }
    }

    /// <summary>Change of the node loads per effect (shift along, shift across, pull in x, pull in y) at its full value in one direction.</summary>
    public static List<Dictionary<string, Vec3>> Changes(Truss t, AnalysisSettings a) =>
        Positions(t, a).Where((_, i) => i % 2 == 0)
                       .Select(s => t.Loads.ToDictionary(kv => kv.Key, kv => s.Model.Loads[kv.Key] - kv.Value)).ToList();

    /// <summary>The load as it may hang in one built copy: every effect at once, each a random part of its full value in [−1, 1].
    /// The total vertical load stays the same and no node is lifted (the parts are halved when the two shifts together would do that).</summary>
    public static Dictionary<string, Vec3> Draw(Truss t, List<Dictionary<string, Vec3>> changes, Random rng)
    {
        int op = t.Dim == 3 ? 2 : 1;
        var u = changes.Select(_ => 2 * rng.NextDouble() - 1).ToList();
        Dictionary<string, Vec3> Met(double f) => t.Loads.ToDictionary(kv => kv.Key, kv =>
        {
            var v = kv.Value;
            for (int i = 0; i < changes.Count; i++) v += changes[i][kv.Key] * (f * u[i]);
            return v;
        });
        var uit = Met(1);
        return uit.Any(kv => kv.Value[op] * t.Loads[kv.Key][op] < 0) ? Met(0.5) : uit;
    }

    /// <summary>Highest use of a member: strength, or the slenderness against its limit when that is exceeded (a tension member that
    /// comes under compression has a stricter limit).</summary>
    static double Use(MemberEval m) => m.Check is { LamOk: false } c ? Math.Max(m.Util, c.Lam / c.LamLim) : m.Util;

    /// <summary>Highest use of the members (with ends, splices and gusset plates) over all skewed positions; null when switched off.</summary>
    public static double? MaxUtil(Truss t, Materiaal fallback, AnalysisSettings a, SheetSettings? sheets = null,
                                  IReadOnlyDictionary<Member, string>? labels = null)
    {
        var standen = Positions(t, a);
        return standen.Count == 0 ? null
            : standen.Max(s => DesignCheck.Run(s.Model, fallback, a, labels, sheets).Members.Where(m => m.HasProfile).Select(Use).DefaultIfEmpty(0).Max());
    }

    /// <summary>Checks the design with the load in every skewed position: members (with their ends, splices and gusset plates), the node
    /// bolts of the bolted 2D model and the anchor bolts. Per item the worst position, most used first; empty when switched off.</summary>
    public static List<SkewRow> Run(Truss t, Materiaal fallback, AnalysisSettings a, SheetSettings? sheets = null,
                                    IReadOnlyDictionary<Member, string>? labels = null)
    {
        var standen = Positions(t, a);
        if (standen.Count == 0) return new();
        a = a.For(t);
        labels ??= Naming.MemberLabels(t);
        double sf = Math.Max(a.SafetyFactor, 1e-9);
        BoltedModel? bouten = null;
        if (t.Dim == 2 && a.CheckConnections && !a.Connections.GussetPlates && t.Members.All(t.Profiles.ContainsKey))
        {
            bouten = BoltedAssembly.Plan(t, new BoltSpec(a.Connections.BoltDiameter), a.Connections);
            if (bouten.Problems.Count > 0) bouten = null;
        }
        List<SkewRow> Toets(Truss k, string stand)
        {
            var d = DesignCheck.Run(k, fallback, a, labels, sheets);
            var r = d.Members.Where(m => m.HasProfile).Select(m => new SkewRow(CheckReport.Member, m.Label, m.Governing, Use(m), 0, stand)).ToList();
            if (bouten is not null)
                foreach (var nb in NodeBoltCheck.Run(k, bouten, d.Result.Forces, a.Connections, fallback, sf))
                {
                    r.Add(new SkewRow(CheckReport.NodeBolt, nb.Node, "bolt shear", nb.MaxShearKN / Math.Max(nb.ShearCapacityKN, 1e-9), 0, stand));
                    foreach (var br in nb.Bearings)
                        r.Add(new SkewRow(CheckReport.NodeBolt, $"{nb.Node}: {(labels.TryGetValue(br.Member, out var l) ? l : br.Member.ToString())}", "bearing",
                                          br.ForceKN / Math.Max(br.CapacityKN, 1e-9), 0, stand));
                }
            r.AddRange(SupportCheck.Run(k, d.Result, a.Connections, sf).Select(s => new SkewRow(CheckReport.Support, s.Node, "anchor bolts", s.Util, 0, stand)));
            return r;
        }
        var midden = Toets(t, "").ToDictionary(r => (r.Kind, r.Item, r.Check == "bolt shear"), r => r.Util);
        return standen.SelectMany(s => Toets(s.Model, s.Name)).GroupBy(r => (r.Kind, r.Item, r.Check == "bolt shear"))
                      .Select(g => g.MaxBy(r => r.Util)! with { CentredUtil = midden.TryGetValue(g.Key, out var u) ? u : 0 })
                      .OrderByDescending(r => r.Util).ToList();
    }
}
