using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Check of one member for axial force plus bending (frame analysis).</summary>
public record FrameMemberEval(Member Member, string Label, double N, double MyMax, double MzMax, double MEnd,
                             double UtilN, double UtilM, double UtilNM, double UtilBolt, double Util, string Governing, bool HasProfile)
{
    public bool Ok => HasProfile && Util <= 1.0 + 1e-9;
}

/// <summary>Outcome of the frame check: the usual truss check (slenderness, buildability, mass) plus N + M per member.</summary>
public class FrameDesignResult
{
    public DesignResult Truss { get; init; } = null!;
    public FrameResult Frame { get; init; } = null!;
    public JointType Joints { get; init; }
    public List<FrameMemberEval> Members { get; } = new();
    public double MaxUtil { get; set; }
    public FrameMemberEval? Critical { get; set; }
    public double MaxDeflectionMm { get; set; }
    public double LoadPointDeflectionMm { get; set; }
    public double MaxMomentKNm => Members.Count == 0 ? 0 : Members.Max(m => Math.Max(m.MyMax, m.MzMax));
    /// <summary>N + M and bolts ok, and the members are slender enough, allowed and buildable (from the truss check).</summary>
    public bool StrengthOk => Truss.AllProfiles && Members.All(m => m.Ok)
                              && Truss.Members.All(e => e.SlenderOk && (e.Check?.Toegestaan ?? true) && e.Buildable);
    public bool DeflectionOk => LoadPointDeflectionMm <= Truss.Settings.MaxDeflectionMm;
    public bool Ok => StrengthOk && DeflectionOk;
}

/// <summary>Frame analysis of a design and the member check for axial force with bending
/// (EN 1993-1-1 6.2.1(7) / 6.3.3 simplified, the same form in EN 1999-1-1 6.3.3):
/// N·SF/N_Rd + k·My·SF/My,Rd + k·Mz·SF/Mz,Rd ≤ 1 with N_Rd the axial capacity incl. buckling, M_Rd = W_el·fy (elastic, any class)
/// and k = 1/(1 − N·SF/Ncr) for compression (Cm = 1, conservative). Bolt groups: the end moment loads the outer bolt with M·r/Σr².
/// Self-weight acts along the members (it bends them); the other loads stay nodal.</summary>
public static class FrameCheck
{
    /// <summary>Bolt slip stiffness per shear plane [N/mm], EN 1993-1-8 table 6.11: 16·d²·f_ub / d_M16.</summary>
    public static double BoltStiffness(ConnectionSettings c) => 16.0 * c.BoltDiameter * c.BoltDiameter * c.BoltFub / 16.0;

    /// <summary>Σr² [mm²] of the bolts of one end (in a row with the standard pitch).</summary>
    public static double SumR2(ConnectionSettings c)
    {
        int n = Math.Max(1, c.BoltsPerEnd);
        double s = Manufacture.Pitch(c), sum = 0;
        for (int i = 0; i < n; i++) { double r = (i - (n - 1) / 2.0) * s; sum += r * r; }
        return sum;
    }

    /// <summary>Rotational stiffness of a member end [kNm/rad]: k_b·Σr² (1 bolt = hinge).</summary>
    public static double EndSpring(ConnectionSettings c) => BoltStiffness(c) * SumR2(c) * 1e-6;

    public static FrameSection Section(Profiel p, Materiaal mat)
    {
        double E = mat.E, G = E / (2 * (1 + (mat.IsAlu ? 0.33 : 0.30)));
        double J;
        if (p.Vorm == "buis") J = p.Iy + p.Iz;
        else if (!p.Open && p.T > 0 && p.H > p.T && p.B > p.T)
        {
            double am = (p.H - p.T) * (p.B - p.T), per = 2 * (p.H - p.T + p.B - p.T);
            J = 4 * am * am * p.T / per;
        }
        else J = p.A * p.T * p.T / 3;
        return new FrameSection(E * p.A / 1000.0, E * p.Iy * 1e-9, E * p.Iz * 1e-9, G * J * 1e-9);
    }

    public static Func<Member, FrameSection> Sections(Truss t, Materiaal fallback) => m =>
    {
        var p = DesignCheck.ProfileOf(t, m);
        return p is null ? FrameSection.Default : Section(p, DesignCheck.MaterialOf(p, fallback));
    };

    /// <summary>Frame analysis under the applied load (x dynamic factor) with self-weight along the members.</summary>
    public static FrameResult Analyse(Truss t, Materiaal fallback, AnalysisSettings s, JointType joints, IReadOnlyDictionary<Member, Vec3>? lineLoads = null)
    {
        var c = Loaded(t, fallback, s, joints, 1.0, out var o);
        if (lineLoads is { Count: > 0 })
        {
            o.MemberLoads ??= new Dictionary<Member, Vec3>();
            foreach (var kv in lineLoads) o.MemberLoads[kv.Key] = (o.MemberLoads.TryGetValue(kv.Key, out var v) ? v : Vec3.Zero) + kv.Value;
        }
        return FrameSolver.Solve(c, o);
    }

