using VakwerkFBD.Core.Model;

namespace VakwerkFBD.Core.Solver;

/// <summary>One buckling mode: load factor λ (the analysed load × λ makes the structure buckle) and its shape.</summary>
public class BucklingMode
{
    public double Lambda { get; init; }
    /// <summary>true: the nodes of the model move (sway, chord or whole structure); false: one or more members bow between their nodes.</summary>
    public bool Global { get; init; }
    /// <summary>Mode shape at the model nodes (largest translation = 1).</summary>
    public Dictionary<string, Vec3> Shape { get; } = new();
    /// <summary>Mode shape along every member (nsub + 1 points from A to B).</summary>
    public Dictionary<Member, Vec3[]> MemberShape { get; } = new();
    /// <summary>Share of the bending energy of the mode per member (0..1).</summary>
    public Dictionary<Member, double> Participation { get; } = new();
    /// <summary>Member that takes the largest share of the mode.</summary>
    public Member? Main { get; set; }
}

public class BucklingResult
{
    public List<BucklingMode> Modes { get; } = new();
    /// <summary>Axial forces under the analysed load (first order), tension positive.</summary>
    public Dictionary<Member, double> N { get; } = new();
    /// <summary>Critical axial force per compressed member [kN] from the lowest mode it takes part in; null when none of the modes found.</summary>
    public Dictionary<Member, double?> Ncr { get; } = new();
    public Dictionary<Member, int> ModeOf { get; } = new();
    public int Subdivisions { get; init; }
    public int Dofs { get; init; }
    public double MillisecondsUsed { get; set; }
    public double AlphaCr => Modes.Count > 0 ? Modes[0].Lambda : double.PositiveInfinity;
    public BucklingMode? FirstGlobal => Modes.FirstOrDefault(m => m.Global);
    public BucklingMode? FirstLocal => Modes.FirstOrDefault(m => !m.Global);
    public double AlphaCrGlobal => FirstGlobal?.Lambda ?? double.PositiveInfinity;
}

public class SecondOrderResult
{
    /// <summary>Member forces along the member: one entry per sub-element (A to B).</summary>
    public Dictionary<Member, FrameMemberForces[]> Parts { get; } = new();
    public Dictionary<string, Vec3> Displacements { get; } = new();
    public Dictionary<string, Vec3> FirstOrderDisplacements { get; } = new();
    public double ImperfectionAmplitude { get; init; }
    public string ImperfectionText { get; init; } = "";
    public int Iterations { get; set; }
    public bool Converged { get; set; }

    public double N(Member m) => Parts[m].Average(p => p.N);
    public double MaxMy(Member m) => Parts[m].Max(p => p.MaxMy);
    public double MaxMz(Member m) => Parts[m].Max(p => p.MaxMz);
    public double EndMoment(Member m)
    {
        var a = Parts[m][0].End; var b = Parts[m][^1].End;
        return Math.Max(Math.Sqrt(a[4] * a[4] + a[5] * a[5]), Math.Sqrt(b[10] * b[10] + b[11] * b[11]));
    }
    /// <summary>Largest displacement second order / first order (the amplification of the imperfection and the loads).</summary>
    public double Amplification
    {
        get
        {
            double a = Displacements.Values.DefaultIfEmpty(Vec3.Zero).Max(v => v.Length), b = FirstOrderDisplacements.Values.DefaultIfEmpty(Vec3.Zero).Max(v => v.Length);
            return b > 1e-15 ? a / b : 1;
        }
    }
}

/// <summary>Stability of the frame model (EN 1993-1-1 5.2 / 5.3): every member split into sub-elements so a member can bow between
/// its nodes; geometric stiffness K_G(N) of each sub-element (consistent, cubic shape functions).
/// Linear buckling: K φ = λ (−K_G) φ for the lowest positive λ (Cholesky K = L·Lᵀ, then the symmetric eigenproblem
/// L⁻¹(−K_G)L⁻ᵀ y = (1/λ) y with Householder + QL). Second order: (K + K_G(N)) u = F − K_G(N) u0 with the imperfection u0,
/// iterated until N no longer changes. Hinges and bolt-group springs are extra rotation unknowns per member end (not condensed),
/// so the geometric stiffness acts on them too.</summary>
public static class StabilitySolver
{
    const int MaxDense = 1400;

    sealed class Sub
    {
        public Member M;
        public int Seg;
        public int[] Dof = new int[12];
        public double L;
        public double[] T = new double[9];
        public double[] Kb = new double[144];
        public double[] Fb = new double[12];
        public Vec3 Wl;
        public FrameSection S = null!;
        public double N;
    }

    sealed class Mesh
    {
        public int Dim, Nsub, Neq;
        public List<Vec3> Pos = new();
        public Dictionary<string, int> NodeIndex = new();
        public int[] Eq = null!;                         // mesh node * 6 + k
        public List<Sub> Subs = new();
        public Dictionary<Member, List<int>> MeshNodes = new();   // per member: mesh nodes A .. B
        public List<(int[] a, int[] b, double[] S)> Springs = new();
        public double[] F = null!;                       // nodal + equivalent member loads
        public List<(string label, string node, Vec3 dir, int meshNode, int ax, double sign)> Rc = new();
    }

