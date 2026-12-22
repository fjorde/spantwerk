using System.Diagnostics;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>One generated and optimized design.</summary>
public record GeneratedDesign(int Index, string Pattern, string Shape, string Description, OptimizerResult Result)
{
    public Truss Model => Result.Model;
    public DesignResult? Design => Result.Design;
    /// <summary>αcr of the lowest global buckling mode under the design load (quick analysis, one element per member, semi-rigid
    /// joints); null when not checked (more than <see cref="DesignGenerator.SwayMaxMembers"/> members, or a large design outside the
    /// <see cref="DesignGenerator.SwayTop"/> lightest) or no global mode.</summary>
    public double? AlphaCrGlobal { get; init; }
    /// <summary>Carries the load with the safety factor, stays within the deflection limit and does not buckle as a whole below the
    /// design load (αcr,global &gt; 1).</summary>
    public bool Valid => Result.Valid && Result.Design!.DeflectionOk && !(AlphaCrGlobal <= 1.0);
    public double Mass => Result.Design?.TotalMass ?? double.MaxValue;
    /// <summary>Booklet score: predicted failure load / own weight.</summary>
    public double Efficiency => Result.Design?.Efficiency ?? 0;
    /// <summary>Estimated cost [€] (<see cref="CostEstimate"/>); only filled in when the designs are ranked by cost. A design whose
    /// cost cannot be estimated gets double.MaxValue, so it ends up last.</summary>
    public double? Cost { get; init; }
    /// <summary>The same design with its cost estimated again (after the profiles changed).</summary>
    public GeneratedDesign WithCost(Materiaal fallback, AnalysisSettings a, CostSettings prices, SheetSettings? sheets)
    {
        try { return this with { Cost = CostEstimate.Run(Model, fallback, a, prices, sheets).Total }; }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { return this with { Cost = double.MaxValue }; }
    }
    /// <summary>Lower is better: the cost when it was estimated, else own mass or minus the booklet score.</summary>
    public double Rank(bool byEfficiency) => Cost ?? (byEfficiency ? -Efficiency : Mass);
}

/// <summary>Progress of a generator run (reported after every design).</summary>
public record GeneratorProgress(int Done, int Total, int Valid, GeneratedDesign Latest, GeneratedDesign? Best, bool NewBest, TimeSpan Elapsed)
{
    public TimeSpan Remaining => Done == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(Elapsed.TotalSeconds / Done * (Total - Done));
}

/// <summary>Design generator ("simulations"): builds many different trusses for a project — web pattern (Pratt, Howe, Warren,
/// Warren with verticals, X-braced), chord shape (flat, gable, arch / tapered), span, heights, number of panels and legs —
/// checks them against the build space and free space, optimizes the profiles of each (lightest steel / aluminium profile per
/// member, one sheet thickness per metal) on all processor cores, and ranks the valid ones by own mass.</summary>
public static class DesignGenerator
{
    public static readonly string[] Patterns = { "Pratt", "Howe", "Warren", "Warren + verticals", "X-braced" };
    /// <summary>Designs up to this many members get the quick global buckling check (a few ms in 2D, under a second for Octatube 3D).
    /// The member check alone let designs through that buckle as a whole: Octatube 3D at αcr 0.21.</summary>
    public static int SwayMaxMembers { get; set; } = 200;
    /// <summary>Up to this many members every valid design is checked for global buckling as soon as it is optimized.</summary>
    public const int SwayAllMembers = 60;
    /// <summary>Larger designs (3D, up to <see cref="SwayMaxMembers"/>) are checked after the run, lightest first, until this many
    /// have passed: checking all of them cost minutes, and only the top of the list is ever built.</summary>
    public static int SwayTop { get; set; } = 10;
    const double G = 9.81;

    public record Layout(string Pattern, string Shape, string Description, Truss Model);

    /// <summary>Which KUBO legs to generate: both, only single legs (3 or 4), or only braced tower legs.</summary>
    public enum LegMode { All, SingleLegs, Towers }

    /// <summary>Smallest depth of the KUBO roof truss [m] and shortest member [m] (realism: room for the bolts, no tiny members).</summary>
    public const double KuboMinDepth = 0.10, KuboMinMember = 0.10;

    // ------------------------------------------------------------------ building blocks
    internal static void Web(Truss t, IReadOnlyList<string> bot, IReadOnlyList<string> top, string pattern, int mid, int firstVertical = 0)
    {
        int n = bot.Count - 1;
        bool alleVert = pattern is "Pratt" or "Howe" or "Warren + verticals" or "X-braced";
        for (int i = firstVertical; i <= n; i++)
            if (alleVert || i == 0 || i == n) t.AddMember(bot[i], top[i]);
        for (int i = 0; i < n; i++)
        {
            switch (pattern)
            {
                case "Pratt":
                    if (i < mid) t.AddMember(top[i], bot[i + 1]); else t.AddMember(bot[i], top[i + 1]);
                    break;
                case "Howe":
                    if (i < mid) t.AddMember(bot[i], top[i + 1]); else t.AddMember(top[i], bot[i + 1]);
                    break;
                case "X-braced":
                    t.AddMember(top[i], bot[i + 1]);
                    t.AddMember(bot[i], top[i + 1]);
                    break;
                default:      // Warren (alternating)
                    if (i % 2 == 0) t.AddMember(bot[i], top[i + 1]); else t.AddMember(top[i], bot[i + 1]);
                    break;
            }
        }
    }

    internal static double ShapeFactor(string shape, double s)
    {
        // s = 0 at the end(s), 1 at the high point
        s = Math.Clamp(s, 0, 1);
        return shape switch
        {
            "gable" => 0.4 + 0.6 * s,
            "arch" => 0.4 + 0.6 * Math.Sqrt(1 - (1 - s) * (1 - s)),
            "tapered" => 0.4 + 0.6 * s,
            _ => 1.0,
        };
    }

