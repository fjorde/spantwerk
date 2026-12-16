using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;

namespace VakwerkFBD.Core.Design;

/// <summary>Regular trusses for your own project (project editor): a braced tower on each support (base plate) and a truss with
/// parallel or gable chords and regular panels on top, high enough to clear the obstacles under it. A force on a chord sits on a
/// node; a force below the truss hangs from a V-shaped hanger (two members, so it stays stable); a force beside the supports is
/// reached by letting the truss cantilever out, like a crane jib. Every member is at most one strip (MaxStaaf) and at least 100 mm.</summary>
public static class OwnProject
{
    const double G = 9.81, MinLid = 0.10;
    /// <summary>Room between neighbouring nodes of the truss and towers [m]: in 3D up to 9 members meet at a node and all need their bolts.</summary>
    const double Ruimte = 0.15, MinToren = 0.12;

    public static readonly string[] Patterns = DesignGenerator.Patterns;

    /// <summary>All candidate layouts (2D) with a description; the generator checks the geometry, the bolts and the sheets.</summary>
    public static List<(string pattern, string shape, string description, Truss model)> Layouts(Requirements e, int level)
    {
        var uit = new List<(string, string, string, Truss)>();
        if (!e.Eigen || e.Grondplaten.Count == 0) return uit;
        double lmax = e.MaxStaaf > 0 ? e.MaxStaaf : 0.6;
        var patronen = level == 1 ? new[] { "Pratt", "Warren" } : Patterns;
        var vormen = level == 1 ? new[] { "flat" } : new[] { "flat", "gable" };
        var dieptes = (level switch { 1 => new[] { 0.15, 0.20 }, 2 => new[] { 0.15, 0.20, 0.25 }, _ => new[] { 0.15, 0.18, 0.20, 0.25, 0.30 } })
                      .Where(d => d < lmax).ToList();
        // the depth that holds all forces between the chords (each 100 mm from a chord): K-panels for forces at different heights
        double spreiding = e.Krachten.Max(k => k.Y) - e.Krachten.Min(k => k.Y);
        if (spreiding > 0.005 && spreiding + 2 * MinLid + 0.01 < lmax) dieptes.Add(Math.Round(spreiding + 2 * MinLid + 0.01, 3));
        var velden = (level switch { 1 => new[] { 0.25 }, 2 => new[] { 0.20, 0.30 }, _ => new[] { 0.15, 0.20, 0.25, 0.30, 0.40 } }).Where(p => p <= lmax).ToArray();
        int maxHoogtes = level switch { 1 => 2, 2 => 3, _ => 5 };
        foreach (var dh in dieptes.Distinct())
            foreach (var hb in Hoogtes(e, dh, lmax).Take(maxHoogtes))
                foreach (var pv in velden)
                    foreach (var pat in patronen)
                        foreach (var vorm in vormen)
                        {
                            Truss? t;
                            try { t = Bouw(e, pat, vorm, hb, dh, pv, lmax); }
                            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException) { continue; }
                            if (t is null) continue;
                            uit.Add((pat, vorm, $"towers + truss at {hb * 1000:0} mm, depth {dh * 1000:0}, panels ≤ {pv * 1000:0} mm", t));
                        }
        return uit;
    }

    /// <summary>Useful heights for the bottom chord: a force on the bottom or top chord, just above the obstacles under the span,
    /// and a few heights above the lowest force (so it can hang under the truss).</summary>
    static IEnumerable<double> Hoogtes(Requirements e, double dh, double lmax)
    {
        var (x0, x1) = Bereik(e);
        double vrij = 0.15;
        foreach (var r in e.VrijeRuimtes) if (r.X1 > x0 && r.X0 < x1 && r.Y1 < e.Bouwruimte.YMax - dh) vrij = Math.Max(vrij, r.Y1 + 0.01);
        foreach (var c in e.Cirkels) if (c.X + c.D / 2 > x0 && c.X - c.D / 2 < x1 && c.Y + c.D / 2 < e.Bouwruimte.YMax - dh) vrij = Math.Max(vrij, c.Y + c.D / 2 + 0.01);
        var kand = new List<double>();
        foreach (var k in e.Krachten) { kand.Add(k.Y); kand.Add(k.Y - dh); kand.Add(k.Y - dh / 2); }       // on the bottom chord, the top chord, or halfway (K-panel)
        kand.Add(vrij);
        double laag = e.Krachten.Min(k => k.Y);
        kand.Add(laag - MinLid - 0.005);                                     // all forces just above the bottom chord (K-panels)
        foreach (var d in new[] { 0.10, 0.15, 0.20, 0.30 }) if (d <= lmax) kand.Add(laag + d);
        return kand.Select(h => Math.Round(h, 3)).Distinct()
                   .Where(h => h >= vrij - 1e-9 && h >= 0.15 && h + dh <= e.Bouwruimte.YMax + 1e-9)
                   .OrderBy(h => Math.Abs(h - vrij));
    }

    /// <summary>The base plates within the build space, overlapping plates merged into one.</summary>
    static List<BasePlate> Steunen(Requirements e)
    {
        var uit = new List<BasePlate>();
        foreach (var p in e.Grondplaten.Select(p => (a: Math.Max(Math.Min(p.X0, p.X1), e.Bouwruimte.X0), b: Math.Min(Math.Max(p.X0, p.X1), e.Bouwruimte.X1)))
                                      .Where(p => p.b - p.a >= 0.06).OrderBy(p => p.a))
        {
            if (uit.Count > 0 && p.a <= uit[^1].X1 + 1e-9) uit[^1].X1 = Math.Max(uit[^1].X1, p.b);
            else uit.Add(new BasePlate { Naam = $"support {uit.Count + 1}", X0 = p.a, X1 = p.b });
        }
        return uit;
    }

    /// <summary>A straight member from p to q passes through an obstacle (same margin as the requirements check).</summary>
    static bool DoorObstakel(Requirements e, (double x, double y) p, (double x, double y) q)
    {
        foreach (var r in e.VrijeRuimtes)
            if (Requirements.SegmentInRect(p, q, r.X0 + 0.003, r.X1 - 0.003, r.Y0 + (r.Y0 > -1e-9 ? 0.003 : -1), r.Y1 - 0.003) > 1e-6) return true;
        foreach (var c in e.Cirkels)
            if (Requirements.SegmentPointDistance(p, q, (c.X, c.Y)) < c.D / 2 + 0.003) return true;
        return false;
    }

    /// <summary>Largest tower width [m] on a wide base plate (a narrow plate gets a tower over its full width).</summary>
    const double MaxToren = 0.25;

    /// <summary>The towers: one on each side of the forces (or one, for a cantilever), each as close to the forces as its base plate
    /// allows, and moved past obstacles that would stand in the tower (below the truss at height hb). A plate that runs under the
    /// forces is used on both sides of them. Returns (outer post x, inner post x, prefix).</summary>
    static List<(double buiten, double binnen, string pre)>? Torens(Requirements e, double hb)
    {
        var platen = Steunen(e);
        if (platen.Count == 0) return null;
        double fx = e.Krachten.Average(k => k.X);
        var links = new List<(double a, double b)>();
        var rechts = new List<(double a, double b)>();
        foreach (var p in platen)
        {
            double a = p.X0 + 0.01, b = p.X1 - 0.01;
            if (b <= fx - 0.05) links.Add((a, b));
            else if (a >= fx + 0.05) rechts.Add((a, b));
            else
            {
                if (fx - 0.05 - a >= MinToren) links.Add((a, fx - 0.05));
                if (b - fx - 0.05 >= MinToren) rechts.Add((fx + 0.05, b));
            }
        }
        bool Blokkeert(double y0) => y0 < hb;
        IEnumerable<(double x0, double x1)> InDeWeg(double x0, double x1) =>
            e.VrijeRuimtes.Where(r => Blokkeert(r.Y0) && r.X1 > x0 - 0.005 && r.X0 < x1 + 0.005).Select(r => (r.X0, r.X1))
             .Concat(e.Cirkels.Where(c => Blokkeert(c.Y - c.D / 2) && c.X + c.D / 2 > x0 - 0.005 && c.X - c.D / 2 < x1 + 0.005).Select(c => (c.X - c.D / 2, c.X + c.D / 2)));
        // a tower footprint on part [a, b], as close to the forces as possible (naarRechts: the inner post faces the forces on the right)
        (double buiten, double binnen)? Plaats((double a, double b) deel, bool naarRechts)
        {
            double w = Math.Min(deel.b - deel.a, MaxToren);
            if (w < MinToren - 1e-9) return null;
            double binnen = naarRechts ? deel.b : deel.a;
            for (int stap = 0; stap < 50; stap++)
            {
                double buiten = naarRechts ? binnen - w : binnen + w;
                if (naarRechts ? buiten < deel.a - 1e-9 : buiten > deel.b + 1e-9) return null;
                double x0 = Math.Min(binnen, buiten), x1 = Math.Max(binnen, buiten);
                var weg = InDeWeg(x0, x1).ToList();
                if (weg.Count == 0) return (Math.Round(buiten, 4), Math.Round(binnen, 4));
                // step past the obstacle(s) in the way, away from the forces
                binnen = naarRechts ? weg.Min(o => o.x0) - 0.01 : weg.Max(o => o.x1) + 0.01;
            }
            return null;
        }
        var uit = new List<(double, double, string)>();
        foreach (var d in links.OrderByDescending(d => d.b))
            if (Plaats(d, true) is (double bu, double bi)) { uit.Add((bu, bi, "L")); break; }
        foreach (var d in rechts.OrderBy(d => d.a))
            if (Plaats(d, false) is (double bu, double bi)) { uit.Add((bu, bi, "R")); break; }
        return uit.Count == 0 ? null : uit;
    }

    /// <summary>x range of the truss: from the outer tower post on the left to the right one, extended to the forces outside it.</summary>
    static (double x0, double x1) Bereik(Requirements e)
    {
        var s = Steunen(e);
        if (s.Count == 0) return (e.Bouwruimte.X0, e.Bouwruimte.X1);
        double x0 = Math.Max(s[0].X0, e.Bouwruimte.X0) + 0.01, x1 = Math.Min(s[^1].X1, e.Bouwruimte.X1) - 0.01;
        foreach (var k in e.Krachten) { x0 = Math.Min(x0, k.X); x1 = Math.Max(x1, k.X); }
        return (x0, x1);
    }

    static Truss? Bouw(Requirements e, string pattern, string shape, double hb, double dh, double paneel, double lmax)
    {
        // tower posts on the supports; topBinnen = where the inner post meets the bottom chord (it may lean, see below)
        if (Torens(e, hb) is not { } plaatsen) return null;
        var torens = plaatsen.Select(tw => (tw.buiten, tw.binnen, topBinnen: tw.binnen, tw.pre)).ToList();
        int steunen = torens.Count;
        // a force on the truss close to an inner post: that post leans so its top comes right under the force (a tapered tower,
        // the foot stays on the base plate); if leaning is not possible, the whole post shifts across the plate
        for (int ti = 0; ti < torens.Count; ti++)
        {
            var (buiten, binnen, topB, pre) = torens[ti];
            double richting = Math.Sign(binnen - buiten);
            foreach (var k in e.Krachten.Where(k => k.Y >= hb - 0.005))
            {
                double d = Math.Abs(k.X - topB);
                if (d < 1e-6 || d >= Ruimte) continue;
                if (Math.Abs(k.X - buiten) >= MinToren && Math.Sign(k.X - buiten) == richting && Math.Abs(k.X - binnen) <= 0.20
                    && !DoorObstakel(e, (binnen, 0.0), (k.X, hb)))
                    topB = Math.Round(k.X, 4);                                         // lean (at most 200 mm over the height, not through an obstacle)
                else
                {
                    double nieuw = k.X - richting * Ruimte;                            // shift away from the force, towards the outer post
                    if (Math.Abs(nieuw - buiten) >= MinToren && Math.Sign(nieuw - buiten) == richting) binnen = topB = Math.Round(nieuw, 4);
                }
            }
            torens[ti] = (buiten, binnen, topB, pre);
        }
        if (torens.Any(tw => Math.Abs(tw.buiten - tw.binnen) < MinToren - 1e-9 || Math.Abs(tw.buiten - tw.topBinnen) < MinToren - 1e-9)) return null;

        // node x positions of the truss: tower post tops and the forces, panels in between of at most 'paneel'
        // a force on (or above) the bottom chord needs a node at its x; a force hanging below the truss does not (V-hanger)
        var opKoord = e.Krachten.Where(k => k.Y >= hb - 0.005).Select(k => k.X);
        var vast = torens.SelectMany(tw => new[] { tw.buiten, tw.topBinnen }).Concat(opKoord).Select(x => Math.Round(x, 4)).Distinct().OrderBy(x => x).ToList();
        foreach (var k in e.Krachten) { if (k.X < vast[0] - 1e-9) vast.Insert(0, Math.Round(k.X, 4)); if (k.X > vast[^1] + 1e-9) vast.Add(Math.Round(k.X, 4)); }
        for (int i = 1; i < vast.Count; i++) if (vast[i] - vast[i - 1] < MinToren - 1e-9) return null;      // too short members
        var xs = new List<double> { vast[0] };
        for (int i = 1; i < vast.Count; i++)
        {
            double gat = vast[i] - vast[i - 1];
            int n = Math.Max(1, (int)Math.Ceiling(gat / paneel - 1e-9));
            for (int j = 1; j <= n; j++) xs.Add(Math.Round(vast[i - 1] + gat * j / n, 4));
        }
        int N = xs.Count - 1;
        if (N < 1) return null;

        var t = new Truss(2);
        double xm = steunen == 2 ? (torens[0].topBinnen + torens[1].topBinnen) / 2 : (xs[0] + xs[^1]) / 2;
        double half = Math.Max(Math.Max(xm - xs[0], xs[^1] - xm), 1e-9);
        var bot = new List<string>();
        var top = new List<string>();
        for (int i = 0; i <= N; i++)
        {
            double s = 1 - Math.Abs(xs[i] - xm) / half;
            t.AddNode($"B{i}", xs[i], hb);
            t.AddNode($"T{i}", xs[i], hb + dh * DesignGenerator.ShapeFactor(shape, s));
            bot.Add($"B{i}");
            top.Add($"T{i}");
        }
        for (int i = 0; i < N; i++) { t.AddMember(bot[i], bot[i + 1]); t.AddMember(top[i], top[i + 1]); }
        int mid = xs.FindIndex(x => x >= xm - 1e-9);
        DesignGenerator.Web(t, bot, top, pattern, Math.Max(0, mid));
        int Index(double x) => xs.FindIndex(v => Math.Abs(v - x) < 1e-6);
        // verticals at the tower posts and the forces (a node where a force or a post comes in)
        foreach (var x in vast) { int i = Index(x); if (i >= 0) t.AddMember(bot[i], top[i]); }

        // towers: the two posts under the bottom chord (the inner one possibly leaning), with horizontals and alternating diagonals
        foreach (var (buiten, binnen, topB, pre) in torens)
        {
            int ib = Index(Math.Round(buiten, 4)), ii = Index(Math.Round(topB, 4));
            if (ib < 0 || ii < 0) return null;
            double w = Math.Max(Math.Abs(binnen - buiten), Math.Abs(topB - buiten));
            int vel = Math.Max(1, (int)Math.Ceiling(hb / Math.Sqrt(Math.Max(lmax * lmax - w * w, 1e-6)) - 1e-9));
            while (hb / vel > lmax) vel++;
            if (hb / vel < Ruimte) return null;
            string P(int k) => k == vel ? bot[ib] : $"{pre}P{k}";
            string Q(int k) => k == vel ? bot[ii] : $"{pre}Q{k}";
            for (int k = 0; k < vel; k++)
            {
                double f = (double)k / vel;
                t.AddNode(P(k), buiten, hb * f);
                t.AddNode(Q(k), Math.Round(binnen + (topB - binnen) * f, 4), hb * f);
            }
            for (int k = 0; k < vel; k++)
            {
                t.AddMember(P(k), P(k + 1));
                t.AddMember(Q(k), Q(k + 1));
                if (k > 0) t.AddMember(P(k), Q(k));
                if (k % 2 == 0) t.AddMember(P(k), Q(k + 1)); else t.AddMember(Q(k), P(k + 1));
            }
            t.AddSupport(P(0), "scharnier");
            t.AddSupport(Q(0), "scharnier");
        }
        // the forces: on a chord node, or hanging under the truss from a V-hanger to the two nearest bottom chord nodes
        int h = 0;
        foreach (var k in e.Krachten)
        {
            var f = new Vec3(k.KgX * G / 1000.0, -k.Kg * G / 1000.0, 0);
            int i = Index(Math.Round(k.X, 4));
            string doel;
            if (i >= 0 && Math.Abs(k.Y - hb) < 0.005) doel = bot[i];
            else if (i >= 0 && Math.Abs(k.Y - t.P(top[i]).Y) < 0.005) doel = top[i];
            else if (k.Y < hb - MinLid * 0.5)
            {
                doel = $"H{++h}";
                t.AddNode(doel, k.X, k.Y);
                // two members up to the bottom chord nodes on both sides of the force (or the node above and the nearest one beside)
                var orde = Enumerable.Range(0, N + 1).OrderBy(j => Math.Abs(xs[j] - k.X)).ToList();
                int links = orde.Where(j => xs[j] < k.X - 1e-6).DefaultIfEmpty(-1).First(), rechts = orde.Where(j => xs[j] > k.X + 1e-6).DefaultIfEmpty(-1).First();
                var paar = links >= 0 && rechts >= 0 ? new[] { links, rechts } : orde.Take(2).ToArray();
                foreach (var j in paar)
                {
                    if (t.Length(doel, bot[j]) > lmax + 1e-9) return null;
                    t.AddMember(doel, bot[j]);
                }
            }
            else if (i >= 0 && k.Y > t.P(top[i]).Y + MinLid * 0.5 || i < 0 && k.Y > hb + 0.005)
            {
                // above the truss: an inverted V from the two nearest top chord nodes up to the force (two struts)
                doel = $"H{++h}";
                t.AddNode(doel, k.X, k.Y);
                var orde = Enumerable.Range(0, N + 1).OrderBy(j => Math.Abs(xs[j] - k.X)).ToList();
                int links = orde.Where(j => xs[j] < k.X - 1e-6).DefaultIfEmpty(-1).First(), rechts = orde.Where(j => xs[j] > k.X + 1e-6).DefaultIfEmpty(-1).First();
                var paar = links >= 0 && rechts >= 0 ? new[] { links, rechts } : orde.Take(2).ToArray();
                foreach (var j in paar)
                {
                    if (t.Length(doel, top[j]) > lmax + 1e-9) return null;
                    t.AddMember(doel, top[j]);
                }
            }
            else if (i >= 0 && k.Y > hb + MinLid - 1e-9 && k.Y < t.P(top[i]).Y - MinLid + 1e-9 && t.FindMember(bot[i], top[i]) is Member staander)
            {
                // between the chords: a K-panel. The vertical gets a node at the force, and the diagonals of the next panel
                // start from that node (no crossing members)
                doel = $"H{++h}";
                t.AddNode(doel, k.X, k.Y);
                t.RemoveMember(staander);
                t.AddMember(bot[i], doel);
                t.AddMember(doel, top[i]);
                int j = i < N ? i + 1 : i - 1;
                foreach (var (a1, b1) in new[] { (bot[i], top[j]), (top[i], bot[j]) })
                    if (t.FindMember(a1, b1) is Member diag) t.RemoveMember(diag);
                foreach (var nb in new[] { bot[j], top[j] })
                {
                    if (t.Length(doel, nb) > lmax + 1e-9) return null;
                    t.AddMember(doel, nb);
                }
            }
            else return null;                                          // no way to reach this force with this height
            t.Loads[doel] = t.Loads.TryGetValue(doel, out var o) ? o + f : f;
        }
        if (t.Members.Any(m => t.Length(m) > lmax + 1e-9 || t.Length(m) < MinLid - 1e-9)) return null;
        // stable (no mechanism)
        try { Solver.TrussSolver.SolveStiffness(t); } catch (InvalidOperationException) { return null; }
        t.Eisen = e.Clone();
        t.Title = $"{e.Project}: towers + truss";
        return t;
    }
}
