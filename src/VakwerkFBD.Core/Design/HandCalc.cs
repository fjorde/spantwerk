using System.Globalization;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>One step of a hand calculation: what is calculated, the formula with the numbers filled in, and the result.</summary>
public sealed record HandCalcStep(string Title, string Formula, string Result);

/// <summary>The member check written out step by step with the real numbers (for the report, the lesson material and a
/// "Details" button): design force, cross-section, tension (yielding, net section / eccentric connection) or compression
/// (class, slenderness, Euler force, buckling curve, χ, buckling resistance and the governing buckling mode), the bolts at the
/// member end and the gusset plate. Values from <see cref="DesignCheck.Run"/>, so the hand calculation and the program agree.</summary>
public static class HandCalc
{
    static readonly CultureInfo C = CultureInfo.InvariantCulture;
    static string F(double v, string fmt = "0.###") => v.ToString(fmt, C);

    /// <param name="t">The model, for the bolt count chosen for this design (1 bolt per end where the optimizer chose that);
    /// without it the bolts setting is shown.</param>
    public static List<HandCalcStep> Member(MemberEval me, AnalysisSettings a, Model.Truss? t = null)
    {
        if (t is not null) a = a.For(t);
        var s = new List<HandCalcStep>();
        if (me.Profile is not { } p || me.Material is not { } mat || me.Check is not { } chk)
        {
            s.Add(new HandCalcStep("No profile", "", "choose a profile first"));
            return s;
        }
        double sf = a.SafetyFactor, NEd = Math.Abs(me.N) * sf;
        bool trek = chk.Trek;
        s.Add(new HandCalcStep("Design force", $"N_Ed = |N| · γ = {F(Math.Abs(me.N))} · {F(sf)}",
                               $"{F(NEd)} kN ({(trek ? "tension" : "compression")})"));
        s.Add(new HandCalcStep("Cross-section", $"{p.Naam}: A = {F(p.A, "0.0")} mm², i_min = {F(p.I, "0.00")} mm, I_min = {F(p.Imin, "0")} mm⁴",
                               $"{mat.Naam}: f_y = {F(mat.Fy, "0")} N/mm², f_u = {F(mat.Fu, "0")} N/mm², E = {F(mat.E, "0")} N/mm²"));
        if (trek)
        {
            s.Add(new HandCalcStep("Yielding", $"N_pl = A · f_y / γM0 = {F(p.A, "0.0")} · {F(mat.Fy, "0")} / {F(StaafToets.GammaM0)} / 1000",
                                   $"{F(chk.Npl)} kN"));
            if (chk.Nu is double nu)
                s.Add(new HandCalcStep(p.Project ? "Eccentric connection / net section" : "Net section",
                                       p.Project ? $"{p.Vorm}, {Math.Max(1, a.Connections.BoltsPerEnd)} × M{a.Connections.BoltDiameter}, d0 = {F(a.Connections.BoltDiameter + a.Connections.HoleClearance)} mm (EN 1993-1-8 3.10.3); N_u"
                                                 : $"0.9 · A_net · f_u / γM2 = 0.9 · {F(chk.Anet, "0.0")} · {F(mat.Fu, "0")} / 1.25 / 1000",
                                       $"{F(nu)} kN"));
            s.Add(new HandCalcStep("Slenderness", $"λ = L_cr / i = {F(chk.L * 1000 * a.BetaFor(me.Member), "0")} / {F(p.I, "0.00")}",
                                   $"{F(chk.Lam, "0")} (≤ {F(chk.LamLim, "0")} {(chk.LamOk ? "OK" : "too slender")})"));
        }
        else
        {
            double beta = a.BetaFor(me.Member), Lcr = beta * chk.L * 1000;
            s.Add(new HandCalcStep("Cross-section class", chk.KlasseTekst == "" ? $"class {chk.KlasseNr}" : chk.KlasseTekst,
                                   $"A_eff = {F(chk.Aeff, "0.0")} mm²"));
            double lam1 = Math.PI * Math.Sqrt(mat.E / mat.Fy);
            s.Add(new HandCalcStep("Buckling length and slenderness", $"L_cr = β · L = {F(beta)} · {F(chk.L * 1000, "0")}; λ = L_cr / i = {F(Lcr, "0")} / {F(p.I, "0.00")}",
                                   $"{F(chk.Lam, "0.0")} (≤ {F(chk.LamLim, "0")} {(chk.LamOk ? "OK" : "too slender")})"));
            s.Add(new HandCalcStep("Relative slenderness", $"λ1 = π · √(E / f_y) = {F(lam1, "0.0")}; λ̄ = λ / λ1 · √(A_eff / A)",
                                   F(chk.LamBar, "0.000")));
            s.Add(new HandCalcStep("Euler force", $"N_cr = π² · E · I_min / L_cr² = π² · {F(mat.E, "0")} · {F(p.Imin, "0")} / {F(Lcr, "0")}² / 1000",
                                   $"{F(chk.Ncr)} kN"));
            double phi = 0.5 * (1 + mat.Alpha * (chk.LamBar - mat.Lam0) + chk.LamBar * chk.LamBar);
            double chi0 = StaafToets.BucklingChi(chk.LamBar, mat.Alpha, mat.Lam0);
            s.Add(new HandCalcStep("Buckling curve", $"Φ = 0.5 · [1 + α (λ̄ − λ̄0) + λ̄²] = 0.5 · [1 + {F(mat.Alpha)} · ({F(chk.LamBar, "0.000")} − {F(mat.Lam0)}) + {F(chk.LamBar, "0.000")}²]",
                                   $"{F(phi, "0.000")}; χ = 1 / (Φ + √(Φ² − λ̄²)) = {F(chi0, "0.000")}"));
            s.Add(new HandCalcStep("Flexural buckling", $"N_b = χ · A_eff · f_y / γM1 = {F(chi0, "0.000")} · {F(chk.Aeff, "0.0")} · {F(mat.Fy, "0")} / {F(StaafToets.GammaM1)} / 1000",
                                   $"{F(chi0 * chk.Aeff * mat.Fy / StaafToets.GammaM1 / 1000)} kN"));
            if (chk.NcrT is double nt)
                s.Add(new HandCalcStep("Torsional / flexural-torsional", $"N_cr,T = {F(nt)} kN (EN 1993-1-3 6.2.3), curve α ≥ 0.34", ""));
            if (Math.Abs(chk.Nb - chi0 * chk.Aeff * mat.Fy / StaafToets.GammaM1 / 1000) > 1e-9)
                s.Add(new HandCalcStep("Governing buckling mode", chk.Knikvorm switch
                {
                    "knik (BB.1.2)" => "angle with ≥ 2 bolts: λ̄_eff = 0.35 + 0.7 λ̄ (EN 1993-1-1 BB.1.2)",
                    "knik + excentriciteit" => "force enters off the axis: N/N_b + N·e / (W·f_y·(1 − N/N_cr)) ≤ 1",
                    "wringknik" => "torsional buckling governs",
                    _ => chk.Knikvorm,
                }, $"N_b = {F(chk.Nb)} kN (χ = {F(chk.Chi, "0.000")})"));
            if (a.JointEccentricityMm > 0)
                s.Add(new HandCalcStep("Joint allowance", $"force off the axis by e_j = {F(a.JointEccentricityMm)} mm (project setting): N/N_b + N·e_j / (W·f_y·(1 − N/N_cr)) ≤ 1, included in N_b", ""));
        }
        s.Add(new HandCalcStep("Member check", $"N_Ed / N_Rd = {F(NEd)} / {F(chk.Cap)}",
                               $"{F(me.UtilMember * 100, "0")} % ({chk.Maatgevend})"));
        if (me.Connection is { } con)
        {
            var c = a.Connections;
            int d = c.BoltDiameter, n = Math.Max(1, c.BoltsPerEnd);
            s.Add(new HandCalcStep("Bolt shear", $"F_v = n · α_v · f_ub · A_s / γM2 = {n} · {F(c.AlphaV)} · {F(c.BoltFub, "0")} · {F(Connections.StressArea(d))} / 1.25 / 1000",
                                   $"{F(con.BoltShear)} kN"));
            s.Add(new HandCalcStep("Bearing", con.Rule == "EN 1993-1-3"
                                       ? $"α_b = min(1, e1 / 3d) = min(1, {F(c.EndDistance)} / {3 * d}) (EN 1993-1-3 table 8.4); F_b = n · 2.5 · α_b · k_t · f_u · d · t / γM2"
                                       : $"F_b = n · 2.5 · α_b · f_u · d · t / γM2 (EN 1993-1-8 table 3.4)",
                                   $"{F(con.Bearing)} kN"));
            s.Add(new HandCalcStep("Member end", $"N_Ed / F_Rd = {F(NEd)} / {F(con.Capacity)}", $"{F(me.UtilConnection * 100, "0")} % ({con.Mode})"));
            foreach (var note in con.Notes) s.Add(new HandCalcStep("Note", note, ""));
        }
        if (me.Gusset is { } g)
            s.Add(new HandCalcStep("Gusset plate", $"t = {F(g.Thickness)} mm, width {F(g.Width, "0.0")} mm, end distance {F(g.EndDistance, "0.0")} mm",
                                   $"F_Rd = {F(g.Capacity)} kN ({g.Mode}), {F(me.UtilGusset * 100, "0")} %"));
        return s;
    }

    /// <summary>The steps as plain text, one per line: "title: formula = result" when the formula is an equation and the result
    /// a value, else "title: formula; result" (a description, or a result that names its own symbol).</summary>
    public static string Text(IEnumerable<HandCalcStep> steps) =>
        string.Join(Environment.NewLine, steps.Select(x => x.Formula == "" ? $"{x.Title}: {x.Result}"
                                                     : x.Result == "" ? $"{x.Title}: {x.Formula}"
                                                     : $"{x.Title}: {x.Formula}{Joiner(x)}{x.Result}"));

    static string Joiner(HandCalcStep x) =>
        (x.Formula.Contains('=') || x.Formula.EndsWith("N_u")) && x.Result.Length > 0 && (char.IsDigit(x.Result[0]) || x.Result[0] == '-') ? " = " : "; ";
}
