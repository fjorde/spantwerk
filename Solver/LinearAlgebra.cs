namespace VakwerkFBD.Core.Solver;

/// <summary>Kleine dichte lineaire algebra (geen externe pakketten nodig).</summary>
public static class LinearAlgebra
{
    /// <summary>Rang van A (rijen x kolommen) met Gauss-eliminatie en volledige pivotering.</summary>
    public static int Rank(double[,] a, double tol = 1e-9)
    {
        int rows = a.GetLength(0), cols = a.GetLength(1);
        var m = (double[,])a.Clone();
        double scale = 1.0;
        foreach (var v in m) scale = Math.Max(scale, Math.Abs(v));
        double eps = tol * scale;
        int rank = 0;
        var colUsed = new bool[cols];
        var rowUsed = new bool[rows];
        while (rank < Math.Min(rows, cols))
        {
            int pr = -1, pc = -1;
            double best = eps;
            for (int i = 0; i < rows; i++)
            {
                if (rowUsed[i]) continue;
                for (int j = 0; j < cols; j++)
                {
                    if (colUsed[j]) continue;
                    double v = Math.Abs(m[i, j]);
                    if (v > best) { best = v; pr = i; pc = j; }
                }
            }
            if (pr < 0) break;
            rowUsed[pr] = true;
            colUsed[pc] = true;
            for (int i = 0; i < rows; i++)
            {
                if (rowUsed[i]) continue;
                double f = m[i, pc] / m[pr, pc];
                if (f == 0.0) continue;
                for (int j = 0; j < cols; j++) m[i, j] -= f * m[pr, j];
            }
            rank++;
        }
        return rank;
    }

    /// <summary>Lost A x = b op (A vierkant) met LU en rijpivotering. Geeft null als A (bijna) singulier is.</summary>
    public static double[]? Solve(double[,] a, double[] b, double tol = 1e-12)
    {
        int n = a.GetLength(0);
        if (a.GetLength(1) != n || b.Length != n) throw new ArgumentException("Matrix moet vierkant zijn.");
        var m = (double[,])a.Clone();
        var x = (double[])b.Clone();
        double scale = 0.0;
        foreach (var v in m) scale = Math.Max(scale, Math.Abs(v));
        if (scale == 0.0) return n == 0 ? Array.Empty<double>() : null;
        double eps = tol * scale;
        for (int k = 0; k < n; k++)
        {
            int p = k;
            double best = Math.Abs(m[k, k]);
            for (int i = k + 1; i < n; i++)
            {
                double v = Math.Abs(m[i, k]);
                if (v > best) { best = v; p = i; }
            }
            if (best <= eps) return null;
            if (p != k)
            {
                for (int j = 0; j < n; j++) (m[k, j], m[p, j]) = (m[p, j], m[k, j]);
                (x[k], x[p]) = (x[p], x[k]);
            }
            for (int i = k + 1; i < n; i++)
            {
                double f = m[i, k] / m[k, k];
                if (f == 0.0) continue;
                m[i, k] = 0.0;
                for (int j = k + 1; j < n; j++) m[i, j] -= f * m[k, j];
                x[i] -= f * x[k];
            }
        }
        for (int i = n - 1; i >= 0; i--)
        {
            double s = x[i];
            for (int j = i + 1; j < n; j++) s -= m[i, j] * x[j];
            x[i] = s / m[i, i];
        }
        return x;
    }

    /// <summary>Same LU with row pivoting as <see cref="Solve"/>, on a flat n x n matrix (row by row) that is overwritten, so no
    /// copy is made. b is overwritten with the solution, which is returned; null when the matrix is (nearly) singular.</summary>
    public static double[]? SolveInPlace(double[] m, int n, double[] x, double tol = 1e-12)
    {
        double scale = 0.0;
        for (int i = 0; i < n * n; i++) scale = Math.Max(scale, Math.Abs(m[i]));
        if (scale == 0.0) return n == 0 ? Array.Empty<double>() : null;
        double eps = tol * scale;
        for (int k = 0; k < n; k++)
        {
            int p = k;
            double best = Math.Abs(m[k * n + k]);
            for (int i = k + 1; i < n; i++)
            {
                double v = Math.Abs(m[i * n + k]);
                if (v > best) { best = v; p = i; }
            }
            if (best <= eps) return null;
            if (p != k)
            {
                for (int j = 0; j < n; j++) (m[k * n + j], m[p * n + j]) = (m[p * n + j], m[k * n + j]);
                (x[k], x[p]) = (x[p], x[k]);
            }
            double piv = m[k * n + k];
            for (int i = k + 1; i < n; i++)
            {
                double f = m[i * n + k] / piv;
                if (f == 0.0) continue;
                m[i * n + k] = 0.0;
                int ri = i * n, rk = k * n;
                for (int j = k + 1; j < n; j++) m[ri + j] -= f * m[rk + j];
                x[i] -= f * x[k];
            }
        }
        for (int i = n - 1; i >= 0; i--)
        {
            double s = x[i];
            for (int j = i + 1; j < n; j++) s -= m[i * n + j] * x[j];
            x[i] = s / m[i * n + i];
        }
        return x;
    }
}