using VakwerkFBD.Core.Project;

namespace VakwerkFBD.Core.Model;

/// <summary>Automatic members: connects the nodes with a triangulation (Delaunay in 2D, nearest neighbours in 3D),
/// skipping members through the free space. "Minimal" keeps only the members needed for a stable,
/// statically determinate truss (shortest first).</summary>
public static class AutoMembers
{
    public record Outcome(int Added, bool Stable, string Text);

    /// <summary>Candidate members (pairs of node names), shortest first.</summary>
    public static List<(string a, string b)> Candidates(Truss t)
    {
        var names = t.NodeNames.ToList();
        var paren = new HashSet<(string, string)>();
        if (t.Dim == 2 && names.Count >= 3)
        {
            foreach (var (i, j) in Delaunay(names.Select(n => (t.P(n).X, t.P(n).Y)).ToList()))
                paren.Add(Order(names[i], names[j]));
        }
        else
        {
            // 3D (or fewer than 3 nodes): every node to its 6 nearest neighbours
            foreach (var a in names)
                foreach (var b in names.Where(b => b != a).OrderBy(b => t.Length(a, b)).Take(6))
                    paren.Add(Order(a, b));
        }
        return paren.Where(p => Allowed(t, p.Item1, p.Item2)).OrderBy(p => t.Length(p.Item1, p.Item2)).ToList();
    }