    // ------------------------------------------------------------------ KUBO: roof truss on legs over the free space
    /// <param name="torenVelden">0 = single legs (benen = 3 or 4); > 0 = braced tower legs with this many panels, standing on the full
    /// width of each base plate (outer edge of the pallet to the end of the truss), so no extra slanting leg is needed.</param>
    /// <param name="hoekschoren">Towers only: a corner brace from the top of each outer tower post to the top chord end of the roof
    /// truss, so the roof truss is held at two nodes per tower (a stiff corner instead of a hinge).</param>
    /// <param name="kruisKoppel">&gt; 0 = cross bracing ("dubbel schoorvak"): every tower panel X-braced, with coupling beams
    /// between the crosses; with two panels the coupling beam lies at this fraction of the tower height.</param>
    public static Truss Kubo(Requirements e, string pattern, string shape, double span, double hOnder, double dh, int velden, int benen, int torenVelden = 0,
                             bool hoekschoren = false, double kruisKoppel = 0)
    {
        double P = e.Pallet.Breedte, m = e.Massa;
        var t = new Truss(2);
        double xl = (P - span) / 2, xr = xl + span, midden = P / 2;
        bool binnen = e.TubeInside;
        // half width of the middle panel: 125 mm (tube hung below), or the tube radius + 20 mm play when the tube lies inside
        double gat = binnen ? e.Cirkels[0].D / 2 + 0.02 : 0.125;
        if (binnen && torenVelden > 0 && !hoekschoren)
            throw new InvalidOperationException("open middle panel: each half needs a corner brace to its tower");
        var (k, N) = KuboRoof(t, e, pattern, shape, xl, xr, midden, hOnder, dh, velden, velden);
        if (torenVelden > 0)
        {
            Toren(t, "L", 0.0, "B0", torenVelden, kruisKoppel);
            Toren(t, "R", P, $"B{N}", torenVelden, kruisKoppel);
            if (hoekschoren)
            {
                t.AddMember($"LP{torenVelden}", "T0");
                t.AddMember($"RP{torenVelden}", $"T{N}");
            }
        }
        else
        {
            t.AddNode("V1", xl, 0); t.AddNode("V2", xr, 0); t.AddNode("V3", 0, 0);
            t.AddMember("V1", "B0"); t.AddMember("V2", $"B{N}"); t.AddMember("V3", "B0");
            foreach (var v in new[] { "V1", "V2", "V3" }) t.AddSupport(v, "scharnier");
            if (binnen) t.AddMember("V3", "T0");      // open middle panel: the left half must not turn about B0
        }
        if (torenVelden == 0 && benen >= 4)
        {
            t.AddNode("V4", P, 0);
            t.AddMember("V4", $"B{N}");
            t.AddSupport("V4", "scharnier");
            if (binnen) t.AddMember("V4", $"T{N}");
        }
        TubeLoad(t, m, k);
        return t;
    }

    /// <summary>The KUBO roof truss from <paramref name="xl"/> to <paramref name="xr"/>: <paramref name="kL"/> panels left of the middle
    /// panel around the tube (at <paramref name="midden"/>) and <paramref name="kR"/> right of it, nodes B0.. (bottom) and T0.. (top).
    /// Returns k (index of the left load node) and N (index of the last node).</summary>
    static (int k, int N) KuboRoof(Truss t, Requirements e, string pattern, string shape, double xl, double xr, double midden,
                                    double hOnder, double dh, int kL, int kR)
    {
        bool binnen = e.TubeInside;
        double gat = binnen ? e.Cirkels[0].D / 2 + 0.02 : 0.125;
        int k = Math.Max(1, kL), kr = Math.Max(1, kR);
        var xs = new List<double>();
        for (int i = 0; i <= k; i++) xs.Add(xl + (midden - gat - xl) * i / k);
        for (int i = 0; i <= kr; i++) xs.Add(midden + gat + (xr - midden - gat) * i / kr);
        int N = xs.Count - 1;
        var bot = new List<string>();
        var top = new List<string>();
        for (int i = 0; i <= N; i++)
        {
            double half = xs[i] <= midden ? midden - xl : xr - midden;
            double s = 1 - Math.Abs(xs[i] - midden) / Math.Max(half, 1e-9);
            t.AddNode($"B{i}", xs[i], hOnder);
            t.AddNode($"T{i}", xs[i], hOnder + dh * ShapeFactor(shape, s));
            bot.Add($"B{i}");
            top.Add($"T{i}");
        }
        for (int i = 0; i < N; i++) { t.AddMember(bot[i], bot[i + 1]); t.AddMember(top[i], top[i + 1]); }
        Web(t, bot, top, pattern, k);
        if (t.FindMember(bot[k], top[k]) is null) t.AddMember(bot[k], top[k]);              // the load nodes always get a vertical
        if (t.FindMember(bot[k + 1], top[k + 1]) is null) t.AddMember(bot[k + 1], top[k + 1]);
        if (binnen)
        {
            OpenPanel(t, bot[k], bot[k + 1], top[k], top[k + 1]);
            StiffenOpenPanel(t, bot[k], bot[k + 1], top[k], top[k + 1], top[Math.Max(0, k - 1)], top[Math.Min(N, k + 2)], OverTubeHeight(e));
            Saddle(t, e, bot[k], bot[k + 1]);
        }
        return (k, N);
    }

    /// <summary>Name of the saddle node the heating element rests on.</summary>
    public const string SaddleNode = "Z";

    /// <summary>Holds the heating element in the truss: a saddle node right under it (6 mm below the tube) on two struts from the
    /// bottom chord nodes beside it, so the tube rests on the truss instead of floating in the open panel. With the verticals
    /// beside it (20 mm play) and the horizontal of the truss over it, the tube is boxed in on all four sides. The saddle must lie
    /// at least 50 mm above the bottom chord (otherwise the struts are nearly in line with the chord and cannot carry it).</summary>
    internal static void Saddle(Truss t, Requirements e, string bL, string bR)
    {
        var c = e.Cirkels[0];
        double y = Templates.PyRound(c.Y - c.D / 2 - 0.006, 3);
        double yB = t.Dim == 3 ? t.P(bL).Z : t.P(bL).Y;
        if (y - yB < 0.05 - 1e-9) throw new InvalidOperationException("no room for a saddle under the tube");
        t.AddNode(SaddleNode, c.X, y);
        t.AddMember(bL, SaddleNode);
        t.AddMember(bR, SaddleNode);
    }

