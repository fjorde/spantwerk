using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using Xunit;

namespace VakwerkFBD.Core.Tests;

public class BracingTests
{
    static string Base(string n) => n.EndsWith("_1") ? n[..^2] : n;

    [Fact]
    public void Bracing_between_the_trusses_only_follows_members_of_the_truss()
    {
        // KUBO with tower legs: the bottom outline (lowest node at each x) runs from the foot of a leg to the bottom chord.
        // A brace between those two was not a member of either truss and crossed the whole structure (user's VLS model:
        // L0b-B1_1 and B2-R0b_1).
        var e = Requirements.Default("KUBO");
        var lay = DesignGenerator.Layouts(e, 1, new AnalysisSettings().Connections).Where(l => l.Description.Contains("tower legs")).ToList();
        Assert.NotEmpty(lay);
        foreach (var l in lay)
        {
            var t2 = l.Model;
            var pairs = new HashSet<(string, string)>(t2.Members.SelectMany(m => new[] { (m.A, m.B), (m.B, m.A) }));
            var (t3, info) = Spanten3D.Maak(t2, 2, new[] { 0.2 });
            foreach (var m in t3.Members)
            {
                bool a1 = m.A.EndsWith("_1"), b1 = m.B.EndsWith("_1");
                if (a1 == b1) continue;                                           // inside one truss
                string a = Base(m.A), b = Base(m.B);
                Assert.True(a == b || pairs.Contains((a, b)) || Math.Abs(t2.P(a).Y - t2.P(b).Y) < 1e-6,
                            $"{l.Description}: brace {m.A}-{m.B} crosses a gap no member spans");
            }
            // stable means: no mechanism. Tower legs make the trusses statically indeterminate already, which is no reason to warn.
            bool lost = true;
            try { Solver.TrussSolver.SolveStiffness(t3); } catch (InvalidOperationException) { lost = false; }
            Assert.True(lost == info.Stabiel, $"{l.Description}: solves {lost}, stable {info.Stabiel}: {info.Tekst}");
        }
    }
}
