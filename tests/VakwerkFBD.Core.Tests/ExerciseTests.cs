using VakwerkFBD.Core.Learning;
using VakwerkFBD.Core.Solver;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Practice exercises: the trusses are determinate, the answers agree with the solver and the worked solution.</summary>
public class ExerciseTests
{
    [Fact]
    public void Every_exercise_has_an_answer_the_solver_agrees_with()
    {
        for (int seed = 1; seed <= 60; seed++)
            foreach (ExerciseKind k in Enum.GetValues<ExerciseKind>())
                foreach (bool nl in new[] { false, true })
                {
                    var e = Exercises.Generate(seed, k, nl);
                    Assert.Equal(0, e.Truss.GetDeterminacy().Degree);
                    Assert.NotEmpty(e.Question);
                    Assert.NotEmpty(e.Hints);
                    Assert.NotEmpty(e.Solution);
                    Assert.True(double.IsFinite(e.Answer));
                    var r = TrussSolver.SolveEquilibrium(e.Truss);
                    if (k == ExerciseKind.Reaction)
                    {
                        double rv = r.Reactions.Where(x => x.Node == e.Node && Math.Abs(x.Direction.Y) > 0.5).Sum(x => x.Value * x.Direction.Y);
                        Assert.Equal(rv, e.Answer, 2);
                    }
                    if (k == ExerciseKind.MemberForce) Assert.Equal(r.Forces[e.Member!.Value], e.Answer, 2);
                    if (k == ExerciseKind.TensionOrCompression) Assert.Equal(3, e.Choices!.Count);
                    Assert.True(Exercises.Check(e, e.Choices is null ? e.Answer.ToString(System.Globalization.CultureInfo.InvariantCulture) : ((int)e.Answer).ToString()));
                }
    }

    [Fact]
    public void Answers_with_a_comma_and_within_two_percent_count()
    {
        var e = Exercises.Generate(7, ExerciseKind.MemberForce, true);
        string s = (e.Answer * 1.01).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
        Assert.True(Exercises.Check(e, s));
        Assert.False(Exercises.Check(e, (e.Answer * 1.2 + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.False(Exercises.Check(e, "abc"));
    }

    [Fact]
    public void A_practice_test_has_every_kind_twice_and_a_grade()
    {
        var a = Exercises.Exam(5, true);
        var b = Exercises.Exam(5, true);
        Assert.Equal(10, a.Count);
        Assert.All(Enum.GetValues<ExerciseKind>(), k => Assert.Equal(2, a.Count(e => e.Kind == k)));
        Assert.Equal(a.Select(e => e.Question), b.Select(e => e.Question));
        Assert.Equal(10, Exercises.Grade(10, 10));
        Assert.Equal(1, Exercises.Grade(0, 10));
        Assert.Equal(5.5, Exercises.Grade(5, 10));
    }
}