    /// <summary>The test load: all on the saddle when the tube rests on one, otherwise half on each load node.</summary>
    static void TubeLoad(Truss t, double massa, int k)
    {
        double F = massa * G / 1000.0;
        if (t.HasNode(SaddleNode)) { t.AddLoad(SaddleNode, 0, -F); return; }
        t.AddLoad($"B{k}", 0, -F / 2);
        t.AddLoad($"B{k + 1}", 0, -F / 2);
    }

    /// <summary>KUBO on the outer bolts (one support point per side): the roof truss spans the free space, which lies from
    /// <paramref name="x0"/> to x0 + 900 mm, and on each side a braced wall fills the room between the pallet edge and the free
    /// space. Each wall narrows to its bolt at the bottom (a triangle on the bolt) and rises as a zigzag of
    /// <paramref name="wandVelden"/> panels (no horizontals, so even the 52.5 mm wall beside a free space on the bolt can be built
    /// with members of at least 100 mm) up to the truss end, and a top node tied to both chord ends. With <paramref name="kruis"/>
    /// the walls are cross braced instead ("dubbel schoorvak"): X-crosses stacked with a coupling beam between them, which needs
    /// walls of at least 100 mm.</summary>
    public static Truss KuboOnBolts(Requirements e, string pattern, string shape, double x0, double hOnder, double dh, int velden, int wandVelden,
                                    bool kruis = false)
    {
        var vr = e.VrijeRuimtes[0];
        var gp = e.Grondplaten.OrderBy(Requirements.Mid).ToList();
        double xl = x0, xr = x0 + (vr.X1 - vr.X0), xsL = Requirements.Mid(gp[0]), xsR = Requirements.Mid(gp[^1]);
        double xoL = e.Bouwruimte.X0, xoR = e.Bouwruimte.X1;
        if (xsL > xl + 1e-9 || xsR < xr - 1e-9) throw new InvalidOperationException("the free space must lie between the bolts");
        double midden = e.Cirkels.Count > 0 ? e.Cirkels[0].X : e.Pallet.Breedte / 2;
        double gat = e.TubeInside ? e.Cirkels[0].D / 2 + 0.02 : 0.125;
        // panels per half in proportion to its length, so a free space to one side still gives panels of similar size
        double lenL = midden - gat - xl, lenR = xr - midden - gat;
        if (lenL < KuboMinMember || lenR < KuboMinMember) throw new InvalidOperationException("tube too close to the wall");
        double gem = (lenL + lenR) / 2;
        int kL = Math.Max(1, (int)Math.Round(velden * lenL / gem)), kR = Math.Max(1, (int)Math.Round(velden * lenR / gem));
        var t = new Truss(2);
        var (k, N) = KuboRoof(t, e, pattern, shape, xl, xr, midden, hOnder, dh, kL, kR);
        Wall(t, "L", xoL, xl, xsL, "B0", "T0", wandVelden, kruis);
        Wall(t, "R", xoR, xr, xsR, $"B{N}", $"T{N}", wandVelden, kruis);
        TubeLoad(t, e.Massa, k);
        t.Eisen = e.Clone();                                    // the free space where this design leaves it
        var v = t.Eisen.VrijeRuimtes[0];
        (v.X0, v.X1) = (xl, xr);
        return t;
    }

    /// <summary>Braced wall between the pallet edge <paramref name="xo"/> and the free space face <paramref name="xi"/> on one bolt
    /// at <paramref name="xs"/>: inner nodes {pre}I1.. on the face (the top one is the truss end <paramref name="bEnd"/>), outer nodes
    /// {pre}O1.. on the pallet edge half a panel lower, zigzag diagonals between them, posts along both lines, a triangle down to the
    /// bolt {pre}S and an outer top node halfway up the end panel tied to <paramref name="bEnd"/> and the top chord end <paramref name="tEnd"/>.</summary>
    /// With <paramref name="kruis"/> the outer nodes lie level with the inner ones, every panel gets both diagonals (an X) and a
    /// coupling beam closes each cross: the posts buckle over one panel and the wall is stiffer in shear.
    static void Wall(Truss t, string pre, double xo, double xi, double xs, string bEnd, string tEnd, int velden, bool kruis = false)
    {
        int q = Math.Max(1, velden);
        double H = t.P(bEnd).Y;
        string S = $"{pre}S";
        string O(int j) => $"{pre}O{j}";
        string I(int j) => j == q ? bEnd : $"{pre}I{j}";
        t.AddNode(S, xs, 0);
        for (int j = 1; j <= q; j++)
        {
            t.AddNode(O(j), xo, kruis ? H * j / q : H * (j - 0.5) / q);
            if (j < q) t.AddNode(I(j), xi, H * j / q);
        }
        t.AddMember(S, O(1));
        t.AddMember(S, I(1));
        t.AddMember(O(1), I(1));
        for (int j = 1; j < q; j++)
        {
            t.AddMember(O(j), O(j + 1));
            t.AddMember(I(j), I(j + 1));
            t.AddMember(I(j), O(j + 1));
            if (kruis) t.AddMember(O(j), I(j + 1));
            t.AddMember(O(j + 1), I(j + 1));
        }
        // top of the wall: an outer node halfway up the truss end panel, tied to both chord ends (a stiff corner; a single brace
        // from O(q) to the top chord would be longer than one 50 cm strip)
        string top = $"{pre}O{q + 1}";
        t.AddNode(top, xo, (H + t.P(tEnd).Y) / 2);
        t.AddMember(O(q), top);
        t.AddMember(top, bEnd);
        t.AddMember(top, tEnd);
        t.AddSupport(S, "scharnier");
    }

    /// <summary>KUBO with the tube inside: no diagonal in the middle panel (it would pass through the heating element). The two
    /// halves are each held by their own legs / towers and joined by the two chords.</summary>
    internal static void OpenPanel(Truss t, string b0, string b1, string t0, string t1)
    {
        foreach (var (a, b) in new[] { (b0, t1), (t0, b1) })
            if (t.FindMember(a, b) is Member m) t.RemoveMember(m);
    }

    /// <summary>Height [m] of the small truss over the tube: just above the heating element.</summary>
    public static double OverTubeHeight(Requirements e) => Templates.PyRound(e.Cirkels[0].Y + e.Cirkels[0].D / 2 + 0.006, 3);

