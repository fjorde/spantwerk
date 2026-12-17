using VakwerkFBD.Core.Design;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Ashby material indices for steel DC01 and aluminium 1050A.</summary>
public class MaterialIndexTests
{
    static readonly VakwerkFBD.Core.Sterkte.Materiaal[] Beide = { Optimizer.Steel, Optimizer.Aluminium };

    [Fact]
    public void A_tie_is_compared_on_density_over_yield_strength()
    {
        var r = MaterialIndex.For(2.0, 0.4, Beide);
        Assert.All(r, x => Assert.Equal("strength (tension)", x.Criterion));
        var st = r.Single(x => x.Material == Optimizer.Steel);
        Assert.Equal(Optimizer.Steel.Rho / Optimizer.Steel.Fy, st.Index, 9);
        Assert.Equal(Optimizer.Steel.Rho * 1e-9 * 2000 / Optimizer.Steel.Fy * 1000, st.MassPerMetre, 9);
        // DC01 (7850 / 200 = 39) against 1050A (2705 / 85 = 32): aluminium is a little lighter as a tie
        Assert.Equal(Optimizer.Aluminium, r[0].Material);
    }

    [Fact]
    public void A_long_strut_is_compared_on_density_over_root_E_and_aluminium_wins()
    {
        var r = MaterialIndex.For(-0.5, 0.5, Beide);
        Assert.All(r, x => Assert.Equal("buckling (compression)", x.Criterion));
        Assert.Equal(Optimizer.Aluminium, r[0].Material);          // 2705/√69000 = 10.3 against 7850/√210000 = 17.1
        Assert.True(r[1].MassPerMetre / r[0].MassPerMetre > 1.5);
        // stiffness: about equal (ρ/E 0.037 against 0.039)
        var k = MaterialIndex.Stiffness(Beide);
        Assert.Equal(2, k.Count);
    }
}
