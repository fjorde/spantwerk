using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>One member as it is built: its cut pieces (two for a back-to-back pair, more when spliced) and the splice plan.</summary>
public sealed record AssemblyPart(Member Member, string Label, string Role, string Profile, bool Alu, double LengthMm, IReadOnlyList<string> Pieces,
                                  SplicePlan? Splice);

/// <summary>One step of the assembly order: the members (labels) that go on in this step.</summary>
public sealed record AssemblyStep(int No, string Title, string Text, IReadOnlyList<string> Members)
{
    /// <summary>3D: the truss plane the step is in, its y [mm]; null in 2D and for the steps between the planes.</summary>
    public double? PlaneY { get; init; }
}

/// <summary>What is bolted together at one node. Layers from bottom to top: a member label, or null for filler washers, with the
/// thickness [mm]; empty when every member end has its own bolts.</summary>
public sealed record NodeCard(string Node, Vec3 PositionMm, IReadOnlyList<string> Members, int Bolts, IReadOnlyList<(string? Member, double Mm)> Layers, double StackMm,
                              string Support, bool Loaded);

/// <summary>One load step of the test: predicted deflection at the measuring point [mm]: elastic, expected (bolts centred in their
/// holes, half the clearance taken up) and upper value (all clearance taken up).</summary>
public sealed record LoadStepPlan(double Kg, double ElasticMm, double ExpectedMm, double UpperMm);

public sealed class AssemblyGuideResult
{
    public List<AssemblyPart> Parts { get; } = new();
    public List<AssemblyStep> Steps { get; } = new();
    public List<NodeCard> Nodes { get; } = new();
    /// <summary>true: one bolt in every node clamps all members (the bolted model); false: bolts per member end.</summary>
    public bool NodeBolts { get; init; }
    public string BoltName { get; init; } = "";
    public string NutName { get; init; } = "";
    public string WasherName { get; init; } = "";
    /// <summary>Spanner size for the bolt head and nut [mm].</summary>
    public double SpannerMm { get; init; }
    public int Bolts { get; set; }
    public int Washers { get; set; }
    public int FillerWashers { get; set; }
    /// <summary>Hole diameter, end distance and pitch [mm].</summary>
    public double HoleMm { get; init; }
    public double EndMm { get; init; }
    public double PitchMm { get; init; }
    /// <summary>Check dimensions before the test: what (span, total length, total height, total width, diagonal), between which nodes
    /// (empty for the totals), nominal [mm].</summary>
    public List<(string What, string Nodes, double Mm)> Dimensions { get; } = new();
    /// <summary>Building tolerance per check dimension [mm].</summary>
    public double ToleranceMm { get; init; } = 1;
    /// <summary>Where the deflection is measured and where the supports are (to subtract their settlement).</summary>
    public string MeasureNode { get; init; } = "";
    public List<string> SupportNodes { get; } = new();
    public List<LoadStepPlan> LoadSteps { get; } = new();
    public double LimitMm { get; init; }
    public double RequiredKg { get; init; }
    public List<string> Notes { get; } = new();
}

/// <summary>Assembly guide and measuring plan from the model (README backlog: "assemblagehandleiding en meetplan"):
/// <list type="bullet">
/// <item>parts list per member with its cut pieces and splices, and the bolts, nuts and washers to have ready;</item>
/// <item>assembly order: long members spliced first, then per truss plane the bottom chord, the web from left to right and the top
///   chord; in 3D the planes are connected last (cross members and bracing). All bolts hand-tight first, tightened when the
///   geometry is right;</item>
/// <item>a card per node: which members meet and, in the bolted model, the order of the layers on the bolt from bottom to top with
///   the filler washers (<see cref="BoltedAssembly"/>);</item>
/// <item>measuring plan: check dimensions (span, height, member lengths node to node, panel diagonals) and the load steps of the
///   test with the predicted deflection at the load point, elastic and with the bolt slip taken up (<see cref="BoltSlip"/>).</item>
/// </list></summary>
public static class AssemblyGuide
{
    const double Tol = 1e-6;

