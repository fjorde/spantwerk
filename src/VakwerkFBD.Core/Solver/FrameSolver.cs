using VakwerkFBD.Core.Model;

namespace VakwerkFBD.Core.Solver;

/// <summary>How the member ends are joined to the nodes in a frame analysis.</summary>
public enum JointType
{
    /// <summary>Hinge: no moment through the joint (gives the same axial forces as the truss analysis).</summary>
    Pinned,
    /// <summary>Rotational spring per member end (bolt group stiffness; 1 bolt = hinge).</summary>
    SemiRigid,
    /// <summary>Fully rigid (welded or continuous member).</summary>
    Rigid,
}

/// <summary>Stiffness of one member: EA [kN], EIy (strong axis) and EIz (weak axis) [kNm2], GJ [kNm2].</summary>
public record FrameSection(double EA, double EIy, double EIz, double GJ)
{
    /// <summary>Default when a member has no profile yet: EA as the truss solver, 20 x 20 x 1 mm steel tube for bending.</summary>
    public static readonly FrameSection Default = new(TrussSolver.DefaultEA, 210000 * 4585e-9, 210000 * 4585e-9, 210000 / 2.6 * 2 * 4585e-9);
}

public class FrameOptions
{
    public JointType Joints { get; set; } = JointType.SemiRigid;
    public Func<Member, FrameSection>? Section { get; set; }
    /// <summary>Rotational spring per member end [kNm/rad] for semi-rigid joints (0 = hinge). Default: hinge.</summary>
    public Func<Member, double>? EndSpring { get; set; }
    /// <summary>Uniform loads along members [kN/m], global directions (self-weight, distributed load cases).</summary>
    public Dictionary<Member, Vec3>? MemberLoads { get; set; }
}

/// <summary>Forces in one member of a frame: local end forces (the forces the nodes exert on the member) and the span load.
/// Local axes: x along the member (A to B), bending about local y = in the vertical plane (strong axis Iy), about local z = sideways.</summary>
public class FrameMemberForces
{
    public required Member Member { get; init; }
    public required double L { get; init; }
    /// <summary>Fx, Fy, Fz, Mx, My, Mz at end A then at end B (kN, kNm), local axes.</summary>
    public required double[] End { get; init; }
    /// <summary>Uniform load along the member in local axes [kN/m].</summary>
    public Vec3 W { get; init; }

    /// <summary>Axial force, tension positive (mean of both ends).</summary>
    public double N => (-End[0] + End[6]) / 2;
    public double NAt(double x) => -End[0] - W.X * x;
    /// <summary>Bending moment about local y (vertical plane) at distance x from end A.</summary>
    public double MyAt(double x) => -End[4] - x * End[2] - W.Z * x * x / 2;
    /// <summary>Bending moment about local z (sideways) at distance x from end A.</summary>
    public double MzAt(double x) => -End[5] + x * End[1] + W.Y * x * x / 2;
    public double Torsion => End[9];
    public double MyA => Math.Abs(End[4]);
    public double MzA => Math.Abs(End[5]);
    public double MyB => Math.Abs(End[10]);
    public double MzB => Math.Abs(End[11]);
    /// <summary>Largest moment at a member end (resultant of both axes) - what the bolt group has to carry.</summary>
    public double MaxEndMoment => Math.Max(Math.Sqrt(End[4] * End[4] + End[5] * End[5]), Math.Sqrt(End[10] * End[10] + End[11] * End[11]));

    double MaxAbs(Func<double, double> f)
    {
        double m = 0;
        for (int i = 0; i <= 40; i++) m = Math.Max(m, Math.Abs(f(L * i / 40.0)));
        return m;
    }
    public double MaxMy => MaxAbs(MyAt);
    public double MaxMz => MaxAbs(MzAt);
    public double MaxM => Math.Max(MaxMy, MaxMz);
}