    static Mesh Build(Truss t, FrameOptions o, int nsub)
    {
        int d = t.Dim;
        var me = new Mesh { Dim = d, Nsub = nsub };
        foreach (var n in t.NodeNames) { me.NodeIndex[n] = me.Pos.Count; me.Pos.Add(d == 2 ? new Vec3(t.P(n).X, t.P(n).Y, 0) : t.P(n)); }
        foreach (var m in t.Members)
        {
            var list = new List<int> { me.NodeIndex[m.A] };
            var a = me.Pos[me.NodeIndex[m.A]]; var b = me.Pos[me.NodeIndex[m.B]];
            for (int i = 1; i < nsub; i++) { list.Add(me.Pos.Count); me.Pos.Add(a + (b - a) * (i / (double)nsub)); }
            list.Add(me.NodeIndex[m.B]);
            me.MeshNodes[m] = list;
        }
        int nn = me.Pos.Count, nOrig = t.NodeCount;
        // rotation unknowns at a model node only when some member end is not a hinge there
        var stiff = new HashSet<string>();
        foreach (var m in t.Members)
            if (Spring(m, o) is not 0.0) { stiff.Add(m.A); stiff.Add(m.B); }
        var fixedT = new HashSet<int>();
        foreach (var n in t.SupportsByNode.Keys.OrderBy(k => k, StringComparer.Ordinal))
            foreach (var dir in Supports.Directions(d, t.SupportsByNode[n]))
            {
                int ax = Supports.MainAxis(dir);
                fixedT.Add(6 * me.NodeIndex[n] + ax);
                double sg = Math.Sign(dir[ax]);
                me.Rc.Add(($"R{"XYZ"[ax]}_{n}", n, dir, me.NodeIndex[n], ax, sg == 0 ? 1.0 : sg));
            }
        me.Eq = new int[6 * nn];
        int neq = 0;
        var names = t.NodeNames;
        for (int i = 0; i < 6 * nn; i++)
        {
            int k = i % 6, node = i / 6;
            bool off = d == 2 && (k == 2 || k == 3 || k == 4)
                       || fixedT.Contains(i)
                       || k >= 3 && node < nOrig && !stiff.Contains(names[node]);
            me.Eq[i] = off ? -1 : neq++;
        }
        int[] Rot(int node) => new[] { me.Eq[6 * node + 3], me.Eq[6 * node + 4], me.Eq[6 * node + 5] };
        int[] Private()
        {
            var r = new int[3];
            for (int k = 0; k < 3; k++) r[k] = d == 2 && k < 2 ? -1 : neq++;
            return r;
        }

        foreach (var m in t.Members)
        {
            var nodes = me.MeshNodes[m];
            var sec = o.Section?.Invoke(m) ?? FrameSection.Default;
            var w = o.MemberLoads is not null && o.MemberLoads.TryGetValue(m, out var wg) ? wg : Vec3.Zero;
            double ks = Spring(m, o);
            int[]? pa = null, pb = null;
            for (int sgi = 0; sgi < nsub; sgi++)
            {
                int na = nodes[sgi], nb = nodes[sgi + 1];
                var s = new Sub { M = m, Seg = sgi, S = sec };
                var v = me.Pos[nb] - me.Pos[na];
                s.L = v.Length;
                if (s.L < 1e-12) throw new InvalidOperationException($"Member {m} has zero length.");
                Axes(v * (1.0 / s.L), d, s.T);
                BeamK(sec, s.L, s.Kb);
                s.Wl = new Vec3(Row(s.T, 0).Dot(w), Row(s.T, 1).Dot(w), Row(s.T, 2).Dot(w));
                FixedEnd(s.Wl, s.L, s.Fb);
                for (int k = 0; k < 3; k++) { s.Dof[k] = me.Eq[6 * na + k]; s.Dof[6 + k] = me.Eq[6 * nb + k]; }
                var ra = Rot(na); var rb = Rot(nb);
                if (sgi == 0 && !double.IsNaN(ks)) { pa = Private(); ra = pa; me.Springs.Add((pa, Rot(na), SpringMatrix(s.T, ks, sec.GJ / s.L, d))); }
                if (sgi == nsub - 1 && !double.IsNaN(ks)) { pb = Private(); rb = pb; me.Springs.Add((pb, Rot(nb), SpringMatrix(s.T, ks, sec.GJ / s.L, d))); }
                for (int k = 0; k < 3; k++) { s.Dof[3 + k] = ra[k]; s.Dof[9 + k] = rb[k]; }
                me.Subs.Add(s);
            }
        }
        me.Neq = neq;
        me.F = new double[neq];
        foreach (var kv in t.Loads)
            for (int k = 0; k < 3; k++)
            {
                int e = me.Eq[6 * me.NodeIndex[kv.Key] + k];
                if (e >= 0) me.F[e] += kv.Value[k];
            }
        foreach (var s in me.Subs)
        {
            var g = ToGlobal(s.T, s.Fb);
            for (int r = 0; r < 12; r++) if (s.Dof[r] >= 0) me.F[s.Dof[r]] -= g[r];
        }
        return me;
    }

    static double Spring(Member m, FrameOptions o)
    {
        double ks = o.Joints switch { JointType.Pinned => 0, JointType.Rigid => double.NaN, _ => Math.Max(0, o.EndSpring?.Invoke(m) ?? 0) };
        return double.IsPositiveInfinity(ks) ? double.NaN : ks;
    }

    static Vec3 Row(double[] T, int r) => new(T[3 * r], T[3 * r + 1], T[3 * r + 2]);

    static void Axes(Vec3 x, int d, double[] T)
    {
        var up = d == 2 ? new Vec3(0, 1, 0) : new Vec3(0, 0, 1);
        var refv = Math.Abs(x.Dot(up)) > 0.999 ? new Vec3(1, 0, 0) : up;
        var y = refv.Cross(x).Normalized();
        var z = x.Cross(y);
        for (int k = 0; k < 3; k++) { T[k] = x[k]; T[3 + k] = y[k]; T[6 + k] = z[k]; }
    }

    static void Sym(double[] K, int r, int c, double v) { K[r * 12 + c] += v; if (r != c) K[c * 12 + r] += v; }

