using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>The written-out member check agrees with the program.</summary>
public class HandCalcTests
{
    static DesignResult Driehoek(out AnalysisSettings a)
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("C", 0.2, 0.2);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["C"] = new Vec3(0, -0.5, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        a = new AnalysisSettings();
        return DesignCheck.Run(t, Optimizer.Steel, a);
    }

    [Fact]
    public void Tension_member_shows_yielding_and_the_eccentric_connection()
    {
        var d = Driehoek(out var a);
        var me = d.Members.Single(m => m.N > 0);
        var s = HandCalc.Member(me, a);
        Assert.Equal($"{me.Check!.Npl.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} kN", s.Single(x => x.Title == "Yielding").Result);
        Assert.Contains(s, x => x.Title.StartsWith("Eccentric connection"));
        Assert.Contains(s, x => x.Title == "Bolt shear");
        Assert.Contains(s, x => x.Title == "Member check" && x.Result.StartsWith($"{me.UtilMember * 100:0} %"));
    }

    [Fact]
    public void Compression_member_shows_the_buckling_curve_with_the_numbers()
    {
        var d = Driehoek(out var a);
        var me = d.Members.First(m => m.N < 0);
        var s = HandCalc.Member(me, a);
        var chk = me.Check!;
        double chi = StaafToets.BucklingChi(chk.LamBar, me.Material!.Alpha, me.Material.Lam0);
        Assert.EndsWith($"χ = 1 / (Φ + √(Φ² − λ̄²)) = {chi.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)}", s.Single(x => x.Title == "Buckling curve").Result);
        Assert.Contains(s, x => x.Title == "Euler force");
        // when the program's buckling resistance differs from plain flexural buckling, the governing mode is shown
        if (Math.Abs(chk.Nb - chi * chk.Aeff * me.Material.Fy / 1000) > 1e-9) Assert.Contains(s, x => x.Title == "Governing buckling mode");
        Assert.Contains("Design force: N_Ed", HandCalc.Text(s));
    }

    [Fact]
    public void The_bolt_count_of_the_design_is_shown_and_the_text_has_no_double_equals()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("C", 0.2, 0.2);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["C"] = new Vec3(0, -0.5, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        t.SetBoltsPerEnd(1);                                   // as the optimizer stores it
        var a = new AnalysisSettings();
        var d = DesignCheck.Run(t, Optimizer.Steel, a.For(t));
        var me = d.Members.First(m => m.N < 0);
        var s = HandCalc.Member(me, a, t);
        var shear = s.Single(x => x.Title == "Bolt shear");
        Assert.StartsWith("F_v = n · α_v · f_ub · A_s / γM2 = 1 ·", shear.Formula);
        Assert.Equal($"{me.Connection!.BoltShear.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} kN", shear.Result);
        // without the model the setting (2 bolts) is shown
        Assert.StartsWith("F_v = n · α_v · f_ub · A_s / γM2 = 2 ·", HandCalc.Member(me, a).Single(x => x.Title == "Bolt shear").Formula);
        foreach (var line in HandCalc.Text(s).Split(Environment.NewLine))
            Assert.DoesNotMatch(@"= [A-Za-zλΦχ_]+ = ", line.Replace("= π", "").Replace("= min", "").Replace("= |N|", "").Replace("= χ", "").Replace("= 0.5 ·", ""));
    }
}
