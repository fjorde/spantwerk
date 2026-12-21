using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>New design engine: profile shapes, design check, optimizer, nesting, naming, auto members, generators.</summary>
public class DesignTests
{
    /// <summary>KUBO as it was before the tube moved inside: the heating element hung under the truss.</summary>
    internal static Requirements KuboTubeBelow()
    {
        var e = KuboOnPlates();
        e.Lastpunt = new LoadPoint { Soort = "buis", X = 0.60, Dx = 0.125, YMin = 1.055, Naam = "heating element (hung from the nodes above)" };
        return e;
    }

    /// <summary>KUBO as it was before only the outer bolts could be used: a 250 mm base plate at each pallet edge and the free
    /// space fixed in the middle.</summary>
    internal static Requirements KuboOnPlates()
    {
        var e = Requirements.Default("KUBO");
        e.Grondplaten.Clear();
        e.Grondplaten.Add(new BasePlate { Naam = "base plate left (M10)", X0 = 0.0, X1 = 0.25 });
        e.Grondplaten.Add(new BasePlate { Naam = "base plate right (M10)", X0 = 0.95, X1 = 1.2 });
        e.VrijeRuimtes[0].SchuifMin = e.VrijeRuimtes[0].SchuifMax = 0;
        return e;
    }

    [Fact]
    public void Stabilize_strengthens_a_design_until_it_passes_bending_and_stability()
    {
        var a = M4.A(1.5);
        var o = new OptimizerSettings();
        var e = Requirements.Default("KUBO");
        var r = Optimizer.Run(DesignGenerator.Layouts(e, 1, a.Connections).First(l => l.Description.StartsWith("walls 150 + 150, bottom 749") && l.Description.EndsWith("(3 panels)")).Model,
                              Optimizer.Steel, a, o);
        Assert.True(r.Valid);
        // a heavier load than it was sized for: the check fails at first and stiffer profiles must fix it (not so heavy that the
        // bolts of a diagonal give out: a stiffer angle does not help the bolts, and only angles and strips can be bolted directly)
        var zwaar = M4.A(1.7);
        var voor = StabilityCheck.Run(r.Model, Optimizer.Steel, zwaar, JointType.SemiRigid);
        Assert.False(voor.Ok);
        var (nieuw, st, n) = Optimizer.Stabilize(r, Optimizer.Steel, zwaar, o, JointType.SemiRigid);
        Assert.True(n > 0);
        Assert.True(st.Ok, $"max {st.MaxUtil:P0} αcr {st.AlphaCr:0.0}");
        Assert.True(nieuw.Design!.TotalMass > r.Design!.TotalMass);
        Assert.Equal(r.Model.Members.Count, nieuw.Model.Members.Count);
        // metals stay as they were (KUBO must use both)
        foreach (var m in r.Model.Members)
            Assert.Equal(r.Model.Profiles[m][..2], nieuw.Model.Profiles[m][..2]);
    }

    [Fact]
    public void KUBO_tube_lies_inside_the_truss()
    {
        var e = Requirements.Default("KUBO");
        Assert.True(e.TubeInside);
        var c = e.Cirkels[0];
        void Inside(Truss t, string wat)
        {
            Assert.True(e.GeometryOk(t), wat + ": " + string.Join("; ", e.Check(t).Where(x => !x.Ok).Select(x => x.Text)));
            // the loaded nodes are under the tube, and some top chord node is over it
            foreach (var n in t.Loads.Keys) Assert.True(t.P(n).Y < c.Y - c.D / 2, $"{wat}: load node {n} not under the tube");
            var xy = t.NodeNames.Select(n => t.Dim == 3 ? (x: t.P(n).X, y: t.P(n).Z) : (x: t.P(n).X, y: t.P(n).Y)).ToList();
            Assert.Contains(xy, p => p.y > c.Y + c.D / 2 && Math.Abs(p.x - c.X) < c.D / 2 + 0.03);
            // the structure carries the load (no mechanism from the open middle panel)
            var r = TrussSolver.SolveAuto(t);
            Assert.NotNull(r.Displacements);
        }
        Inside(Templates.Project("KUBO"), "template");
        var lay = DesignGenerator.Layouts(e, 1);
        Assert.NotEmpty(lay);
        foreach (var l in lay.Take(20)) Inside(l.Model, l.Description);
        // a design with the tube hung below no longer meets the requirements (load nodes too high)
        var oud = Templates.Project(KuboTubeBelow());
        Assert.False(e.GeometryOk(oud));
    }

    [Theory]
    [InlineData("ST strip 25x2")]
    [InlineData("AL hoek 20x20x2")]
    [InlineData("ST U 30x15x2")]
    [InlineData("AL koker 25x20x2")]
    [InlineData("ST 2L 20x20x2")]
    [InlineData("AL 2U 30x15x2")]
    public void Sheet_profiles_of_any_size_are_found_by_name(string naam)
    {
        var p = Profielen.Zoek(naam);
        Assert.NotNull(p);
        Assert.Equal(naam, p!.Naam);
        Assert.True(p.A > 0 && p.Imin > 0 && p.Imin <= p.Iy + 1e-9);
    }

    [Fact]
    public void Strip_section_properties_are_exact()
    {
        var p = Profielen.Maak("strip", 30, 30, 2, Optimizer.Steel);
        Assert.Equal(60, p.A, 6);
        Assert.Equal(30 * 8 / 12.0, p.Imin, 6);
        Assert.Equal(2 * 27000 / 12.0, p.Iy, 6);
    }

    [Fact]
    public void Back_to_back_pair_is_stiffer_than_two_single_angles()
    {
        var l = Profielen.Maak("hoek", 25, 25, 2, Optimizer.Aluminium);
        var l2 = Profielen.Maak("2L", 25, 25, 2, Optimizer.Aluminium);
        Assert.Equal(2 * l.A, l2.A, 6);
        Assert.True(l2.Imin > 2 * l.Imin);
        Assert.Equal(2, l2.Pieces);
    }

    [Fact]
    public void Optimizer_finds_a_valid_light_design_for_KUBO()
    {
        var a = M4.A(1.5);
        // the old template (tube hung under the truss) has 60 mm verticals: too short for two M4 bolts at each end
        Assert.NotEmpty(Manufacture.TooShort(Templates.Project(KuboTubeBelow()), a.Connections));
        var t = DesignGenerator.Layouts(Requirements.Default("KUBO"), 1, a.Connections)[0].Model;
        var r = Optimizer.Run(t, Optimizer.Steel, a, new OptimizerSettings());
        Assert.Empty(r.NoSolution);
        Assert.NotNull(r.Design);
        Assert.True(r.Design!.StrengthOk, string.Join("; ", r.Design.Members.Where(m => !m.Ok).Select(m => $"{m.Label} {m.Util:0.00}")));
        Assert.True(r.Design.FailureLoadKg >= 70 * 1.5 * 0.99, $"failure load {r.Design.FailureLoadKg}");
        Assert.True(r.Design.TotalMass < 2.2, $"mass {r.Design.TotalMass}");   // angles only, each strong enough on its one node bolt
        Assert.True(r.Model.Profiles.Count == t.Members.Count);
    }

    [Fact]
    public void Design_check_with_self_weight_keeps_equilibrium()
    {
        var t = Templates.Project("Octatube");
        var r = Optimizer.Run(t, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings { RespectSheets = false });
        var d = r.Design!;
        double ry = d.Result.Reactions.Sum(x => x.Direction.Y * x.Value);
        double load = t.Loads.Values.Sum(v => v.Y);
        double self = DesignCheck.SelfWeightLoads(r.Model, Optimizer.Steel, d.ConnectionMass).Values.Sum(v => v.Y);
        Assert.Equal(-(load + self), ry, 6);
        Assert.True(d.LoadPointDeflectionMm > 0);
    }

    [Fact]
    public void Nesting_places_strips_on_the_sheet()
    {
        var pieces = Enumerable.Range(0, 12).Select(i => new CutPiece($"P{i}", $"M{i}", "x", "U", false, 60, 400, false)).ToList();
        var n = Nesting.Nest(pieces, new SheetSettings());
        Assert.True(n.Fits);
        Assert.Single(n.Sheets);
        Assert.Equal(12, n.Sheets[0].Pieces.Count);
        var te = Enumerable.Range(0, 40).Select(i => new CutPiece($"P{i}", $"M{i}", "x", "U", false, 60, 400, false)).ToList();
        Assert.False(Nesting.Nest(te, new SheetSettings()).Fits);
    }

