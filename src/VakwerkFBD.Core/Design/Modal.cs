using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>One natural mode: frequency [Hz] and the node displacements of the mode shape (largest component 1).</summary>
public sealed record VibrationMode(int Number, double FrequencyHz, IReadOnlyDictionary<string, Vec3> Shape)
{
    /// <summary>Node that moves most in this mode.</summary>
    public string MaxNode => Shape.MaxBy(kv => kv.Value.Length).Key;
}

public sealed class ModalResult
{
    public List<VibrationMode> Modes { get; } = new();
    /// <summary>Total vibrating mass [kg]: members, bolts and plates, and the hanging test load when included.</summary>
    public double MassKg { get; init; }
    public List<string> Notes { get; } = new();
    public double FirstHz => Modes.Count > 0 ? Modes[0].FrequencyHz : 0;
}

/// <summary>Natural frequencies of the truss (pin-jointed, axial stiffness only) with lumped masses:
/// half of each member's mass at each of its nodes, the connection mass (bolts, gusset plates) spread equally over the nodes as in
/// the self-weight, and, when <c>includeLoadMass</c>, the mass of the test load (load / g) at its node.
/// Solves K φ = ω² M φ for the free degrees of freedom (supports as in the stiffness method), with M diagonal:
/// A = M^-1/2 K M^-1/2, eigenvalues by the cyclic Jacobi method; f = ω / 2π.
/// A 2D truss only vibrates in its own plane here; sideways (out-of-plane) modes need the 3D model.</summary>
public static class Modal
{
    public static ModalResult Run(Truss t, Materiaal fallback, AnalysisSettings a, int modes = 6, bool includeLoadMass = true)
    {
        a = a.For(t);
        int d = t.Dim;
        var names = t.NodeNames;
        var idx = new Dictionary<string, int>();
        for (int i = 0; i < names.Count; i++) idx[names[i]] = i;
        int ndof = d * names.Count;
        var res = new List<string>();

        // lumped masses [kg] per node
        var mass = new double[names.Count];
        foreach (var m in t.Members)
        {
            var p = DesignCheck.ProfileOf(t, m);
            var mat = DesignCheck.MaterialOf(p, fallback);
            double area = p?.A ?? 0;                        // mm2
            double kg = area * 1e-6 * mat.Rho * t.Length(m);
            mass[idx[m.A]] += kg / 2;
            mass[idx[m.B]] += kg / 2;
        }
        double conn = DesignCheck.MassConnections(t, fallback, a);
        if (names.Count > 0) for (int i = 0; i < mass.Length; i++) mass[i] += conn / names.Count;
        if (includeLoadMass)
            foreach (var kv in t.Loads)
                mass[idx[kv.Key]] += kv.Value.Length * 1000.0 / AnalysisSettings.G;
        double total = mass.Sum();

        // stiffness [N/m]
        var ea = DesignCheck.EA(t, fallback);              // kN
        var K = new double[ndof, ndof];
        foreach (var m in t.Members)
        {
            var v = t.P(m.B) - t.P(m.A);
            if (d == 2) v = new Vec3(v.X, v.Y, 0);
            double L = v.Length;
            if (L < 1e-12) continue;
            var e = v * (1.0 / L);
            double k = ea(m) * 1000.0 / L;
            int ia = d * idx[m.A], ib = d * idx[m.B];
            for (int r = 0; r < d; r++)
                for (int c = 0; c < d; c++)
                {
                    double b = k * e[r] * e[c];
                    K[ia + r, ia + c] += b; K[ib + r, ib + c] += b;
                    K[ia + r, ib + c] -= b; K[ib + r, ia + c] -= b;
                }
        }
        var vast = new HashSet<int>();
        foreach (var n in t.SupportsByNode.Keys)
            foreach (var dir in Supports.Directions(d, t.SupportsByNode[n]))
                vast.Add(d * idx[n] + Supports.MainAxis(dir));
        var vrij = Enumerable.Range(0, ndof).Where(i => !vast.Contains(i) && mass[i / d] > 0).ToArray();
        int nf = vrij.Length;
        var result = new ModalResult { MassKg = total };
        if (nf == 0) { result.Notes.Add("No free degrees of freedom."); return result; }

        var A = new double[nf, nf];
        for (int i = 0; i < nf; i++)
            for (int j = 0; j < nf; j++)
                A[i, j] = K[vrij[i], vrij[j]] / Math.Sqrt(mass[vrij[i] / d] * mass[vrij[j] / d]);
        var (lam, vec) = Jacobi(A);

        var order = Enumerable.Range(0, nf).OrderBy(i => lam[i]).ToList();
        double scale = order.Count > 0 ? Math.Abs(lam[order[^1]]) : 1;
        int nr = 0;
        foreach (int i in order)
        {
            if (lam[i] < 1e-9 * Math.Max(scale, 1))
            {
                if (!result.Notes.Any(x => x.StartsWith("Mechanism"))) result.Notes.Add("Mechanism: the truss can move without deforming (a frequency of 0 Hz); see Problems.MechanismNodes.");
                continue;
            }
            var shape = names.ToDictionary(n => n, _ => Vec3.Zero);
            double max = 0;
            var u = new double[ndof];
            for (int r = 0; r < nf; r++) { u[vrij[r]] = vec[r, i] / Math.Sqrt(mass[vrij[r] / d]); max = Math.Max(max, Math.Abs(u[vrij[r]])); }
            foreach (var n in names)
            {
                int b = d * idx[n];
                shape[n] = d == 2 ? new Vec3(u[b], u[b + 1], 0) * (1 / Math.Max(max, 1e-300)) : new Vec3(u[b], u[b + 1], u[b + 2]) * (1 / Math.Max(max, 1e-300));
            }
            result.Modes.Add(new VibrationMode(++nr, Math.Sqrt(lam[i]) / (2 * Math.PI), shape));
            if (nr >= modes) break;
        }
        if (d == 2) result.Notes.Add("2D: only vibration in the truss plane; sideways modes need the 3D model.");
        result.Notes.Add("Pin-jointed, axial stiffness only; bolt slip and member bending are not included.");
        return result;
    }