    /// <summary>The model with the applied load (x dynamic factor) and connection weight as nodal loads, the self-weight as member
    /// loads, all x factor; and the frame options (sections, joint springs) that go with it.</summary>
    public static Truss Loaded(Truss t, Materiaal fallback, AnalysisSettings s, JointType joints, double factor, out FrameOptions o)
    {
        s = s.For(t);
        var c = t.Clone();
        c.Loads.Clear();
        double fa = s.DynamicFactor * factor;
        foreach (var kv in t.Loads) c.AddLoad(kv.Key, kv.Value.X * fa, kv.Value.Y * fa, kv.Value.Z * fa);
        Dictionary<Member, Vec3>? w = null;
        if (s.IncludeSelfWeight)
        {
            w = new Dictionary<Member, Vec3>();
            foreach (var m in t.Members)
            {
                var p = DesignCheck.ProfileOf(t, m);
                if (p is null) continue;
                double kNm = p.A * 1e-6 * DesignCheck.MaterialOf(p, fallback).Rho * AnalysisSettings.G / 1000.0 * s.SelfWeightFactor * factor;
                w[m] = DesignCheck.Down(t, kNm);
            }
            double conn = DesignCheck.MassConnections(t, fallback, s);
            if (conn > 0)
                foreach (var n in c.NodeNames)
                {
                    var v = DesignCheck.Down(t, conn / c.NodeCount * AnalysisSettings.G / 1000.0 * s.SelfWeightFactor * factor)
                            + (c.Loads.TryGetValue(n, out var old) ? old : Vec3.Zero);
                    c.AddLoad(n, v.X, v.Y, v.Z);
                }
        }
        double ks = EndSpring(s.Connections);
        o = new FrameOptions { Joints = joints, Section = Sections(c, fallback), EndSpring = _ => ks, MemberLoads = w };
        return c;
    }

    /// <summary>Elastic section moduli [kNm capacity] about the strong (y) and weak (z) axis: W_el·fy/γM1.</summary>
    public static (double y, double z) MomentCapacity(Profiel p, Materiaal mat)
    {
        double wy = p.Iy / Math.Max(p.H / 2, 1e-9), wz = p.Iz / Math.Max((p.B > 0 ? p.B : p.H) / 2, 1e-9);   // mm3
        return (wy * mat.Fy / StaafToets.GammaM1 * 1e-6, wz * mat.Fy / StaafToets.GammaM1 * 1e-6);
    }

    /// <summary>N + M check of one member. Forces x sf are design values. secondOrder: the moments already include the
    /// second-order effects, so they are not amplified again (k = 1).</summary>
    public static (double un, double um, double ub, double util, string gov, ToetsResultaat chk) CheckMember(
        Profiel p, Materiaal mat, double N, double my, double mz, double mEnd, double L, AnalysisSettings s, double sf, double beta, bool secondOrder = false)
    {
        int nb = Math.Max(1, s.Connections.BoltsPerEnd);
        var chk = StaafToets.Toets(p, mat, N * sf, L, beta, StaafToets.GatStandaard(mat), nb, s.Connections.BoltDiameter, s.JointEccentricityMm, s.Connections.HoleClearance);
        double un = chk.Util;
        var (mRdY, mRdZ) = MomentCapacity(p, mat);
        double k = 1;
        if (N < 0 && !secondOrder)
        {
            double r = -N * sf / Math.Max(chk.Ncr, 1e-12);
            k = r < 0.999 ? 1 / (1 - r) : 1000;
        }
        double um = k * sf * (my / Math.Max(mRdY * ChiLT(p, mat, L), 1e-12) + mz / Math.Max(mRdZ, 1e-12));
        double unm = un + um;
        double ub = 0;
        if (s.CheckConnections && p.Project)
        {
            var con = Connections.EndCapacity(p, mat, s.Connections);
            double perBolt = con.Capacity / nb;
            double sr2 = SumR2(s.Connections), rmax = (nb - 1) / 2.0 * Manufacture.Pitch(s.Connections);
            double fm = nb > 1 && sr2 > 0 ? mEnd * 1000 * rmax / sr2 : 0;          // kN (kNm·mm / mm²)
            ub = Math.Sqrt(Math.Pow(Math.Abs(N) / nb, 2) + fm * fm) * sf / Math.Max(perBolt, 1e-12);
        }
        double u = Math.Max(unm, ub);
        string gov = ub > unm ? "bolts: N + end moment"
                   : um < 1e-9 ? chk.Maatgevend
                   : N < 0 ? "compression + bending" : "tension + bending";
        return (un, um, ub, u, gov, chk);
    }

