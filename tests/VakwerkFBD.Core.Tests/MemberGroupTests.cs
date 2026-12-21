using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Member groups in the optimizer: members of a group share one profile.</summary>
public class MemberGroupTests
{
    static Truss Kubo()
    {
        var e = Requirements.Default("KUBO");
        var t = DesignGenerator.Layouts(e, 1)[0].Model;
        t.Eisen = e.Clone();
        return t;
    }

    [Fact]
    public void Mirror_images_get_the_same_profile()
    {
        var t = Kubo();
        var map = Optimizer.GroupMap(t, MemberGroups.Mirror);
        Assert.Contains(map.Values, g => g.Count == 2);
        var r = Optimizer.Run(t, Optimizer.Steel, new AnalysisSettings(), new OptimizerSettings { Groups = MemberGroups.Mirror });
        foreach (var g in map.Values) Assert.Single(g.Select(m => r.Model.Profiles[m]).Distinct());
        Assert.True(r.Design!.StrengthOk);
    }

    [Fact]
    public void Per_role_one_profile_and_all_equal_gives_one_profile()
    {
        var t = Kubo();
        var a = new AnalysisSettings();
        var rol = Optimizer.Run(t, Optimizer.Steel, a, new OptimizerSettings { Groups = MemberGroups.Role });
        var rollen = Naming.Roles(t);
        foreach (var g in t.Members.GroupBy(m => rollen[m]))
            Assert.Single(g.Select(m => rol.Model.Profiles[m]).Distinct());
        Assert.True(rol.Design!.StrengthOk);

        var e = Requirements.Default("Octatube");
        var o = DesignGenerator.Layouts(e, 1)[0].Model;
        o.Eisen = e.Clone();
        var alles = Optimizer.Run(o, Optimizer.Steel, a, new OptimizerSettings { Groups = MemberGroups.All });
        Assert.Single(alles.Model.Profiles.Values.Distinct());
        // the same profile everywhere is heavier than the free choice
        var vrij = Optimizer.Run(o, Optimizer.Steel, a, new OptimizerSettings());
        Assert.True(alles.Design!.TotalMass >= vrij.Design!.TotalMass - 1e-9);
    }
}
