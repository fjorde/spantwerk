using VakwerkFBD.Core.Model;

namespace VakwerkFBD.Core.Solver;

public record Reaction(string Label, string Node, Vec3 Direction, double Value);

public class TrussResult
{
    public Dictionary<Member, double> Forces { get; } = new();
    public List<Reaction> Reactions { get; } = new();
    /// <summary>Verplaatsingen in m (alleen stijfheidsmethode).</summary>
    public Dictionary<string, Vec3>? Displacements { get; set; }
    public string Method { get; set; } = "";
    public double Residual { get; set; }
    public Determinacy Determinacy { get; set; } = null!;
    public double MillisecondsUsed { get; set; }

    public double MaxAbsForce => Forces.Count == 0 ? 0.0 : Forces.Values.Max(v => Math.Abs(v));
}

/// <summary>Rekenkern, gelijk aan de Python-versie:
///  - knopenmethode (evenwicht in elke knoop, A x = b) voor statisch bepaalde vakwerken;
///  - stijfheidsmethode (K u = F) voor statisch onbepaalde vakwerken en voor verplaatsingen.
/// Krachten in kN, trek positief.</summary>
public static class TrussSolver
{
    /// <summary>Standaard EA als er (nog) geen profiel is: A = 1000 mm2, E = 210000 N/mm2 -> 210000 kN.</summary>
    public const double DefaultEA = 210000.0 * 1000.0 / 1000.0;

    public static TrussResult SolveAuto(Truss t, Func<Member, double>? ea = null)
        => t.GetDeterminacy().Degree > 0 ? SolveStiffness(t, ea) : SolveEquilibrium(t);

    static void CheckSize(Truss t)
    {
        if (t.NodeCount < 2 || t.Members.Count == 0)
            throw new InvalidOperationException("Model too small: at least 2 nodes and 1 member are needed.");
    }

    static List<(string node, Vec3 dir, string label)> ReactionColumns(Truss t)
    {
        var cols = new List<(string, Vec3, string)>();
        foreach (var n in t.SupportsByNode.Keys.OrderBy(k => k, StringComparer.Ordinal))
            foreach (var d in Supports.Directions(t.Dim, t.SupportsByNode[n]))
                cols.Add((n, d, $"R{"XYZ"[Supports.MainAxis(d)]}_{n}"));
        return cols;
    }

    public static TrussResult SolveEquilibrium(Truss t)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        CheckSize(t);
        var det = t.GetDeterminacy();
        int d = t.Dim;
        var names = t.NodeNames;
        var idx = new Dictionary<string, int>();
        for (int i = 0; i < names.Count; i++) idx[names[i]] = i;
        var rcols = ReactionColumns(t);
        int nA = d * names.Count, nM = t.Members.Count, nR = rcols.Count, nU = nM + nR;
        var A = new double[nA, nU];
        var b = new double[nA];
        for (int j = 0; j < nM; j++)
        {
            var m = t.Members[j];
            var e = t.Unit(m.A, m.B);
            for (int k = 0; k < d; k++)
            {
                A[d * idx[m.A] + k, j] += e[k];
                A[d * idx[m.B] + k, j] -= e[k];
            }
        }
        for (int j = 0; j < nR; j++)
            for (int k = 0; k < d; k++)
                A[d * idx[rcols[j].node] + k, nM + j] += rcols[j].dir[k];
        foreach (var kv in t.Loads)
            for (int k = 0; k < d; k++)
                b[d * idx[kv.Key] + k] -= kv.Value[k];