    /// <summary>Makes the open middle panel stiff for a one-sided load: a shallow truss over the tube between the two verticals
    /// (nodes ML / MR at height yM, a horizontal and two crossing diagonals up to the top chord), tied into each half with a
    /// member to the next top chord node. Without it the panel passes no shear (no diagonal can go through the tube), so a load on
    /// one side is carried by that half alone. The verticals must reach at least KuboMinMember above yM.</summary>
    internal static void StiffenOpenPanel(Truss t, string bL, string bR, string tL, string tR, string tLL, string tRR, double yM)
    {
        double y(string n) => t.Dim == 3 ? t.P(n).Z : t.P(n).Y;
        if (y(tL) - yM < KuboMinMember - 1e-9 || y(tR) - yM < KuboMinMember - 1e-9)
            throw new InvalidOperationException("no room for the truss over the tube");
        foreach (var (a, b) in new[] { (bL, tL), (bR, tR) })
            while (t.FindMember(a, b) is Member m) t.RemoveMember(m);
        t.AddNode("ML", t.P(bL).X, yM);
        t.AddNode("MR", t.P(bR).X, yM);
        t.AddMember(bL, "ML"); t.AddMember("ML", tL);
        t.AddMember(bR, "MR"); t.AddMember("MR", tR);
        t.AddMember("ML", "MR");
        t.AddMember("ML", tR); t.AddMember("MR", tL);
        t.AddMember("ML", tLL); t.AddMember("MR", tRR);
    }

    /// <summary>Braced tower leg: an outer post at <paramref name="xBuiten"/> and an inner post under the truss end node, both on the
    /// base plate, with horizontals and alternating diagonals in <paramref name="velden"/> panels.</summary>
    static void Toren(Truss t, string pre, double xBuiten, string binnenTop, int velden, double koppel = 0)
    {
        var top = t.P(binnenTop);
        double xb = top.X, h = top.Y;
        bool kruis = koppel > 0;
        if (kruis && (velden < 2 || koppel >= 1)) throw new ArgumentException("cross bracing needs a tower of at least two panels");
        for (int i = 0; i <= velden; i++)
        {
            double y = kruis && velden == 2 && i == 1 ? h * koppel : h * i / velden;
            t.AddNode($"{pre}P{i}", xBuiten, y);
            if (i < velden) t.AddNode($"{pre}Q{i}", xb, y);
        }
        string Q(int i) => i == velden ? binnenTop : $"{pre}Q{i}";
        for (int i = 0; i < velden; i++)
        {
            t.AddMember($"{pre}P{i}", $"{pre}P{i + 1}");
            t.AddMember(Q(i), Q(i + 1));
            if (i > 0) t.AddMember($"{pre}P{i}", Q(i));
            if (kruis) { t.AddMember($"{pre}P{i}", Q(i + 1)); t.AddMember(Q(i), $"{pre}P{i + 1}"); }
            else if (i % 2 == 0) t.AddMember($"{pre}P{i}", Q(i + 1)); else t.AddMember(Q(i), $"{pre}P{i + 1}");
        }
        t.AddMember($"{pre}P{velden}", binnenTop);
        t.AddSupport($"{pre}P0", "scharnier");
        t.AddSupport(Q(0), "scharnier");
    }

    // ------------------------------------------------------------------ Octatube: roof with a cantilever
    public static Truss Octatube(Requirements e, string pattern, string shape, double xLinks, double xSteun, double hOnder, double dh, int velden)
    {
        var t = new Truss(2);
        double xTip = e.Lastpunt.X;
        int k = Math.Max(1, velden);
        var xs = new List<double>();
        for (int i = 0; i <= k; i++) xs.Add(xLinks + (xSteun - xLinks) * i / k);
        xs.Add(xTip);
        int N = xs.Count - 1;
        var bot = new List<string>();
        var top = new List<string>();
        for (int i = 0; i <= N; i++)
        {
            // tapered: full height over the support, lower towards both ends
            double s = xs[i] <= xSteun ? 0.5 + 0.5 * (xs[i] - xLinks) / Math.Max(xSteun - xLinks, 1e-9) : 0.0;
            t.AddNode($"B{i}", xs[i], hOnder);
            t.AddNode($"T{i}", xs[i], hOnder + dh * (shape == "flat" ? 1.0 : ShapeFactor("tapered", s)));
            bot.Add($"B{i}");
            top.Add($"T{i}");
        }
        for (int i = 0; i < N; i++) { t.AddMember(bot[i], bot[i + 1]); t.AddMember(top[i], top[i + 1]); }
        // cantilever: hogging moment, so 'Pratt' puts the diagonals in tension towards the support
        Web(t, bot, top, pattern, pattern == "Howe" ? 0 : N);
        t.AddMember(bot[k], top[k]);
        // the two left legs stand on the ends of the left base plate (not only xLinks apart): an A-frame as wide as the plate
        // allows. With the feet 30 mm apart the whole roof swayed sideways (αcr 0.12 in 3D, 0.2 with the earlier optimizer).
        double xVoet = e.Grondplaten.Count > 0 ? Math.Max(xLinks, e.Grondplaten.OrderBy(g => g.X0).First().X1 - 0.01) : xLinks;
        t.AddNode("V1", xVoet, 0); t.AddNode("V3", 0, 0); t.AddNode("V2", xSteun, 0);
        t.AddMember("V1", "B0"); t.AddMember("V3", "B0"); t.AddMember("V2", $"B{k}");
        foreach (var v in new[] { "V1", "V2", "V3" }) t.AddSupport(v, "scharnier");
        t.AddLoad($"B{N}", 0, -e.Massa * G / 1000.0);
        return t;
    }

