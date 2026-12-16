namespace VakwerkFBD.Core.Model;

/// <summary>Something wrong with the model, and the nodes and members it is about (so the drawing can highlight them).</summary>
public sealed record Problem(string Text, IReadOnlyList<string> Nodes, IReadOnlyList<Member> Members, bool IsWarning = false);

/// <summary>Finds the parts of a model that stop it from being solved: loose nodes, nodes on top of each other, members of zero
/// length and the nodes that can still move freely (a mechanism).</summary>
public static class Problems
{
    public static List<Problem> Find(Truss t, bool mechanism = true)
    {
        var uit = new List<Problem>();
        if (t.NodeCount == 0) return uit;
        var verbonden = new HashSet<string>(t.Members.SelectMany(m => new[] { m.A, m.B }));
        var los = t.NodeNames.Where(n => !verbonden.Contains(n)).ToList();
        if (los.Count > 0) uit.Add(new Problem("Loose node(s) without a member: " + string.Join(", ", los), los, Array.Empty<Member>()));
        foreach (var g in t.NodeNames.GroupBy(n => (Math.Round(t.P(n).X, 6), Math.Round(t.P(n).Y, 6), Math.Round(t.P(n).Z, 6))).Where(g => g.Count() > 1))
            uit.Add(new Problem($"Nodes {string.Join(", ", g)} are at the same position", g.ToList(), Array.Empty<Member>()));
        var nul = t.Members.Where(m => t.Length(m) < 1e-9).ToList();
        if (nul.Count > 0) uit.Add(new Problem("Member(s) of zero length: " + string.Join(", ", nul), Array.Empty<string>(), nul));
        if (t.SupportsByNode.Count == 0) uit.Add(new Problem("No supports: the whole truss can move", t.NodeNames.ToList(), Array.Empty<Member>()));
        else if (mechanism && t.Members.Count > 0)
        {
            var vrij = MechanismNodes(t).Where(n => verbonden.Contains(n)).ToList();
            if (vrij.Count > 0)
                uit.Add(new Problem("Mechanism: these nodes can still move (add a member or a support to fix them): " + string.Join(", ", vrij.Take(12)) +
                                    (vrij.Count > 12 ? $" (and {vrij.Count - 12} more)" : ""),
                                    vrij, t.Members.Where(m => vrij.Contains(m.A) && vrij.Contains(m.B)).ToList()));
        }
        return uit;
    }

    /// <summary>The nodes that move in a zero-energy mode: the null space of the stiffness matrix of the free degrees of freedom
    /// (unit EA, the supports held), found with Gauss-Jordan elimination. Empty when the truss is stable.</summary>
    public static List<string> MechanismNodes(Truss t)
    {
        int d = t.Dim;
        var names = t.NodeNames;
        var idx = new Dictionary<string, int>();
        for (int i = 0; i < names.Count; i++) idx[names[i]] = i;
        int ndof = d * names.Count;
        var vast = new HashSet<int>();
        foreach (var kv in t.SupportsByNode)
            if (idx.TryGetValue(kv.Key, out int ni))
                foreach (var dir in Supports.Directions(d, kv.Value)) vast.Add(d * ni + Supports.MainAxis(dir));
        var vrij = Enumerable.Range(0, ndof).Where(i => !vast.Contains(i)).ToArray();
        int n = vrij.Length;
        if (n == 0) return new();
        var pos = new int[ndof];
        Array.Fill(pos, -1);
        for (int i = 0; i < n; i++) pos[vrij[i]] = i;
        var K = new double[n, n];
        foreach (var m in t.Members)
        {
            var v = t.P(m.B) - t.P(m.A);
            if (d == 2) v = new Vec3(v.X, v.Y, 0);
            double L = v.Length;
            if (L < 1e-12) continue;
            var e = v * (1.0 / L);
            int ia = d * idx[m.A], ib = d * idx[m.B];
            for (int r = 0; r < d; r++)
                for (int c = 0; c < d; c++)
                {
                    double k = e[r] * e[c] / L;
                    void Add(int i, int j, double w) { if (pos[i] >= 0 && pos[j] >= 0) K[pos[i], pos[j]] += w; }
                    Add(ia + r, ia + c, k); Add(ib + r, ib + c, k); Add(ia + r, ib + c, -k); Add(ib + r, ia + c, -k);
                }
        }
        // Gauss-Jordan with partial pivoting; columns without a pivot span the null space
        double schaal = 0;
        for (int i = 0; i < n; i++) schaal = Math.Max(schaal, Math.Abs(K[i, i]));
        double tol = Math.Max(schaal, 1e-12) * 1e-9;
        var pivotKolom = new List<int>();
        var vrijeKolommen = new List<int>();
        int rij = 0;
        for (int c = 0; c < n; c++)
        {
            int best = -1; double bv = tol;
            for (int r = rij; r < n; r++) if (Math.Abs(K[r, c]) > bv) { bv = Math.Abs(K[r, c]); best = r; }
            if (best < 0) { vrijeKolommen.Add(c); for (int r = rij; r < n; r++) K[r, c] = 0; continue; }
            if (best != rij) for (int j = 0; j < n; j++) (K[rij, j], K[best, j]) = (K[best, j], K[rij, j]);
            double p = K[rij, c];
            for (int j = c; j < n; j++) K[rij, j] /= p;
            for (int r = 0; r < n; r++)
            {
                if (r == rij) continue;
                double f = K[r, c];
                if (Math.Abs(f) < 1e-300) continue;
                for (int j = c; j < n; j++) K[r, j] -= f * K[rij, j];
            }
            pivotKolom.Add(c);
            rij++;
        }
        var beweegt = new HashSet<int>();
        foreach (int f in vrijeKolommen)
        {
            var mode = new double[n];
            mode[f] = 1;
            for (int r = 0; r < pivotKolom.Count; r++) mode[pivotKolom[r]] = -K[r, f];
            double max = mode.Max(Math.Abs);
            for (int i = 0; i < n; i++) if (Math.Abs(mode[i]) > 1e-6 * max) beweegt.Add(vrij[i] / d);
        }
        return beweegt.OrderBy(i => i).Select(i => names[i]).ToList();
    }
}
