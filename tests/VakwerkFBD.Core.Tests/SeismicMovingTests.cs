using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;
using Xunit;

namespace VakwerkFBD.Core.Tests;

public class SeismicMovingTests
{
    /// <summary>A Warren truss of four bays 0.25 m, 0.2 m high, pinned left and on a roller right.</summary>
    static Truss Brug()
    {
        var t = new Truss { Dim = 2 };
        for (int i = 0; i <= 4; i++) t.AddNode($"O{i}", i * 0.25, 0);
        for (int i = 0; i < 4; i++) t.AddNode($"B{i}", i * 0.25 + 0.125, 0.2);
        for (int i = 0; i < 4; i++) { t.AddMember($"O{i}", $"O{i + 1}"); t.AddMember($"O{i}", $"B{i}"); t.AddMember($"B{i}", $"O{i + 1}"); }
        for (int i = 0; i < 3; i++) t.AddMember($"B{i}", $"B{i + 1}");
        t.AddSupport("O0", "scharnier");
        t.AddSupport("O4", "rol-horizontaal");
        return t;
    }

    [Fact]
    public void Moving_load_makes_one_alternative_per_bottom_chord_node_and_the_envelope_covers_the_worst_position()
    {
        var t = Brug();
        var set = new LoadSet { Cases = { new LoadCase { Name = "trolley", Kind = LoadKind.User, Distribution = Distribution.MovingBottom, Q = 0.5 } } };
        Assert.True(set.HasCases);
        var cases = set.Expanded(t);
        Assert.Equal(5, cases.Count);
        Assert.All(cases, c => Assert.Single(c.Nodal));
        var uls = set.Combinations(t, 2.0).Where(c => c.Uls).ToList();
        Assert.Equal(1 + 5, uls.Count);                                    // permanent-only + one per position
        // the bottom chord in the middle is most stressed with the trolley in the middle
        var a = new AnalysisSettings { IncludeSelfWeight = false };
        double Midden(Combination c) => TrussSolver.SolveAuto(LoadSet.Loaded(t, c)).Forces[t.Members.First(m => m.A == "O2" && m.B == "O3" || m.A == "O1" && m.B == "O2")];
        var beste = uls.Skip(1).OrderByDescending(Midden).First();
        Assert.Contains("O2", beste.Name);
    }

    [Fact]
    public void Seismic_case_pushes_sideways_with_a_over_g_times_the_permanent_weight_in_both_directions()
    {
        var t = Brug();
        var set = new LoadSet
        {
            Cases =
            {
                new LoadCase { Name = "dead", Kind = LoadKind.Permanent, Nodal = { ["B1"] = new[] { 0, -1.0, 0 }, ["B2"] = new[] { 0, -1.0, 0 } } },
                new LoadCase { Name = "earthquake", Kind = LoadKind.Seismic, Q = 0.2 },
            },
        };
        Assert.True(set.HasCases);
        var seis = set.Combinations(t, 2.0).Where(c => c.Name.StartsWith("Seismic")).ToList();
        Assert.Equal(2, seis.Count);
        foreach (var c in seis)
        {
            var k = LoadSet.Loaded(t, c);
            double fx = k.Loads.Values.Sum(v => v.X), fy = k.Loads.Values.Sum(v => v.Y);
            Assert.Equal(0.4, Math.Abs(fx), 6);                            // 0.2 × 2 kN
            Assert.Equal(-2.0, fy, 6);                                     // G with factor 1.0
            Assert.Equal(-2.0, fy, 6);
        }
        Assert.Equal(-1, Math.Sign(LoadSet.Loaded(t, seis[0]).Loads.Values.Sum(v => v.X)) * Math.Sign(LoadSet.Loaded(t, seis[1]).Loads.Values.Sum(v => v.X)));
        // with the material the self-weight adds to the mass
        foreach (var m in t.Members) t.Profiles[m] = "ST strip 20x1";
        var met = set.Combinations(t, 2.0, Materialen.Get(Materialen.StaalProject), new AnalysisSettings()).First(c => c.Name.StartsWith("Seismic"));
        Assert.True(Math.Abs(LoadSet.Loaded(t, met).Loads.Values.Sum(v => v.X)) > 0.4);
    }
}