    // ------------------------------------------------------------------ Mammoet: tower with a jib
    public static Truss Mammoet(Requirements e, string pattern, string shape, double hoogte, double jibH, int veldenToren, int veldenJib)
    {
        var gp = e.Grondplaten[0];
        double basis = gp.X1 - gp.X0, reik = e.Lastpunt.X - gp.X1;
        var t = new Truss(2);
        int n = Math.Max(1, veldenToren);
        for (int k = 0; k <= n; k++)
        {
            double y = hoogte * k / n;
            t.AddNode($"L{k}", 0, y);
            t.AddNode($"R{k}", basis, y);
        }
        for (int k = 0; k < n; k++)
        {
            t.AddMember($"L{k}", $"L{k + 1}");
            t.AddMember($"R{k}", $"R{k + 1}");
            t.AddMember($"L{k}", $"R{k}");
            bool zig = pattern is "Warren" or "Warren + verticals";
            if (pattern == "X-braced") { t.AddMember($"L{k}", $"R{k + 1}"); t.AddMember($"R{k}", $"L{k + 1}"); }
            else if (!zig || k % 2 == 0) t.AddMember($"L{k}", $"R{k + 1}");
            else t.AddMember($"R{k}", $"L{k + 1}");
        }
        t.AddMember($"L{n}", $"R{n}");
        t.AddNode("U0", 0, hoogte + jibH);
        t.AddNode("U1", basis, hoogte + jibH);
        t.AddMember($"L{n}", "U0"); t.AddMember($"R{n}", "U1"); t.AddMember("U0", "U1"); t.AddMember($"L{n}", "U1");
        int m = Math.Max(1, veldenJib);
        var bot = new List<string> { $"R{n}" };
        var top = new List<string> { "U1" };
        for (int i = 1; i <= m; i++)
        {
            double x = basis + reik * i / m;
            double s = 1 - (double)i / m;                        // tapered: lower towards the tip
            t.AddNode($"J{i}", x, hoogte);
            t.AddNode($"W{i}", x, hoogte + jibH * (shape == "flat" ? 1.0 : ShapeFactor("tapered", s)));
            bot.Add($"J{i}");
            top.Add($"W{i}");
        }
        for (int i = 0; i < m; i++) { t.AddMember(bot[i], bot[i + 1]); t.AddMember(top[i], top[i + 1]); }
        Web(t, bot, top, pattern, pattern == "Howe" ? 0 : m, firstVertical: 1);
        t.AddMember(bot[m], top[m]);
        t.AddSupport("L0", "scharnier");
        t.AddSupport("R0", "rol-horizontaal");
        t.AddLoad($"J{m}", 0, -e.Massa * G / 1000.0);
        if (gp.X0 != 0.0)
            foreach (var kv in t.Nodes.ToList()) t.MoveNode(kv.Key, kv.Value + new Vec3(gp.X0, 0, 0));
        return t;
    }

    // ------------------------------------------------------------------ 3D: two truss planes with purlins and bracing
    /// <summary>Distances between the two truss planes [m]. Project rule: the base plates have M10 bolts in a 250 × 250 mm square,
    /// so both planes must stand on that plate (at most 250 mm apart, centred on the bolt square).</summary>
    public static double[] PlaneSpacings(int level) => level switch { 1 => new[] { 0.25 }, 2 => new[] { 0.20, 0.25 }, _ => new[] { 0.15, 0.20, 0.25 } };

    /// <summary>2D layout -> 3D structure: two planes <paramref name="spacing"/> apart (centred on the pallet depth and the bolt square),
    /// purlins and the minimal bracing for lateral stability, every support bolted (fixed in x, y and z), and the test load
    /// shared by both planes (the KUBO heating element / the carabiner hangs between them).</summary>
    public static Truss To3D(Truss t2, double spacing, int planes = 2)
    {
        var (t3, _) = Spanten3D.Maak(t2, planes, Enumerable.Repeat(spacing, planes - 1).ToList(), verband: false);
        foreach (var n in t3.SupportsByNode.Keys.ToList()) t3.SupportsByNode[n] = "kogel";
        foreach (var k in t3.Loads.Keys.ToList()) t3.Loads[k] = t3.Loads[k] * (1.0 / planes);
        double diepte = t2.Eisen?.Pallet.Diepte ?? 0.8;
        double dy = diepte / 2 - spacing * (planes - 1) / 2;          // centre the planes on the pallet (and the bolt square)
        foreach (var kv in t3.Nodes.ToList()) t3.MoveNode(kv.Key, kv.Value + new Vec3(0, dy, 0));
        t3.Eisen = t2.Eisen?.Clone();
        // lateral members: purlins between the planes first, then diagonal bracing in the chord, web and leg 'planes' -
        // only members that stay out of the free space and the load shape, and only as many as needed for stability
        string N(string n, int k) => k == 0 ? n : $"{n}_{k}";
        var kand = new List<(string soort, string a, string b)>();
        for (int k = 0; k + 1 < planes; k++)
        {
            foreach (var n in t2.NodeNames.Where(n => !t2.SupportsByNode.ContainsKey(n)).OrderByDescending(n => t2.P(n).Y).ThenBy(n => t2.P(n).X))
                kand.Add(("gording", N(n, k), N(n, k + 1)));
            foreach (var m in t2.Members.OrderByDescending(m => Math.Min(t2.P(m.A).Y, t2.P(m.B).Y)).ThenBy(m => t2.Length(m)))
            {
                kand.Add(("verband", N(m.A, k), N(m.B, k + 1)));
                kand.Add(("verband", N(m.B, k), N(m.A, k + 1)));
            }
        }
        kand = kand.Where(c => t3.HasNode(c.a) && t3.HasNode(c.b) && AutoMembers.Allowed(t3, c.a, c.b)).ToList();
        Spanten3D.VulAanTotBepaald(t3, kand);
        return t3;
    }

    /// <summary>3D checks on top of the 2D requirements (which are checked in the x-z plane): every node within the pallet depth and
    /// every support on the 250 × 250 mm bolt square of a base plate.</summary>
    public static bool Fits3D(Truss t)
    {
        if (t.Dim != 3 || t.Eisen is not Requirements e) return true;
        double yc = e.Pallet.Diepte / 2;
        if (t.Nodes.Any(kv => kv.Value.Y < -1e-6 || kv.Value.Y > e.Pallet.Diepte + 1e-6)) return false;
        return t.SupportsByNode.Keys.All(n => Math.Abs(t.P(n).Y - yc) <= 0.125 + 1e-6);
    }

    // ------------------------------------------------------------------ all layouts for a project
    /// <summary>A member longer than the project allows (one strip, no splices).</summary>
    static bool TooLong(Requirements e, Truss t) => e.MaxStaaf > 0 && t.Members.Any(m => t.Length(m) > e.MaxStaaf + 1e-9);

    static double[] Plus(double b, IEnumerable<double> d) => d.Select(x => Templates.PyRound(b + x, 3)).Distinct().OrderBy(v => v).ToArray();

