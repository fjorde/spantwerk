using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;
using Xunit;

namespace VakwerkFBD.Core.Tests;

public class FrameTests
{
    static readonly FrameSection S100 = new(1e6, 100, 100, 100);   // EA 1e6 kN, EI 100 kNm2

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

    /// <summary>Simply supported beam of 2 m: two members, load or spring at the middle node M.</summary>
    static Truss Beam()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("M", 1, 0); t.AddNode("B", 2, 0);
        t.AddMember("A", "M"); t.AddMember("M", "B");
        t.AddSupport("A", "scharnier");
        t.AddSupport("B", "rol-horizontaal");
        return t;
    }

    [Fact]
    public void A_frame_with_hinged_joints_gives_the_truss_forces_in_2D()
    {
        var t = Ligger();
        t.AddLoad("T1", 0.3, -2.0);
        t.AddLoad("T2", 0, -0.7);
        var truss = TrussSolver.SolveStiffness(t, _ => S100.EA);
        var frame = FrameSolver.Solve(t, new FrameOptions { Joints = JointType.Pinned, Section = _ => S100 });
        foreach (var m in t.Members)
        {
            Assert.Equal(truss.Forces[m], frame.Members[m].N, 9);
            Assert.True(frame.Members[m].MaxM < 1e-9);
        }
        foreach (var r in truss.Reactions) Assert.Equal(r.Value, frame.Reactions.Single(x => x.Label == r.Label).Value, 9);
        foreach (var n in t.NodeNames) Assert.True((truss.Displacements![n] - frame.Displacements[n]).Length < 1e-12);
    }

    [Fact]
    public void A_frame_with_hinged_joints_gives_the_truss_forces_in_3D()
    {
        var t = new Truss(3);
        t.AddNode("A", 0, 0, 0); t.AddNode("B", 1, 0, 0); t.AddNode("C", 1, 1, 0); t.AddNode("D", 0, 1, 0);
        t.AddNode("E", 0.5, 0.5, 0.8); t.AddNode("F", 0.5, 0.5, 1.6);
        foreach (var (a, b) in new[] { ("A", "B"), ("B", "C"), ("C", "D"), ("D", "A"), ("A", "C"), ("A", "E"), ("B", "E"), ("C", "E"), ("D", "E"),
                                        ("A", "F"), ("B", "F"), ("C", "F"), ("E", "F") })
            t.AddMember(a, b);
        t.AddSupport("A", "kogel"); t.AddSupport("B", "rol-vlak"); t.AddSupport("C", "rol-vlak"); t.AddSupport("D", "rol-vlak");
        t.SupportsByNode["B"] = "kogel";
        t.AddLoad("F", 0.4, -0.2, -3.0);
        t.AddLoad("E", 0, 0.5, -1.0);
        var truss = TrussSolver.SolveStiffness(t, _ => S100.EA);
        var frame = FrameSolver.Solve(t, new FrameOptions { Joints = JointType.Pinned, Section = _ => S100 });
        foreach (var m in t.Members) Assert.Equal(truss.Forces[m], frame.Members[m].N, 7);
        foreach (var r in truss.Reactions) Assert.Equal(r.Value, frame.Reactions.Single(x => x.Label == r.Label).Value, 7);
    }

    [Fact]
    public void Simply_supported_beam_with_a_point_load_gives_PL_over_4_and_PL3_over_48EI()
    {
        var t = Beam();
        t.AddLoad("M", 0, -10);
        var f = FrameSolver.Solve(t, new FrameOptions { Joints = JointType.Rigid, Section = _ => S100 });
        var am = f.Members[t.Members[0]];
        Assert.Equal(5.0, am.MaxM, 6);                        // PL/4 = 10·2/4
        Assert.Equal(5.0, Math.Abs(am.MyAt(1.0)), 6);
        Assert.Equal(0.0, am.MyAt(0.0), 6);                   // hinged support
        Assert.Equal(-10.0 * 8 / (48 * 100), f.Displacements["M"].Y, 9);
        Assert.Equal(5.0, f.Reactions.Single(r => r.Label == "RY_A").Value, 9);
    }

    [Fact]
    public void Simply_supported_beam_with_a_uniform_load_gives_qL2_over_8_and_5qL4_over_384EI()
    {
        var t = Beam();
        var w = t.Members.ToDictionary(m => m, _ => new Vec3(0, -3, 0));
        var f = FrameSolver.Solve(t, new FrameOptions { Joints = JointType.Rigid, Section = _ => S100, MemberLoads = w });
        Assert.Equal(1.5, f.Members[t.Members[0]].MaxM, 6);   // 3·4/8
        Assert.Equal(-5.0 * 3 * 16 / (384 * 100), f.Displacements["M"].Y, 9);
        Assert.Equal(3.0, f.Reactions.Single(r => r.Label == "RY_A").Value, 9);
        Assert.Equal(3.0, f.Reactions.Single(r => r.Label == "RY_B").Value, 9);
    }

    [Fact]
    public void A_semi_rigid_joint_at_midspan_adds_the_hinge_rotation_to_the_deflection()
    {
        var t = Beam();
        t.AddLoad("M", 0, -10);
        const double k = 50;     // kNm/rad per member end
        var f = FrameSolver.Solve(t, new FrameOptions { Joints = JointType.SemiRigid, Section = _ => S100, EndSpring = _ => k });
        // the supports are hinges anyway; at M the two springs in series give a kink of 2M/k, which adds kink·L/4
        double expected = 10.0 * 8 / (48 * 100) + 2 * 5.0 / k * 2 / 4;
        Assert.Equal(-expected, f.Displacements["M"].Y, 9);
        Assert.Equal(5.0, f.Members[t.Members[0]].MaxM, 6);   // statically determinate: the moment does not change
    }

    [Fact]
    public void Portal_frame_with_hinged_bases_takes_Hh_over_2_in_each_knee()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0, 2); t.AddNode("C", 4, 2); t.AddNode("D", 4, 0);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("C", "D");
        t.AddSupport("A", "scharnier"); t.AddSupport("D", "scharnier");
        t.AddLoad("B", 10, 0);
        var f = FrameSolver.Solve(t, new FrameOptions { Joints = JointType.Rigid, Section = _ => S100 });
        Assert.Equal(10.0, f.Members[t.Members[0]].MaxM, 3);       // H·h/2 (axially rigid members; EA 1e6 kN changes it by 2e-5) = 10·2/2
        Assert.Equal(10.0, f.Members[t.Members[2]].MaxM, 3);
        Assert.Equal(-5.0, f.Reactions.Single(r => r.Label == "RX_A").Value, 3);
        Assert.Equal(5.0, Math.Abs(f.Reactions.Single(r => r.Label == "RY_A").Value), 3);     // H·h/L
        // with hinged joints the same portal is a mechanism
        Assert.Throws<InvalidOperationException>(() => FrameSolver.Solve(t, new FrameOptions { Joints = JointType.Pinned, Section = _ => S100 }));
    }

    [Fact]
    public void Bolt_group_stiffness_follows_EN_1993_1_8_and_one_bolt_is_a_hinge()
    {
        var c = new ConnectionSettings { BoltDiameter = 4, BoltsPerEnd = 2, BoltFub = 800 };
        Assert.Equal(12800, FrameCheck.BoltStiffness(c), 6);            // 16·4²·800/16 N/mm
        Assert.Equal(12800 * 72 * 1e-6, FrameCheck.EndSpring(c), 9);    // pitch 12 mm: Σr² = 2·6²
        Assert.Equal(0, FrameCheck.EndSpring(new ConnectionSettings { BoltsPerEnd = 1 }));
    }

    [Fact]
    public void The_frame_check_with_hinges_and_no_self_weight_equals_the_truss_check()
    {
        var t = Ligger();
        foreach (var m in t.Members) t.Profiles[m] = Profielen.Maak("koker", 30, 30, 1.5, Optimizer.Steel).Naam;
        t.AddLoad("T1", 0, -2.0);
        var a = new AnalysisSettings { IncludeSelfWeight = false };
        var fr = FrameCheck.Run(t, Optimizer.Steel, a, JointType.Pinned);
        foreach (var e in fr.Members)
        {
            var te = fr.Truss.Members.Single(x => x.Member == e.Member);
            Assert.Equal(te.N, e.N, 6);
            Assert.Equal(te.UtilMember, e.UtilN, 6);
            Assert.Equal(0, e.UtilM, 9);
        }
        // self-weight along the members and semi-rigid joints add bending: the utilisation can only go up a little
        var semi = FrameCheck.Run(t, Optimizer.Steel, new AnalysisSettings(), JointType.SemiRigid);
        Assert.True(semi.MaxMomentKNm > 0);
        Assert.True(semi.StrengthOk);
    }
}
