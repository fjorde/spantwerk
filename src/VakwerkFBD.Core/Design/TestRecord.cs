using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>One tensile test of a strip of the own sheet: the measured forces over the measured cross-section.</summary>
public sealed class TensileSample
{
    /// <summary>true = aluminium sheet, false = steel sheet.</summary>
    [JsonPropertyName("alu")] public bool Alu { get; set; }
    [JsonPropertyName("dikte")] public double ThicknessMm { get; set; }
    [JsonPropertyName("breedte")] public double WidthMm { get; set; }
    /// <summary>Highest force of the test [N].</summary>
    [JsonPropertyName("fmax")] public double FmaxN { get; set; }
    /// <summary>Force at yield (Rp0.2) [N]; 0 = not read off.</summary>
    [JsonPropertyName("fy")] public double FyN { get; set; }

    public double AreaMm2 => ThicknessMm * WidthMm;
    public bool Valid => ThicknessMm > 0 && WidthMm > 0 && FmaxN > 0;
    /// <summary>Tensile strength f_u = F_max / (t · b) [N/mm²].</summary>
    public double Fu => Valid ? FmaxN / AreaMm2 : 0;
    /// <summary>Yield strength f_y = F_y / (t · b) [N/mm²], or null when not read off.</summary>
    public double? Fy => Valid && FyN > 0 ? FyN / AreaMm2 : null;
}

/// <summary>What was measured: tensile tests of the own sheet, and the test day itself (highest load, whether and where it failed,
/// the deflection at the test load). Saved in the .vwp under "testdag", so it stays with the design.</summary>
public sealed class TestRecord
{
    public const string Key = "testdag";

    [JsonPropertyName("trekproeven")] public List<TensileSample> Tensile { get; set; } = new();
    /// <summary>Highest load that was put on the truss [kg] (0 = not tested yet).</summary>
    [JsonPropertyName("maxlast")] public double MaxLoadKg { get; set; }
    /// <summary>Did it fail at <see cref="MaxLoadKg"/>? false: it carried that load.</summary>
    [JsonPropertyName("bezweken")] public bool Failed { get; set; }
    /// <summary>Where it failed (member, node or bolt), free text.</summary>
    [JsonPropertyName("waar")] public string FailedAt { get; set; } = "";
    /// <summary>Measured deflection at the test load [mm] (0 = not measured).</summary>
    [JsonPropertyName("doorbuiging")] public double DeflectionMm { get; set; }
    [JsonPropertyName("datum")] public string Date { get; set; } = "";
    [JsonPropertyName("opmerking")] public string Notes { get; set; } = "";

    public bool HasTest => MaxLoadKg > 0;

    public TestRecord Clone()
    {
        var r = (TestRecord)MemberwiseClone();
        r.Tensile = Tensile.Select(x => x.MemberwiseCloneSample()).ToList();
        return r;
    }

    public static TestRecord? Of(Truss t)
    {
        if (t.Extra?[Key] is not JsonNode n) return null;
        try { return n.Deserialize<TestRecord>(); }
        catch (JsonException) { return null; }
    }

    public static void Store(Truss t, TestRecord? r)
    {
        if (r is null) { t.Extra?.Remove(Key); return; }
        t.Extra ??= new JsonObject();
        t.Extra[Key] = JsonSerializer.SerializeToNode(r);
    }

    /// <summary>Measured strength of one metal relative to the assumed minimum: f_y / f_y,min when the yield force was read off in every
    /// test, else f_u / f_u,min. Mean and coefficient of variation over the tests (CoV only from 2 tests or more).</summary>
    public (double mean, double? cov, int n, double fyOrFu, bool yield)? Strength(bool alu)
    {
        var s = Tensile.Where(x => x.Alu == alu && x.Valid).ToList();
        if (s.Count == 0) return null;
        var assumed = alu ? Optimizer.Aluminium : Optimizer.Steel;
        bool yield = s.All(x => x.Fy is not null);
        var vals = s.Select(x => yield ? x.Fy!.Value : x.Fu).ToList();
        var ratios = vals.Select(v => v / (yield ? assumed.Fy : assumed.Fu)).ToList();
        double mean = ratios.Average();
        double? cov = null;
        if (ratios.Count >= 2)
        {
            double sd = Math.Sqrt(ratios.Sum(x => (x - mean) * (x - mean)) / (ratios.Count - 1));
            cov = sd / mean;
        }
        return (mean, cov, s.Count, vals.Average(), yield);
    }

