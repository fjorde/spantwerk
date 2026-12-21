using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Project;
using Xunit;

namespace VakwerkFBD.Core.Tests;

public class CrossBracingTests
{
    [Fact]
    public void Kubo_on_bolts_offers_cross_braced_walls_from_the_normal_search_on()
    {
        var e = Requirements.Default("KUBO");
        Assert.DoesNotContain(DesignGenerator.Layouts(e, 1), l => l.Description.Contains("cross braced"));
        var kruis = DesignGenerator.Layouts(e, 2).Where(l => l.Description.Contains("cross braced")).ToList();
        Assert.NotEmpty(kruis);
        foreach (var l in kruis.Take(10))
        {
            var t = l.Model;
            Assert.True(t.GetDeterminacy().Degree >= 0);
            // each wall panel has both diagonals: the outer and inner nodes lie level
            Assert.Equal(t.P("LO1").Y, t.P("LI1").Y, 9);
            Assert.Contains(t.Members, m => (m.A == "LO1" || m.B == "LO1") && t.P(m.A == "LO1" ? m.B : m.A) is var p
                                             && Math.Abs(p.X - t.P("LI1").X) < 1e-9 && p.Y > t.P("LO1").Y + 1e-9);
            Assert.NotNull(t.FindMember("LI1", "LO2") ?? t.FindMember("LO2", "LI1"));
            Assert.All(t.Members, m => Assert.True(t.Length(m) >= DesignGenerator.KuboMinMember - 1e-9));
        }
    }
}
