using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Optimizing one component, choosing on cost, stability inside the optimizer, load cases in the frame / generator,
/// nodal loads per case, return periods and lateral-torsional buckling.</summary>
public class ListFinishTests
{
    static Truss Kubo(int i = 0) => DesignGenerator.Layouts(Requirements.Default("KUBO"), 1)[i].Model;

    [Fact]
    public void Only_the_chosen_members_get_another_profile()
    {
        var o = new OptimizerSettings { RespectSheets = false };
        var a = new AnalysisSettings();
        var t = Optimizer.Run(Kubo(), Optimizer.Steel, a, o).Model;
        // the diagonals too heavy: optimize only those
        var rol = Naming.Roles(t);
        var d = t.Members.Where(m => rol[m] == "D").ToHashSet();
        Assert.NotEmpty(d);
        var zwaar = t.Clone();
        var dik = Optimizer.Candidates(o, t.Profiles.Values.Select(n => Profielen.Zoek(n)!).First(p => p.MatKey == Optimizer.Steel.Naam).T, 0)
                           .Last(c => c.Profile.Vorm == "hoek" && c.Profile.H <= 30).Profile.Naam;
        foreach (var m in d) zwaar.Profiles[m] = dik;
        o.OnlyMembers = d;
        var r = Optimizer.Run(zwaar, Optimizer.Steel, a, o);
        Assert.All(t.Members.Where(m => !d.Contains(m)), m => Assert.Equal(zwaar.Profiles[m], r.Model.Profiles[m]));
        Assert.True(r.Design!.TotalMass < DesignCheck.Run(zwaar, Optimizer.Steel, a).TotalMass);
        Assert.Contains(r.Log, l => l.Contains("keep their profile"));
    }

    [Fact]
    public void Choosing_on_cost_is_not_more_expensive_than_choosing_on_mass()
    {
        var a = new AnalysisSettings();
        var o = new OptimizerSettings { RespectSheets = false };
        var p = new CostSettings { AluPerKg = 30, PerFold = 2 };
        var massa = Optimizer.Run(Kubo(), Optimizer.Steel, a, o);
        o.Costs = p;
        var kosten = Optimizer.Run(Kubo(), Optimizer.Steel, a, o);
        Assert.True(kosten.Valid);
        Assert.Null(massa.Cost);
        Assert.True(kosten.Cost <= CostEstimate.Run(massa.Model, Optimizer.Steel, a, p, o.Sheets).Total + 1e-9);
    }

    [Fact]
    public void Stable_optimizer_keeps_groups_together_and_trims()
    {
        var a = new AnalysisSettings { SafetyFactor = 1.5 };
        var o = new OptimizerSettings { RespectSheets = false, Groups = MemberGroups.Mirror };
        int geraakt = 0;
        foreach (var l in DesignGenerator.Layouts(Requirements.Default("Octatube"), 1).Take(12))
        {
            var r = Optimizer.Run(l.Model, Optimizer.Steel, a, o);
            if (!r.Valid) continue;
            var (zonder, st0, n0) = Optimizer.Stabilize(r, Optimizer.Steel, a, o, JointType.SemiRigid);
            if (n0 == 0 || !st0.Ok) continue;
            geraakt++;
            var (met, st, _) = Optimizer.Stabilize(r, Optimizer.Steel, a, o, JointType.SemiRigid, trimRuns: 40);
            Assert.True(st.Ok);
            Assert.True(met.Valid);
            Assert.True(met.Design!.TotalMass <= zonder.Design!.TotalMass + 1e-9);
            foreach (var g in Optimizer.GroupMap(met.Model, MemberGroups.Mirror).Values)
                Assert.Single(g.Select(m => met.Model.Profiles[m]).Distinct());
        }
        Assert.True(geraakt > 0);
    }

    [Fact]
    public void Line_loads_keep_the_total_and_bend_the_chord()
    {
        var t = Kubo();
        t.Loads.Clear();
        var set = new LoadSet
        {
            Cases =
            {
                new LoadCase { Name = "snow", Kind = LoadKind.Snow, Distribution = Distribution.TopVertical, Q = 0.4 },
                new LoadCase { Name = "wind", Kind = LoadKind.Wind, Distribution = Distribution.TopNormal, Q = 0.2 },
            },
        };
        LoadSet.Store(t, set);
        var m = Optimizer.Run(t, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings { RespectSheets = false }).Model;
        foreach (var c in set.Combinations(m, 1.5).Where(c => c.Uls))
        {
            var knoop = LoadSet.Loaded(m, c).Loads.Values.Aggregate(Vec3.Zero, (x, y) => x + y);
            var lijn = LoadSet.LineLoads(m, c).Aggregate(Vec3.Zero, (x, kv) => x + kv.Value * m.Length(kv.Key));
            Assert.Equal(0, (knoop - lijn).Length, 9);
            Assert.Empty(LoadSet.NodalOnly(m, c).Loads);
        }
        var a = new AnalysisSettings { IncludeSelfWeight = false };
        var r = FrameCheck.RunCombinations(m, Optimizer.Steel, a, JointType.Pinned, set);
        Assert.Equal(set.Combinations(m, 1.5).Count(c => c.Uls), r.Count);
        var (sneeuw, res) = r.First(x => x.Combination.Terms.Any(q => q.Case.Name == "snow"));
        // pinned ends: the largest chord moment is q·L²/8 of the load at right angles to the member
        var rand = LoadSet.LineLoads(m, sneeuw).MaxBy(kv => m.Length(kv.Key));
        var e = (m.P(rand.Key.B) - m.P(rand.Key.A)).Normalized();
        double L = m.Length(rand.Key), q = (rand.Value - e * (rand.Value.X * e.X + rand.Value.Y * e.Y)).Length;
        Assert.Equal(q * L * L / 8, res.Members.First(x => x.Member == rand.Key).MyMax, 6);
        Assert.NotEmpty(StabilityCheck.RunCombinations(m, Optimizer.Steel, a, JointType.SemiRigid, set));
    }