    /// <summary>All candidate layouts of a project. level 1 = quick, 2 = normal, 3 = thorough. threeD: every 2D layout is also
    /// built as a 3D structure for each allowed plane spacing.</summary>
    public static List<Layout> Layouts(Requirements e, int level, bool threeD, ConnectionSettings? bolts = null, LegMode legs = LegMode.All)
    {
        bolts ??= new ConnectionSettings();
        var vlak = Layouts(e, level, bolts, legs);
        if (!threeD) return vlak;
        var spacings = PlaneSpacings(level);
        return vlak.AsParallel().AsOrdered().SelectMany(l => spacings.Select(d =>
        {
            Truss t3;
            try { t3 = To3D(l.Model, d); } catch (ArgumentException) { return null; }
            if (t3.GetDeterminacy().Degree < 0 || !Fits3D(t3) || !e.GeometryOk(t3) || Manufacture.TooShort(t3, bolts).Count > 0 || TooLong(e, t3)) return null;
            string desc = $"{l.Description}, 2 planes {d * 1000:0} apart";
            t3.Title = $"{e.Project} 3D: {l.Pattern}, {l.Shape}, {desc}";
            return new Layout(l.Pattern, l.Shape, desc, t3);
        })).Where(x => x is not null).Select(x => x!).ToList();
    }

