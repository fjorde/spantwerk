using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using Xunit;

namespace VakwerkFBD.Core.Tests;

public class DeflectionTests
{
    [Fact]
    public void Superposition_and_unit_load_method_give_the_stiffness_deflection()
    {
        var a = new AnalysisSettings { SafetyFactor = 1.5, DynamicFactor = 1.2 };
        var t = Templates.Project("KUBO");
        t = Optimizer.Run(t, Optimizer.Steel, a, new OptimizerSettings()).Model;
        t.AddLoad("T1", 0.05, -0.2);                       // a second, sideways load: superposition must still add up
        var d = DesignCheck.Run(t, Optimizer.Steel, a);
        var b = DeflectionBreakdown.Run(t, Optimizer.Steel, a, d.LoadPointNode);
        Assert.Equal(d.LoadPointDeflectionMm, b.TotalMm, 6);
        Assert.Equal(b.TotalMm, b.SuperpositionMm, 6);
        Assert.Equal(b.TotalMm, b.UnitLoadMm, 6);
        Assert.True(b.Loads.Count >= 3);                    // the loads + self-weight
    }

    [Fact]
    public void Truss_over_the_tube_makes_the_KUBO_middle_panel_stiff_for_a_one_sided_load()
    {
        var e = DesignTests.KuboOnPlates();          // the portal template stands on the old 250 mm base plates
        var a = new AnalysisSettings { SafetyFactor = 1.5 };
        var s = new AnalysisSettings { IncludeSelfWeight = false };
        double yM = DesignGenerator.OverTubeHeight(e);
        double gat = e.Cirkels[0].D / 2 + 0.02;
        // the same truss, one with the open middle panel only and one with the truss over the tube; same profiles everywhere
        var open = Templates.KuboPortaal(1.2, 0.95, 0.75, 1.18, 2, 70, 3, gat, open: true);
        var stijf = Templates.KuboPortaal(1.2, 0.95, 0.75, 1.18, 2, 70, 3, gat, open: true, yOverBuis: yM);
        foreach (var t in new[] { open, stijf })
        {
            t.Eisen = e.Clone();
            foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        }
        Assert.True(e.GeometryOk(stijf), string.Join("; ", e.Check(stijf).Where(x => !x.Ok).Select(x => x.Text)));
        Assert.Contains(stijf.Members, m => m.Has("ML") && m.Has("MR"));
        // one-sided: only the left load node loaded
        double EenZijdig(Truss t)
        {
            var c = t.Clone();
            var links = c.Loads.Keys.OrderBy(k => c.P(k).X).First();
            var f = c.Loads[links];
            c.Loads.Clear();
            c.AddLoad(links, f.X, f.Y * 2, 0);
            return DeflectionBreakdown.Run(c, Optimizer.Steel, s, links).TotalMm;
        }
        double d0 = EenZijdig(open), d1 = EenZijdig(stijf);
        Assert.True(d1 < d0 / 5, $"one-sided: open {d0:0.00} mm, stiffened {d1:0.00} mm");
        // the generator only makes stiffened tube-inside layouts
        foreach (var l in DesignGenerator.Layouts(e, 1).Take(10)) Assert.True(l.Model.HasNode("ML"), l.Description);
        foreach (var l in DesignGenerator.Layouts(Requirements.Default("KUBO"), 1).Take(10)) Assert.True(l.Model.HasNode("ML"), l.Description);
    }

    [Fact]
    public void Unit_load_method_matches_the_hand_formula_for_a_two_bar_truss()
    {
        // symmetric two-bar truss: δ = F·L / (2·E·A·sin²α)
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 2, 0); t.AddNode("C", 1, -1);
        t.AddMember("A", "C"); t.AddMember("B", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "scharnier");
        t.AddLoad("C", 0, -1.0);
        foreach (var m in t.Members) t.Profiles[m] = "ST strip 20x2";
        var s = new AnalysisSettings { IncludeSelfWeight = false, DynamicFactor = 1.0 };
        var b = DeflectionBreakdown.Run(t, Optimizer.Steel, s, "C");
        double EA = b.Members[0].EA, L = Math.Sqrt(2), sin = 1 / Math.Sqrt(2);
        Assert.Equal(1.0 * L / (2 * EA * sin * sin) * 1000, b.TotalMm, 6);
        Assert.Equal(b.TotalMm, b.UnitLoadMm, 6);
        Assert.All(b.Members, x => Assert.Equal(b.TotalMm / 2, x.DeltaMm, 6));
    }

    [Fact]
    public void A_slender_compressed_member_is_flagged_as_buckling()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0, 0.5);
        t.AddMember("A", "B");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-verticaal");
        t.AddLoad("B", 0, -3.0);
        t.Profiles[t.Members[0]] = "AL hoek 12x12x1";
        var d = DesignCheck.Run(t, Optimizer.Aluminium, new AnalysisSettings { IncludeSelfWeight = false });
        var m = d.Members[0];
        Assert.True(m.BucklingGoverns);
        Assert.True(m.Buckles);
        t.Loads.Clear();
        t.AddLoad("B", 0, 3.0);                             // the same force in tension: no buckling
        Assert.False(DesignCheck.Run(t, Optimizer.Aluminium, new AnalysisSettings { IncludeSelfWeight = false }).Members[0].Buckles);
    }
}

