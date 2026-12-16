using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>The check overview collects every check of a design, group by group.</summary>
public class CheckReportTests
{
    static Truss Driehoek()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("M", 0.2, 0); t.AddNode("C", 0.2, 0.2);
        foreach (var (p, q) in new[] { ("A", "M"), ("M", "B"), ("A", "C"), ("C", "B"), ("M", "C") }) t.AddMember(p, q);
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["M"] = new Vec3(0, -0.5, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        return t;
    }

    [Fact]
    public void Without_gusset_plates_it_has_members_ends_node_bolts_and_the_deflection()
    {
        var a = new AnalysisSettings();
        var r = CheckReport.Run(Driehoek(), Optimizer.Steel, a);
        Assert.Equal(5, r.Group(CheckReport.Member).Count());
        Assert.Equal(5, r.Group(CheckReport.MemberEnd).Count());
        Assert.Empty(r.Group(CheckReport.Gusset));
        Assert.Equal(4, r.NodeBolts.Count);
        Assert.Contains(r.Rows, x => x.Group == CheckReport.NodeBolt && x.Item == "M" && x.Check.StartsWith("bolt shear"));
        var defl = Assert.Single(r.Group(CheckReport.Deflection));
        Assert.Equal("mm", defl.Unit);
        Assert.NotNull(r.Slip);
        // the overview uses the same forces and safety factor as the design check
        var mem = r.Design.Members.First();
        var row = r.Rows.First(x => x.Group == CheckReport.Member && x.Item == mem.Label);
        Assert.Equal(Math.Abs(mem.N) * a.SafetyFactor, row.Demand, 9);
        Assert.Equal(mem.UtilMember, row.Util, 9);
        Assert.Equal(r.Rows.Max(x => x.Util), r.MaxUtil, 12);
    }

    [Fact]
    public void With_gusset_plates_every_plate_end_has_its_checks_and_node_bolts_are_skipped()
    {
        var a = new AnalysisSettings();
        a.Connections.GussetPlates = true;
        var r = CheckReport.Run(Driehoek(), Optimizer.Steel, a);
        Assert.Empty(r.NodeBolts);
        Assert.Contains(r.Notes, n => n.StartsWith("Node bolts"));
        // plates at M and C (3 members each): 6 member ends, each with at least bearing, yield and one direction-specific check
        var ends = r.Group(CheckReport.Gusset).Select(x => x.Item).Distinct().ToList();
        Assert.Equal(6, ends.Count);
        Assert.All(ends, e => Assert.True(r.Rows.Count(x => x.Item == e) >= 3));
        // the design check uses the weakest of them
        foreach (var me in r.Design.Members.Where(m => m.Gusset is not null))
        {
            double worst = r.Rows.Where(x => x.Group == CheckReport.Gusset && x.Item.StartsWith(me.Label + " @")).Max(x => x.Util);
            Assert.Equal(worst, me.UtilGusset, 9);
        }
    }
}