    /// <summary>All candidate 2D layouts of a project. level 1 = quick, 2 = normal, 3 = thorough.</summary>
    public static List<Layout> Layouts(Requirements e, int level, ConnectionSettings? bolts = null, LegMode legs = LegMode.All)
    {
        bolts ??= new ConnectionSettings();
        int n = Math.Clamp(level, 1, 3) + 1;          // 2, 3 or 4 values per parameter
        double P = e.Pallet.Breedte, yMax = e.Bouwruimte.YMax;
        var uit = new List<Layout>();
        string Mm(double v) => $"{v * 1000:0}";
        void Voeg(string pat, string shape, string desc, Func<Truss> bouw)
        {
            Truss t;
            try { t = bouw(); } catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException) { return; }
            if (t.GetDeterminacy().Degree < 0) AutoMembers.Apply(t, minimal: true);
            if (t.GetDeterminacy().Degree < 0) return;
            var eigen = t.Eisen;                                            // a builder may already have placed a sliding free space
            t.Eisen = eigen ?? e.Clone();
            if (!e.GeometryOk(t)) return;
            if (eigen is null) t.Eisen.PlaceFreeSpaces(t);                  // a sliding free space where this design leaves it
            if (Manufacture.TooShort(t, bolts).Count > 0) return;          // every member must take its bolt groups
            if (TooLong(e, t)) return;                                     // every member from one strip (KUBO: 50 cm)
            t.Title = $"{e.Project}: {pat}, {shape}, {desc}";
            uit.Add(new Layout(pat, shape, desc, t));
        }
        if (e.Eigen)
        {
            // own project: braced towers on the supports and a regular truss over the obstacles to the forces
            foreach (var (pat, shape, desc, ot) in OwnProject.Layouts(e, level))
                Voeg(pat, shape, desc, () => ot);
            return uit;
        }
        switch (e.Project)
        {
            case "KUBO":
            {
                var vr = e.VrijeRuimtes[0];
                var c = e.Cirkels.Count > 0 ? e.Cirkels[0] : new CircleSpace { X = P / 2, Y = 0.93, D = 0.25 };
                double topC = c.Y + c.D / 2.0;
                var spans = Templates.Reeks(Math.Max(vr.X1 - vr.X0 + 0.01, P - 0.48), P - 0.04, n);
                var hon = Plus(topC, new[] { 0.006, 0.03, 0.06, 0.09 }.Take(n));
                // roof truss at least 100 mm deep (the build space above the heating element allows about 140 mm)
                var dhs = Templates.Reeks(KuboMinDepth, Math.Max(KuboMinDepth + 0.005, yMax - topC - 0.006), n);
                bool binnen = e.TubeInside;
                double[] tops = Array.Empty<double>();
                if (binnen)
                {
                    // tube inside: bottom chord between the free space and the tube, top chord over the tube
                    // (at least 50 mm under the saddle the tube rests on)
                    double lo = vr.Y1 + 0.006, hi = c.Y - c.D / 2 - 0.006 - 0.05;
                    if (hi < lo) break;
                    hon = Templates.Reeks(lo, hi, n);
                    // top chord high enough for the stiffening truss over the tube (verticals of at least KuboMinMember above it)
                    tops = Templates.Reeks(OverTubeHeight(e) + KuboMinMember, yMax, n);
                    dhs = new[] { 0.0 };
                }
                if (e.OnBolts)
                {
                    // one bolt per side: no single legs (a bar on a bolt is a pendulum); a braced wall on each bolt beside the free space,
                    // which may slide between the bolts (thick wall left / both the same / thick wall right)
                    if (legs == LegMode.SingleLegs) break;
                    var plekken = vr.Schuift ? Templates.Reeks(vr.SchuifMin, vr.SchuifMax, n + 1, 4) : new[] { vr.X0 };
                    var wanden = legs == LegMode.Towers || level >= 2 ? new[] { 2, 3, 4 } : new[] { 2, 3 };
                    // cross braced walls ("dubbel schoorvak") from the normal search on, where the walls are wide enough
                    var kruisWand = legs == LegMode.Towers || level >= 2 ? new[] { false, true } : new[] { false };
                    foreach (var pat in Patterns)
                        foreach (var shape in new[] { "flat", "gable", "arch" })
                            foreach (var x0 in plekken)
                                foreach (var h in hon)
                                    foreach (var dh in binnen ? tops.Select(y => Templates.PyRound(y - h, 3)) : dhs)
                                        foreach (var v in new[] { 1, 2, 3, 4 }.Take(n))
                                            foreach (var q in wanden)
                                            foreach (var kr in kruisWand)
                                            {
                                                double wl = x0 - e.Bouwruimte.X0, wr = e.Bouwruimte.X1 - x0 - (vr.X1 - vr.X0);
                                                if (kr && Math.Min(wl, wr) < KuboMinMember - 1e-9) continue;     // coupling beams of at least 100 mm
                                                Voeg(pat, shape, $"walls {wl * 1000:0.#} + {wr * 1000:0.#}, bottom {Mm(h)}, depth {Mm(dh)}, {v}+{v} panels, " +
                                                                 (kr ? $"cross braced tower legs on the bolts ({q} crosses)" : $"tower legs on the bolts ({q} panels)"),
                                                     () =>
                                                     {
                                                         if (h + dh > yMax + 1e-9) throw new InvalidOperationException();
                                                         var k = KuboOnBolts(e, pat, shape, x0, h, dh, v, q, kr);
                                                         if (k.Members.Any(m => k.Length(m) < KuboMinMember - 1e-9)) throw new InvalidOperationException();
                                                         return k;
                                                     });
                                            }
                    break;
                }
                var velden = new[] { 1, 2, 3, 4 }.Take(n);
                // legs: always symmetric - a vertical and a slanting leg on BOTH sides (A-frame), or braced towers on both base plates
                var benen = new List<(int b, int toren)>();
                if (legs != LegMode.Towers) benen.Add((4, 0));
                if (legs != LegMode.SingleLegs)          // towers only: search more tower panel counts
                    foreach (var tv in e.MaxStaaf > 0
                                 ? (legs == LegMode.Towers || level >= 2 ? new[] { 3, 4, 5 } : new[] { 3, 4 })     // panels short enough for one strip
                                 : legs == LegMode.Towers ? (level == 1 ? new[] { 2, 3 } : new[] { 2, 3, 4 })
                                 : level switch { 1 => new[] { 3 }, 2 => new[] { 3, 4 }, _ => new[] { 2, 3, 4 } }) benen.Add((0, tv));
                // double cross bracing ("dubbel schoorvak"): towers of two X-braced panels with a coupling beam between them
                // (with strips of limited length the crosses are stacked in as many panels as the plain towers)
                var opties = benen.Select(x => (x.Item1, x.Item2, 0.0)).ToList();
                if (legs != LegMode.SingleLegs)
                {
                    foreach (var f in level >= 2 ? new[] { 0.4, 0.5, 0.6 } : new[] { 0.5 }) opties.Add((0, 2, f));
                    foreach (var tv in benen.Where(x => x.toren > 2).Select(x => x.toren).Distinct().ToList()) opties.Add((0, tv, 0.5));
                }
                foreach (var pat in Patterns)
                    foreach (var shape in new[] { "flat", "gable", "arch" })
                        foreach (var sp in spans)
                            foreach (var h in hon)
                                foreach (var dh in binnen ? tops.Select(y => Templates.PyRound(y - h, 3)) : dhs)
                                    foreach (var v in velden)
                                        foreach (var (b, tv, kk) in opties)
                                        foreach (var hs in tv > 0 ? (binnen ? new[] { true } : new[] { false, true }) : new[] { false })
                                        {
                                            // towers stand between the pallet edge and the truss end: at least 80 mm wide and on the base plate
                                            double breedte = (P - sp) / 2;
                                            if (tv > 0 && (breedte < 0.08 || breedte > e.Grondplaten.Min(g => g.X1 - g.X0) + 1e-9)) continue;
                                            Voeg(pat, shape, $"span {Mm(sp)}, bottom {Mm(h)}, depth {Mm(dh)}, {v}+{v} panels" +
                                                 (tv > 0 ? (kk > 0 ? (tv == 2 ? $", tower legs (double cross bracing, coupling beam at {kk * 100:0} %)" : $", tower legs (cross bracing, {tv} panels)") : $", tower legs ({tv} panels)") + (hs ? ", corner braces" : "") : b == 4 ? ", 4 legs" : ""),
                                                 () =>
                                                 {
                                                     if (h + dh > yMax + 1e-9) throw new InvalidOperationException();
                                                     var k = Kubo(e, pat, shape, sp, h, dh, v, b, tv, hs, kk);
                                                     // no tiny members: every member at least 100 mm, so the bolts fit and it can be built
                                                     if (k.Members.Any(m => k.Length(m) < KuboMinMember - 1e-9)) throw new InvalidOperationException();
                                                     return k;
                                                 });
                                        }
                break;
            }
            case "Octatube":
            {
                var gp = e.Grondplaten.OrderBy(g => g.X0).ToList();
                double yVrij = e.VrijeRuimtes.Max(r => r.Y1);
                var xl = Templates.Reeks(0.03, Math.Max(0.035, gp[0].X1 - 0.01), Math.Max(2, n - 1));
                var xs = Templates.Reeks(gp[^1].X0 + 0.006, gp[^1].X1 - 0.006, 2);
                var hon = Plus(yVrij, new[] { 0.01, 0.04, 0.08, 0.12 }.Take(n));
                var dhs = Templates.Reeks(0.08, Math.Max(0.09, yMax - yVrij - 0.02), n);
                var velden = new[] { 2, 3, 4, 5 }.Take(n);
                foreach (var pat in Patterns)
                    foreach (var shape in new[] { "flat", "tapered" })
                        foreach (var a in xl)
                            foreach (var s in xs)
                                foreach (var h in hon)
                                    foreach (var dh in dhs)
                                        foreach (var v in velden)
                                            Voeg(pat, shape, $"left {Mm(a)}, support {Mm(s)}, bottom {Mm(h)}, depth {Mm(dh)}, {v} panels",
                                                 () => { if (h + dh > yMax + 1e-9) throw new InvalidOperationException(); return Octatube(e, pat, shape, a, s, h, dh, v); });
                break;
            }
            case "Mammoet":
            {
                var lp = e.Lastpunt;
                var hs = Templates.Reeks(lp.YMin + 0.02, Math.Max(lp.YMin + 0.03, yMax - 0.10), n);
                var jh = Templates.Reeks(0.08, 0.30, n);
                var vt = new[] { 2, 3, 4, 5 }.Take(n);
                var vj = new[] { 2, 3, 4, 5 }.Take(n);
                foreach (var pat in Patterns)
                    foreach (var shape in new[] { "flat", "tapered" })
                        foreach (var h in hs)
                            foreach (var j in jh)
                                foreach (var a in vt)
                                    foreach (var b in vj)
                                        Voeg(pat, shape, $"tower {Mm(h)}, jib depth {Mm(j)}, {a} tower / {b} jib panels",
                                             () => { if (h + j > yMax + 1e-9) throw new InvalidOperationException(); return Mammoet(e, pat, shape, h, j, a, b); });
                break;
            }
        }
        return uit;
    }

    /// <summary>Robust ranking: the best <paramref name="top"/> designs (by booklet score) are each 'built' <paramref name="samples"/> times
    /// with realistic scatter (see <see cref="Robustness"/>) and ranked by the 5 % lower bound of the failure load per own weight.</summary>
    public static List<(GeneratedDesign design, RobustResult robust)> RankRobust(IEnumerable<GeneratedDesign> designs, Materiaal fallback, AnalysisSettings a,
                                                                              SheetSettings sheets, RobustSettings r, int top = 30, int samples = 150,
                                                                              CancellationToken ct = default, IProgress<int>? progress = null)
    {
        var rr = r.Clone();
        rr.Samples = samples;
        var lijst = designs.OrderByDescending(d => d.Efficiency).Take(top).ToList();
        var uit = new List<(GeneratedDesign, RobustResult)>();
        int i = 0;
        foreach (var d in lijst)
        {
            ct.ThrowIfCancellationRequested();
            uit.Add((d, Robustness.Run(d.Model, fallback, a, sheets, rr, ct)));
            progress?.Report(++i);
        }
        return uit.OrderByDescending(x => x.Item2.RobustScore).ToList();
    }

    /// <summary>Generate, optimize and rank. Progress is reported after every design; the result is sorted lightest valid first.</summary>
    public static List<GeneratedDesign> Run(Requirements e, Materiaal fallback, AnalysisSettings a, OptimizerSettings o, int level,
                                            CancellationToken ct, IProgress<GeneratorProgress>? progress, bool threeD = false, double torsionMm = 0,
                                            bool rankByEfficiency = false, LegMode legs = LegMode.All, CostSettings? rankByCost = null, LoadSet? loadCases = null)
    {
        var layouts = Layouts(e, level, threeD, a.Connections, legs);
        if (torsionMm > 0)                                       // off-centre load: every design is optimized for the twisting moment
            layouts = layouts.Select(l => l with { Model = Torsion.Apply(l.Model, torsionMm) }).ToList();
        if (loadCases is { HasCases: true })                     // every layout also carries the load cases (nodal loads belong to one model: left out)
        {
            var set = loadCases.Clone();
            foreach (var c in set.Cases) c.Nodal.Clear();
            foreach (var l in layouts) LoadSet.Store(l.Model, set);
        }
        var quick = o.Clone();
        quick.Iterations = 4;
        quick.MaxSheetMoves = 0;                  // the design must fit on the booklet sheets (o.RespectSheets); the repair works in at most 6 rounds
        var combos = Optimizer.ThicknessCombos(quick);
        var alle = new System.Collections.Concurrent.ConcurrentBag<GeneratedDesign>();
        var sw = Stopwatch.StartNew();
        int klaar = 0, geldig = 0;
        GeneratedDesign? beste = null;
        var slot = new object();
        var po = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Environment.ProcessorCount };
        try
        {
            Parallel.For(0, layouts.Count, po, i =>
            {
                var l = layouts[i];
                OptimizerResult r;
                try { r = Optimizer.Run(l.Model, fallback, a, quick, ct, null, null, combos); }
                catch (InvalidOperationException) { r = new OptimizerResult { Model = l.Model }; }
                double? acr = null;
                if (r.Valid && r.Model.Members.Count <= Math.Min(SwayAllMembers, SwayMaxMembers))
                {
                    try
                    {
                        acr = Sway(r.Model, fallback, a);
                    }
                    catch (InvalidOperationException) { }
                }
                var g = new GeneratedDesign(i + 1, l.Pattern, l.Shape, l.Description, r) { AlphaCrGlobal = acr };
                if (rankByCost is not null && g.Valid) g = g.WithCost(fallback, a, rankByCost, o.Sheets);
                alle.Add(g);
                GeneratorProgress p;
                lock (slot)
                {
                    klaar++;
                    bool nieuw = false;
                    if (g.Valid)
                    {
                        geldig++;
                        if (beste is null || g.Rank(rankByEfficiency) < beste.Rank(rankByEfficiency)) { beste = g; nieuw = true; }
                    }
                    p = new GeneratorProgress(klaar, layouts.Count, geldig, g, beste, nieuw, sw.Elapsed);
                }
                progress?.Report(p);
            });
        }
        catch (OperationCanceledException) { /* stopped: return what we have */ }
        var lijst = alle.Where(x => x.Valid).OrderBy(x => x.Rank(rankByEfficiency)).ThenBy(x => x.Mass).ToList();
        // large designs: global buckling for the lightest ones only, in batches of one design per core, until SwayTop have passed
        int passed = 0;
        for (int start = 0; start < lijst.Count && passed < SwayTop && !ct.IsCancellationRequested; )
        {
            var batch = new List<int>();
            for (; start < lijst.Count && batch.Count < Environment.ProcessorCount; start++)
            {
                int c = lijst[start].Model.Members.Count;
                if (c <= Math.Min(SwayAllMembers, SwayMaxMembers)) passed++;          // already checked in the loop
                else if (c <= SwayMaxMembers) batch.Add(start);
                if (passed + batch.Count >= SwayTop) { start++; break; }
            }
            var acr = new double?[batch.Count];
            Parallel.For(0, batch.Count, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, k =>
            {
                try { acr[k] = Sway(lijst[batch[k]].Model, fallback, a); }
                catch (InvalidOperationException) { }
            });
            for (int k = 0; k < batch.Count; k++)
            {
                lijst[batch[k]] = lijst[batch[k]] with { AlphaCrGlobal = acr[k] };
                if (lijst[batch[k]].Valid) passed++;
            }
        }
        return lijst.Where(x => x.Valid).ToList();
    }

    /// <summary>Quick global buckling check of one design, on one core (the designs already run in parallel on all cores).</summary>
    static double? Sway(Truss m, Materiaal fallback, AnalysisSettings a)
    {
        using var one = Solver.SpdFactor.SerialScope();
        double v = StabilityCheck.AlphaCrGlobal(m, fallback, a, Solver.JointType.SemiRigid);
        return double.IsPositiveInfinity(v) ? null : v;
    }
}