    [Fact]
    public void Member_labels_and_logical_node_names()
    {
        var t = Templates.Pratt(4, 1, 4, 1);
        var lab = Naming.MemberLabels(t);
        Assert.Equal(t.Members.Count, lab.Count);
        Assert.Equal(4, lab.Values.Count(v => v.StartsWith("TC")));
        Assert.Equal(4, lab.Values.Count(v => v.StartsWith("BC")));
        Assert.Equal(4, lab.Values.Count(v => v.StartsWith("D")));
        var map = Naming.LogicalNodeNames(t);
        t.RenameNodes(map);
        Assert.Contains("S1", t.NodeNames);
        Assert.Contains("T1", t.NodeNames);
        Assert.Equal(2, t.SupportsByNode.Count);
        TrussSolver.SolveAuto(t);
    }

    [Theory]
    [InlineData("Warren")]
    [InlineData("Modified Warren")]
    [InlineData("Pratt")]
    [InlineData("Howe")]
    [InlineData("K-truss")]
    [InlineData("Fink")]
    [InlineData("Arch (parabolic)")]
    public void Generated_trusses_are_stable(string type)
    {
        foreach (int v in new[] { 3, 4, 5, 6 })
        {
            var t = Generators.Make(type, 6, 1, v, 1);
            var r = TrussSolver.SolveAuto(t);
            Assert.True(r.Forces.Count == t.Members.Count, $"{type} {v}");
        }
    }

    [Fact]
    public void Auto_members_make_a_node_cloud_stable()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 1, 0); t.AddNode("C", 2, 0);
        t.AddNode("D", 0.5, 0.8); t.AddNode("E", 1.5, 0.8);
        t.AddSupport("A", "scharnier"); t.AddSupport("C", "rol-horizontaal");
        t.AddLoad("D", 0, -1);
        var o = AutoMembers.Apply(t, minimal: true);
        Assert.True(o.Stable);
        Assert.Equal(0, t.GetDeterminacy().Degree);
        TrussSolver.SolveEquilibrium(t);
    }
}

public class GeneratorTests
{
    [Fact]
    public void Mammoet_cannot_be_bolted_with_one_node_bolt_and_the_optimizer_says_why()
    {
        // the members at the foot carry more than one M5 bolt can take in bearing in 1 to 2 mm sheet
        var e = Requirements.Default("Mammoet");
        var t = DesignGenerator.Layouts(e, 1)[0].Model;
        t.Eisen = e.Clone();
        var r = Optimizer.Run(t, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings());
        Assert.False(r.Valid);
        Assert.NotEmpty(r.NoSolution);
        Assert.Contains(r.Warnings, w => w.Contains("node bolt") && w.Contains("gusset plates"));
    }

    [Fact]
    public void Mammoet_with_gusset_plates_passes_every_check_after_the_stability_step()
    {
        // the optimizer checks the gusset plate at each member end (as DesignCheck does), and the stability step only takes
        // stiffer profiles that still pass the strength checks
        var e = Requirements.Default("Mammoet");
        var a = new AnalysisSettings();
        a.Connections.GussetPlates = true;
        var t = DesignGenerator.Layouts(e, 1, a.Connections)[0].Model;
        t.Eisen = e.Clone();
        var o = new OptimizerSettings();
        var r = Optimizer.Run(t, Optimizer.Steel, a, o);
        Assert.True(r.Valid, string.Join("; ", r.Warnings));
        Assert.All(r.Design!.Members, m => Assert.True(m.UtilGusset <= 1.0 + 1e-9, $"{m.Label} gusset {m.UtilGusset:0.00}"));
        var (s, st, _) = Optimizer.Stabilize(r, Optimizer.Steel, a, o, VakwerkFBD.Core.Solver.JointType.SemiRigid);
        Assert.True(s.Valid);
        var cr = CheckReport.Run(s.Model, Optimizer.Steel, a);
        Assert.True(cr.Ok, $"{cr.Governing?.Item} {cr.Governing?.Check} {cr.Governing?.Util:0.00}");
    }

    [Theory]
    [InlineData("KUBO")]
    [InlineData("Octatube")]
    public void Generator_finds_valid_designs_with_booklet_sheet_thicknesses(string project)
    {
        var e = Requirements.Default(project);
        var layouts = DesignGenerator.Layouts(e, 1);
        Assert.True(layouts.Count >= 20, $"{project}: only {layouts.Count} layouts");
        Assert.Contains(layouts, l => l.Pattern == "Howe");
        int meldingen = 0;
        var res = DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings(), 1, default,
                                      new SyncProgress<GeneratorProgress>(_ => meldingen++));
        Assert.Equal(layouts.Count, meldingen);
        Assert.NotEmpty(res);
        var best = res[0];
        Assert.True(best.Valid);
        Assert.True(best.Design!.FailureLoadKg >= e.Massa * 1.5 * 0.99);
        // booklet: steel sheet 1 or 1.5 mm, aluminium 1, 1.5 or 2 mm
        foreach (var m in best.Design.Members)
            Assert.Contains(m.Profile!.T, m.Material!.IsAlu ? new[] { 1.0, 1.5, 2.0 } : new[] { 1.0, 1.5 });
        for (int i = 1; i < res.Count; i++) Assert.True(res[i].Mass >= res[i - 1].Mass);
        // no design that buckles as a whole below the design load; small 2D models are all checked
        Assert.All(res, d => Assert.True(d.AlphaCrGlobal is null or > 1.0));
    }

    [Theory]
    [InlineData("KUBO")]
    [InlineData("Octatube")]
    [InlineData("Mammoet")]
    public void Generator_makes_valid_3D_designs_within_the_project_rules(string project)
    {
        var e = Requirements.Default(project);
        var layouts = DesignGenerator.Layouts(e, 1, threeD: true);
        Assert.NotEmpty(layouts);
        Assert.All(layouts, l => Assert.Equal(3, l.Model.Dim));
        var res = DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), TestSheets.For(project), 1, default, null, threeD: true);
        Assert.NotEmpty(res);
        var best = res[0];
        var t = best.Model;
        Assert.True(best.Valid);
        Assert.True(DesignGenerator.Fits3D(t));
        Assert.True(e.GeometryOk(t));
        // the test load is shared by the two planes: total stays 70 kg
        Assert.Equal(e.Massa * 9.81 / 1000, t.Loads.Values.Sum(v => -v.Z), 6);
        // two planes and lateral members between them
        Assert.Equal(2, t.Nodes.Select(kv => Math.Round(kv.Value.Y, 6)).Distinct().Count());
        Assert.Contains(t.Members, m => Math.Abs(t.P(m.A).Y - t.P(m.B).Y) > 1e-6);
        Assert.All(t.SupportsByNode.Values, s => Assert.Equal("kogel", s));
        Assert.True(best.Design!.FailureLoadKg >= e.Massa * 1.5 * 0.99);
        Assert.All(res, d => Assert.True(d.AlphaCrGlobal is null or > 1.0));
    }

    sealed class SyncProgress<T>(Action<T> a) : IProgress<T> { public void Report(T v) { lock (this) a(v); } }
}

public class TorsionTests
{
    [Fact]
    public void Off_centre_load_twists_the_structure_and_needs_stronger_members()
    {
        var e = Requirements.Default("KUBO");
        var t3 = DesignGenerator.Layouts(e, 1, threeD: true)[0].Model;
        Assert.True(Torsion.Possible(t3));
        var tw = Torsion.Apply(t3, 60);
        // total load unchanged, moment F x e
        Assert.Equal(t3.Loads.Values.Sum(v => v.Z), tw.Loads.Values.Sum(v => v.Z), 9);
        Assert.Equal(70 * 9.81 * 0.060, Torsion.Moment(tw, 60), 6);
        // back to centred
        var terug = Torsion.Apply(tw, 0);
        foreach (var kv in t3.Loads) Assert.Equal(kv.Value.Z, terug.Loads[kv.Key].Z, 9);
        // the same profiles work harder when the load is off-centre
        var a = new AnalysisSettings();
        var opt = Optimizer.Run(t3, Optimizer.Steel, a, new OptimizerSettings { RespectSheets = false });
        var gedraaid = Torsion.Apply(opt.Model, 60);
        var d0 = DesignCheck.Run(opt.Model, Optimizer.Steel, a);
        var d1 = DesignCheck.Run(gedraaid, Optimizer.Steel, a);
        Assert.True(d1.MaxUtil > d0.MaxUtil, $"util {d0.MaxUtil} -> {d1.MaxUtil}");
        Assert.True(d1.FailureLoadKg < d0.FailureLoadKg);
    }

