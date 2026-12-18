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

    [Fact]
    public void Workshop_rows_flag_an_angle_too_narrow_for_M5_and_a_member_too_short_for_its_bolts()
    {
        var a = new AnalysisSettings();                               // M5, hole 5.5 mm: flat face needs 2 × 1.2 × 5.5 = 13.2 mm
        var t = Driehoek();
        var ok = CheckReport.Run(t, Optimizer.Steel, a);
        var faces = ok.Group(CheckReport.Workshop).Where(x => x.Check.StartsWith("flat face")).ToList();
        Assert.Equal(5, faces.Count);
        Assert.All(faces, x => { Assert.Equal(13.2, x.Demand, 6); Assert.Equal(13.5, x.Capacity, 6); Assert.True(x.Ok); });
        Assert.Equal(5, ok.Group(CheckReport.Workshop).Count(x => x.Check.StartsWith("length")));

        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 12x12x1";      // flat 11 mm
        var smal = CheckReport.Run(t, Optimizer.Steel, a);
        Assert.All(smal.Group(CheckReport.Workshop).Where(x => x.Check.StartsWith("flat face")), x => Assert.False(x.Ok));
        Assert.False(smal.Ok);

        // a 3 mm member cannot take a bolt group at both ends
        var k = new Truss(2);
        k.AddNode("A", 0, 0); k.AddNode("B", 0.003, 0); k.AddNode("C", 0.0015, 0.2);
        foreach (var (p, q) in new[] { ("A", "B"), ("A", "C"), ("B", "C") }) k.AddMember(p, q);
        k.AddSupport("A", "scharnier"); k.AddSupport("B", "rol-horizontaal");
        k.Loads["C"] = new Vec3(0, -0.1, 0);
        foreach (var m in k.Members) k.Profiles[m] = "ST hoek 15x15x1.5";
        var kort = CheckReport.Run(k, Optimizer.Steel, a, stability: null);
        var rij = Assert.Single(kort.Group(CheckReport.Workshop), x => x.Check.StartsWith("length") && !x.Ok);
        Assert.Equal(3.0, rij.Capacity, 6);
    }
}