    /// <summary>Eigenvalues and eigenvectors (columns) of a symmetric matrix, cyclic Jacobi.</summary>
    public static (double[] values, double[,] vectors) Jacobi(double[,] a0)
    {
        int n = a0.GetLength(0);
        var a = (double[,])a0.Clone();
        var v = new double[n, n];
        for (int i = 0; i < n; i++) v[i, i] = 1;
        for (int sweep = 0; sweep < 100; sweep++)
        {
            double off = 0, diag = 0;
            for (int i = 0; i < n; i++)
            {
                diag += a[i, i] * a[i, i];
                for (int j = i + 1; j < n; j++) off += a[i, j] * a[i, j];
            }
            if (off <= 1e-24 * Math.Max(diag, 1e-300)) break;
            for (int p = 0; p < n - 1; p++)
                for (int q = p + 1; q < n; q++)
                {
                    if (Math.Abs(a[p, q]) < 1e-300) continue;
                    double theta = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                    double tt = Math.Sign(theta == 0 ? 1 : theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                    double c = 1 / Math.Sqrt(tt * tt + 1), s = tt * c;
                    for (int k = 0; k < n; k++)
                    {
                        double akp = a[k, p], akq = a[k, q];
                        a[k, p] = c * akp - s * akq;
                        a[k, q] = s * akp + c * akq;
                    }
                    for (int k = 0; k < n; k++)
                    {
                        double apk = a[p, k], aqk = a[q, k];
                        a[p, k] = c * apk - s * aqk;
                        a[q, k] = s * apk + c * aqk;
                    }
                    for (int k = 0; k < n; k++)
                    {
                        double vkp = v[k, p], vkq = v[k, q];
                        v[k, p] = c * vkp - s * vkq;
                        v[k, q] = s * vkp + c * vkq;
                    }
                }
        }
        var w = new double[n];
        for (int i = 0; i < n; i++) w[i] = a[i, i];
        return (w, v);
    }
}