    [Fact]
    public void Generator_designs_for_the_torsion_load()
    {
        var e = Requirements.Default("Mammoet");
        var res = DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings(), 1, default, null, threeD: true, torsionMm: 50);
        Assert.NotEmpty(res);
        var best = res[0];
        Assert.True(best.Valid);
        var loads = best.Model.Loads.Values.Select(v => -v.Z).OrderBy(v => v).ToList();
        Assert.True(loads[^1] > loads[0] * 1.5, "the load is shared unequally");
    }
}

public class SheetTests
{
    [Fact]
    public void Booklet_presets_set_the_sheet_sizes()
    {
        var s = new SheetSettings();
        SheetPresets.Apply(s, SheetPresets.BookletMin);
        Assert.Equal((990.0, 490.0, 1), s.For(true));
        SheetPresets.Apply(s, SheetPresets.ThirdAlu);
        Assert.Equal((1000.0, 500.0, 2), s.For(true));
        Assert.Equal(1, s.For(false).N);
        Assert.Equal(1.3525, SheetPresets.SheetMass(s, true, 1.0), 4);
    }

    [Theory]
    [InlineData("KUBO")]
    [InlineData("Mammoet")]
    public void Generated_3D_designs_fit_on_the_booklet_sheets_with_direct_bolted_joints(string project)
    {
        var e = Requirements.Default(project);
        var o = TestSheets.For(project);
        var a = new AnalysisSettings();
        var res = DesignGenerator.Run(e, Optimizer.Steel, a, o, 1, default, null, threeD: true);
        Assert.NotEmpty(res);
        var best = res[0];
        Assert.True(best.Result.SheetsRequired);
        var labels = Naming.MemberLabels(best.Model);
        var pieces = Nesting.Pieces(best.Model, Optimizer.Steel, labels, o.Sheets, a.Connections);
        Assert.DoesNotContain(pieces, p => p.Shape is "plate" or "tab");          // members bolted directly onto each other
        var n = Nesting.Nest(pieces, o.Sheets);
        Assert.True(n.Fits, $"{project}: steel {n.SheetsNeeded(false)}, alu {n.SheetsNeeded(true)} sheets");
    }
}

public class SpliceTests
{
    [Fact]
    public void A_1200_mm_U_profile_is_made_of_50_cm_strips_with_splice_plates()
    {
        var u = Profielen.Maak("U", 20, 15, 1.5, Optimizer.Steel);
        var s = new SheetSettings();
        var c = new ConnectionSettings();
        var sp = Splice.Plan(u, 1200, s, c);
        Assert.NotNull(sp);
        Assert.Equal(500, s.MaxStrip);                                  // booklet: strips at most 50 cm
        Assert.Equal(3, sp!.Parts);
        Assert.Equal(new[] { 500.0, 500.0, 200.0 }, sp.PartLengths);
        Assert.Equal(new[] { 500.0, 1000.0 }, sp.Positions);
        Assert.Null(Splice.Plan(u, 480, s, c));
        var (cap, mode) = Splice.Capacity(sp, u, Optimizer.Steel, c);
        Assert.True(cap > 0, mode);
        Assert.True(Splice.Mass(sp, u, Optimizer.Steel, c) > 0);
    }

    [Fact]
    public void Long_members_are_spliced_in_the_design_check_and_on_the_cutting_plan()
    {
        var e = Requirements.Default("Octatube");             // Octatube allows spliced members (KUBO: one strip per member)
        var a = new AnalysisSettings();
        var o = new OptimizerSettings();
        var r = Optimizer.Run(DesignGenerator.Layouts(e, 1)[0].Model, Optimizer.Steel, a, o);
        var d = r.Design!;
        var lang = d.Members.Where(m => m.L * 1000 > o.Sheets.MaxStrip).ToList();
        Assert.NotEmpty(lang);                                   // Octatube legs are about 700 mm
        Assert.All(lang, m => Assert.NotNull(m.Splice));
        Assert.All(d.Members.Where(m => m.L * 1000 <= o.Sheets.MaxStrip), m => Assert.Null(m.Splice));
        var lab = Naming.MemberLabels(r.Model);
        var pieces = Nesting.Pieces(r.Model, Optimizer.Steel, lab, o.Sheets, a.Connections);
        Assert.All(pieces, p => Assert.True(p.Length <= o.Sheets.MaxStrip + 1e-6, $"{p.Id} {p.Length}"));
        Assert.Contains(pieces, p => p.Shape == "splice");
        // parts of a member add up to its length
        var leg = lang[0];
        Assert.Equal(leg.L * 1000, pieces.Where(p => p.Member == leg.Label && p.Shape != "splice" && !p.Id.Contains('b')).Sum(p => p.Length), 3);
    }
}

public class ManufactureTests
{
    [Fact]
    public void Bolt_face_and_member_length_rules()
    {
        var c = M4.C();                        // M4 8.8, 2 bolts per end
        Assert.Equal(10.8, Manufacture.MinBoltFace(c), 6);       // 2 x 1.2 d0, d0 = 4.5
        Assert.False(Manufacture.FaceOk(Profielen.Maak("hoek", 10, 10, 1, Optimizer.Steel), c));
        Assert.True(Manufacture.FaceOk(Profielen.Maak("hoek", 15, 15, 1, Optimizer.Steel), c));
        Assert.False(Manufacture.FaceOk(Profielen.Maak("U", 10, 10, 1, Optimizer.Steel), c));
        Assert.True(Manufacture.MinLength(c, 3, 3) > 80);
    }

    [Theory]
    [InlineData("KUBO")]
    [InlineData("Octatube")]
    [InlineData("Mammoet")]
    public void Generated_3D_designs_can_be_built(string project)
    {
        var e = Requirements.Default(project);
        var a = M4.A();
        var o = TestSheets.For(project);
        var res = DesignGenerator.Run(e, Optimizer.Steel, a, o, 1, default, null, threeD: true);
        Assert.NotEmpty(res);
        var best = res[0];
        var t = best.Model;
        Assert.All(best.Design!.Members, m => Assert.True(m.Buildable, $"{m.Label}: {m.Problem}"));
        Assert.All(best.Design.Members, m => Assert.True(Manufacture.BoltFace(m.Profile!) >= Manufacture.MinBoltFace(a.Connections) - 1e-9));
        Assert.Empty(Manufacture.TooShort(t, a.Connections));
        Assert.True(t.Profiles.Values.Distinct().Count() <= o.MaxProfileTypes, string.Join(", ", t.Profiles.Values.Distinct()));
        var pieces = Nesting.Pieces(t, Optimizer.Steel, Naming.MemberLabels(t), o.Sheets, a.Connections);
        Assert.DoesNotContain(pieces, p => p.Shape is "plate" or "tab");
    }
}

/// <summary>Sheets used by the 3D tests: KUBO in 3D needs the third sheet the booklet mentions (two planes with buildable bolted
/// profiles take about 83 % of two sheets, which does not pack); the other projects fit on one steel + one aluminium sheet.</summary>
/// <summary>The bolt setup these design tests were tuned on: M4 8.8, at most 2 bolts per end. The default is now M5 10.9
/// (the project bolt); these tests check the methods, so they keep the old bolt. M5Defaults checks the new default.</summary>
static class M4
{
    public static ConnectionSettings C() => new() { BoltDiameter = 4, BoltFub = 800, BoltsPerEnd = 2 };
    public static AnalysisSettings A(double? safetyFactor = null)
    {
        var a = new AnalysisSettings { Connections = C() };
        if (safetyFactor is double sf) a.SafetyFactor = sf;
        return a;
    }
}

static class TestSheets
{
    public static OptimizerSettings For(string project)
    {
        var o = new OptimizerSettings();
        if (project == "KUBO") SheetPresets.Apply(o.Sheets, SheetPresets.ThirdAlu);
        return o;
    }
}

public class KuboSheetTests
{
    [Fact]
    public void Realistic_KUBO_in_3D_fits_on_the_two_booklet_sheets_and_is_lighter_with_a_third()
    {
        // towers in two planes, 50 cm strips, both metals; with 1 bolt per end and 12 x 12 angles it fits on 1 steel + 1 aluminium sheet
        var e = Requirements.Default("KUBO");
        var twee = DesignGenerator.Run(e, Optimizer.Steel, M4.A(), new OptimizerSettings(), 1, default, null, threeD: true);
        var drie = DesignGenerator.Run(e, Optimizer.Steel, M4.A(), TestSheets.For("KUBO"), 1, default, null, threeD: true);
        Assert.NotEmpty(twee);
        Assert.NotEmpty(drie);
        Assert.All(twee, d => Assert.True(d.Result.FitsSheets));
        Assert.True(drie[0].Mass <= twee[0].Mass + 1e-9);
        Assert.NotEmpty(DesignGenerator.Run(e, Optimizer.Steel, M4.A(), new OptimizerSettings(), 1, default, null, threeD: false));
    }
}