    /// <summary>Lateral-torsional buckling factor χ_LT for bending about the strong axis of a member between its nodes. Elastic critical
    /// moment of pure bending without the warping stiffness: M_cr = π/L · √(E·I_z · G·I_t), on the safe side for U, angle and strip.
    /// Steel: EN 1993-1-1 6.3.2.2, curve d (α 0.76), no reduction up to λ 0.4 (6.3.2.3); aluminium: EN 1999-1-1 6.3.2.2, α 0.2, λ0 0.4.
    /// Closed sections: 1.</summary>
    public static double ChiLT(Profiel p, Materiaal mat, double L)
    {
        if (!p.Open || p.Iy <= p.Iz * 1.0001 || L <= 0) return 1;
        var s = Section(p, mat);
        double mcr = Math.PI / L * Math.Sqrt(s.EIz * s.GJ);
        double mel = p.Iy / Math.Max(p.H / 2, 1e-9) * mat.Fy * 1e-6;
        double lam = Math.Sqrt(mel / Math.Max(mcr, 1e-12));
        if (lam <= 0.4) return 1;
        double alpha = mat.IsAlu ? 0.2 : 0.76, lam0 = mat.IsAlu ? 0.4 : 0.2;
        double phi = 0.5 * (1 + alpha * (lam - lam0) + lam * lam);
        return Math.Min(1, 1 / (phi + Math.Sqrt(Math.Max(0, phi * phi - lam * lam))));
    }

    /// <summary>The frame analysis for every strength combination of the load cases (the booklet test first). Distributed loads act
    /// along the members, so they bend the chords; the truss check beside it has them at the nodes.</summary>
    public static List<(Combination Combination, FrameDesignResult Result)> RunCombinations(Truss t, Materiaal fallback, AnalysisSettings s, JointType joints,
        LoadSet set, IReadOnlyDictionary<Member, string>? labels = null, SheetSettings? sheets = null)
    {
        labels ??= Naming.MemberLabels(t);
        return set.Combinations(t, s.SafetyFactor, fallback, s).Where(c => c.Uls)
                  .Select(c => (c, Run(LoadSet.Loaded(t, c), fallback, LoadSet.SettingsFor(s, c), joints, labels, sheets,
                                       c.Booklet ? null : LoadSet.NodalOnly(t, c), c.Booklet ? null : LoadSet.LineLoads(t, c)))).ToList();
    }

    /// <param name="frameModel">The model for the frame analysis when its loads differ from <paramref name="t"/> (line loads kept apart).</param>
    /// <param name="lineLoads">Extra line loads on the members [kN/m of member length].</param>
    public static FrameDesignResult Run(Truss t, Materiaal fallback, AnalysisSettings s, JointType joints,
                                        IReadOnlyDictionary<Member, string>? labels = null, SheetSettings? sheets = null,
                                        Truss? frameModel = null, IReadOnlyDictionary<Member, Vec3>? lineLoads = null)
    {
        s = s.For(t);
        labels ??= Naming.MemberLabels(t);
        var truss = DesignCheck.Run(t, fallback, s, labels, sheets);
        var fr = Analyse(frameModel ?? t, fallback, s, joints, lineLoads);
        var res = new FrameDesignResult { Truss = truss, Frame = fr, Joints = joints };
        double sf = Math.Max(s.SafetyFactor, 1e-9);
        foreach (var m in t.Members)
        {
            string lab = labels.TryGetValue(m, out var lb) ? lb : m.ToString();
            var f = fr.Members[m];
            double N = f.N, my = f.MaxMy, mz = f.MaxMz, me = f.MaxEndMoment;
            var p = DesignCheck.ProfileOf(t, m);
            if (p is null)
            {
                res.Members.Add(new FrameMemberEval(m, lab, N, my, mz, me, 0, 0, 0, 0, 0, "no profile", false));
                continue;
            }
            var mat = DesignCheck.MaterialOf(p, fallback);
            double L = t.Length(m);
            var (un, um, ub, u, gov, _) = CheckMember(p, mat, N, my, mz, me, L, s, sf, s.BetaFor(m));
            res.Members.Add(new FrameMemberEval(m, lab, N, my, mz, me, un, um, un + um, ub, u, gov, true));
        }
        foreach (var me in res.Members.Where(x => x.HasProfile))
            if (res.Critical is null || me.Util > res.Critical.Util) res.Critical = me;
        res.MaxUtil = res.Critical?.Util ?? 0;
        if (fr.Displacements.Count > 0)
        {
            res.MaxDeflectionMm = fr.Displacements.Values.Max(v => v.Length) * 1000;
            if (t.Loads.Count > 0)
            {
                var lp = t.Loads.OrderByDescending(kv => kv.Value.Length).First().Key;
                res.LoadPointDeflectionMm = fr.Displacements.TryGetValue(lp, out var ul) ? ul.Length * 1000 : 0;
            }
        }
        return res;
    }
}