public class FrameResult
{
    public Dictionary<Member, FrameMemberForces> Members { get; } = new();
    public List<Reaction> Reactions { get; } = new();
    /// <summary>Node displacements [m].</summary>
    public Dictionary<string, Vec3> Displacements { get; } = new();
    /// <summary>Node rotations [rad] (global axes).</summary>
    public Dictionary<string, Vec3> Rotations { get; } = new();
    public JointType Joints { get; init; }
    public double MillisecondsUsed { get; set; }
    public double MaxAbsMoment => Members.Count == 0 ? 0 : Members.Values.Max(f => f.MaxM);

    /// <summary>The axial forces as a truss result (for the existing drawing and checks).</summary>
    public TrussResult AsTruss(Truss t)
    {
        var r = new TrussResult { Method = "frame analysis (" + Joints + " joints)", Determinacy = t.GetDeterminacy(), MillisecondsUsed = MillisecondsUsed };
        foreach (var kv in Members) r.Forces[kv.Key] = kv.Value.N;
        r.Reactions.AddRange(Reactions);
        r.Displacements = new Dictionary<string, Vec3>(Displacements);
        return r;
    }
}

/// <summary>Linear frame analysis (stiffness method with Euler-Bernoulli beam elements, 3 DOF per node in 2D and 6 in 3D).
/// Members carry axial force, bending moments, shear and torsion. Released or spring-connected member ends are handled by static
/// condensation of an internal end rotation, so a hinge, a bolt-group spring and a rigid joint all use the same element.
/// Units: kN, m, kNm. Supports are hinges/rollers as in the truss model (they do not hold rotations).</summary>
public static class FrameSolver
{
    static readonly int[] Bending = { 4, 5, 10, 11 };   // local θy, θz at both ends

    public static FrameResult Solve(Truss t, FrameOptions? o = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        o ??= new FrameOptions();
        if (t.NodeCount < 2 || t.Members.Count == 0)
            throw new InvalidOperationException("Model too small: at least 2 nodes and 1 member are needed.");
        int d = t.Dim;
        var names = t.NodeNames;
        var idx = new Dictionary<string, int>();
        for (int i = 0; i < names.Count; i++) idx[names[i]] = i;

        // equation numbers: 6 DOF per node, out-of-plane DOFs (uz, θx, θy) removed in 2D, supported translations removed
        var eq = new int[6 * names.Count];
        var fixedDof = new HashSet<int>();
        var rcols = new List<(string label, string node, Vec3 dir, int dof, double sign)>();
        foreach (var n in t.SupportsByNode.Keys.OrderBy(k => k, StringComparer.Ordinal))
            foreach (var dir in Supports.Directions(d, t.SupportsByNode[n]))
            {
                int ax = Supports.MainAxis(dir);
                int dof = 6 * idx[n] + ax;
                fixedDof.Add(dof);
                double sg = Math.Sign(dir[ax]);
                rcols.Add(($"R{"XYZ"[ax]}_{n}", n, dir, dof, sg == 0 ? 1.0 : sg));
            }
        // a node where every member end is a hinge has no bending stiffness: its rotations are not unknowns
        // (in 3D the members' torsion is then held at that end; with hinged joints this gives exactly the truss analysis)
        var stiffNode = new HashSet<string>();
        foreach (var m in t.Members)
            if (Element.SpringOf(m, o) is not 0.0) { stiffNode.Add(m.A); stiffNode.Add(m.B); }
        int nf = 0;
        for (int i = 0; i < eq.Length; i++)
        {
            int k = i % 6;
            bool inactive = d == 2 && (k == 2 || k == 3 || k == 4) || k >= 3 && !stiffNode.Contains(names[i / 6]);
            eq[i] = inactive || fixedDof.Contains(i) ? -1 : nf++;
        }

        var K = new double[nf * nf];
        var F = new double[nf];
        var P = new double[eq.Length];                     // nodal loads, all DOFs
        foreach (var kv in t.Loads)
            for (int k = 0; k < 3; k++) P[6 * idx[kv.Key] + k] += kv.Value[k];

        var els = new List<Element>();
        foreach (var m in t.Members)
        {
            var e = Element.Build(t, m, o, d);
            els.Add(e);
            int ia = 6 * idx[m.A], ib = 6 * idx[m.B];
            e.Dofs = new int[12];
            for (int k = 0; k < 6; k++) { e.Dofs[k] = ia + k; e.Dofs[6 + k] = ib + k; }
            for (int r = 0; r < 12; r++)
            {
                int er = eq[e.Dofs[r]];
                if (er < 0) continue;
                F[er] -= e.Fg[r];                          // equivalent nodal loads of the span load
                for (int c = 0; c < 12; c++)
                {
                    int ec = eq[e.Dofs[c]];
                    if (ec >= 0) K[er * nf + ec] += e.Kg[r * 12 + c];
                }
            }
        }
        for (int i = 0; i < eq.Length; i++) if (eq[i] >= 0) F[eq[i]] += P[i];

        var u = new double[eq.Length];
        if (nf > 0)
        {
            var uf = LinearAlgebra.SolveInPlace(K, nf, F, 1e-14) ?? throw new InvalidOperationException(
                "Mechanism: the stiffness matrix is singular.\nThe structure is not stable (too few members or supports, or a node without a member).");
            for (int i = 0; i < eq.Length; i++) if (eq[i] >= 0) u[i] = uf[eq[i]];
        }

        var res = new FrameResult { Joints = o.Joints };
        var R = new double[eq.Length];
        foreach (var e in els)
        {
            var ue = new double[12];
            for (int k = 0; k < 12; k++) ue[k] = u[e.Dofs[k]];
            var end = e.EndForces(ue);
            res.Members[e.M] = new FrameMemberForces { Member = e.M, L = e.L, End = end, W = e.Wl };
            var g = e.ToGlobal(end);
            for (int k = 0; k < 12; k++) R[e.Dofs[k]] += g[k];
        }
        foreach (var rc in rcols) res.Reactions.Add(new Reaction(rc.label, rc.node, rc.dir, (R[rc.dof] - P[rc.dof]) * rc.sign));
        foreach (var n in names)
        {
            int i = 6 * idx[n];
            res.Displacements[n] = new Vec3(u[i], u[i + 1], d == 2 ? 0 : u[i + 2]);
            res.Rotations[n] = new Vec3(u[i + 3], u[i + 4], u[i + 5]);
        }
        res.MillisecondsUsed = sw.Elapsed.TotalMilliseconds;
        return res;
    }