public class TowerTests
{
    [Fact]
    public void KUBO_generator_also_builds_braced_tower_legs()
    {
        var e = Requirements.Default("KUBO");
        var a = new AnalysisSettings();
        var lay = DesignGenerator.Layouts(e, 1, a.Connections);
        var torens = lay.Where(l => l.Description.Contains("tower legs")).ToList();
        Assert.NotEmpty(torens);
        foreach (var l in torens)
        {
            var t = l.Model;
            Assert.True(e.GeometryOk(t));
            Assert.Empty(Manufacture.TooShort(t, a.Connections));
            Assert.DoesNotContain("V3", t.NodeNames);                     // no slanting leg to the pallet corner
            Assert.All(t.SupportsByNode.Keys, n => Assert.Contains(e.Grondplaten, g => g.X0 - 1e-6 <= t.P(n).X && t.P(n).X <= g.X1 + 1e-6));
        }
        var res = DesignGenerator.Run(e, Optimizer.Steel, a, new OptimizerSettings(), 1, default, null);
        Assert.Contains(res, r => r.Description.Contains("tower legs"));
    }

    [Fact]
    public void Leg_choice_gives_only_towers_or_only_single_legs()
    {
        var e = Requirements.Default("KUBO");
        var a = new AnalysisSettings();
        var alle = DesignGenerator.Layouts(e, 1, a.Connections);
        var torens = DesignGenerator.Layouts(e, 1, a.Connections, DesignGenerator.LegMode.Towers);
        var poten = DesignGenerator.Layouts(e, 1, a.Connections, DesignGenerator.LegMode.SingleLegs);
        Assert.NotEmpty(torens);
        Assert.Empty(poten);                     // KUBO: every member one 50 cm strip, so single legs of about 1 m are not possible
        Assert.All(torens, l => Assert.Contains("tower legs", l.Description));
        Assert.All(alle, l => Assert.Contains("tower legs", l.Description));
        Assert.True(torens.Count > alle.Count(l => l.Description.Contains("tower legs")));   // towers only searches more tower variants
        var res = DesignGenerator.Run(e, Optimizer.Steel, a, new OptimizerSettings(), 1, default, null, legs: DesignGenerator.LegMode.Towers);
        Assert.NotEmpty(res);
        Assert.All(res, r => Assert.Contains("tower legs", r.Description));
    }

    [Fact]
    public void KUBO_towers_in_3D_carry_the_load_with_the_third_sheet()
    {
        // a 3D tower is a box with 4 posts: about 1.1 m² of strips, more than the two booklet sheets (1.0 m²) together
        var e = Requirements.Default("KUBO");
        var res = DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), TestSheets.For("KUBO"), 1, default, null, threeD: true,
                                      legs: DesignGenerator.LegMode.Towers);
        Assert.NotEmpty(res);
        Assert.All(res, r => Assert.Contains("tower legs", r.Description));
    }
}

public class KuboBoltTests
{
    [Fact]
    public void KUBO_stands_only_on_the_outer_bolts_with_the_free_space_anywhere_between_them()
    {
        var e = Requirements.Default("KUBO");
        Assert.True(e.OnBolts);
        var a = new AnalysisSettings();
        var lay = DesignGenerator.Layouts(e, 1, a.Connections);
        Assert.NotEmpty(lay);
        var wanden = new HashSet<string>();
        foreach (var l in lay)
        {
            var t = l.Model;
            Assert.True(e.GeometryOk(t), l.Description);
            Assert.Empty(Manufacture.TooShort(t, a.Connections));
            Assert.Equal(2, t.SupportsByNode.Count);                                    // one bolt per side
            Assert.Contains(t.SupportsByNode.Keys, n => Math.Abs(t.P(n).X - 0.0525) < 1e-9);
            Assert.Contains(t.SupportsByNode.Keys, n => Math.Abs(t.P(n).X - 1.1475) < 1e-9);
            Assert.True(t.GetDeterminacy().Degree >= 0);
            var vr = t.Eisen!.VrijeRuimtes[0];                                         // where this design leaves the free space
            Assert.Equal(0.90, vr.X1 - vr.X0, 6);
            Assert.True(vr.X0 >= 0.0525 - 1e-9 && vr.X1 <= 1.1475 + 1e-9);
            wanden.Add((vr.X0 * 1000).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
        }
        string gezien = string.Join(", ", wanden) + $" ({lay.Count} layouts)";
        Assert.True(wanden.Contains("52.5"), gezien);       // free space against the left bolt: walls 52.5 + 247.5
        Assert.True(wanden.Contains("150"), gezien);        // in the middle: 150 + 150
        Assert.True(wanden.Contains("247.5"), gezien);      // against the right bolt
        Assert.Empty(DesignGenerator.Layouts(e, 1, a.Connections, DesignGenerator.LegMode.SingleLegs));

        var res = DesignGenerator.Run(e, Optimizer.Steel, a, new OptimizerSettings(), 1, default, null);
        Assert.NotEmpty(res);
        Assert.Contains(res, r => r.Valid);
        var best = res[0];
        Assert.True(best.Design!.StrengthOk);
        Assert.True(best.Design.FailureLoadKg >= 70 * a.SafetyFactor * 0.99, $"failure load {best.Design.FailureLoadKg}");
    }

    [Fact]
    public void The_tube_rests_on_its_own_holder_members_and_is_boxed_in_by_the_truss()
    {
        var e = Requirements.Default("KUBO");
        var c = e.Cirkels[0];
        foreach (var l in DesignGenerator.Layouts(e, 1).Take(30))
        {
            var t = l.Model;
            var z = DesignGenerator.SaddleNode;
            Assert.True(t.HasNode(z), l.Description);
            Assert.Equal(new[] { z }, t.Loads.Keys);                                       // all 70 kg on the saddle
            Assert.Equal(70 * 9.81 / 1000, -t.Loads[z].Y, 6);
            var p = t.P(z);
            Assert.Equal(c.X, p.X, 6);
            Assert.True(c.Y - c.D / 2 - p.Y is > 0 and < 0.01);                           // just under the tube
            var houders = t.Members.Where(m => m.Has(z)).ToList();
            Assert.Equal(2, houders.Count);                                                // two struts of its own
            var rol = Naming.Roles(t);
            Assert.All(houders, m => Assert.Equal("H", rol[m]));
            Assert.Equal(2, rol.Values.Count(r => r == "H"));
            // boxed in: a node beside the tube on each side and a member over it
            Assert.Contains(t.NodeNames, n => t.P(n).X < c.X - c.D / 2 && t.P(n).X > c.X - c.D / 2 - 0.03 && t.P(n).Y > c.Y);
            Assert.Contains(t.NodeNames, n => t.P(n).X > c.X + c.D / 2 && t.P(n).X < c.X + c.D / 2 + 0.03 && t.P(n).Y > c.Y);
            Assert.NotNull(TrussSolver.SolveAuto(t).Displacements);
        }
        var r3 = Naming.Roles(DesignGenerator.Layouts(e, 1, true).First().Model);
        Assert.Equal(4, r3.Values.Count(r => r == "H"));                                    // both truss planes in 3D
    }

    [Fact]
    public void A_support_beside_the_bolt_or_a_member_through_every_position_of_the_free_space_fails_the_check()
    {
        var e = Requirements.Default("KUBO");
        var t = Templates.Project(e);
        Assert.True(e.GeometryOk(t));
        var s = t.SupportsByNode.Keys.First();
        t.MoveNode(s, t.P(s) + new Vec3(0.03, 0, 0));                                  // 30 mm beside the bolt
        Assert.False(e.Check(t).Single(c => c.Name == "Opleggingen op de grondplaten").Ok);

        var u = Templates.Project(e);
        u.AddNode("X1", 0.30, 0.0); u.AddNode("X2", 0.30, 0.70); u.AddMember("X1", "X2");   // a post 250 mm from the left edge
        u.AddNode("X3", 0.90, 0.0); u.AddNode("X4", 0.90, 0.70); u.AddMember("X3", "X4");   // and one 300 mm from the right edge
        var c = e.Check(u).Single(x => x.Name == "Vrije ruimte");
        Assert.False(c.Ok, c.Text);                                                     // no 900 mm gap left between the bolts
        var v = Templates.Project(e);
        v.AddNode("X1", 1.06, 0.0); v.AddNode("X2", 1.06, 0.70); v.AddMember("X1", "X2");   // only a post near the right bolt
        Assert.Contains(e.PlacedFreeSpaces(v), r => r.X1 <= 1.06 + 1e-9);               // the free space slides to the left
    }

    [Fact]
    public void Problems_name_the_free_nodes_of_a_mechanism_and_the_members_through_the_free_space()
    {
        // a triangle on two supports is stable; a node hanging on one member is free, a square without a diagonal folds
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 1, 0); t.AddNode("C", 0.5, 0.5);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        Assert.Empty(Problems.MechanismNodes(t));
        t.AddNode("D", 0.5, 1.0); t.AddMember("C", "D");
        Assert.Equal(new[] { "D" }, Problems.MechanismNodes(t));
        var p = Problems.Find(t).Single();
        Assert.Contains("D", p.Nodes);

        var q = new Truss(2);
        q.AddNode("A", 0, 0); q.AddNode("B", 1, 0); q.AddNode("C", 1, 1); q.AddNode("D", 0, 1);
        foreach (var (a, b) in new[] { ("A", "B"), ("B", "C"), ("C", "D"), ("D", "A") }) q.AddMember(a, b);
        q.AddSupport("A", "scharnier"); q.AddSupport("B", "scharnier");
        Assert.Equal(new[] { "C", "D" }, Problems.MechanismNodes(q));
        q.AddMember("A", "C");
        Assert.Empty(Problems.MechanismNodes(q));

        var e = Requirements.Default("KUBO");
        var u = Templates.Project(e);
        u.AddNode("X1", 0.60, 0.0); u.AddNode("X2", 0.60, 0.70); u.AddMember("X1", "X2");   // a post through the middle of the free space
        var it = e.Offenders(u);
        Assert.True(it.ContainsKey("Vrije ruimte"));
        Assert.Contains(new Member("X1", "X2"), it["Vrije ruimte"].Members);
        Assert.False(e.Offenders(Templates.Project(e)).ContainsKey("Vrije ruimte"));
    }

