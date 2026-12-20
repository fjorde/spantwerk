using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Sterkte;
using Xunit;
using Xunit.Abstractions;

namespace VakwerkFBD.Core.Tests;

/// <summary>Assembly guide and measuring plan from the model.</summary>
public class AssemblyGuideTests
{
    readonly ITestOutputHelper _out;
    public AssemblyGuideTests(ITestOutputHelper o) => _out = o;

    [Fact]
    public void A_bolted_triangle_gets_one_bolt_per_node_and_its_layers()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("C", 0.2, 0.2);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["C"] = new Vec3(0, -0.5, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        var g = AssemblyGuide.Run(t, Optimizer.Steel, new AnalysisSettings());
        Assert.True(g.NodeBolts);
        Assert.Equal(3, g.Bolts);
        Assert.Equal(6, g.Washers);
        Assert.Equal(3, g.Parts.Count);
        Assert.All(g.Nodes, n => Assert.Equal(2, n.Layers.Count(l => l.Member is not null)));
        Assert.Equal("C", g.MeasureNode);
        Assert.Contains(g.Dimensions, d => d.What == "span" && Math.Abs(d.Mm - 400) < 1e-6);
        Assert.Equal(5, g.LoadSteps.Count);
        Assert.Equal(0, g.LoadSteps[0].UpperMm);
        Assert.True(g.LoadSteps[^1].UpperMm >= g.LoadSteps[^1].ExpectedMm && g.LoadSteps[^1].ExpectedMm >= g.LoadSteps[^1].ElasticMm);
        Assert.Equal("Check and tighten", g.Steps[^1].Title);
        // every member is placed in exactly one step
        var geplaatst = g.Steps.SelectMany(s => s.Members).ToList();
        Assert.Equal(g.Parts.Select(p => p.Label).OrderBy(x => x), geplaatst.OrderBy(x => x));
    }

    [Fact]
    public void Without_gusset_plates_the_optimizer_only_picks_angles_and_strips()
    {
        var e = Requirements.Default("KUBO");
        var t = DesignGenerator.Layouts(e, 1)[0].Model;
        t.Eisen = e.Clone();
        var a = new AnalysisSettings();
        Assert.False(a.Connections.GussetPlates);
        var o = new OptimizerSettings();
        Assert.Contains("2L", o.Shapes);
        Assert.Equal(new[] { "hoek", "strip" }, Optimizer.ForJoints(o, a).Shapes.OrderBy(x => x));
        var opt = Optimizer.Run(t, Optimizer.Steel, a, o);
        Assert.All(opt.Model.Members, m => Assert.Contains(Profielen.Parse(opt.Model.Profiles[m])!.Vorm, Optimizer.FlatBolted));
        var bm = VakwerkFBD.Core.IO.BoltedAssembly.Plan(opt.Model, new VakwerkFBD.Core.IO.BoltSpec(a.Connections.BoltDiameter), a.Connections);
        Assert.DoesNotContain(bm.Problems, p => p.Contains("not an angle or strip"));
        // with gusset plates the other shapes stay allowed
        var ag = new AnalysisSettings();
        ag.Connections.GussetPlates = true;
        Assert.Same(o, Optimizer.ForJoints(o, ag));
    }

    [Fact]
    public void A_KUBO_design_is_built_in_order_and_measured_at_the_load()
    {
        var e = Requirements.Default("KUBO");
        foreach (int dim in new[] { 2, 3 })
        {
            var t = dim == 2 ? DesignGenerator.Layouts(e, 1)[0].Model : Spanten3D.Maak(DesignGenerator.Layouts(e, 1)[0].Model, 2, new[] { 0.2 }).model;
            t.Eisen = e.Clone();
            var opt = Optimizer.Run(t, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings());
            var g = AssemblyGuide.Run(opt.Model, Optimizer.Steel, new AnalysisSettings());
            _out.WriteLine($"{dim}D: node bolts {g.NodeBolts}, {g.Bolts} bolts, {g.FillerWashers} fillers, {g.Parts.Count} parts, measure {g.MeasureNode}");
            foreach (var s in g.Steps) _out.WriteLine($"  {s.No}. {s.Title}: {string.Join(" ", s.Members)}");
            foreach (var d in g.Dimensions) _out.WriteLine($"  {d.What} {d.Nodes}: {d.Mm:0.0}");
            foreach (var l in g.LoadSteps) _out.WriteLine($"  {l.Kg:0} kg: {l.ElasticMm:0.00} / {l.ExpectedMm:0.00} / {l.UpperMm:0.00}");
            foreach (var n in g.Notes) _out.WriteLine("  " + n);
            var geplaatst = g.Steps.SelectMany(s => s.Members).ToList();
            Assert.Equal(g.Parts.Count, geplaatst.Count);
            Assert.Equal(g.Parts.Count, geplaatst.Distinct().Count());
            Assert.NotEqual("", g.MeasureNode);
            Assert.Equal(70, g.RequiredKg);
            Assert.Equal(80, g.LimitMm);
            Assert.True(g.Bolts > 0);
            Assert.Contains(g.Steps, s => s.Title.StartsWith("Bottom chord"));
            Assert.Contains(g.Steps, s => s.Title.StartsWith("Top chord"));
        }
    }
}
