using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>One line of the check overview: what is checked, the design value against the resistance, and which rule.</summary>
/// <param name="Group">One of the <see cref="CheckReport"/> group names (member, member end, splice, gusset plate, node bolt, deflection).</param>
/// <param name="Item">Member label, "member @ node" or node name.</param>
/// <param name="Check">The check, e.g. "buckling", "bolt shear", "gusset tear-out".</param>
/// <param name="Demand">Design value (forces with the safety factor) [kN], or the deflection [mm].</param>
/// <param name="Capacity">Resistance [kN] or limit [mm].</param>
public sealed record CheckRow(string Group, string Item, string Check, double Demand, double Capacity, string Unit, string Rule)
{
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
    public double Util => Capacity > 1e-12 ? Math.Abs(Demand) / Capacity : (Math.Abs(Demand) < 1e-12 ? 0 : 9.99);
    public bool Ok => Util <= 1.0 + 1e-9;
}

/// <summary>All checks of one design together, for a separate check window or report.</summary>
public sealed class CheckReportResult
{
    public List<CheckRow> Rows { get; } = new();
    /// <summary>Remarks on what was not checked and why.</summary>
    public List<string> Notes { get; } = new();
    public DesignResult Design { get; init; } = null!;
    public List<NodeBoltResult> NodeBolts { get; init; } = new();
    public List<SupportResult> Supports { get; init; } = new();
    public SlipDeflectionResult? Slip { get; init; }
    /// <summary>The stability check (αcr, second order with the sway imperfection), when it ran.</summary>
    public StabilityResult? Stability { get; init; }
    public CheckRow? Governing => Rows.Count == 0 ? null : Rows.MaxBy(r => r.Util);
    public double MaxUtil => Governing?.Util ?? 0;
    public bool Ok => Rows.All(r => r.Ok);
    /// <summary>The rows of one group, most used first.</summary>
    public IEnumerable<CheckRow> Group(string g) => Rows.Where(r => r.Group == g).OrderByDescending(r => r.Util);
}

/// <summary>Collects every check of a design in one list, group by group, so a window can show them apart from the design itself:
/// <list type="bullet">
/// <item><see cref="Member"/>: the member check (StaafToets: yielding, buckling, net section of the eccentric connection);</item>
/// <item><see cref="MemberEnd"/>: bolt shear or bearing at a member end (Connections.EndCapacity);</item>
/// <item><see cref="SpliceGroup"/>: splices of members longer than one strip;</item>
/// <item><see cref="Gusset"/>: every check of <see cref="GussetCheck"/> at each member end with a gusset plate (gusset plates on);</item>
/// <item><see cref="NodeBolt"/>: without gusset plates, in 2D: the one bolt per node of the bolted model (NodeBoltCheck);</item>
/// <item><see cref="Skew"/>: members, node bolts and anchors that are used more when the load hangs beside its place or pulls askew
/// (SkewLoad; only when set in the analysis settings), each at its worst load position;</item>
/// <item><see cref="Deflection"/>: the deflection with bolt slip (bolt centred in its hole) against the limit (BoltSlip);</item>
/// <item><see cref="StabilityGroup"/>: αcr of the whole truss under the design load and the second-order member check with the sway
/// imperfection (StabilityCheck, semi-rigid joints unless asked otherwise, at most StabilityMaxMembers members). A design can pass every member check and still sway.</item>
/// <item><see cref="Workshop"/>: can it be built (Manufacture), for sheet profiles: the flat face takes the hole with e2 = 1.2 d0 on both sides and the
/// washer (demand = width needed, capacity = flat width), and the member is long enough for the bolt groups at both ends and the node clearance.</item>
/// </list>
/// Forces are those of <see cref="DesignCheck.Run"/> (load × dynamic factor + self-weight); the demand includes the safety factor.</summary>
public static class CheckReport
{
    public const string Member = "Member", MemberEnd = "Member end", SpliceGroup = "Splice", Gusset = "Gusset plate",
                        NodeBolt = "Node bolt", Support = "Support", Skew = "Skewed load", Deflection = "Deflection", StabilityGroup = "Stability", Workshop = "Workshop";

    public static readonly string[] Groups = { Member, MemberEnd, SpliceGroup, Gusset, NodeBolt, Support, Skew, Deflection, StabilityGroup, Workshop };

    /// <summary>Above this many members the stability check is left out of the overview; the stability window runs it on its own.
    /// KUBO 3D (144 members) takes about 1.5 s since the subspace solver (it was about 2 minutes).</summary>
    public const int StabilityMaxMembers = 200;