    [Fact]
    public void The_free_space_is_centred_between_the_walls_with_the_same_clearance_left_and_right()
    {
        var e = Requirements.Default("KUBO");
        foreach (var (links, rechts) in new[] { (0.10, 1.04), (0.097, 0.997), (0.06, 1.10) })
        {
            var t = new Truss(2);
            t.AddNode("A", links, 0); t.AddNode("B", links, 0.75); t.AddNode("C", rechts, 0); t.AddNode("D", rechts, 0.75);
            t.AddMember("A", "B"); t.AddMember("C", "D"); t.AddMember("B", "D");         // two walls and a beam over the free space
            var p = e.PlacedFreeSpaces(t)[0];
            double gl = p.X0 - links, gr = rechts - p.X1;
            Assert.True(Math.Abs(gl - gr) <= 0.001, $"walls {links}-{rechts}: gap left {gl * 1000:0.0} mm, right {gr * 1000:0.0} mm"); // same gap on both sides
            Assert.Equal(0.90, p.X1 - p.X0, 6);
        }
    }
}

public class RankTests
{
    [Fact]
    public void Ranking_by_booklet_score_puts_the_highest_load_per_own_weight_first()
    {
        var e = Requirements.Default("KUBO");
        var res = DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings(), 1, default, null, rankByEfficiency: true);
        Assert.NotEmpty(res);
        Assert.All(res, r => Assert.True(r.Efficiency <= res[0].Efficiency + 1e-9));
    }
}

public class RobustnessTests
{
    [Fact]
    public void Monte_Carlo_gives_a_repeatable_spread_and_weak_spots()
    {
        var e = Requirements.Default("KUBO");
        var a = new AnalysisSettings { JointEccentricityMm = 0 };      // nominal without the joint allowance: copies without scatter equal it
        var o = new OptimizerSettings();
        var best = DesignGenerator.Run(e, Optimizer.Steel, a, o, 1, default, null)[0];
        var r = new RobustSettings { Samples = 200 };
        var r1 = Robustness.Run(best.Model, Optimizer.Steel, a, o.Sheets, r);
        var r2 = Robustness.Run(best.Model, Optimizer.Steel, a, o.Sheets, r);
        Assert.Equal(200, r1.FailureKg.Count);
        Assert.Equal(r1.P5, r2.P5, 9);                                  // same seed: same result
        Assert.True(r1.P5 < r1.P50 && r1.P50 < r1.P95);
        Assert.True(r1.P5 < r1.NominalKg);                              // imperfections cost strength
        Assert.True(r1.P5 > 0.5 * r1.NominalKg);
        Assert.NotEmpty(r1.WeakSpots);
        Assert.Equal(1.0, r1.WeakSpots.Values.Sum(), 6);
        // without any scatter the copies equal the nominal design
        var exact = new RobustSettings { Samples = 20, StrengthMean = 1, StrengthCov = 0, StiffnessCov = 0, ThicknessTolerance = 0, Crookedness = 1,
                                         JointEccentricity = 0, JointQuality = 1, NodeTolerance = 0 };
        var r3 = Robustness.Run(best.Model, Optimizer.Steel, a, o.Sheets, exact);
        Assert.All(r3.FailureKg, kg => Assert.Equal(r3.NominalKg, kg, 3));
    }

    [Fact]
    public void Robust_ranking_orders_by_the_lower_bound_per_own_weight()
    {
        var e = Requirements.Default("KUBO");
        var a = new AnalysisSettings();
        var o = new OptimizerSettings();
        var res = DesignGenerator.Run(e, Optimizer.Steel, a, o, 1, default, null, rankByEfficiency: true);
        var rank = DesignGenerator.RankRobust(res, Optimizer.Steel, a, o.Sheets, new RobustSettings(), top: 6, samples: 60);
        Assert.Equal(Math.Min(6, res.Count), rank.Count);
        for (int i = 1; i < rank.Count; i++) Assert.True(rank[i].robust.RobustScore <= rank[i - 1].robust.RobustScore + 1e-9);
    }
}