    /// <summary>One beam element with its condensed stiffness (local and global) and the data to recover the end forces.</summary>
    sealed class Element
    {
        public Member M;
        public double L;
        public double[] T = new double[9];      // rows: local x, y, z in global components
        public double[] Kb = new double[144];   // beam stiffness, local
        public double[] Fb = new double[12];    // beam fixed-end forces, local
        public double[] Ks = new double[4];     // spring per released DOF (index in Bending), NaN = not released
        public double[] Kc = new double[144];   // condensed, local
        public double[] Fc = new double[12];
        public double[] Kg = new double[144];   // condensed, global
        public double[] Fg = new double[12];
        public Vec3 Wl;
        public int[] Dofs = null!;
        int ni;
        int[] map = new int[12];                // beam DOF -> row in the (12 + ni) system
        double[] A = null!;                     // (12 + ni)^2 system before condensation
        double[] G = null!;

        public static Element Build(Truss t, Member m, FrameOptions o, int d)
        {
            var e = new Element { M = m };
            var v = t.P(m.B) - t.P(m.A);
            if (d == 2) v = new Vec3(v.X, v.Y, 0);
            e.L = v.Length;
            if (e.L < 1e-12) throw new InvalidOperationException($"Member {m} has zero length.");
            var x = v * (1.0 / e.L);
            var up = d == 2 ? new Vec3(0, 1, 0) : new Vec3(0, 0, 1);
            var refv = Math.Abs(x.Dot(up)) > 0.999 ? new Vec3(1, 0, 0) : up;
            var y = refv.Cross(x).Normalized();
            var z = x.Cross(y);
            for (int k = 0; k < 3; k++) { e.T[k] = x[k]; e.T[3 + k] = y[k]; e.T[6 + k] = z[k]; }

            var s = o.Section?.Invoke(m) ?? FrameSection.Default;
            e.BeamStiffness(s);
            var w = o.MemberLoads is not null && o.MemberLoads.TryGetValue(m, out var wg) ? wg : Vec3.Zero;
            e.Wl = new Vec3(x.Dot(w), y.Dot(w), z.Dot(w));
            double L = e.L, L2 = L * L;
            e.Fb[0] = e.Fb[6] = -e.Wl.X * L / 2;
            e.Fb[1] = e.Fb[7] = -e.Wl.Y * L / 2;
            e.Fb[5] = -e.Wl.Y * L2 / 12; e.Fb[11] = e.Wl.Y * L2 / 12;
            e.Fb[2] = e.Fb[8] = -e.Wl.Z * L / 2;
            e.Fb[4] = e.Wl.Z * L2 / 12; e.Fb[10] = -e.Wl.Z * L2 / 12;

            double ks = SpringOf(m, o);
            for (int i = 0; i < 4; i++) e.Ks[i] = ks;
            e.Condense();
            e.Rotate();
            return e;
        }