    static void BeamK(FrameSection s, double L, double[] K)
    {
        double L2 = L * L, L3 = L2 * L;
        double a = s.EA / L; Sym(K, 0, 0, a); Sym(K, 6, 6, a); Sym(K, 0, 6, -a);
        double g = s.GJ / L; Sym(K, 3, 3, g); Sym(K, 9, 9, g); Sym(K, 3, 9, -g);
        double z = s.EIz;
        Sym(K, 1, 1, 12 * z / L3); Sym(K, 1, 5, 6 * z / L2); Sym(K, 1, 7, -12 * z / L3); Sym(K, 1, 11, 6 * z / L2);
        Sym(K, 5, 5, 4 * z / L); Sym(K, 5, 7, -6 * z / L2); Sym(K, 5, 11, 2 * z / L);
        Sym(K, 7, 7, 12 * z / L3); Sym(K, 7, 11, -6 * z / L2); Sym(K, 11, 11, 4 * z / L);
        double y = s.EIy;
        Sym(K, 2, 2, 12 * y / L3); Sym(K, 2, 4, -6 * y / L2); Sym(K, 2, 8, -12 * y / L3); Sym(K, 2, 10, -6 * y / L2);
        Sym(K, 4, 4, 4 * y / L); Sym(K, 4, 8, 6 * y / L2); Sym(K, 4, 10, 2 * y / L);
        Sym(K, 8, 8, 12 * y / L3); Sym(K, 8, 10, 6 * y / L2); Sym(K, 10, 10, 4 * y / L);
    }

    /// <summary>Consistent geometric stiffness of a beam with axial force N (tension positive), local axes.</summary>
    static double[] GeoK(double N, double L)
    {
        var K = new double[144];
        double c = N / L, L2 = L * L;
        // v - θz
        Sym(K, 1, 1, c * 6 / 5); Sym(K, 1, 5, c * L / 10); Sym(K, 1, 7, -c * 6 / 5); Sym(K, 1, 11, c * L / 10);
        Sym(K, 5, 5, c * 2 * L2 / 15); Sym(K, 5, 7, -c * L / 10); Sym(K, 5, 11, -c * L2 / 30);
        Sym(K, 7, 7, c * 6 / 5); Sym(K, 7, 11, -c * L / 10); Sym(K, 11, 11, c * 2 * L2 / 15);
        // w - θy
        Sym(K, 2, 2, c * 6 / 5); Sym(K, 2, 4, -c * L / 10); Sym(K, 2, 8, -c * 6 / 5); Sym(K, 2, 10, -c * L / 10);
        Sym(K, 4, 4, c * 2 * L2 / 15); Sym(K, 4, 8, c * L / 10); Sym(K, 4, 10, -c * L2 / 30);
        Sym(K, 8, 8, c * 6 / 5); Sym(K, 8, 10, c * L / 10); Sym(K, 10, 10, c * 2 * L2 / 15);
        return K;
    }

    static void FixedEnd(Vec3 w, double L, double[] F)
    {
        double L2 = L * L;
        F[0] = F[6] = -w.X * L / 2;
        F[1] = F[7] = -w.Y * L / 2; F[5] = -w.Y * L2 / 12; F[11] = w.Y * L2 / 12;
        F[2] = F[8] = -w.Z * L / 2; F[4] = w.Z * L2 / 12; F[10] = -w.Z * L2 / 12;
    }