public class NestingQualityTests
{
    [Fact]
    public void MaxRects_packs_mixed_strips_at_least_as_tight_as_rows()
    {
        var rnd = new Random(3);
        var stukken = Enumerable.Range(0, 60).Select(i => new CutPiece($"P{i}", $"M{i}", "x", "hoek", true, 20 + 10 * rnd.Next(5), 100 + rnd.Next(800), false)).ToList();
        var s = new SheetSettings { AluSheets = 10 };
        var n = Nesting.Nest(stukken, s);
        Assert.True(n.Fits);
        Assert.Equal(stukken.Count, n.Sheets.Sum(x => x.Pieces.Count));
        // no two pieces overlap and all stay on the sheet
        foreach (var sh in n.Sheets)
        {
            foreach (var p in sh.Pieces)
                Assert.True(p.X >= -1e-9 && p.Y >= -1e-9 && p.X + p.SizeX <= sh.Length + 1e-6 && p.Y + p.SizeY <= sh.Width + 1e-6, p.Piece.Id);
            for (int i = 0; i < sh.Pieces.Count; i++)
                for (int j = i + 1; j < sh.Pieces.Count; j++)
                {
                    var a = sh.Pieces[i]; var b = sh.Pieces[j];
                    bool overlap = a.X < b.X + b.SizeX - 1e-6 && b.X < a.X + a.SizeX - 1e-6 && a.Y < b.Y + b.SizeY - 1e-6 && b.Y < a.Y + a.SizeY - 1e-6;
                    Assert.False(overlap, $"{a.Piece.Id} / {b.Piece.Id}");
                }
        }
    }
}
public class KuboRulesTests
{
    [Fact]
    public void KUBO_designs_use_both_steel_and_aluminium()
    {
        var e = Requirements.Default("KUBO");
        Assert.True(e.BothMetals);
        foreach (bool drie in new[] { false, true })
        {
            var res = DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), TestSheets.For("KUBO"), 1, default, null, threeD: drie);
            Assert.NotEmpty(res);
            Assert.All(res, r => Assert.True(r.Result.UsesSteel && r.Result.UsesAluminium, r.Description));
            // each metal at least 30 % of the member length (default), within the 2 % tolerance
            Assert.All(res, r => Assert.InRange(r.Result.SteelShare, 0.28, 0.72));
        }
    }

    [Fact]
    public void Members_given_the_other_metal_are_listed_once_not_as_a_line_per_member()
    {
        var e = Requirements.Default("KUBO");
        var t = Templates.Project(e);
        var o = TestSheets.For("KUBO");
        o.RequireBothMetals = true;
        var r = Optimizer.Run(t, Optimizer.Steel, new AnalysisSettings { SafetyFactor = 1.5 }, o);
        Assert.True(r.UsesSteel && r.UsesAluminium);
        Assert.NotEmpty(r.Moves);
        Assert.All(r.Moves, m => Assert.False(string.IsNullOrEmpty(m.Label)));
        // one summary line per kind of move, naming every member
        foreach (var g in r.Moves.GroupBy(x => (x.ToAlu, x.ForSheets)))
        {
            var regels = r.Log.Where(l => l.StartsWith($"{g.Count()} member(s) moved to {(g.Key.ToAlu ? "aluminium" : "steel")}")).ToList();
            Assert.Single(regels);
            Assert.All(g, m => Assert.Contains(m.Label, regels[0]));
        }
        Assert.DoesNotContain(r.Log, l => l.EndsWith("to fit the sheets.") && !l.Contains("member(s)"));
        Assert.DoesNotContain(r.Log, l => l.Contains(" made of "));
    }

    [Fact]
    public void KUBO_with_one_metal_only_is_not_valid()
    {
        var e = Requirements.Default("KUBO");
        var o = new OptimizerSettings { UseSteel = false };
        var res = DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), o, 1, default, null);
        Assert.Empty(res);
    }

    [Fact]
    public void Joints_are_bolted_directly_without_gusset_plates_by_default()
    {
        var a = new AnalysisSettings();
        Assert.False(a.Connections.GussetPlates);
        var e = Requirements.Default("KUBO");
        var lay = DesignGenerator.Layouts(e, 1, true, a.Connections)[0];
        var r = Optimizer.Run(lay.Model, Optimizer.Steel, a, TestSheets.For("KUBO"));
        var labels = Naming.MemberLabels(r.Model);
        var stukken = Nesting.Pieces(r.Model, Optimizer.Steel, labels, new SheetSettings(), a.Connections);
        Assert.DoesNotContain(stukken, p => p.Shape is "plate" or "tab");
        // mass of the joints = bolts only
        double bouten = 2.0 * r.Model.Members.Count * a.Connections.BoltsPerEnd * Connections.BoltSetMass(a.Connections.BoltDiameter);
        Assert.Equal(bouten, Connections.Mass(r.Model, a.Connections, 2700), 9);
        // with gusset plates switched on they come back
        var c = a.Connections.Clone();
        c.GussetPlates = true;
        Assert.Contains(Nesting.Pieces(r.Model, Optimizer.Steel, labels, new SheetSettings(), c), p => p.Shape is "plate" or "tab");
        Assert.True(Connections.Mass(r.Model, c, 2700) > bouten);
    }
}
public class RealismTests
{
    [Fact]
    public void KUBO_layouts_have_symmetric_legs_a_deep_enough_truss_and_no_tiny_members()
    {
        var e = Requirements.Default("KUBO");
        var lay = DesignGenerator.Layouts(e, 3, new ConnectionSettings());
        Assert.NotEmpty(lay);
        foreach (var l in lay)
        {
            var t = l.Model;
            Assert.All(t.Members, m => Assert.True(t.Length(m) >= DesignGenerator.KuboMinMember - 1e-9, $"{l.Description}: {m}"));
            // supports mirror each other about the middle of the pallet
            var xs = t.SupportsByNode.Keys.Select(n => Math.Round(t.P(n).X, 4)).OrderBy(x => x).ToList();
            var gespiegeld = xs.Select(x => Math.Round(e.Pallet.Breedte - x, 4)).OrderBy(x => x).ToList();
            Assert.Equal(xs, gespiegeld);
            double diepte = t.NodeNames.Where(n => n.StartsWith("T")).Max(n => t.P(n).Y) - t.NodeNames.Where(n => n.StartsWith("B")).Min(n => t.P(n).Y);
            Assert.True(diepte >= DesignGenerator.KuboMinDepth - 1e-9, l.Description);
        }
    }

    [Fact]
    public void Generated_designs_use_strips_of_at_most_50_cm()
    {
        var e = Requirements.Default("KUBO");
        var o = TestSheets.For("KUBO");
        var res = DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), o, 1, default, null, threeD: true);
        Assert.NotEmpty(res);
        var t = res[0].Model;
        var pieces = Nesting.Pieces(t, Optimizer.Steel, Naming.MemberLabels(t), o.Sheets, new AnalysisSettings().Connections);
        Assert.All(pieces, p => Assert.True(p.Length <= 500 + 1e-6, $"{p.Id} {p.Length:0} mm"));
    }
}
public class MemberLengthTests
{
    [Fact]
    public void KUBO_members_are_one_strip_of_at_most_50_cm()
    {
        var e = Requirements.Default("KUBO");
        Assert.Equal(0.50, e.MaxStaaf, 9);
        var res = DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), TestSheets.For("KUBO"), 1, default, null, threeD: true);
        Assert.NotEmpty(res);
        Assert.All(res, r => Assert.All(r.Design!.Members, m =>
        {
            Assert.True(m.L <= 0.50 + 1e-9, $"{r.Description}: {m.Label} {m.L * 1000:0} mm");
            Assert.Null(m.Splice);
        }));
        // a hand-made KUBO design with a long member is flagged as not buildable
        var eb = DesignTests.KuboTubeBelow();                 // bottom chord over the tube: no saddle, the old tube-below layout
        var t = DesignGenerator.Kubo(eb, "Pratt", "flat", 0.91, 1.061, 0.12, 1, 4);
        t.Eisen = eb.Clone();
        var o = TestSheets.For("KUBO");
        var d = Optimizer.Run(t, Optimizer.Steel, new AnalysisSettings(), o).Design!;
        Assert.Contains(d.Members, m => m.L > 0.5 && m.Problem is string p && p.Contains("longer than one strip"));
    }
}
public class CornerBraceTests
{
    [Fact]
    public void Corner_braces_tie_the_tower_tops_to_the_roof_truss_and_stiffen_it_sideways()
    {
        var e = DesignTests.KuboTubeBelow();      // without a corner brace the open panel of the tube-inside truss is not allowed
        var z = DesignGenerator.Kubo(e, "Howe", "flat", 0.91, 1.061, 0.10, 1, 0, 3, false);
        var m = DesignGenerator.Kubo(e, "Howe", "flat", 0.91, 1.061, 0.10, 1, 0, 3, true);
        Assert.Equal(z.Members.Count + 2, m.Members.Count);
        Assert.Contains(m.Members, x => x.Has("LP3") && x.Has("T0"));
        Assert.All(m.Members, x => Assert.True(m.Length(x) <= e.MaxStaaf + 1e-9));
        double Sway(Truss t)
        {
            t.Eisen = e.Clone();
            var r = Optimizer.Run(t, Optimizer.Steel, M4.A(), new OptimizerSettings()).Model.Clone();
            r.Loads.Clear();
            r.AddLoad("T0", 0.010, 0);
            return DesignCheck.Solve(r, DesignCheck.EA(r, Optimizer.Steel)).Displacements!["T0"].X;
        }
        Assert.True(Sway(m) < 0.8 * Sway(z));
        Assert.Contains(DesignGenerator.Layouts(e, 1, M4.C()), l => l.Description.Contains("corner braces"));
    }
}
public class MaterialTests
{
    [Fact]
    public void Small_profiles_come_in_1_mm_steps_and_a_12_mm_angle_takes_an_M4_bolt()
    {
        var c = Optimizer.Candidates(new OptimizerSettings(), 1.0, 1.0);
        Assert.Contains(c, x => x.Profile.Vorm == "hoek" && Math.Abs(x.Profile.H - 12) < 1e-9);
        var hoek12 = c.First(x => x.Profile.Vorm == "hoek" && Math.Abs(x.Profile.H - 12) < 1e-9).Profile;
        Assert.True(Manufacture.FaceOk(hoek12, M4.C()));
        Assert.DoesNotContain(c, x => x.Profile.Vorm == "hoek" && Math.Abs(x.Profile.H - 11) < 1e-9 && Manufacture.FaceOk(x.Profile, M4.C()));
    }