        /// <summary>End spring [kNm/rad]: 0 = hinge, NaN = rigid.</summary>
        public static double SpringOf(Member m, FrameOptions o)
        {
            double ks = o.Joints switch
            {
                JointType.Pinned => 0,
                JointType.Rigid => double.NaN,
                _ => Math.Max(0, o.EndSpring?.Invoke(m) ?? 0),
            };
            return double.IsPositiveInfinity(ks) ? double.NaN : ks;
        }

        void BeamStiffness(FrameSection s)
        {
            double L = this.L, L2 = L * L, L3 = L2 * L;
            void S(int r, int c, double v) { Kb[r * 12 + c] += v; if (r != c) Kb[c * 12 + r] += v; }
            double a = s.EA / L; S(0, 0, a); S(6, 6, a); S(0, 6, -a);
            double g = s.GJ / L; S(3, 3, g); S(9, 9, g); S(3, 9, -g);
            double z = s.EIz;      // bending in the local x-y plane (v, θz)
            S(1, 1, 12 * z / L3); S(1, 5, 6 * z / L2); S(1, 7, -12 * z / L3); S(1, 11, 6 * z / L2);
            S(5, 5, 4 * z / L); S(5, 7, -6 * z / L2); S(5, 11, 2 * z / L);
            S(7, 7, 12 * z / L3); S(7, 11, -6 * z / L2); S(11, 11, 4 * z / L);
            double y = s.EIy;      // bending in the local x-z plane (w, θy)
            S(2, 2, 12 * y / L3); S(2, 4, -6 * y / L2); S(2, 8, -12 * y / L3); S(2, 10, -6 * y / L2);
            S(4, 4, 4 * y / L); S(4, 8, 6 * y / L2); S(4, 10, 2 * y / L);
            S(8, 8, 12 * y / L3); S(8, 10, 6 * y / L2); S(10, 10, 4 * y / L);
        }