    public static AssemblyGuideResult Run(Truss t, Materiaal fallback, AnalysisSettings a, SheetSettings? sheets = null)
    {
        sheets ??= new SheetSettings();
        a = a.For(t);
        var c = a.Connections;
        var labels = Naming.MemberLabels(t);
        var roles = Naming.Roles(t);
        var bolt = new BoltSpec(c.BoltDiameter, c.BoltFub >= 1000 ? "10.9" : "8.8");

        BoltedModel? model = null;
        if (t.Dim == 2 && !c.GussetPlates && t.Members.Count > 0)
        {
            var bm = BoltedAssembly.Plan(t, bolt, c);
            if (bm.Problems.Count == 0) model = bm;
        }
        double up(Vec3 p) => t.Dim == 2 ? p.Y : p.Z;

        // ---- support and load test: deflection at the load point
        SlipDeflectionResult? mid = null, worst = null;
        var notes = new List<string>();
        if (t.Loads.Count > 0 && t.SupportsByNode.Count > 0 && t.Members.Count > 0)
        {
            try
            {
                mid = BoltSlip.Run(t, fallback, a, 0.5, labels: labels);
                worst = BoltSlip.Run(t, fallback, a, 1.0, labels: labels);
            }
            catch (InvalidOperationException ex) { notes.Add("Deflection: " + ex.Message); }
        }
        double appliedKg = t.Loads.Values.Sum(v => -(t.Dim == 2 ? v.Y : v.Z)) * 1000 / AnalysisSettings.G;
        double reqKg = t.Eisen?.Massa ?? 0;
        var res = new AssemblyGuideResult
        {
            NodeBolts = model is not null, BoltName = bolt.BoltName, NutName = bolt.NutName, WasherName = bolt.WasherName, SpannerMm = bolt.Head.s,
            HoleMm = Manufacture.HoleDiameter(c), EndMm = Manufacture.EndDistance(c), PitchMm = Manufacture.Pitch(c),
            MeasureNode = mid?.Node ?? "", LimitMm = t.Eisen?.DoorzakMax ?? mid?.LimitMm ?? a.MaxDeflectionMm, RequiredKg = reqKg,
        };
        res.Notes.AddRange(notes);
        res.SupportNodes.AddRange(t.NodeNames.Where(t.SupportsByNode.ContainsKey));

        // ---- parts
        var pieces = Nesting.Pieces(t, fallback, labels, sheets, c);
        foreach (var m in t.Members.OrderBy(m => labels.TryGetValue(m, out var l) ? l : "", StringComparer.Ordinal))
        {
            var p = DesignCheck.ProfileOf(t, m);
            string lab = labels.TryGetValue(m, out var l) ? l : m.ToString();
            double L = t.Length(m) * 1000;
            var mat = p is null ? fallback : DesignCheck.MaterialOf(p, fallback);
            var sp = p is { Project: true } ? Splice.Plan(p, L, sheets, c) : null;
            var mine = pieces.Where(x => x.Member == lab).Select(x => x.Id).ToList();
            if (mine.Count == 0) mine.Add(lab);
            res.Parts.Add(new AssemblyPart(m, lab, roles.TryGetValue(m, out var r) ? r : "", p?.Naam ?? "", mat.IsAlu, L, mine, sp));
        }

        // ---- bolts and washers
        int splitsBouten = res.Parts.Where(x => x.Splice is not null)
                                    .Sum(x => x.Splice!.Splices * 2 * x.Splice.BoltsEachSide * Math.Max(1, DesignCheck.ProfileOf(t, x.Member)?.Pieces ?? 1));
        int perEnd = c.For(t).BoltsPerEnd;
        var atNode = t.NodeNames.ToDictionary(n => n, n => t.Members.Where(m => m.Has(n)).ToList());
        if (model is not null)
        {
            res.Bolts = model.Stacks.Count + splitsBouten;
            res.FillerWashers = model.Stacks.Sum(s => s.Layers.Where(x => x.Member is null)
                                                          .Sum(x => (int)Math.Max(1, Math.Round((x.z1 - x.z0) / Math.Max(bolt.Washer.h, 0.1)))));
        }
        else res.Bolts = t.Members.Count * 2 * perEnd + splitsBouten;
        res.Washers = 2 * res.Bolts;

        // ---- node cards
        var stacks = model?.Stacks.ToDictionary(s => s.Node) ?? new Dictionary<string, BoltStack>();
        foreach (var n in t.NodeNames)
        {
            var mems = atNode[n].Select(m => labels.TryGetValue(m, out var l) ? l : m.ToString()).OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (mems.Count == 0) continue;
            var layers = new List<(string?, double)>();
            double h = 0;
            if (stacks.TryGetValue(n, out var st))
            {
                foreach (var (z0, z1, bm) in st.Layers.OrderBy(x => x.z0))
                    layers.Add((bm is null ? null : labels.TryGetValue(bm.Mem, out var l) ? l : bm.Mem.ToString(), z1 - z0));
                h = st.Height;
            }
            int bouten = model is not null ? (st is not null ? 1 : 0) : mems.Count * perEnd;
            var pos = t.P(n) * 1000;
            res.Nodes.Add(new NodeCard(n, pos, mems, bouten, layers, h, t.SupportsByNode.TryGetValue(n, out var su) ? su : "", t.Loads.ContainsKey(n)));
        }
        if (model is not null)
        {
            var hoog = model.Stacks.OrderByDescending(s => s.Height).FirstOrDefault();
            if (hoog is not null && hoog.Height + 2 * bolt.Washer.h + bolt.Nut.m + 2 * bolt.Pitch > bolt.Length)
                res.Notes.Add($"The highest stack (node {hoog.Node}) is {hoog.Height:0.#} mm: the bolts must be at least " +
                              $"{BoltSpec.StandardLengths.FirstOrDefault(L => bolt.MaxStack(L) >= hoog.Height, bolt.MaxLength):0} mm long.");
        }

        // ---- assembly order
        Steps(t, res, labels, roles, up);

        // ---- check dimensions
        var all = t.NodeNames.Select(t.P).ToList();
        if (all.Count >= 2)
        {
            if (t.SupportsByNode.Count >= 2)
            {
                var sup = t.SupportsByNode.Keys.Select(t.P).OrderBy(p => p.X).ToList();
                res.Dimensions.Add(("span", "", (sup[^1] - sup[0]).Length * 1000));
            }
            res.Dimensions.Add(("total length", "", (all.Max(p => p.X) - all.Min(p => p.X)) * 1000));
            res.Dimensions.Add(("total height", "", (all.Max(up) - all.Min(up)) * 1000));
            if (t.Dim == 3) res.Dimensions.Add(("total width", "", (all.Max(p => p.Y) - all.Min(p => p.Y)) * 1000));
            res.Dimensions.AddRange(Diagonals(t, up));
        }

        // ---- load steps
        if (mid is not null)
        {
            double basis = reqKg > 0 ? reqKg : appliedKg;
            // the slip is taken up as soon as the bolts bear (a small load), the elastic part grows with the load
            double half = Math.Max(Math.Abs(mid.WithSlipMm) - Math.Abs(mid.ElasticMm), 0);
            double full = Math.Max(Math.Abs((worst ?? mid).WithSlipMm) - Math.Abs(mid.ElasticMm), half);
            double perKg = appliedKg > 1e-9 ? Math.Abs(mid.ElasticMm) / appliedKg : 0;
            foreach (double f in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 })
            {
                double kg = f * basis, el = perKg * kg;
                res.LoadSteps.Add(new LoadStepPlan(kg, el, f == 0 ? 0 : el + half, f == 0 ? 0 : el + full));
            }
            if (Math.Abs(appliedKg - basis) > 0.5)
                res.Notes.Add($"The deflection per kg is from the load on the drawing ({appliedKg:0.#} kg) and scaled linearly to the load steps; self-weight and bolt slip are included.");
        }
        return res;
    }

    /// <summary>Assembly order. Per truss plane (2D: one): the bottom chord, the web from left to right, the top chord; in 3D the
    /// planes are connected last. Spliced members are pre-assembled first.</summary>
    static void Steps(Truss t, AssemblyGuideResult res, Dictionary<Member, string> labels, Dictionary<Member, string> roles, Func<Vec3, double> up)
    {
        string L(Member m) => labels.TryGetValue(m, out var l) ? l : m.ToString();
        double Mx(Member m) => (t.P(m.A).X + t.P(m.B).X) / 2;
        int no = 1;
        var splices = res.Parts.Where(p => p.Splice is not null).Select(p => p.Label).ToList();
        if (splices.Count > 0)
            res.Steps.Add(new AssemblyStep(no++, "Splice the long members",
                "Lay the parts of each long member in line, butt to butt, and bolt the splice plate over the joint. Check the length node to node " +
                "before bolting the member into the truss.", splices));
        var gedaan = new HashSet<Member>();
        IEnumerable<IGrouping<double, Member>> vlakken = t.Dim == 2
            ? t.Members.GroupBy(_ => 0.0)
            : t.Members.Where(m => Math.Abs(t.P(m.A).Y - t.P(m.B).Y) < Tol).GroupBy(m => Math.Round(t.P(m.A).Y, 6)).OrderBy(g => g.Key);
        foreach (var vlak in vlakken)
        {
            var mems = vlak.ToList();
            // 3D: the plane as a 2D truss (x, z), so the chords are found as in 2D
            var rol = roles;
            if (t.Dim == 3)
            {
                var t2 = new Truss(2);
                foreach (var n in mems.SelectMany(m => new[] { m.A, m.B }).Distinct()) { var q = t.P(n); t2.AddNode(n, q.X, q.Z); }
                foreach (var m in mems) t2.AddMember(m.A, m.B);
                foreach (var n in t2.NodeNames.Where(t.SupportsByNode.ContainsKey)) t2.AddSupport(n, "scharnier");
                var r2 = Naming.Roles(t2);
                rol = mems.ToDictionary(m => m, m => r2.FirstOrDefault(kv => kv.Key.Has(m.A) && kv.Key.Has(m.B)).Value ?? "");
            }
            bool Onder(Member m) => rol.GetValueOrDefault(m) == "BC";
            bool Boven(Member m) => rol.GetValueOrDefault(m) == "TC";
            double? waar = t.Dim == 2 ? null : vlak.Key * 1000;
            var onder = mems.Where(Onder).OrderBy(Mx).ToList();
            var web = mems.Where(m => !Onder(m) && !Boven(m)).OrderBy(Mx).ThenBy(m => (up(t.P(m.A)) + up(t.P(m.B))) / 2).ToList();
            var boven = mems.Where(Boven).OrderBy(Mx).ToList();
            if (onder.Count > 0)
                res.Steps.Add(new AssemblyStep(no++, "Bottom chord",
                    "Lay the bottom chord flat on the table on the drawing (scale 1:1 or with the node coordinates) and fix the support nodes. " +
                    "Put the bolts in by hand, do not tighten yet.", onder.Select(L).ToList()) { PlaneY = waar });
            if (web.Count > 0)
                res.Steps.Add(new AssemblyStep(no++, "Web members from left to right",
                    "Add the verticals and diagonals panel by panel from left to right, in the layer order of the node cards. Each panel forms a " +
                    "triangle with the chord, so the truss keeps its shape while you work.", web.Select(L).ToList()) { PlaneY = waar });
            if (boven.Count > 0)
                res.Steps.Add(new AssemblyStep(no++, "Top chord",
                    "Place the top chord on the web members and put in the bolts of every node.", boven.Select(L).ToList()) { PlaneY = waar });
            gedaan.UnionWith(mems);
        }
        var rest = t.Members.Where(m => !gedaan.Contains(m)).ToList();
        if (rest.Count > 0)
        {
            var dwars = rest.Where(m => roles.GetValueOrDefault(m) == "P").OrderBy(Mx).ToList();
            var verband = rest.Where(m => roles.GetValueOrDefault(m) != "P").OrderBy(Mx).ToList();
            if (dwars.Count > 0)
                res.Steps.Add(new AssemblyStep(no++, "Connect the truss planes",
                    "Stand the plane trusses up at their distance and connect them with the cross members, first at the supports, then towards the middle.",
                    dwars.Select(L).ToList()));
            if (verband.Count > 0)
                res.Steps.Add(new AssemblyStep(no++, "Bracing between the planes",
                    "Add the bracing between the planes; it keeps the truss square. Measure both diagonals of each braced panel before tightening.",
                    verband.Select(L).ToList()));
        }
        res.Steps.Add(new AssemblyStep(no, "Check and tighten",
            "Measure the check dimensions of the measuring plan with everything hand-tight. Within tolerance: tighten every bolt snug (firmly by hand " +
            "with a normal spanner, not preloaded), working from the middle to the ends. Check the dimensions again afterwards.", new List<string>()));
    }

    /// <summary>Both diagonals of the quadrilateral panels between two verticals (or between a vertical and the next one), as a check
    /// that the truss is square; in 3D also the diagonals of the rectangle between the two planes at the supports.</summary>
    static IEnumerable<(string, string, double)> Diagonals(Truss t, Func<Vec3, double> up)
    {
        var uit = new List<(string, string, double)>();
        // the first and the last panel: nodes on the outline at the left and right end
        var pts = t.NodeNames.ToDictionary(n => n, t.P);
        if (pts.Count < 4) return uit;
        double xmin = pts.Values.Min(p => p.X), xmax = pts.Values.Max(p => p.X);
        string? Hoek(bool rechts, bool boven) => pts.Where(kv => Math.Abs(kv.Value.X - (rechts ? xmax : xmin)) < 1e-6)
            .OrderBy(kv => boven ? -up(kv.Value) : up(kv.Value)).ThenBy(kv => kv.Value.Y).Select(kv => kv.Key).FirstOrDefault();
        string? lo = Hoek(false, false), lb = Hoek(false, true), ro = Hoek(true, false), rb = Hoek(true, true);
        if (lo is not null && rb is not null && lo != rb) uit.Add(("diagonal", $"{lo} - {rb}", (pts[rb] - pts[lo]).Length * 1000));
        if (lb is not null && ro is not null && lb != ro && lb != lo && ro != rb) uit.Add(("diagonal", $"{lb} - {ro}", (pts[ro] - pts[lb]).Length * 1000));
        if (t.Dim == 3)
        {
            var sup = t.SupportsByNode.Keys.Select(n => (n, p: pts[n])).OrderBy(x => x.p.X).ThenBy(x => x.p.Y).ToList();
            if (sup.Count >= 4)
            {
                var a = sup[0]; var d = sup[^1];
                var b = sup.Where(x => Math.Abs(x.p.X - a.p.X) < 1e-6).OrderByDescending(x => x.p.Y).First();
                var cc = sup.Where(x => Math.Abs(x.p.X - d.p.X) < 1e-6).OrderBy(x => x.p.Y).First();
                if (a.n != d.n) uit.Add(("diagonal", $"{a.n} - {d.n}", (d.p - a.p).Length * 1000));
                if (b.n != cc.n && b.n != a.n) uit.Add(("diagonal", $"{b.n} - {cc.n}", (cc.p - b.p).Length * 1000));
            }
        }
        return uit;
    }
}