    /// <param name="stability">Joint model for the stability check (default semi-rigid, as the App: 1 bolt per end is a hinge);
    /// null leaves it out.</param>
    public static CheckReportResult Run(Truss t, Materiaal fallback, AnalysisSettings a, SheetSettings? sheets = null,
                                        JointType? stability = JointType.SemiRigid)
    {
        a = a.For(t);
        var d = DesignCheck.Run(t, fallback, a, null, sheets);
        double sf = Math.Max(a.SafetyFactor, 1e-9);
        var c = a.Connections;
        var rows = new List<CheckRow>();
        var notes = new List<string>();
        var plateMat = c.GussetPlates ? GussetCheck.PlateMaterial(t, fallback) : null;

        foreach (var me in d.Members)
        {
            double NEd = Math.Abs(me.N) * sf;
            if (me.Check is null || me.Profile is null)
            {
                rows.Add(new CheckRow(Member, me.Label, "no profile", 1, 0, "kN", ""));
                continue;
            }
            rows.Add(new CheckRow(Member, me.Label, me.Check.Maatgevend, NEd, me.Check.Cap, "kN", "EN 1993-1-1 / EN 1993-1-3 / EN 1999-1-1"));
            if (me.Connection is { } con)
                rows.Add(new CheckRow(MemberEnd, me.Label, con.Mode, NEd, con.Capacity, "kN", con.Rule) { Notes = con.Notes });
            if (me.Profile.Project)
            {
                double face = Manufacture.BoltFace(me.Profile);
                if (!double.IsInfinity(face))
                    rows.Add(new CheckRow(Workshop, me.Label, $"flat face for M{c.BoltDiameter}", Manufacture.MinBoltFace(c), face, "mm",
                                          "EN 1993-1-8 table 3.3: e2 ≥ 1.2 d0 on both sides of the hole, washer"));
                rows.Add(new CheckRow(Workshop, me.Label, "length for the bolt groups", Manufacture.MinLength(t, me.Member, c), t.Length(me.Member) * 1000, "mm",
                                      "end distance e1, pitch p1 (EN 1993-1-8 table 3.3) and node clearance at both ends"));
            }
            if (me.Splice is not null && me.UtilSplice > 0)
                rows.Add(new CheckRow(SpliceGroup, me.Label, $"{me.Splice.Splices} splice(s)", NEd, NEd / me.UtilSplice, "kN", "EN 1993-1-8"));
            if (plateMat is not null && me.Profile.Project)
            {
                foreach (var n in new[] { me.Member.A, me.Member.B })
                {
                    if (!GussetCheck.HasPlate(t, n, c) || Manufacture.NeedsTabs(t, me.Member)) continue;
                    var g = GussetCheck.End(c, plateMat, me.N > 0 ? 1 : -1, me.Profile.H, t.Members.Count(x => x.Has(n)));
                    string item = $"{me.Label} @ {n}";
                    foreach (var (v, name, rule) in new (double, string, string)[]
                    {
                        (g.Bearing, "bearing in the plate", "EN 1993-1-3 table 8.4 / EN 1993-1-8 table 3.4"),
                        (g.TearOut, "tear-out", "EN 1993-1-8 3.10.2"),
                        (g.WhitmoreYield, $"yield of {g.Width:0.#} mm (Whitmore)", "EN 1993-1-1 6.2.3"),
                        (g.WhitmoreNet, "net section", "EN 1993-1-1 6.2.3"),
                        (g.SingleHole, "plate around the hole", "EN 1993-1-8 table 3.9"),
                        (g.Buckling, $"buckling over {g.FreeLength:0} mm", "Thornton, K = 0.65"),
                    })
                        if (!double.IsPositiveInfinity(v)) rows.Add(new CheckRow(Gusset, item, name, NEd, v, "kN", rule) { Notes = g.Notes });
                }
            }
        }

        // the one bolt per node of the bolted model (members stacked on each other, no gusset plates)
        var nodeBolts = new List<NodeBoltResult>();
        if (c.GussetPlates) notes.Add("Node bolts: not checked separately with gusset plates (each member end has its own bolts).");
        else if (t.Dim != 2) notes.Add("Node bolts: only for 2D trusses (the bolted model is 2D).");
        else
        {
            var model = BoltedAssembly.Plan(t, new BoltSpec(c.BoltDiameter), c);
            if (model.Problems.Count > 0) notes.Add("Node bolts: not checked: " + string.Join(" ", model.Problems));
            else
            {
                nodeBolts = NodeBoltCheck.Run(t, model, d.Result.Forces, c, fallback, sf);
                foreach (var nb in nodeBolts)
                {
                    rows.Add(new CheckRow(NodeBolt, nb.Node, $"bolt shear (β_p {nb.BetaP:0.00})", nb.MaxShearKN, nb.ShearCapacityKN, "kN",
                                          "EN 1993-1-8 table 3.4, 3.6.1(12)") { Notes = nb.Notes });
                    foreach (var br in nb.Bearings)
                        rows.Add(new CheckRow(NodeBolt, $"{nb.Node}: {d.Members.FirstOrDefault(m => m.Member == br.Member)?.Label ?? br.Member.ToString()}",
                                              "bearing", br.ForceKN, br.CapacityKN, "kN", br.Rule));
                }
            }
        }

        // supports: the anchor bolts on the base plate
        var supports = new List<SupportResult>();
        if (t.Loads.Count > 0 && d.Result is not null)
        {
            supports = SupportCheck.Run(t, d.Result, c, sf);
            foreach (var su in supports)
            {
                string bout = $"{c.AnchorsPerSupport} × M{c.AnchorDiameter}";
                rows.Add(new CheckRow(Support, su.Node, $"anchor {bout}: shear {su.Shear:0.00} kN" + (su.Lifts ? $" + tension {su.Uplift:0.00} kN" : ""),
                                      su.Util, 1.0, "", "EN 1993-1-8 table 3.4: Fv/Fv,Rd + Ft/(1.4 Ft,Rd)") { Notes = su.Notes });
            }
            if (supports.Any(x => x.Lifts)) notes.Add("Supports: " + string.Join(", ", supports.Where(x => x.Lifts).Select(x => x.Node)) + " pull down (uplift): bolt these feet to the base plate.");
        }

        // the load beside its place or pulling askew: only the items that get worse than under the centred load
        if (SkewLoad.Active(t, a))
        {
            var scheef = SkewLoad.Run(t, fallback, a, sheets).Where(x => x.Util > x.CentredUtil + 0.005).ToList();
            string regel = FormattableString.Invariant($"project setting: load {a.SkewMm:0.#} mm beside its place, pulling {a.SkewDegrees:0.#}° askew");
            foreach (var x in scheef)
                rows.Add(new CheckRow(Skew, x.Item, FormattableString.Invariant($"load {x.Position} (centred {x.CentredUtil * 100:0} %)"), x.Util, 1.0, "", regel));
            if (scheef.Count == 0) notes.Add("Skewed load: no member or bolt is used more than under the centred load.");
        }

        // deflection with bolt slip
        SlipDeflectionResult? slip = null;
        if (t.Loads.Count > 0)
        {
            try
            {
                slip = BoltSlip.Run(t, fallback, a);
                rows.Add(new CheckRow(Deflection, slip.Node, $"with bolt slip (elastic {slip.ElasticMm:0.0} mm)", slip.WithSlipMm, slip.LimitMm, "mm",
                                      "unit-load method, slip ± clearance / 2 per member end") { Notes = slip.Notes });
            }
            catch (InvalidOperationException ex) { notes.Add("Deflection: " + ex.Message); }
        }

        // stability of the whole truss: αcr and the second-order member check
        StabilityResult? st = null;
        if (stability is not null && t.Members.Count > StabilityMaxMembers)
            notes.Add($"Stability: not in this overview for {t.Members.Count} members (it takes minutes); run the stability check separately.");
        else if (stability is JointType jt && (t.Loads.Count > 0 || LoadSet.Of(t) is { HasCases: true }))
        {
            try
            {
                st = StabilityCheck.RunWorst(t, fallback, a, jt, d.Members.ToDictionary(m => m.Member, m => m.Label));
                rows.Add(new CheckRow(StabilityGroup, "whole truss", "αcr: load factor to elastic buckling", 1.0, st.AlphaCr, "×",
                                      "EN 1993-1-1 5.2.1") { Notes = new[] { st.Classification } });
                foreach (var sm in st.Members.Where(x => x.HasProfile))
                    rows.Add(new CheckRow(StabilityGroup, sm.Label, sm.UtilSecondOrder is null ? $"buckling, model length ({sm.Governing})"
                                                                     : $"second order N + M ({sm.Governing})", sm.Util, 1.0, "",
                                          sm.UtilSecondOrder is null ? "EN 1993-1-1 6.3.1" : "EN 1993-1-1 5.2.2, 6.3.3"));
                if (st.Combination != "") notes.Add("Stability: worst load combination: " + st.Combination);
                if (st.SecondOrderError is string err) notes.Add("Stability: second order did not run: " + err);
            }
            catch (InvalidOperationException ex) { notes.Add("Stability: " + ex.Message); }
        }

        var res = new CheckReportResult { Design = d, NodeBolts = nodeBolts, Supports = supports, Slip = slip, Stability = st };
        res.Rows.AddRange(rows);
        res.Notes.AddRange(notes);
        return res;
    }
}