        int rank = LinearAlgebra.Rank(A);
        if (rank < nU)
            throw new InvalidOperationException($"System cannot be solved: rank {rank} < {nU} unknowns.\n{det.Text}.\n" +
                "Check the supports and whether all nodes are sufficiently connected (triangulated).");
        if (rank < nA)
            throw new InvalidOperationException($"Mechanism: rank {rank} < {nA} equilibrium equations.\n{det.Text}.\n" +
                "The structure is not stable in all directions (too few members or supports, or a node without a member).");
        // rang = nA = nU: vierkant en regulier
        var x = LinearAlgebra.Solve(A, b) ?? throw new InvalidOperationException("Singular system (mechanism).");
        double res = 0, bn = 0;
        for (int i = 0; i < nA; i++)
        {
            double s = -b[i];
            for (int j = 0; j < nU; j++) s += A[i, j] * x[j];
            res += s * s;
            bn += b[i] * b[i];
        }
        res = Math.Sqrt(res);
        if (res > 1e-6 * Math.Max(1.0, Math.Sqrt(bn)))
            throw new InvalidOperationException($"No equilibrium possible (residual {res:G3} kN).\n{det.Text}.");
        var r = new TrussResult { Method = "knopenmethode (evenwicht)", Residual = res, Determinacy = det };
        for (int j = 0; j < nM; j++) r.Forces[t.Members[j]] = x[j];
        for (int j = 0; j < nR; j++) r.Reactions.Add(new Reaction(rcols[j].label, rcols[j].node, rcols[j].dir, x[nM + j]));
        r.MillisecondsUsed = sw.Elapsed.TotalMilliseconds;
        return r;
    }

    [ThreadStatic] static double[]? _k, _kff;

    /// <summary>A zeroed buffer of at least n numbers for this thread.</summary>
    static double[] Buffer(ref double[]? b, int n)
    {
        if (b is null || b.Length < n) b = new double[Math.Max(n, 64)];
        else Array.Clear(b, 0, n);
        return b;
    }

    public static TrussResult SolveStiffness(Truss t, Func<Member, double>? ea = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        CheckSize(t);
        ea ??= _ => DefaultEA;
        int d = t.Dim;
        var names = t.NodeNames;
        var idx = new Dictionary<string, int>();
        for (int i = 0; i < names.Count; i++) idx[names[i]] = i;
        int ndof = d * names.Count;
        // the matrices are reused per thread (flat, row by row): a fresh 150 x 150 matrix per analysis lands on the large-object heap
        // and makes the garbage collector stop all threads, so the generator could only keep about 3 of 16 cores busy
        var K = Buffer(ref _k, ndof * ndof);
        var geom = new List<(Member m, Vec3 e, double L, double k)>();
        foreach (var m in t.Members)
        {
            var v = t.P(m.B) - t.P(m.A);
            if (d == 2) v = new Vec3(v.X, v.Y, 0);
            double L = v.Length;
            if (L < 1e-12) throw new InvalidOperationException($"Member {m} has zero length.");
            var e = v * (1.0 / L);
            double k = ea(m) / L;
            int ia = d * idx[m.A], ib = d * idx[m.B];
            for (int r = 0; r < d; r++)
                for (int c = 0; c < d; c++)
                {
                    double blok = k * e[r] * e[c];
                    K[(ia + r) * ndof + ia + c] += blok;
                    K[(ib + r) * ndof + ib + c] += blok;
                    K[(ia + r) * ndof + ib + c] -= blok;
                    K[(ib + r) * ndof + ia + c] -= blok;
                }
            geom.Add((m, e, L, k));
        }
        var F = new double[ndof];
        foreach (var kv in t.Loads)
            for (int k = 0; k < d; k++) F[d * idx[kv.Key] + k] += kv.Value[k];

        var vast = new HashSet<int>();
        var rcols = new List<(string label, string node, Vec3 dir, int dof, double sign)>();
        foreach (var n in t.SupportsByNode.Keys.OrderBy(k => k, StringComparer.Ordinal))
            foreach (var dir in Supports.Directions(d, t.SupportsByNode[n]))
            {
                int ax = Supports.MainAxis(dir);
                int dof = d * idx[n] + ax;
                vast.Add(dof);
                double sg = Math.Sign(dir[ax]);
                rcols.Add(($"R{"XYZ"[ax]}_{n}", n, dir, dof, sg == 0 ? 1.0 : sg));
            }
        var vrij = Enumerable.Range(0, ndof).Where(i => !vast.Contains(i)).ToArray();
        var u = new double[ndof];
        if (vrij.Length > 0)
        {
            int nf = vrij.Length;
            var Kff = Buffer(ref _kff, nf * nf);
            var Ff = new double[nf];
            for (int i = 0; i < nf; i++)
            {
                Ff[i] = F[vrij[i]];
                for (int j = 0; j < nf; j++) Kff[i * nf + j] = K[vrij[i] * ndof + vrij[j]];
            }
            var uf = LinearAlgebra.SolveInPlace(Kff, nf, Ff, 1e-10) ?? throw new InvalidOperationException(
                "Mechanism: the stiffness matrix is singular.\nThe structure is not stable (too few members or supports, or a node without a member).");
            for (int i = 0; i < vrij.Length; i++) u[vrij[i]] = uf[i];
        }
        var R = new double[ndof];
        for (int i = 0; i < ndof; i++)
        {
            double s = -F[i];
            for (int j = 0; j < ndof; j++) s += K[i * ndof + j] * u[j];
            R[i] = s;
        }
        var result = new TrussResult { Method = "stijfheidsmethode (K u = F)", Determinacy = t.GetDeterminacy() };
        foreach (var rc in rcols) result.Reactions.Add(new Reaction(rc.label, rc.node, rc.dir, R[rc.dof] * rc.sign));
        foreach (var (m, e, L, k) in geom)
        {
            int ia = d * idx[m.A], ib = d * idx[m.B];
            double du = 0;
            for (int c = 0; c < d; c++) du += e[c] * (u[ib + c] - u[ia + c]);
            result.Forces[m] = ea(m) / L * du;
        }
        double res = 0;
        foreach (int i in vrij) res += R[i] * R[i];
        result.Residual = Math.Sqrt(res);
        result.Displacements = new Dictionary<string, Vec3>();
        foreach (var n in names)
        {
            int i = d * idx[n];
            result.Displacements[n] = d == 2 ? new Vec3(u[i], u[i + 1], 0) : new Vec3(u[i], u[i + 1], u[i + 2]);
        }
        result.MillisecondsUsed = sw.Elapsed.TotalMilliseconds;
        return result;
    }
}
