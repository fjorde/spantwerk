using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Model;
using Xunit;

namespace VakwerkFBD.Core.Tests;

/// <summary>The own tensile tests and the test-day result: saved with the design, used in the prediction, compared afterwards.</summary>
public class TestRecordTests
{
    static Truss Driehoek()
    {
        var t = new Truss(2);
        t.AddNode("A", 0, 0); t.AddNode("B", 0.4, 0); t.AddNode("M", 0.2, 0); t.AddNode("C", 0.2, 0.2);
        foreach (var (p, q) in new[] { ("A", "M"), ("M", "B"), ("A", "C"), ("C", "B"), ("M", "C") }) t.AddMember(p, q);
        t.AddSupport("A", "scharnier"); t.AddSupport("B", "rol-horizontaal");
        t.Loads["M"] = new Vec3(0, -0.5, 0);
        foreach (var m in t.Members) t.Profiles[m] = "ST hoek 15x15x1.5";
        return t;
    }

    [Fact]
    public void Saved_in_the_vwp_and_read_back()
    {
        var t = Driehoek();
        TestRecord.Store(t, new TestRecord
        {
            MaxLoadKg = 74, Failed = true, FailedAt = "D3", DeflectionMm = 12.5, Date = "2027-01-20",
            Tensile = { new TensileSample { Alu = false, ThicknessMm = 1, WidthMm = 20, FmaxN = 6000, FyN = 4600 } },
        });
        var back = TestRecord.Of(VwpFile.FromJson(VwpFile.ToJson(t)));
        Assert.NotNull(back);
        Assert.Equal(74, back!.MaxLoadKg);
        Assert.True(back.Failed);
        Assert.Equal("D3", back.FailedAt);
        Assert.Equal(12.5, back.DeflectionMm);
        var s = Assert.Single(back.Tensile);
        Assert.Equal(300, s.Fu, 9);                          // 6000 N / 20 mm²
        Assert.Equal(230, s.Fy!.Value, 9);
        TestRecord.Store(t, null);
        Assert.Null(TestRecord.Of(t));
    }

    [Fact]
    public void Strength_is_relative_to_the_assumed_minimum_with_the_scatter_of_the_tests()
    {
        var r = new TestRecord
        {
            Tensile =
            {
                new TensileSample { ThicknessMm = 1, WidthMm = 20, FmaxN = 6000, FyN = 4400 },     // f_y 220 = 1.10 × 200 (DC01)
                new TensileSample { ThicknessMm = 1, WidthMm = 20, FmaxN = 6000, FyN = 4000 },     // f_y 200 = 1.00 × 200
                new TensileSample { Alu = true, ThicknessMm = 1, WidthMm = 20, FmaxN = 2310 },     // f_u 115.5 = 1.10 × 105 (1050A), no yield read off
            },
        };
        var st = r.Strength(false)!.Value;
        Assert.Equal(1.05, st.mean, 9);
        Assert.True(st.yield);
        Assert.Equal(Math.Sqrt(0.005) / 1.05, st.cov!.Value, 9);
        var al = r.Strength(true)!.Value;
        Assert.Equal(1.10, al.mean, 9);
        Assert.False(al.yield);
        Assert.Null(al.cov);

        var rs = r.Apply(new RobustSettings());
        Assert.Equal(1.05, rs.SteelStrengthMean!.Value, 9);
        Assert.Equal(Math.Sqrt(0.005) / 1.05, rs.SteelStrengthCov!.Value, 9);
        Assert.Equal(1.10, rs.AluStrengthMean!.Value, 9);
        Assert.Null(rs.AluStrengthCov);                       // one test: the default scatter stays
    }

    [Fact]
    public void A_weak_tensile_test_lowers_the_prediction_and_the_test_is_compared_with_it()
    {
        var a = new AnalysisSettings();
        var rs = new RobustSettings { Samples = 40 };
        var t = Driehoek();
        var gewoon = TestDay.Run(t, Optimizer.Steel, a, null, rs);

        TestRecord.Store(t, new TestRecord { Tensile = { new TensileSample { ThicknessMm = 1, WidthMm = 20, FmaxN = 4000, FyN = 3200 } } });   // f_y 160 = 0.8 × 200
        var zwak = TestDay.Run(t, Optimizer.Steel, a, null, rs);
        Assert.True(zwak.P5Kg < gewoon.P5Kg);
        Assert.True(zwak.P50Kg < gewoon.P50Kg);
        Assert.Contains(zwak.Notes, n => n.StartsWith("Tensile test steel (1×): f_y = 160"));

        var laag = new TestRecord { MaxLoadKg = zwak.P5Kg * 0.5, Failed = true }.Compare(zwak);
        Assert.False(Assert.Single(laag).ok);
        var goed = new TestRecord { MaxLoadKg = zwak.P50Kg, Failed = true, DeflectionMm = Math.Abs(zwak.WithSlipMm) }.Compare(zwak);
        Assert.All(goed, x => Assert.True(x.ok));
    }
}
