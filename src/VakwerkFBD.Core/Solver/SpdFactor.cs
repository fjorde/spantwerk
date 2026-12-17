using System.Numerics;
using System.Runtime.InteropServices;

namespace VakwerkFBD.Core.Solver;

/// <summary>Cholesky factor K = L·Lᵀ of a symmetric positive definite matrix in dense row-major storage, for the stability solver.
/// <para>Faster than a plain dense factor in three ways, with the same arithmetic:</para>
/// <list type="bullet">
/// <item>Envelope: row i of L is zero left of the first non-zero of row i of K (Cholesky keeps the profile), so every loop
/// starts there. Frame models have short rows.</item>
/// <item>The column of L below the diagonal is filled on all processor cores (each row is one dot product).</item>
/// <item>Dot products and row updates use SIMD (<see cref="Vector{T}"/>).</item>
/// </list>
/// Solves run with one or many right-hand sides; the block solve reads L once for all of them.</summary>
public sealed class SpdFactor
{
    readonly double[] _l;
    readonly int[] _first;
    public int N { get; }

    SpdFactor(double[] l, int[] first, int n) { _l = l; _first = first; N = n; }

    /// <summary>Number of stored entries inside the envelope (lower triangle), a measure of the work.</summary>
    public long EnvelopeSize { get { long s = 0; for (int i = 0; i < N; i++) s += i - _first[i] + 1; return s; } }

    /// <summary>Factors a (n × n, row-major, symmetric; only the lower triangle is read). Null when not positive definite
    /// (pivot ≤ 1e-13 × largest diagonal, as the dense Cholesky of the stability solver).</summary>
    public static SpdFactor? Factor(double[] a, int n)
    {
        var l = new double[(long)n * n];
        var first = new int[n];
        double scale = 0;
        for (int i = 0; i < n; i++)
        {
            int f = i;
            int ri = i * n;
            for (int c = 0; c < i; c++) if (a[ri + c] != 0) { f = c; break; }
            first[i] = f;
            Array.Copy(a, ri + f, l, ri + f, i - f + 1);
            scale = Math.Max(scale, Math.Abs(a[ri + i]));
        }
        // rows that reach back to column j, for each j: the rows i > j with first[i] <= j
        bool ok = true;
        for (int j = 0; j < n && ok; j++)
        {
            int rj = j * n;
            double s = l[rj + j] - Dot(l, rj + first[j], l, rj + first[j], j - first[j]);
            if (!(s > 1e-13 * scale)) { ok = false; break; }
            double d = Math.Sqrt(s);
            l[rj + j] = d;
            int fj = first[j];
            // work in this column: about Σ (j - max(first)) over the rows below; go parallel only when it pays
            long work = (long)(n - j - 1) * Math.Max(1, j - fj);
            void Row(int i)
            {
                int fi = first[i];
                if (fi > j) return;
                int ri = i * n, k0 = Math.Max(fi, fj);
                l[ri + j] = (l[ri + j] - Dot(l, ri + k0, l, rj + k0, j - k0)) / d;
            }
            if (work > 40_000 && !Serial) Parallel.For(j + 1, n, Row);
            else for (int i = j + 1; i < n; i++) Row(i);
        }
        return ok ? new SpdFactor(l, first, n) : null;
    }

    static readonly AsyncLocal<bool> serial = new();

    /// <summary>true inside <see cref="SerialScope"/>: the stability solver then runs on one core. Used where the caller already
    /// runs designs in parallel on all cores (design generator), so the solver's own parallel loops would only compete with them.
    /// Also true while the thread pool has queued work: every core is busy then, and a parallel loop would only wait for workers
    /// (one parallel loop per matrix column made the factorization 40 times slower under load).</summary>
    public static bool Serial => serial.Value || ThreadPool.PendingWorkItemCount > 0;

    /// <summary>Runs the stability solver on the calling thread only until the scope is disposed.</summary>
    public static IDisposable SerialScope()
    {
        bool old = serial.Value;
        serial.Value = true;
        return new Restore(old);
    }

    sealed class Restore(bool old) : IDisposable
    {
        public void Dispose() => serial.Value = old;
    }