    /// <summary>The scatter settings with the measured strength filled in per metal (the CoV of a single test is not known: the default
    /// stays, with at least 3 % for the spread within the sheet).</summary>
    public RobustSettings Apply(RobustSettings r)
    {
        r = r.Clone();
        if (Strength(false) is { } st) { r.SteelStrengthMean = st.mean; r.SteelStrengthCov = st.cov is double c ? Math.Max(c, 0.03) : null; }
        if (Strength(true) is { } al) { r.AluStrengthMean = al.mean; r.AluStrengthCov = al.cov is double c ? Math.Max(c, 0.03) : null; }
        return r;
    }

    /// <summary>Notes on the tensile tests, for the test-day summary.</summary>
    public IEnumerable<string> StrengthNotes()
    {
        foreach (bool alu in new[] { false, true })
            if (Strength(alu) is { } s)
            {
                var m = alu ? Optimizer.Aluminium : Optimizer.Steel;
                yield return $"Tensile test {(alu ? "aluminium" : "steel")} ({s.n}×): {(s.yield ? "f_y" : "f_u")} = {s.fyOrFu:0} N/mm², " +
                             $"{s.mean:0.00} × the assumed {(s.yield ? m.Fy : m.Fu):0} N/mm²" + (s.cov is double c ? $", scatter {c * 100:0.#} %" : "") +
                             "; used in the built copies.";
            }
    }

    /// <summary>The test against the prediction: was the measured load inside the predicted range, and the deflection.</summary>
    public List<(string what, bool ok, string text)> Compare(TestDayResult p)
    {
        var res = new List<(string, bool, string)>();
        if (HasTest)
        {
            if (Failed)
            {
                bool binnen = MaxLoadKg >= p.P5Kg * 0.95 && MaxLoadKg <= Math.Max(p.CollapseP50Kg, p.P50Kg) * 1.25;
                string waar = MaxLoadKg < p.P5Kg ? "below the 5 % value: weaker than 19 of 20 predicted copies (check the joints, the drilling and the material)"
                            : MaxLoadKg > p.P50Kg * 1.25 ? "well above the prediction: stronger than calculated (the model is on the safe side)"
                            : "inside the predicted range";
                res.Add(("Failure load", binnen, $"failed at {MaxLoadKg:0} kg; predicted 5 % {p.P5Kg:0} kg, 50 % {p.P50Kg:0} kg: {waar}"));
                if (FailedAt != "")
                    res.Add(("Where", p.WeakSpot == "" || FailedAt.Contains(p.WeakSpot, StringComparison.OrdinalIgnoreCase),
                             $"failed at {FailedAt}; the most frequent weak spot in the simulation was {(p.WeakSpot == "" ? "-" : p.WeakSpot)}"));
            }
            else
                res.Add(("Load", MaxLoadKg >= p.RequiredKg - 1e-9 || p.RequiredKg <= 0,
                         $"carried {MaxLoadKg:0} kg without failing" + (p.RequiredKg > 0 ? $" (required {p.RequiredKg:0} kg)" : "") + $"; predicted 5 % {p.P5Kg:0} kg"));
        }
        if (DeflectionMm > 0)
        {
            double lo = Math.Abs(p.ElasticMm), hi = Math.Max(Math.Abs(p.WorstSlipMm), Math.Abs(p.WithJointsMm));
            bool binnen = DeflectionMm >= lo * 0.8 && DeflectionMm <= hi * 1.2;
            string waar = DeflectionMm < lo * 0.8 ? "stiffer than calculated" : DeflectionMm > hi * 1.2 ? "softer than calculated: bolts loose, holes too large or a joint gives way" : "between elastic and all slip taken up, as expected";
            res.Add(("Deflection", binnen, $"measured {DeflectionMm:0.0} mm; elastic {lo:0.0} mm, with slip {Math.Abs(p.WithSlipMm):0.0} mm, worst {hi:0.0} mm: {waar}" +
                                           (p.LimitMm > 0 ? $"; limit {p.LimitMm:0} mm {(DeflectionMm <= p.LimitMm ? "met" : "exceeded")}" : "")));
        }
        return res;
    }
}

static class TensileSampleClone
{
    internal static TensileSample MemberwiseCloneSample(this TensileSample s) =>
        new() { Alu = s.Alu, ThicknessMm = s.ThicknessMm, WidthMm = s.WidthMm, FmaxN = s.FmaxN, FyN = s.FyN };
}
