using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Natural frequencies with lumped masses.</summary>
public class ModalTests
{
    [Fact]
    public void Jacobi_finds_the_eigenvalues_of_a_symmetric_matrix()
    {
        var (w, v) = Modal.Jacobi(new double[,] { { 2, 1 }, { 1, 2 } });
        var s = w.OrderBy(x => x).ToArray();
        Assert.Equal(1, s[0], 12);
        Assert.Equal(3, s[1], 12);
        // eigenvectors are orthonormal
        Assert.Equal(0, v[0, 0] * v[0, 1] + v[1, 0] * v[1, 1], 12);
    }

    [Fact]
    public void One_bar_with_a_mass_is_a_spring_and_mass()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0);
        t.AddMember("A", "B");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");      // B can only move along the bar
        t.Loads["B"] = new Vec3(0.981, 0, 0);                                      // 100 kg
        var m = t.Members[0];
        t.Profiles[m] = "ST hoek 15x15x1.5";
        var a = new AnalysisSettings();
        a.Connections.IncludeMass = false;
        var r = Modal.Run(t, Optimizer.Steel, a);
        var p = DesignCheck.ProfileOf(t, m)!;
        double k = DesignCheck.EA(t, Optimizer.Steel)(m) * 1000 / 0.4;            // N/m
        double mB = 0.981 * 1000 / AnalysisSettings.G + p.A * 1e-6 * Optimizer.Steel.Rho * 0.4 / 2;
        var mode = Assert.Single(r.Modes);
        Assert.Equal(Math.Sqrt(k / mB) / (2 * Math.PI), mode.FrequencyHz, 6);
        Assert.Equal("B", mode.MaxNode);
        // without the load mass it is much higher
        Assert.True(Modal.Run(t, Optimizer.Steel, a, includeLoadMass: false).FirstHz > 10 * mode.FrequencyHz);
    }

    [Fact]
    public void A_triangle_has_three_modes_in_rising_order()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("C", 0.2, 0.2);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["C"] = new Vec3(0, -0.5, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        var r = Modal.Run(t, Optimizer.Steel, new AnalysisSettings());
        Assert.Equal(3, r.Modes.Count);                 // 6 dof - 3 support directions
        Assert.True(r.Modes.Zip(r.Modes.Skip(1)).All(x => x.First.FrequencyHz <= x.Second.FrequencyHz + 1e-9));
        Assert.True(r.FirstHz > 0);
        Assert.True(r.MassKg > 0.5 / AnalysisSettings.G * 1000);
        Assert.DoesNotContain(r.Notes, n => n.StartsWith("Mechanism"));
    }
}