    /// <summary>Parallel.For, or a plain loop inside <see cref="SerialScope"/>.</summary>
    public static void For(int from, int to, Action<int> body)
    {
        if (Serial) for (int i = from; i < to; i++) body(i);
        else Parallel.For(from, to, body);
    }

    /// <summary>Solves K x = b (b is not changed).</summary>
    public double[] Solve(double[] b)
    {
        var x = (double[])b.Clone();
        ForwardInPlace(x);
        BackwardInPlace(x);
        return x;
    }

    /// <summary>x ← L⁻¹ x.</summary>
    public void ForwardInPlace(double[] x)
    {
        int n = N;
        for (int i = 0; i < n; i++)
        {
            int ri = i * n, f = _first[i];
            x[i] = (x[i] - Dot(_l, ri + f, x, f, i - f)) / _l[ri + i];
        }
    }

    /// <summary>x ← L⁻ᵀ x (column-oriented: reads the rows of L).</summary>
    public void BackwardInPlace(double[] x)
    {
        int n = N;
        for (int k = n - 1; k >= 0; k--)
        {
            int rk = k * n, f = _first[k];
            double v = x[k] / _l[rk + k];
            x[k] = v;
            if (v != 0) Axpy(-v, _l, rk + f, x, f, k - f);
        }
    }

    /// <summary>X ← L⁻¹ X for p right-hand sides stored row-major (X[i * p + c]).</summary>
    public void ForwardBlock(double[] X, int p)
    {
        int n = N;
        for (int i = 0; i < n; i++)
        {
            int ri = i * n, f = _first[i], xi = i * p;
            for (int k = f; k < i; k++)
            {
                double lik = _l[ri + k];
                if (lik != 0) Axpy(-lik, X, k * p, X, xi, p);
            }
            Scale(X, xi, p, 1.0 / _l[ri + i]);
        }
    }

    /// <summary>X ← L⁻ᵀ X for p right-hand sides stored row-major.</summary>
    public void BackwardBlock(double[] X, int p)
    {
        int n = N;
        for (int k = n - 1; k >= 0; k--)
        {
            int rk = k * n, f = _first[k], xk = k * p;
            Scale(X, xk, p, 1.0 / _l[rk + k]);
            for (int i = f; i < k; i++)
            {
                double lki = _l[rk + i];
                if (lki != 0) Axpy(-lki, X, xk, X, i * p, p);
            }
        }
    }

    // ------------------------------------------------------------------ SIMD kernels

    internal static double Dot(double[] a, int ia, double[] b, int ib, int len)
    {
        if (len <= 0) return 0;
        var sa = a.AsSpan(ia, len);
        var sb = b.AsSpan(ib, len);
        double s = 0;
        int i = 0;
        if (Vector.IsHardwareAccelerated && len >= 2 * Vector<double>.Count)
        {
            var va = MemoryMarshal.Cast<double, Vector<double>>(sa);
            var vb = MemoryMarshal.Cast<double, Vector<double>>(sb);
            var acc = Vector<double>.Zero;
            for (int k = 0; k < va.Length; k++) acc += va[k] * vb[k];
            s = Vector.Dot(acc, Vector<double>.One);
            i = va.Length * Vector<double>.Count;
        }
        for (; i < len; i++) s += sa[i] * sb[i];
        return s;
    }

    /// <summary>y[iy..] += alpha · x[ix..] over len entries.</summary>
    internal static void Axpy(double alpha, double[] x, int ix, double[] y, int iy, int len)
    {
        if (len <= 0) return;
        var sx = x.AsSpan(ix, len);
        var sy = y.AsSpan(iy, len);
        int i = 0;
        if (Vector.IsHardwareAccelerated && len >= Vector<double>.Count)
        {
            var vx = MemoryMarshal.Cast<double, Vector<double>>(sx);
            var vy = MemoryMarshal.Cast<double, Vector<double>>(sy);
            var va = new Vector<double>(alpha);
            for (int k = 0; k < vx.Length; k++) vy[k] += va * vx[k];
            i = vx.Length * Vector<double>.Count;
        }
        for (; i < len; i++) sy[i] += alpha * sx[i];
    }

    static void Scale(double[] x, int ix, int len, double f)
    {
        var s = x.AsSpan(ix, len);
        for (int i = 0; i < s.Length; i++) s[i] *= f;
    }
}