    /// <summary>Spring between a private end rotation and the node rotation: k about local y and z, torsion held (penalty).</summary>
    static double[] SpringMatrix(double[] T, double ks, double gjl, int d)
    {
        var diag = new[] { d == 2 ? 0 : 1e4 * Math.Max(gjl, 1e-6), ks, ks };
        var S = new double[9];
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 3; c++)
            {
                double v = 0;
                for (int k = 0; k < 3; k++) v += T[3 * k + r] * diag[k] * T[3 * k + c];
                S[3 * r + c] = v;
            }
        return S;
    }

    static double[] ToGlobal(double[] T, double[] fl)
    {
        var g = new double[12];
        for (int r = 0; r < 12; r++)
        {
            int rb = r / 3 * 3, rr = r % 3;
            for (int k = 0; k < 3; k++) g[r] += T[3 * k + rr] * fl[rb + k];
        }
        return g;
    }

    static double[] ToLocal(double[] T, double[] ug)
    {
        var l = new double[12];
        for (int r = 0; r < 12; r++)
        {
            int rb = r / 3 * 3, rr = r % 3;
            for (int k = 0; k < 3; k++) l[r] += T[3 * rr + k] * ug[rb + k];
        }
        return l;
    }

    static double[] RotateMatrix(double[] T, double[] Kl)
    {
        var tmp = new double[144];
        var Kg = new double[144];
        for (int r = 0; r < 12; r++)
            for (int c = 0; c < 12; c++)
            {
                int cb = c / 3 * 3, cc = c % 3;
                double s = 0;
                for (int k = 0; k < 3; k++) s += Kl[r * 12 + cb + k] * T[3 * k + cc];
                tmp[r * 12 + c] = s;
            }
        for (int r = 0; r < 12; r++)
        {
            int rb = r / 3 * 3, rr = r % 3;
            for (int c = 0; c < 12; c++)
            {
                double s = 0;
                for (int k = 0; k < 3; k++) s += T[3 * k + rr] * tmp[(rb + k) * 12 + c];
                Kg[r * 12 + c] = s;
            }
        }
        return Kg;
    }

    static void Add(double[] K, int n, int[] dof, double[] ke)
    {
        for (int r = 0; r < 12; r++)
        {
            int er = dof[r];
            if (er < 0) continue;
            for (int c = 0; c < 12; c++)
            {
                int ec = dof[c];
                if (ec >= 0) K[er * n + ec] += ke[r * 12 + c];
            }
        }
    }

    static double[] Stiffness(Mesh me)
    {
        int n = me.Neq;
        var K = new double[n * n];
        foreach (var s in me.Subs) Add(K, n, s.Dof, RotateMatrix(s.T, s.Kb));
        foreach (var (a, b, S) in me.Springs)
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                {
                    double v = S[3 * r + c];
                    if (v == 0) continue;
                    if (a[r] >= 0 && a[c] >= 0) K[a[r] * n + a[c]] += v;
                    if (b[r] >= 0 && b[c] >= 0) K[b[r] * n + b[c]] += v;
                    if (a[r] >= 0 && b[c] >= 0) K[a[r] * n + b[c]] -= v;
                    if (b[r] >= 0 && a[c] >= 0) K[b[r] * n + a[c]] -= v;
                }
        return K;
    }

    static double[] Geometric(Mesh me)
    {
        int n = me.Neq;
        var G = new double[n * n];
        foreach (var s in me.Subs) Add(G, n, s.Dof, RotateMatrix(s.T, GeoK(s.N, s.L)));
        return G;
    }

    static double[] Gather(Sub s, double[] u)
    {
        var ue = new double[12];
        for (int k = 0; k < 12; k++) ue[k] = s.Dof[k] >= 0 ? u[s.Dof[k]] : 0;
        return ue;
    }

    /// <summary>Axial force of every sub-element from the displacements.</summary>
    static void AxialForces(Mesh me, double[] u)
    {
        foreach (var s in me.Subs)
        {
            var ul = ToLocal(s.T, Gather(s, u));
            s.N = s.S.EA / s.L * (ul[6] - ul[0]);   // the mean over the sub-element
        }
    }

    static double[] Solve(double[] K, int n, double[] F, string what)
    {
        var a = (double[])K.Clone();
        var b = (double[])F.Clone();
        return LinearAlgebra.SolveInPlace(a, n, b, 1e-14) ?? throw new InvalidOperationException(what);
    }

    /// <summary>Number of sub-elements per member: 4 when the model is small, fewer for big 3D models (at least 2).</summary>
    public static int Subdivisions(Truss t)
    {
        int per = t.Dim == 2 ? 3 : 6;
        for (int ns = 4; ns >= 2; ns--)
            if (per * (t.NodeCount + (ns - 1) * t.Members.Count) + 2 * per * t.Members.Count <= MaxDense) return ns;
        return 2;
    }

    /// <summary>Up to this many unknowns the buckling modes come from the full dense eigen decomposition (exactly as before);
    /// above it from subspace iteration, which only looks for the lowest modes (10 to 100 times faster on 3D models).</summary>
    public const int DenseEigenMax = 300;

    /// <param name="dense">null: dense up to <see cref="DenseEigenMax"/> unknowns, subspace above; true / false forces one
    /// method (for comparison tests).</param>
    public static BucklingResult Buckling(Truss t, FrameOptions o, int modes = 12, int nsub = 0, bool? dense = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (t.NodeCount < 2 || t.Members.Count == 0) throw new InvalidOperationException("Model too small: at least 2 nodes and 1 member are needed.");
        if (nsub <= 0) nsub = Subdivisions(t);
        var me = Build(t, o, nsub);
        int n = me.Neq;
        var K = Stiffness(me);
        var res = new BucklingResult { Subdivisions = nsub, Dofs = n };
        if (dense ?? n <= DenseEigenMax) BucklingDense(t, me, K, n, modes, res);
        else BucklingSubspace(t, me, K, n, modes, res);
        foreach (var m in t.Members)
        {
            res.Ncr[m] = null;
            if (res.N[m] >= -1e-12) continue;
            for (int i = 0; i < res.Modes.Count; i++)
            {
                var md = res.Modes[i];
                double p = md.Participation.TryGetValue(m, out var v) ? v : 0, pmax = md.Participation.Values.DefaultIfEmpty(0).Max();
                if (p >= 0.25 * pmax && p > 1e-6)
                {
                    res.Ncr[m] = md.Lambda * -res.N[m];
                    res.ModeOf[m] = i;
                    break;
                }
            }
        }
        res.MillisecondsUsed = sw.Elapsed.TotalMilliseconds;
        return res;
    }

    static void BucklingDense(Truss t, Mesh me, double[] K, int n, int modes, BucklingResult res)
    {
        var u = Solve(K, n, me.F, "Mechanism: the stiffness matrix is singular.\nThe structure is not stable (too few members or supports).");
        AxialForces(me, u);
        foreach (var m in t.Members) res.N[m] = me.Subs.Where(s => s.M == m).Average(s => s.N);

        // K = L Lᵀ ; C = L⁻¹ (−K_G) L⁻ᵀ
        var Lc = (double[])K.Clone();
        if (!Cholesky(Lc, n)) throw new InvalidOperationException("Mechanism: the stiffness matrix is not positive definite.");
        var G = Geometric(me);
        for (int i = 0; i < G.Length; i++) G[i] = -G[i];
        var X = new double[n * n];                 // X = L⁻¹ G (column by column)
        var col = new double[n];
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++) col[i] = G[i * n + j];
            Forward(Lc, n, col);
            for (int i = 0; i < n; i++) X[i * n + j] = col[i];
        }
        var C = new double[n * n];                 // C = L⁻¹ Xᵀ
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++) col[i] = X[j * n + i];
            Forward(Lc, n, col);
            for (int i = 0; i < n; i++) C[i * n + j] = col[i];
        }
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++) { double v = (C[i * n + j] + C[j * n + i]) / 2; C[i * n + j] = v; C[j * n + i] = v; }
        var (mu, V) = SymmetricEigen(C, n);
        double mmax = mu.Length == 0 ? 0 : mu.Max(Math.Abs);
        var order = Enumerable.Range(0, mu.Length).Where(i => mu[i] > 1e-9 * Math.Max(mmax, 1e-300)).OrderByDescending(i => mu[i]).Take(modes).ToList();
        foreach (int idx in order)
        {
            var y = new double[n];
            for (int i = 0; i < n; i++) y[i] = V[i * n + idx];
            Backward(Lc, n, y);                    // φ = L⁻ᵀ y
            res.Modes.Add(MakeMode(t, me, y, 1.0 / mu[idx]));
        }
    }

    /// <summary>K factored once (envelope Cholesky on all cores); the lowest modes of C = L⁻¹(−K_G)L⁻ᵀ by subspace iteration with
    /// Rayleigh-Ritz: only C·Y is needed (two block triangular solves and a sparse K_G product), never C itself. The p largest
    /// eigenvalues by size converge; the positive ones among them are the lowest buckling modes. When fewer positive modes than
    /// asked are found the subspace is made larger (tension members give negative eigenvalues that can crowd it).</summary>
    static void BucklingSubspace(Truss t, Mesh me, double[] K, int n, int modes, BucklingResult res)
    {
        // renumber the unknowns (reverse Cuthill-McKee) so the envelope of K, and with it the factor, is narrow
        var perm = ReverseCuthillMcKee(K, n);             // perm[new] = old
        var Kp = Permute(K, n, perm);
        var f = Factor(Kp, n, "Mechanism: the stiffness matrix is singular.\nThe structure is not stable (too few members or supports).",
                       "Mechanism: the stiffness matrix is not positive definite.");
        var Fp = new double[n];
        for (int k = 0; k < n; k++) Fp[k] = me.F[perm[k]];
        var up = f.Solve(Fp);
        var u = new double[n];
        for (int k = 0; k < n; k++) u[perm[k]] = up[k];
        AxialForces(me, u);
        foreach (var m in t.Members) res.N[m] = me.Subs.Where(s => s.M == m).Average(s => s.N);
        var Gp = Permute(Geometric(me), n, perm);
        var (rowPtr, colIdx, val) = Csr(Gp, n, -1.0);

        int p = Math.Min(n, Math.Max(3 * modes, modes + 16));
        for (int attempt = 0; ; attempt++)
        {
            var found = Subspace(f, rowPtr, colIdx, val, n, p, modes, out bool full);
            // fewer positive modes than asked: tension members give negative eigenvalues that can fill the subspace, so try a
            // larger one (twice at most); a model with fewer compressed members simply has fewer modes
            if (found.Count >= modes || p >= n || attempt >= 2)
            {
                foreach (var (mu, phiP) in found)
                {
                    var phi = new double[n];
                    for (int k = 0; k < n; k++) phi[perm[k]] = phiP[k];
                    res.Modes.Add(MakeMode(t, me, phi, 1.0 / mu));
                }
                return;
            }
            p = Math.Min(n, 2 * p);
        }
    }

    /// <summary>Reverse Cuthill-McKee order of the graph of the non-zeros of A: perm[new index] = old index.</summary>
    static int[] ReverseCuthillMcKee(double[] A, int n)
    {
        var adj = new List<int>[n];
        for (int i = 0; i < n; i++)
        {
            adj[i] = new List<int>();
            int ri = i * n;
            for (int j = 0; j < n; j++) if (j != i && A[ri + j] != 0) adj[i].Add(j);
        }
        var order = new List<int>(n);
        var seen = new bool[n];
        while (order.Count < n)
        {
            // start each component at a node of least degree
            int start = -1;
            for (int i = 0; i < n; i++) if (!seen[i] && (start < 0 || adj[i].Count < adj[start].Count)) start = i;
            var q = new Queue<int>();
            q.Enqueue(start); seen[start] = true;
            while (q.Count > 0)
            {
                int v = q.Dequeue();
                order.Add(v);
                foreach (int w in adj[v].Where(w => !seen[w]).OrderBy(w => adj[w].Count))
                {
                    seen[w] = true;
                    q.Enqueue(w);
                }
            }
        }
        order.Reverse();
        return order.ToArray();
    }

    /// <summary>P A Pᵀ: B[i, j] = A[perm[i], perm[j]].</summary>
    static double[] Permute(double[] A, int n, int[] perm)
    {
        var B = new double[n * n];
        SpdFactor.For(0, n, i =>
        {
            int ri = perm[i] * n, bi = i * n;
            for (int j = 0; j < n; j++) B[bi + j] = A[ri + perm[j]];
        });
        return B;
    }

    /// <summary>Subspace iteration for the largest positive eigenvalues μ of C; returns (μ, φ = L⁻ᵀ y) largest μ first.
    /// full: the subspace is filled with converged eigenvalues, so more positive ones may lie below it.</summary>
    static List<(double mu, double[] phi)> Subspace(SpdFactor f, int[] rowPtr, int[] colIdx, double[] val, int n, int p, int modes, out bool full)
    {
        var rnd = new Random(1);
        var Y = new double[n * p];
        for (int i = 0; i < Y.Length; i++) Y[i] = rnd.NextDouble() - 0.5;
        Orthonormalize(Y, n, p);
        var W = new double[n * p];
        double[] theta = Array.Empty<double>();
        double[] S = Array.Empty<double>();
        double[] CX = new double[n * p], X = new double[n * p];
        List<int> wanted = new();
        double scale = 0;
        full = false;
        int it = 0;
        for (; it < 400; it++)
        {
            // W = C Y = L⁻¹ (−K_G) L⁻ᵀ Y
            var Z = (double[])Y.Clone();
            f.BackwardBlock(Z, p);
            Array.Clear(W);
            SpdFactor.For(0, n, i =>
            {
                for (int k = rowPtr[i]; k < rowPtr[i + 1]; k++) SpdFactor.Axpy(val[k], Z, colIdx[k] * p, W, i * p, p);
            });
            f.ForwardBlock(W, p);
            // Rayleigh-Ritz: H = Yᵀ W
            var H = new double[p * p];
            for (int a = 0; a < p; a++)
                for (int b = a; b < p; b++)
                {
                    double v = 0;
                    for (int i = 0; i < n; i++) v += Y[i * p + a] * W[i * p + b];
                    H[a * p + b] = v; H[b * p + a] = v;
                }
            for (int a = 0; a < p; a++)
                for (int b = a + 1; b < p; b++) { double v = (H[a * p + b] + H[b * p + a]) / 2; H[a * p + b] = v; H[b * p + a] = v; }
            (theta, S) = SymmetricEigen(H, p);
            // Ritz vectors X = Y S and C X = W S
            Array.Clear(X); Array.Clear(CX);
            SpdFactor.For(0, n, i =>
            {
                for (int a = 0; a < p; a++)
                {
                    double y = Y[i * p + a], w = W[i * p + a];
                    for (int c = 0; c < p; c++) { double sac = S[a * p + c]; X[i * p + c] += y * sac; CX[i * p + c] += w * sac; }
                }
            });
            scale = theta.Length == 0 ? 0 : theta.Max(Math.Abs);
            var th = theta;
            double thr = 1e-9 * Math.Max(scale, 1e-300);
            wanted = Enumerable.Range(0, p).Where(c => th[c] > thr).OrderByDescending(c => th[c]).Take(modes).ToList();
            // converged: residual ‖C x − θ x‖ small for every wanted Ritz pair (x has unit length)
            bool done = it > 0;
            int convergedAll = 0;
            for (int c = 0; c < p; c++)
            {
                double r = 0;
                for (int i = 0; i < n; i++) { double d = CX[i * p + c] - th[c] * X[i * p + c]; r += d * d; }
                bool ok = Math.Sqrt(r) <= 1e-8 * Math.Max(scale, 1e-300);
                if (ok) convergedAll++;
                else if (wanted.Contains(c)) done = false;
            }
            full = convergedAll == p;
            if (done) break;
            // next subspace: C X, orthonormalized
            Array.Copy(CX, Y, Y.Length);
            Orthonormalize(Y, n, p);
        }
        var outp = new List<(double, double[])>();
        foreach (int c in wanted)
        {
            var y = new double[n];
            for (int i = 0; i < n; i++) y[i] = X[i * p + c];
            f.BackwardInPlace(y);                  // φ = L⁻ᵀ y
            int imax = 0;
            for (int i = 1; i < n; i++) if (Math.Abs(y[i]) > Math.Abs(y[imax])) imax = i;
            if (y[imax] < 0) for (int i = 0; i < n; i++) y[i] = -y[i];   // a fixed sign, so the imperfection does not depend on the run
            outp.Add((theta[c], y));
        }
        return outp;
    }

    /// <summary>Modified Gram-Schmidt on the p columns of Y (n × p, row-major).</summary>
    static void Orthonormalize(double[] Y, int n, int p)
    {
        for (int c = 0; c < p; c++)
        {
            for (int pass = 0; pass < 2; pass++)
                for (int b = 0; b < c; b++)
                {
                    double d = 0;
                    for (int i = 0; i < n; i++) d += Y[i * p + b] * Y[i * p + c];
                    for (int i = 0; i < n; i++) Y[i * p + c] -= d * Y[i * p + b];
                }
            double nr = 0;
            for (int i = 0; i < n; i++) nr += Y[i * p + c] * Y[i * p + c];
            nr = Math.Sqrt(nr);
            if (nr < 1e-300)
            {
                for (int i = 0; i < n; i++) Y[i * p + c] = ((i * 7919 + c * 104729) % 1000) / 1000.0 - 0.5;   // degenerate: new direction
                c--;
                continue;
            }
            for (int i = 0; i < n; i++) Y[i * p + c] /= nr;
        }
    }

    /// <summary>Sparse copy (CSR) of a dense matrix, times a factor.</summary>
    static (int[] rowPtr, int[] colIdx, double[] val) Csr(double[] A, int n, double factor)
    {
        var rp = new int[n + 1];
        var ci = new List<int>();
        var vv = new List<double>();
        for (int i = 0; i < n; i++)
        {
            int ri = i * n;
            for (int j = 0; j < n; j++) if (A[ri + j] != 0) { ci.Add(j); vv.Add(factor * A[ri + j]); }
            rp[i + 1] = ci.Count;
        }
        return (rp, ci.ToArray(), vv.ToArray());
    }

    /// <summary>Cholesky factor of K, or the mechanism message: "singular" when the matrix is singular, else "not positive definite".</summary>
    static SpdFactor Factor(double[] K, int n, string singular, string notPd)
    {
        var f = SpdFactor.Factor(K, n);
        if (f is not null) return f;
        Solve(K, n, new double[n], singular);      // throws when singular
        throw new InvalidOperationException(notPd);
    }

    static BucklingMode MakeMode(Truss t, Mesh me, double[] phi, double lambda)
    {
        Vec3 Tr(int node) => new(Val(me.Eq[6 * node]), Val(me.Eq[6 * node + 1]), Val(me.Eq[6 * node + 2]));
        double Val(int e) => e >= 0 ? phi[e] : 0;
        double maxAll = 0, maxOrig = 0;
        for (int i = 0; i < me.Pos.Count; i++)
        {
            double l = Tr(i).Length;
            maxAll = Math.Max(maxAll, l);
            if (i < t.NodeCount) maxOrig = Math.Max(maxOrig, l);
        }
        double sc = maxAll > 0 ? 1 / maxAll : 1;
        var md = new BucklingMode { Lambda = lambda, Global = maxOrig >= 0.5 * maxAll };
        foreach (var nm in t.NodeNames) md.Shape[nm] = Tr(me.NodeIndex[nm]) * sc;
        foreach (var kv in me.MeshNodes) md.MemberShape[kv.Key] = kv.Value.Select(i => Tr(i) * sc).ToArray();
        // bending energy per member: ½ φᵀ K_b φ of its sub-elements without the axial part
        var e = new Dictionary<Member, double>();
        foreach (var s in me.Subs)
        {
            var ul = ToLocal(s.T, Gather(s, phi));
            double en = 0;
            for (int r = 0; r < 12; r++)
            {
                if (r == 0 || r == 6) continue;
                for (int c = 0; c < 12; c++)
                    if (c != 0 && c != 6) en += ul[r] * s.Kb[r * 12 + c] * ul[c];
            }
            e[s.M] = (e.TryGetValue(s.M, out var x) ? x : 0) + en;
        }
        double tot = e.Values.Sum();
        foreach (var kv in e) md.Participation[kv.Key] = tot > 0 ? kv.Value / tot : 0;
        md.Main = e.Count == 0 ? null : e.OrderByDescending(kv => kv.Value).First().Key;
        return md;
    }

    /// <summary>Second-order (P-Δ and P-δ) analysis with an initial imperfection in the shape of a buckling mode.</summary>
    public static SecondOrderResult SecondOrder(Truss t, FrameOptions o, BucklingMode? imperfection, double amplitude, string text, int nsub = 0)
    {
        if (nsub <= 0) nsub = Subdivisions(t);
        var me = Build(t, o, nsub);
        int n = me.Neq;
        var K = Stiffness(me);
        // one renumbering (reverse Cuthill-McKee) for every factor: K_G has the pattern of K
        var perm = ReverseCuthillMcKee(K, n);
        double[] SolveP(SpdFactor fac, double[] b)
        {
            var bp = new double[n];
            for (int k = 0; k < n; k++) bp[k] = b[perm[k]];
            var xp = fac.Solve(bp);
            var x = new double[n];
            for (int k = 0; k < n; k++) x[perm[k]] = xp[k];
            return x;
        }
        var Kp = Permute(K, n, perm);
        var u1 = SolveP(Factor(Kp, n, "Mechanism: the stiffness matrix is singular.", "Mechanism: the stiffness matrix is singular."), me.F);
        AxialForces(me, u1);
        // imperfection as unknown vector: translations from the mode shape along the members, rotations 0
        var u0 = new double[n];
        if (imperfection is not null && amplitude > 0)
            foreach (var kv in me.MeshNodes)
            {
                if (!imperfection.MemberShape.TryGetValue(kv.Key, out var sh)) continue;
                for (int i = 0; i < kv.Value.Count; i++)
                    for (int k = 0; k < 3; k++)
                    {
                        int e = me.Eq[6 * kv.Value[i] + k];
                        if (e >= 0) u0[e] = sh[i][k] * amplitude;
                    }
            }
        var res = new SecondOrderResult { ImperfectionAmplitude = amplitude, ImperfectionText = text };
        var u = u1;
        double[] prevN = me.Subs.Select(s => s.N).ToArray();
        for (int it = 1; it <= 40; it++)
        {
            var G = Geometric(me);
            var rhs = (double[])me.F.Clone();
            SpdFactor.For(0, n, i => rhs[i] -= SpdFactor.Dot(G, i * n, u0, 0, n));
            // K_T = K + K_G, renumbered; one Cholesky both checks stability and solves
            var KTp = Permute(G, n, perm);
            for (int i = 0; i < KTp.Length; i++) KTp[i] += Kp[i];
            var fac = SpdFactor.Factor(KTp, n)
                      ?? throw new InvalidOperationException("Unstable: under this load the structure buckles (second-order stiffness not positive definite).");
            u = SolveP(fac, rhs);
            AxialForces(me, u);
            res.Iterations = it;
            double dmax = 0, nmax = 1e-9;
            for (int i = 0; i < me.Subs.Count; i++) { dmax = Math.Max(dmax, Math.Abs(me.Subs[i].N - prevN[i])); nmax = Math.Max(nmax, Math.Abs(me.Subs[i].N)); prevN[i] = me.Subs[i].N; }
            if (dmax <= 1e-7 * nmax) { res.Converged = true; break; }
        }
        // member forces: K_b u + K_G (u + u0) + fixed-end forces, local
        foreach (var m in t.Members)
        {
            var parts = new List<FrameMemberForces>();
            foreach (var s in me.Subs.Where(x => x.M == m))
            {
                var ul = ToLocal(s.T, Gather(s, u));
                var tot = ToLocal(s.T, Gather(s, u.Select((v, i) => v + u0[i]).ToArray()));
                var kg = GeoK(s.N, s.L);
                var f = new double[12];
                for (int r = 0; r < 12; r++)
                {
                    double v = s.Fb[r];
                    for (int c = 0; c < 12; c++) v += s.Kb[r * 12 + c] * ul[c] + kg[r * 12 + c] * tot[c];
                    f[r] = v;
                }
                parts.Add(new FrameMemberForces { Member = m, L = s.L, End = f, W = s.Wl });
            }
            res.Parts[m] = parts.ToArray();
        }
        foreach (var nm in t.NodeNames)
        {
            int i = me.NodeIndex[nm];
            Vec3 V(double[] x) => new(me.Eq[6 * i] >= 0 ? x[me.Eq[6 * i]] : 0, me.Eq[6 * i + 1] >= 0 ? x[me.Eq[6 * i + 1]] : 0, me.Eq[6 * i + 2] >= 0 ? x[me.Eq[6 * i + 2]] : 0);
            res.Displacements[nm] = V(u);
            res.FirstOrderDisplacements[nm] = V(u1);
        }
        return res;
    }

    // ------------------------------------------------------------------ dense linear algebra

    /// <summary>In-place Cholesky: the lower triangle becomes L. false when not positive definite.</summary>
    static bool Cholesky(double[] a, int n)
    {
        double scale = 0;
        for (int i = 0; i < n; i++) scale = Math.Max(scale, Math.Abs(a[i * n + i]));
        for (int j = 0; j < n; j++)
        {
            double s = a[j * n + j];
            for (int k = 0; k < j; k++) s -= a[j * n + k] * a[j * n + k];
            if (s <= 1e-13 * scale) return false;
            double d = Math.Sqrt(s);
            a[j * n + j] = d;
            for (int i = j + 1; i < n; i++)
            {
                double v = a[i * n + j];
                int ri = i * n, rj = j * n;
                for (int k = 0; k < j; k++) v -= a[ri + k] * a[rj + k];
                a[ri + j] = v / d;
            }
        }
        return true;
    }

    static void Forward(double[] L, int n, double[] x)
    {
        for (int i = 0; i < n; i++)
        {
            double s = x[i];
            int ri = i * n;
            for (int k = 0; k < i; k++) s -= L[ri + k] * x[k];
            x[i] = s / L[ri + i];
        }
    }

    static void Backward(double[] L, int n, double[] x)
    {
        for (int i = n - 1; i >= 0; i--)
        {
            double s = x[i];
            for (int k = i + 1; k < n; k++) s -= L[k * n + i] * x[k];
            x[i] = s / L[i * n + i];
        }
    }

    /// <summary>All eigenvalues and eigenvectors (columns of V) of a symmetric matrix: Householder tridiagonalisation and the
    /// implicit QL method (tred2 / tql2 as in EISPACK and JAMA).</summary>
    public static (double[] d, double[] V) SymmetricEigen(double[] A, int n)
    {
        var V = (double[])A.Clone();
        var d = new double[n];
        var e = new double[n];
        if (n == 0) return (d, V);
        // tred2
        for (int j = 0; j < n; j++) d[j] = V[(n - 1) * n + j];
        for (int i = n - 1; i > 0; i--)
        {
            double scale = 0, h = 0;
            for (int k = 0; k < i; k++) scale += Math.Abs(d[k]);
            if (scale == 0)
            {
                e[i] = d[i - 1];
                for (int j = 0; j < i; j++) { d[j] = V[(i - 1) * n + j]; V[i * n + j] = 0; V[j * n + i] = 0; }
            }
            else
            {
                for (int k = 0; k < i; k++) { d[k] /= scale; h += d[k] * d[k]; }
                double f = d[i - 1], g = Math.Sqrt(h);
                if (f > 0) g = -g;
                e[i] = scale * g;
                h -= f * g;
                d[i - 1] = f - g;
                for (int j = 0; j < i; j++) e[j] = 0;
                for (int j = 0; j < i; j++)
                {
                    f = d[j];
                    V[j * n + i] = f;
                    g = e[j] + V[j * n + j] * f;
                    for (int k = j + 1; k <= i - 1; k++) { g += V[k * n + j] * d[k]; e[k] += V[k * n + j] * f; }
                    e[j] = g;
                }
                f = 0;
                for (int j = 0; j < i; j++) { e[j] /= h; f += e[j] * d[j]; }
                double hh = f / (h + h);
                for (int j = 0; j < i; j++) e[j] -= hh * d[j];
                for (int j = 0; j < i; j++)
                {
                    f = d[j]; g = e[j];
                    for (int k = j; k <= i - 1; k++) V[k * n + j] -= f * e[k] + g * d[k];
                    d[j] = V[(i - 1) * n + j];
                    V[i * n + j] = 0;
                }
            }
            d[i] = h;
        }
        for (int i = 0; i < n - 1; i++)
        {
            V[(n - 1) * n + i] = V[i * n + i];
            V[i * n + i] = 1;
            double h = d[i + 1];
            if (h != 0)
            {
                for (int k = 0; k <= i; k++) d[k] = V[k * n + i + 1] / h;
                for (int j = 0; j <= i; j++)
                {
                    double g = 0;
                    for (int k = 0; k <= i; k++) g += V[k * n + i + 1] * V[k * n + j];
                    for (int k = 0; k <= i; k++) V[k * n + j] -= g * d[k];
                }
            }
            for (int k = 0; k <= i; k++) V[k * n + i + 1] = 0;
        }
        for (int j = 0; j < n; j++) { d[j] = V[(n - 1) * n + j]; V[(n - 1) * n + j] = 0; }
        V[(n - 1) * n + n - 1] = 1;
        e[0] = 0;
        // tql2
        for (int i = 1; i < n; i++) e[i - 1] = e[i];
        e[n - 1] = 0;
        double ff = 0, tst1 = 0, eps = Math.Pow(2, -52);
        for (int l = 0; l < n; l++)
        {
            tst1 = Math.Max(tst1, Math.Abs(d[l]) + Math.Abs(e[l]));
            int m = l;
            while (m < n) { if (Math.Abs(e[m]) <= eps * tst1) break; m++; }
            if (m == n) m = n - 1;
            if (m > l)
            {
                int iter = 0;
                do
                {
                    if (++iter > 60) break;
                    double g = d[l];
                    double p = (d[l + 1] - g) / (2 * e[l]);
                    double r = Hypot(p, 1);
                    if (p < 0) r = -r;
                    d[l] = e[l] / (p + r);
                    d[l + 1] = e[l] * (p + r);
                    double dl1 = d[l + 1];
                    double h = g - d[l];
                    for (int i = l + 2; i < n; i++) d[i] -= h;
                    ff += h;
                    p = d[m];
                    double c = 1, c2 = c, c3 = c, el1 = e[l + 1], s = 0, s2 = 0;
                    for (int i = m - 1; i >= l; i--)
                    {
                        c3 = c2; c2 = c; s2 = s;
                        g = c * e[i]; h = c * p;
                        r = Hypot(p, e[i]);
                        e[i + 1] = s * r;
                        s = e[i] / r; c = p / r;
                        p = c * d[i] - s * g;
                        d[i + 1] = h + s * (c * g + s * d[i]);
                        for (int k = 0; k < n; k++)
                        {
                            h = V[k * n + i + 1];
                            V[k * n + i + 1] = s * V[k * n + i] + c * h;
                            V[k * n + i] = c * V[k * n + i] - s * h;
                        }
                    }
                    p = -s * s2 * c3 * el1 * e[l] / dl1;
                    e[l] = s * p;
                    d[l] = c * p;
                } while (Math.Abs(e[l]) > eps * tst1);
            }
            d[l] += ff;
            e[l] = 0;
        }
        return (d, V);
    }

    static double Hypot(double a, double b)
    {
        a = Math.Abs(a); b = Math.Abs(b);
        if (a > b) { double r = b / a; return a * Math.Sqrt(1 + r * r); }
        if (b > 0) { double r = a / b; return b * Math.Sqrt(1 + r * r); }
        return 0;
    }
}