    [Fact]
    public void The_optimizer_picks_1_or_2_bolts_per_end_whichever_is_lighter_and_remembers_it_in_the_model()
    {
        var e = Requirements.Default("KUBO");
        var t3 = DesignGenerator.Layouts(e, 1, true, M4.C())[0].Model;      // many lightly loaded members: 1 bolt wins
        var a = M4.A();
        var o = TestSheets.For("KUBO");
        var een = Optimizer.Run(t3, Optimizer.Steel, a, o);
        var o2 = o.Clone(); o2.SingleBoltIfPossible = false;
        var twee = Optimizer.Run(t3, Optimizer.Steel, a, o2);
        Assert.True(een.Valid);
        Assert.Equal(1, een.Model.BoltsPerEnd());
        Assert.True(een.Design!.TotalMass < twee.Design!.TotalMass);
        // a 2D design where one bolt needs bigger angles: the optimizer keeps 2 bolts
        var t = DesignGenerator.Layouts(e, 1, M4.C())[0].Model;
        var beste = Optimizer.Run(t, Optimizer.Steel, a, new OptimizerSettings());
        var alleen2 = Optimizer.Run(t, Optimizer.Steel, a, new OptimizerSettings { SingleBoltIfPossible = false });
        Assert.True(beste.Design!.TotalMass <= alleen2.Design!.TotalMass + 1e-9);
        // the design check of the saved model uses its own bolt count
        Assert.Equal(een.Design.ConnectionMass, DesignCheck.Run(een.Model, Optimizer.Steel, a).ConnectionMass, 9);
        // and it survives saving to a .vwp file
        var pad = Path.Combine(Path.GetTempPath(), $"spantwerk_bolts_{Guid.NewGuid():N}.vwp");
        try
        {
            VakwerkFBD.Core.IO.VwpFile.Save(pad, een.Model);
            Assert.Equal(1, VakwerkFBD.Core.IO.VwpFile.Load(pad).BoltsPerEnd());
        }
        finally { File.Delete(pad); }
    }

    [Fact]
    public void The_stiffness_solver_gives_the_same_answer_with_reused_buffers()
    {
        var e = Requirements.Default("KUBO");
        var groot = DesignGenerator.Layouts(e, 1, true, new ConnectionSettings())[0].Model;
        var klein = DesignGenerator.Layouts(e, 1)[0].Model;
        var r1 = VakwerkFBD.Core.Solver.TrussSolver.SolveStiffness(klein);
        VakwerkFBD.Core.Solver.TrussSolver.SolveStiffness(groot);              // a larger model in between, same thread
        var r2 = VakwerkFBD.Core.Solver.TrussSolver.SolveStiffness(klein);
        Assert.All(klein.Members, m => Assert.Equal(r1.Forces[m], r2.Forces[m], 12));
    }
}
public class OwnProjectTests
{
    static Requirements Project()
    {
        var e = Requirements.NewProject("Test project");
        e.Cirkels.Add(new CircleSpace { Naam = "pipe", X = 0.60, Y = 0.95, D = 0.10 });
        e.Krachten.Add(new PointLoad { Naam = "side", X = 0.35, Y = 0.75, Kg = 10, KgX = 5 });
        e.Massa = e.Krachten.Sum(k => k.Total);
        return e;
    }

    [Fact]
    public void Layouts_go_around_the_obstacles_carry_every_force_and_are_stable()
    {
        var e = Project();
        var lay = DesignGenerator.Layouts(e, 2);
        Assert.NotEmpty(lay);
        foreach (var l in lay)
        {
            var t = l.Model; var d = l.Description;
            Assert.True(e.GeometryOk(t), d + ": " + string.Join(" | ", e.Check(t).Where(c => !c.Ok && !c.IsWarning).Select(c => c.Text)));
            Assert.True(t.GetDeterminacy().Degree >= 0, d);
            VakwerkFBD.Core.Solver.TrussSolver.SolveStiffness(t);              // throws for a mechanism
            Assert.All(t.Members, m => Assert.True(t.Length(m) >= 0.10 - 1e-9, $"{d}: {m} {t.Length(m) * 1000:0} mm"));
            Assert.Equal(e.Krachten.Count, t.Loads.Count);
        }
    }

    [Fact]
    public void The_generator_builds_valid_designs_for_an_own_project_in_2D_and_3D()
    {
        var e = Project();
        foreach (bool drie in new[] { false, true })
        {
            var res = DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings(), 1, default, null, threeD: drie);
            Assert.NotEmpty(res);
            Assert.All(res, r => Assert.True(r.Valid));
            Assert.All(res, r => Assert.All(r.Model.Members, m => Assert.True(r.Model.Length(m) <= e.MaxStaaf + 1e-9)));
        }
    }

    [Fact]
    public void An_own_project_is_saved_with_its_forces()
    {
        var e = Project();
        var terug = System.Text.Json.JsonSerializer.Deserialize<Requirements>(System.Text.Json.JsonSerializer.Serialize(e))!;
        Assert.True(terug.Eigen);
        Assert.Equal(e.Krachten.Count, terug.Krachten.Count);
        Assert.Equal(5, terug.Krachten[1].KgX, 9);
        Assert.False(Requirements.Default("KUBO").Eigen);
        var t = Templates.Project(e);
        Assert.True(t.Members.Count > 0);
        Assert.True(e.GeometryOk(t));
    }
}
public class OwnProjectHardCaseTests
{
    static Requirements Met(string naam, params PointLoad[] extra)
    {
        var e = Requirements.NewProject(naam);
        e.Cirkels.Add(new CircleSpace { Naam = "pipe", X = 0.60, Y = 0.95, D = 0.10 });
        e.Krachten.AddRange(extra);
        e.Massa = e.Krachten.Sum(k => k.Total);
        return e;
    }

    [Theory]
    [InlineData(0.25, 0.75)]     // force 60 mm beside a 200 mm base plate: the inner tower post leans out to it
    [InlineData(0.35, 0.62)]     // forces at different heights: K-panel inside the truss
    [InlineData(0.25, 0.70)]     // both, under a pipe
    public void Hard_force_positions_still_give_buildable_designs(double x, double y)
    {
        var e = Met("hard", new PointLoad { Naam = "side", X = x, Y = y, Kg = 10, KgX = 5 });
        var res = DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings(), 2, default, null);
        Assert.NotEmpty(res);
        var t = res[0].Model;
        Assert.True(e.GeometryOk(t));
        Assert.All(e.Krachten, k => Assert.Contains(t.Loads.Keys, n => Math.Abs(t.P(n).X - k.X) < 0.005 && Math.Abs(t.P(n).Y - k.Y) < 0.005));
        Assert.All(t.SupportsByNode.Keys, n => Assert.Contains(e.Grondplaten, g => g.X0 - 1e-6 <= t.P(n).X && t.P(n).X <= g.X1 + 1e-6));
        // no two members cross
        var ms = t.Members.ToList();
        for (int i = 0; i < ms.Count; i++)
            for (int j = i + 1; j < ms.Count; j++)
                if (!ms[i].Has(ms[j].A) && !ms[i].Has(ms[j].B))
                    Assert.False(Kruist(t, ms[i], ms[j]), $"{ms[i]} crosses {ms[j]}");
    }

    static bool Kruist(Truss t, Member a, Member b)
    {
        static double O(Vec3 p, Vec3 q, Vec3 r) => (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);
        Vec3 p1 = t.P(a.A), p2 = t.P(a.B), p3 = t.P(b.A), p4 = t.P(b.B);
        double d1 = O(p3, p4, p1), d2 = O(p3, p4, p2), d3 = O(p1, p2, p3), d4 = O(p1, p2, p4);
        return ((d1 > 1e-12 && d2 < -1e-12) || (d1 < -1e-12 && d2 > 1e-12)) && ((d3 > 1e-12 && d4 < -1e-12) || (d3 < -1e-12 && d4 > 1e-12));
    }
}
public class OwnProjectSupportTests
{
    [Fact]
    public void Overlapping_and_wide_supports_give_normal_towers_next_to_the_obstacle()
    {
        // like a user project: support 1 from 0 to 200 mm, support 2 from 100 to 1200 mm (overlapping, and under the obstacle)
        var e = Requirements.NewProject("wide supports");
        e.Grondplaten.Clear();
        e.Grondplaten.Add(new BasePlate { Naam = "support 1", X0 = 0.0, X1 = 0.2 });
        e.Grondplaten.Add(new BasePlate { Naam = "support 2", X0 = 0.1, X1 = 1.2 });
        e.Krachten.Add(new PointLoad { Naam = "load 2", X = 0.80, Y = 0.75, Kg = 10, KgX = 5 });
        e.Massa = e.Krachten.Sum(k => k.Total);
        var lay = DesignGenerator.Layouts(e, 2);
        Assert.NotEmpty(lay);
        foreach (var l in lay)
        {
            var t = l.Model;
            var steunen = t.SupportsByNode.Keys.Select(n => t.P(n).X).OrderBy(x => x).ToList();
            // towers on both sides of the obstacle (300-900 mm), each at most 250 mm wide
            Assert.Contains(steunen, x => x < 0.3);
            Assert.Contains(steunen, x => x > 0.9);
            Assert.All(steunen, x => Assert.False(x > 0.3 && x < 0.9, $"support at {x * 1000:0} mm under the obstacle"));
            Assert.True(steunen.Where(x => x < 0.6).Max() - steunen.Where(x => x < 0.6).Min() <= 0.25 + 1e-9);
            Assert.True(steunen.Where(x => x > 0.6).Max() - steunen.Where(x => x > 0.6).Min() <= 0.25 + 1e-9);
        }
        Assert.NotEmpty(DesignGenerator.Run(e, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings(), 1, default, null));
    }
}
public class LoadCaseTests
{
    /// <summary>Two panels of 1 m, 1 m deep: bottom B0-B1-B2, top T0-T1-T2, verticals and diagonals, pinned at B0 and B2.</summary>
    static Truss Ligger()
    {
        var t = new Truss(2);
        for (int i = 0; i <= 2; i++) { t.AddNode($"B{i}", i, 0); t.AddNode($"T{i}", i, 1); }
        for (int i = 0; i < 2; i++) { t.AddMember($"B{i}", $"B{i + 1}"); t.AddMember($"T{i}", $"T{i + 1}"); t.AddMember($"B{i}", $"T{i + 1}"); }
        for (int i = 0; i <= 2; i++) t.AddMember($"B{i}", $"T{i}");
        t.AddSupport("B0", "scharnier");
        t.AddSupport("B2", "rol-horizontaal");
        return t;
    }

