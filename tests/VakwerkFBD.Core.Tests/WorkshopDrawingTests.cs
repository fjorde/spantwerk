using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>Workshop drawings without SolidWorks: flat strips with folds, holes and notches.</summary>
public class WorkshopDrawingTests
{
    [Fact]
    public void An_angle_in_the_bolted_model_has_a_hole_at_each_node_and_one_fold()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("C", 0.2, 0.2);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        var c = new ConnectionSettings();
        var d = WorkshopDrawings.Run(t, Optimizer.Steel, c);
        Assert.Equal(3, d.Sum(x => x.Count));
        var ab = d.Single(x => x.Members.Contains("BC1"));
        Assert.Single(ab.Folds);
        double face = 15 - 3 + Math.PI / 4 * (1.5 + 0.75);                    // outer leg - (r + t) + half the bend allowance
        Assert.Equal(face, ab.Folds[0], 9);
        Assert.Equal(2 * face, ab.Width, 9);
        Assert.Equal(2, ab.Holes.Count);
        Assert.Equal(400, ab.Holes[1].X - ab.Holes[0].X, 6);
        Assert.Equal(ab.Length, ab.Holes[0].X + ab.Holes[1].X, 6);         // the same overhang at both ends
        Assert.Equal(face / 2, ab.Holes[0].Y, 9);                                 // middle of the bolt leg
        Assert.All(d, x => Assert.All(x.Cutouts, cu => Assert.True(cu.Y0 >= face - 1e-9 && cu.X1 > cu.X0)));   // notches only in the standing leg
    }

    [Fact]
    public void The_flat_width_is_the_one_SolidWorks_unfolds()
    {
        var p = Profielen.MaakPlaat("hoek", 12, 12, 1, Optimizer.Steel);
        Assert.Equal(22.36, WorkshopDrawings.Faces(p).Sum(), 2);               // 2 (12 - 2) + π/2 · 1.5
    }

    [Fact]
    public void A_long_member_is_drawn_in_parts_with_its_splice_plate()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.8, 0); t.AddNode("C", 0.4, 0.3);
        t.AddMember("A", "B"); t.AddMember("B", "C"); t.AddMember("A", "C");
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        foreach (var m in t.Members) t.Profiles[m] = "ST U 30x20x1";
        var c = new ConnectionSettings { BoltsPerEnd = 2, GussetPlates = true };
        var d = WorkshopDrawings.Run(t, Optimizer.Steel, c, new SheetSettings { MaxStrip = 500 });
        var deel = d.Where(x => x.Kind == "part").ToList();
        Assert.Equal(2, deel.Count);
        Assert.Equal(800, deel.Sum(x => x.Length), 6);
        Assert.Equal(2, deel[0].Folds.Count);
        Assert.Contains(d, x => x.Kind == "splice" && x.Holes.Count == 4);
        // each part: 2 end holes and 2 splice holes
        Assert.All(deel, x => Assert.Equal(4, x.Holes.Count));
    }
}