        /// <summary>Released end rotations become internal DOFs joined to the node rotation by the spring; condense them out.</summary>
        void Condense()
        {
            ni = 0;
            for (int j = 0; j < 12; j++) map[j] = j;
            for (int i = 0; i < 4; i++) if (!double.IsNaN(Ks[i])) map[Bending[i]] = 12 + ni++;
            int n = 12 + ni;
            A = new double[n * n];
            G = new double[n];
            for (int r = 0; r < 12; r++)
            {
                G[map[r]] += Fb[r];
                for (int c = 0; c < 12; c++) A[map[r] * n + map[c]] += Kb[r * 12 + c];
            }
            for (int i = 0; i < 4; i++)
            {
                if (double.IsNaN(Ks[i])) continue;
                int ext = Bending[i], inn = map[ext];
                double k = Ks[i];
                A[ext * n + ext] += k; A[inn * n + inn] += k; A[ext * n + inn] -= k; A[inn * n + ext] -= k;
            }
            // Kc = Kee - Kei Kii^-1 Kie ; Fc = Fe - Kei Kii^-1 Fi
            for (int r = 0; r < 12; r++)
            {
                Fc[r] = G[r];
                for (int c = 0; c < 12; c++) Kc[r * 12 + c] = A[r * n + c];
            }
            if (ni == 0) return;
            for (int c = 0; c < 13; c++)
            {
                // column c of Kie (c = 12: Fi)
                var rhs = new double[ni];
                for (int i = 0; i < ni; i++) rhs[i] = c < 12 ? A[(12 + i) * n + c] : G[12 + i];
                var x = SolveInner(rhs);
                for (int r = 0; r < 12; r++)
                {
                    double s = 0;
                    for (int i = 0; i < ni; i++) s += A[r * n + 12 + i] * x[i];
                    if (c < 12) Kc[r * 12 + c] -= s; else Fc[r] -= s;
                }
            }
        }

        double[] SolveInner(double[] rhs)
        {
            int n = 12 + ni;
            var m = new double[ni * ni];
            for (int i = 0; i < ni; i++)
                for (int j = 0; j < ni; j++) m[i * ni + j] = A[(12 + i) * n + 12 + j];
            var b = (double[])rhs.Clone();
            return LinearAlgebra.SolveInPlace(m, ni, b, 1e-15) ?? new double[ni];
        }

        void Rotate()
        {
            // Kg = Λ^T Kc Λ, Fg = Λ^T Fc with Λ = diag(T, T, T, T)
            var tmp = new double[144];
            for (int r = 0; r < 12; r++)
                for (int c = 0; c < 12; c++)
                {
                    int cb = c / 3 * 3, cc = c % 3;
                    double s = 0;
                    for (int k = 0; k < 3; k++) s += Kc[r * 12 + cb + k] * T[k * 3 + cc];
                    tmp[r * 12 + c] = s;
                }
            for (int r = 0; r < 12; r++)
            {
                int rb = r / 3 * 3, rr = r % 3;
                for (int c = 0; c < 12; c++)
                {
                    double s = 0;
                    for (int k = 0; k < 3; k++) s += T[k * 3 + rr] * tmp[(rb + k) * 12 + c];
                    Kg[r * 12 + c] = s;
                }
            }
            Fg = ToGlobal(Fc);
        }

        public double[] ToGlobal(double[] fl)
        {
            var g = new double[12];
            for (int r = 0; r < 12; r++)
            {
                int rb = r / 3 * 3, rr = r % 3;
                double s = 0;
                for (int k = 0; k < 3; k++) s += T[k * 3 + rr] * fl[rb + k];
                g[r] = s;
            }
            return g;
        }

        /// <summary>Local end forces of the beam from the global node displacements of its two nodes.</summary>
        public double[] EndForces(double[] ug)
        {
            var ul = new double[12];
            for (int r = 0; r < 12; r++)
            {
                int rb = r / 3 * 3, rr = r % 3;
                double s = 0;
                for (int k = 0; k < 3; k++) s += T[rr * 3 + k] * ug[rb + k];
                ul[r] = s;
            }
            var ub = (double[])ul.Clone();
            if (ni > 0)
            {
                int n = 12 + ni;
                var rhs = new double[ni];
                for (int i = 0; i < ni; i++)
                {
                    double s = G[12 + i];
                    for (int c = 0; c < 12; c++) s += A[(12 + i) * n + c] * ul[c];
                    rhs[i] = -s;
                }
                var ui = SolveInner(rhs);
                for (int j = 0; j < 12; j++) if (map[j] >= 12) ub[j] = ui[map[j] - 12];
            }
            var f = new double[12];
            for (int r = 0; r < 12; r++)
            {
                double s = Fb[r];
                for (int c = 0; c < 12; c++) s += Kb[r * 12 + c] * ub[c];
                f[r] = s;
            }
            return f;
        }
    }
}