    [Fact]
    public void Snow_on_the_top_chord_and_crop_on_the_bottom_chord_are_lumped_to_the_nodes()
    {
        var t = Ligger();
        var sneeuw = LoadSet.NodalLoads(t, new LoadCase { Name = "S", Kind = LoadKind.Snow, Distribution = Distribution.TopVertical, Q = 2.0 });
        Assert.Equal(3, sneeuw.Count);
        Assert.Equal(-1.0, sneeuw["T0"].Y, 9);
        Assert.Equal(-2.0, sneeuw["T1"].Y, 9);
        Assert.Equal(-1.0, sneeuw["T2"].Y, 9);
        var gewas = LoadSet.NodalLoads(t, new LoadCase { Name = "C", Kind = LoadKind.Crop, Distribution = Distribution.BottomVertical, Q = 0.5 });
        Assert.Equal(new[] { "B0", "B1", "B2" }, gewas.Keys.OrderBy(k => k));
        Assert.Equal(-0.5, gewas["B1"].Y, 9);
    }

    [Fact]
    public void Wind_pressure_acts_at_right_angles_to_a_roof_slope()
    {
        // gable A(0,0) - C(1,1) - B(2,0) with a bottom tie A-B; slopes of 45 degrees, L = sqrt(2)
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("C", 1, 1); t.AddNode("B", 2, 0);
        t.AddMember("A", "C"); t.AddMember("C", "B"); t.AddMember("A", "B");
        var w = LoadSet.NodalLoads(t, new LoadCase { Name = "W", Kind = LoadKind.Wind, Distribution = Distribution.TopNormal, Q = 1.0 });
        Assert.Equal(0.5, w["A"].X, 9); Assert.Equal(-0.5, w["A"].Y, 9);
        Assert.Equal(0.0, w["C"].X, 9); Assert.Equal(-1.0, w["C"].Y, 9);
        Assert.Equal(-0.5, w["B"].X, 9); Assert.Equal(-0.5, w["B"].Y, 9);
        // suction (negative q) pulls outwards
        var z = LoadSet.NodalLoads(t, new LoadCase { Name = "Z", Kind = LoadKind.Wind, Distribution = Distribution.TopNormal, Q = -1.0 });
        Assert.Equal(1.0, z["C"].Y, 9);
    }

    [Fact]
    public void Combinations_follow_EN_1990_with_one_case_per_kind()
    {
        var t = Ligger();
        var set = new LoadSet
        {
            Cases =
            {
                new LoadCase { Name = "S", Kind = LoadKind.Snow, Distribution = Distribution.TopVertical, Q = 1 },
                new LoadCase { Name = "W", Kind = LoadKind.Wind, Distribution = Distribution.TopNormal, Q = -1 },
            },
        };
        var c = set.Combinations(t, 1.5);
        var uls = c.Where(x => x.Uls).ToList();
        var sls = c.Where(x => !x.Uls).ToList();
        Assert.DoesNotContain(c, x => x.Booklet);                      // no test load on this model
        Assert.Equal(4, uls.Count);                                     // G only; S leading; W leading with γG 1.35 and 1.0
        Assert.Equal(2, sls.Count);
        var sLead = uls.Single(x => x.Terms.Any(y => y.Case.Name == "S" && Math.Abs(y.Factor - 1.5) < 1e-9));
        Assert.Equal(1.35, sLead.SelfWeightFactor, 9);
        Assert.Equal(1.5 * 0.6, sLead.Terms.Single(y => y.Case.Name == "W").Factor, 9);
        Assert.Contains(uls, x => Math.Abs(x.SelfWeightFactor - 1.0) < 1e-9 && x.Terms.Any(y => y.Case.Name == "W" && Math.Abs(y.Factor - 1.5) < 1e-9)
                                  && x.Terms.Any(y => y.Case.Name == "S" && Math.Abs(y.Factor - 0.75) < 1e-9));
        // with a test load, the booklet combination comes first
        t.AddLoad("T1", 0, -0.5);
        Assert.True(set.Combinations(t, 1.5)[0].Booklet);
    }

    [Fact]
    public void The_envelope_is_the_factored_sum_of_the_cases()
    {
        var t = Ligger();
        foreach (var m in t.Members) t.Profiles[m] = Profielen.Maak("koker", 30, 30, 1.5, Optimizer.Steel).Naam;      // slender enough for the 1.41 m diagonals
        var a = new AnalysisSettings { IncludeSelfWeight = false };
        var sneeuw = new LoadCase { Name = "S", Kind = LoadKind.Snow, Distribution = Distribution.TopVertical, Q = 0.2 };
        var set = new LoadSet { Cases = { sneeuw } };
        var env = LoadCombinations.Run(t, Optimizer.Steel, a, set);
        // reference: the snow case alone, analysed directly
        var ref1 = t.Clone();
        foreach (var kv in LoadSet.NodalLoads(t, sneeuw)) ref1.AddLoad(kv.Key, kv.Value.X, kv.Value.Y);
        var r = DesignCheck.Solve(ref1, DesignCheck.EA(ref1, Optimizer.Steel));
        foreach (var m in t.Members)
        {
            double n = r.Forces[m] * 1.5;
            var e = env.Members[m];
            Assert.Equal(Math.Max(0, n), e.NTension, 9);
            Assert.Equal(Math.Min(0, n), e.NCompression, 9);
        }
        Assert.True(env.StrengthOk);
        Assert.Contains("1.5·S", env.Critical!.Combination);
    }

    [Fact]
    public void The_optimizer_designs_for_every_combination_and_the_load_cases_are_saved()
    {
        var e = Requirements.Default("KUBO");
        var t = DesignGenerator.Layouts(e, 1)[0].Model;
        var zonder = Optimizer.Run(t, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings());
        var set = new LoadSet { Cases = { new LoadCase { Name = "snow", Kind = LoadKind.Snow, Distribution = Distribution.TopVertical, Q = 3.0 } } };
        LoadSet.Store(t, set);
        var met = Optimizer.Run(t, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings());
        Assert.NotNull(met.Envelope);
        Assert.True(met.Envelope!.StrengthOk, string.Join(" | ", met.Log));
        Assert.True(met.Design!.TotalMass > zonder.Design!.TotalMass);   // the snow needs heavier members than the 70 kg test
        // stored in the model and in the .vwp file
        var pad = Path.Combine(Path.GetTempPath(), $"spantwerk_lc_{Guid.NewGuid():N}.vwp");
        try
        {
            VakwerkFBD.Core.IO.VwpFile.Save(pad, met.Model);
            var terug = LoadSet.Of(VakwerkFBD.Core.IO.VwpFile.Load(pad));
            Assert.NotNull(terug);
            Assert.Equal(3.0, terug!.Cases.Single().Q, 9);
            Assert.Equal(LoadKind.Snow, terug.Cases.Single().Kind);
        }
        finally { File.Delete(pad); }
    }
}