    static (string, string) Order(string a, string b) => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);

    /// <summary>Not through a free space or the load shape, not crossing an existing member (2D), not through another node.</summary>
    public static bool Allowed(Truss t, string a, string b)
    {
        if (t.FindMember(a, b) is not null || t.Length(a, b) < 1e-9) return false;
        (double x, double y) P(string n) => t.Dim == 3 ? (t.P(n).X, t.P(n).Z) : (t.P(n).X, t.P(n).Y);
        var p = P(a);
        var q = P(b);
        if (t.Eisen is Requirements e)
        {
            foreach (var r in e.VrijeRuimtes)
                if (Requirements.SegmentInRect(p, q, r.X0 + 0.003, r.X1 - 0.003, r.Y0 + (r.Y0 > -1e-9 ? 0.003 : -1), r.Y1 - 0.003) > 1e-6) return false;
            foreach (var c in e.Cirkels)
                if (Requirements.SegmentPointDistance(p, q, (c.X, c.Y)) < c.D / 2 + 0.003) return false;
        }
        if (t.Dim == 2)
        {
            foreach (var n in t.NodeNames)
                if (n != a && n != b && Requirements.SegmentPointDistance(p, q, P(n)) < 1e-4) return false;
            foreach (var m in t.Members)
                if (!m.Has(a) && !m.Has(b) && Cross(p, q, P(m.A), P(m.B))) return false;
        }
        return true;
    }

    static bool Cross((double x, double y) p1, (double x, double y) p2, (double x, double y) p3, (double x, double y) p4)
    {
        static double O((double x, double y) a, (double x, double y) b, (double x, double y) c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        double d1 = O(p3, p4, p1), d2 = O(p3, p4, p2), d3 = O(p1, p2, p3), d4 = O(p1, p2, p4);
        return ((d1 > 1e-12 && d2 < -1e-12) || (d1 < -1e-12 && d2 > 1e-12)) && ((d3 > 1e-12 && d4 < -1e-12) || (d3 < -1e-12 && d4 > 1e-12));
    }

    /// <summary>Adds members. minimal = only members that add stability (rank), until statically determinate.</summary>
    public static Outcome Apply(Truss t, bool minimal)
    {
        int d = t.Dim, N = d * t.NodeCount;
        var idx = t.NodeNames.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i);
        var basis = new List<double[]>();
        bool Probeer(double[] c)
        {
            var r = (double[])c.Clone();
            for (int k = 0; k < 2; k++)
                foreach (var q in basis)
                {
                    double s = 0;
                    for (int i = 0; i < N; i++) s += q[i] * r[i];
                    if (s == 0) continue;
                    for (int i = 0; i < N; i++) r[i] -= q[i] * s;
                }
            double nr = Math.Sqrt(r.Sum(v => v * v)), nc = Math.Sqrt(c.Sum(v => v * v));
            if (nr <= 1e-7 * Math.Max(1.0, nc)) return false;
            for (int i = 0; i < N; i++) r[i] /= nr;
            basis.Add(r);
            return true;
        }
        double[] Staaf(string a, string b)
        {
            var c = new double[N];
            var u = t.Unit(a, b);
            for (int k = 0; k < d; k++) { c[d * idx[a] + k] = u[k]; c[d * idx[b] + k] = -u[k]; }
            return c;
        }
        foreach (var m in t.Members) Probeer(Staaf(m.A, m.B));
        foreach (var kv in t.SupportsByNode)
            foreach (var dir in Supports.Directions(d, kv.Value))
            {
                var c = new double[N];
                for (int k = 0; k < d; k++) c[d * idx[kv.Key] + k] = dir[k];
                Probeer(c);
            }
        int added = 0;
        foreach (var (a, b) in Candidates(t))
        {
            if (minimal && basis.Count >= N) break;
            if (!Allowed(t, a, b)) continue;                 // an earlier added member may cross it now
            bool nuttig = Probeer(Staaf(a, b));
            if (minimal && !nuttig) continue;
            if (t.AddMember(a, b)) added++;
        }
        bool stabiel = basis.Count >= N;
        string txt = $"{added} member(s) added. " + (stabiel ? "The truss is stable." : "Not yet stable: add nodes, supports or members.");
        return new Outcome(added, stabiel, txt);
    }

    /// <summary>Bowyer-Watson Delaunay triangulation: returns the edges (index pairs).</summary>
    public static HashSet<(int, int)> Delaunay(List<(double x, double y)> pts)
    {
        var edges = new HashSet<(int, int)>();
        int n = pts.Count;
        if (n < 2) return edges;
        double minX = pts.Min(p => p.x), maxX = pts.Max(p => p.x), minY = pts.Min(p => p.y), maxY = pts.Max(p => p.y);
        double dm = Math.Max(Math.Max(maxX - minX, maxY - minY), 1e-6) * 20, mx = (minX + maxX) / 2, my = (minY + maxY) / 2;
        var all = new List<(double x, double y)>(pts) { (mx - dm, my - dm), (mx, my + dm), (mx + dm, my - dm) };
        var tris = new List<(int a, int b, int c)> { (n, n + 1, n + 2) };
        bool InCirc((int a, int b, int c) tr, (double x, double y) p)
        {
            var (ax, ay) = all[tr.a]; var (bx, by) = all[tr.b]; var (cx, cy) = all[tr.c];
            double d = 2 * (ax * (by - cy) + bx * (cy - ay) + cx * (ay - by));
            if (Math.Abs(d) < 1e-18) return false;
            double ux = ((ax * ax + ay * ay) * (by - cy) + (bx * bx + by * by) * (cy - ay) + (cx * cx + cy * cy) * (ay - by)) / d;
            double uy = ((ax * ax + ay * ay) * (cx - bx) + (bx * bx + by * by) * (ax - cx) + (cx * cx + cy * cy) * (bx - ax)) / d;
            double r2 = (ax - ux) * (ax - ux) + (ay - uy) * (ay - uy);
            return (p.x - ux) * (p.x - ux) + (p.y - uy) * (p.y - uy) < r2 * (1 - 1e-12);
        }
        for (int i = 0; i < n; i++)
        {
            var slecht = tris.Where(tr => InCirc(tr, all[i])).ToList();
            var rand = new Dictionary<(int, int), int>();
            foreach (var tr in slecht)
                foreach (var (u, v) in new[] { (tr.a, tr.b), (tr.b, tr.c), (tr.c, tr.a) })
                {
                    var k = u < v ? (u, v) : (v, u);
                    rand[k] = rand.TryGetValue(k, out var c) ? c + 1 : 1;
                }
            tris.RemoveAll(tr => slecht.Contains(tr));
            foreach (var kv in rand.Where(kv => kv.Value == 1)) tris.Add((kv.Key.Item1, kv.Key.Item2, i));
        }
        foreach (var tr in tris)
            foreach (var (u, v) in new[] { (tr.a, tr.b), (tr.b, tr.c), (tr.c, tr.a) })
                if (u < n && v < n) edges.Add(u < v ? (u, v) : (v, u));
        // collinear points give no triangles: connect them in order
        if (edges.Count == 0)
        {
            var ord = Enumerable.Range(0, n).OrderBy(i => pts[i].x).ThenBy(i => pts[i].y).ToList();
            for (int i = 0; i + 1 < n; i++) edges.Add(ord[i] < ord[i + 1] ? (ord[i], ord[i + 1]) : (ord[i + 1], ord[i]));
        }
        return edges;
    }
}