    [Fact]
    public void Nodal_loads_per_case_can_be_typed()
    {
        var t = Kubo();
        string n = t.NodeNames[0], n2 = t.NodeNames[1];
        var d = LoadCase.ParseNodal($"{n}: 0,5 / {n2}: 1; -0.25", t);
        Assert.Equal(-0.5, d[n][1]);
        Assert.Equal(new[] { 1, -0.25, 0 }, d[n2]);
        var c = new LoadCase { Nodal = d };
        Assert.Equal(d[n2], LoadCase.ParseNodal(c.NodalText(2), t)[n2]);
        Assert.Throws<FormatException>(() => LoadCase.ParseNodal("nergens: 1", t));
        Assert.Throws<FormatException>(() => LoadCase.ParseNodal($"{n}: a", t));
        Assert.Throws<FormatException>(() => LoadCase.ParseNodal($"{n}: 1; 2; 3", t));
        Assert.Empty(LoadCase.ParseNodal("", t));
    }

    [Fact]
    public void Generator_designs_carry_the_load_cases()
    {
        var set = new LoadSet { Cases = { new LoadCase { Name = "snow", Kind = LoadKind.Snow, Distribution = Distribution.TopVertical, Q = 0.5, Nodal = { ["A"] = new[] { 0.0, -9, 0 } } } } };
        var r = DesignGenerator.Run(Requirements.Default("Octatube"), Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings { RespectSheets = false }, 1, default, null, loadCases: set);
        Assert.NotEmpty(r);
        Assert.All(r.Take(5), g => { Assert.True(g.Result.Envelope!.Ok); Assert.Empty(LoadSet.Of(g.Model)!.Cases[0].Nodal); });
        Assert.Single(set.Cases[0].Nodal);
    }

    [Fact]
    public void Return_periods()
    {
        Assert.Equal(1, LoadSet.SnowReturn(50), 9);
        Assert.Equal(1, LoadSet.WindReturn(50), 9);
        Assert.InRange(LoadSet.SnowReturn(15, 0.8), 0.746, 0.766);      // 0.756 in a published Dutch greenhouse calculation, which uses ln(1/15) for ln(-ln(1-1/15))
        Assert.Equal(24.9 / 27.0, Math.Sqrt(LoadSet.WindReturn(15, 0.234)), 2);
    }

    [Fact]
    public void Lateral_torsional_buckling_factor()
    {
        var steel = Optimizer.Steel;
        var strip = Profielen.Maak("strip", 40, 40, 1, steel);
        var koker = Profielen.Maak("koker", 40, 20, 1, steel);
        Assert.Equal(1, FrameCheck.ChiLT(koker, steel, 1));
        double kort = FrameCheck.ChiLT(strip, steel, 0.1), lang = FrameCheck.ChiLT(strip, steel, 1.0);
        Assert.True(lang < kort && kort <= 1);
        // a long strip: χ·M_el approaches M_cr = π/L·√(EIz·GIt)
        var s = FrameCheck.Section(strip, steel);
        double mcr = Math.PI / 3.0 * Math.Sqrt(s.EIz * s.GJ), mel = strip.Iy / 20 * steel.Fy * 1e-6;
        Assert.InRange(FrameCheck.ChiLT(strip, steel, 3.0) * mel / mcr, 0.7, 1.0);
    }

    /// <summary>With load cases the stability step of F6 must cover every combination, not only the test load.</summary>
    [Fact]
    public void Stability_step_covers_the_load_combinations()
    {
        var a = new AnalysisSettings();
        var o = new OptimizerSettings { RespectSheets = false };
        var t = DesignGenerator.Layouts(Requirements.Default("Octatube"), 1, true)[0].Model;
        LoadSet.Store(t, new LoadSet
        {
            Active = true,
            Cases =
            {
                new LoadCase { Name = "snow", Kind = LoadKind.Snow, Distribution = Distribution.TopVertical, Q = 0.4 },
                new LoadCase { Name = "wind", Kind = LoadKind.Wind, Distribution = Distribution.TopNormal, Q = 0.4 },
            },
        });
        var first = Optimizer.Run(t, Optimizer.Steel, a, o);
        Assert.True(first.Valid);
        Assert.True(StabilityCheck.Run(first.Model, Optimizer.Steel, a, JointType.SemiRigid).Ok);   // the test load alone passes
        var worst = StabilityCheck.RunWorst(first.Model, Optimizer.Steel, a, JointType.SemiRigid);
        Assert.False(worst.Ok);                                                                     // snow with wind does not
        Assert.Contains("wind", worst.Combination);
        var (r, st, n) = Optimizer.Stabilize(first, Optimizer.Steel, a, o, JointType.SemiRigid, trimRuns: 3);
        Assert.True(n > 0);
        Assert.True(st.Ok);
        Assert.True(r.Valid);
        var na = StabilityCheck.RunAll(r.Model, Optimizer.Steel, a, JointType.SemiRigid);
        Assert.True(na.TrueForAll(x => x.Ok));
        Assert.Equal(na[0].Combination, st.Combination);                                            // F6 reports the worst of all, as the check overview does
        Assert.Equal(na[0].MaxUtil, st.MaxUtil, 6);
    }
}
