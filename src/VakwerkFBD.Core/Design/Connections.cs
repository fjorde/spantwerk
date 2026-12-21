using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Bolted member-end connection settings (EN 1993-1-8 / EN 1999-1-1 style checks).</summary>
public class ConnectionSettings
{
    /// <summary>Bolt diameter [mm]. Default M5, the bolt of the project (M4 / M5 allowed).</summary>
    public int BoltDiameter { get; set; } = 5;
    /// <summary>Bolts per member end (most allowed). Default 2: the optimizer then uses 1 bolt per end where that is enough
    /// (OptimizerSettings.SingleBoltIfPossible) and stores the choice in the model.</summary>
    public int BoltsPerEnd { get; set; } = 2;
    /// <summary>Bolt ultimate strength [N/mm2] (8.8 = 800, 10.9 = 1000).</summary>
    public double BoltFub { get; set; } = 1000;
    /// <summary>Shear factor alpha_v (EN 1993-1-8 table 3.4 / EN 1993-1-3 table 8.4): 0.6 for classes 4.6, 5.6 and 8.8;
    /// 0.5 for 4.8, 5.8, 6.8 and 10.9. null = derived from BoltFub (1000 = 10.9 gives 0.5, otherwise 0.6).</summary>
    public double? BoltAlphaV { get; set; }
    /// <summary>The shear factor alpha_v that is used.</summary>
    public double AlphaV => BoltAlphaV ?? (BoltFub >= 1000 ? 0.5 : 0.6);
    /// <summary>End distance e1 [mm] (from hole centre to member end).</summary>
    public double EndDistance { get; set; } = 10;
    /// <summary>Hole clearance [mm]: hole diameter d0 = d + clearance (default 0.5: M5 in a 5.5 mm hole). Used for the bearing,
    /// the edge distances, the net section in the member check and the bolt slip.</summary>
    public double HoleClearance { get; set; } = 0.5;
    /// <summary>false (default): the members are bolted directly onto each other - web members onto the chord, purlins and bracing
    /// onto the chord flange - without gusset plates or bent tabs. true: gusset plates at nodes with 3+ members and bent tabs.</summary>
    public bool GussetPlates { get; set; }
    /// <summary>Gusset plate area per member end [mm2] (only nodes with 3 or more members get a gusset).</summary>
    public double GussetAreaPerEnd { get; set; } = 1200;
    /// <summary>Gusset plate thickness [mm] wanted; the thickness used is the nearest sheet that exists in the plate material,
    /// not thicker (GussetCheck.Thickness: DC01 only comes in 1 and 1.5 mm).</summary>
    public double GussetThickness { get; set; } = 2.0;
    /// <summary>Anchor bolts that hold each support on the base plate (booklet: M10). Diameter [mm], fub [N/mm2] (800 = class 8.8,
    /// the class is not given in the booklet) and number per support (SupportCheck).</summary>
    public int AnchorDiameter { get; set; } = 10;
    public double AnchorFub { get; set; } = 800;
    public int AnchorsPerSupport { get; set; } = 1;
    /// <summary>Include gusset plates and bolts in the structure mass.</summary>
    public bool IncludeMass { get; set; } = true;

    public ConnectionSettings Clone() => (ConnectionSettings)MemberwiseClone();
}

public record ConnectionCheck(double Capacity, string Mode, double BoltShear, double Bearing)
{
    /// <summary>Which rule was used for bearing: "EN 1993-1-3" (sheet thinner than 3 mm) or "EN 1993-1-8".</summary>
    public string Rule { get; init; } = "EN 1993-1-8";
    /// <summary>Remarks on the range of validity of that rule (empty = within range).</summary>
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
}

/// <summary>Bolts per member end chosen for one design (the optimizer uses 1 bolt where every joint is strong enough). Stored in the
/// model's extra fields ("bouten_per_eind"), so it is saved in the .vwp file; null = the bolts setting applies.</summary>
public static class DesignBolts
{
    const string Key = "bouten_per_eind";

    public static int? BoltsPerEnd(this Truss t)
    {
        try { return t.Extra?[Key] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<int>(out var n) && n > 0 ? n : null; }
        catch (InvalidOperationException) { return null; }
    }

    public static void SetBoltsPerEnd(this Truss t, int? n)
    {
        if (n is null) { t.Extra?.Remove(Key); return; }
        t.Extra ??= new System.Text.Json.Nodes.JsonObject();
        t.Extra[Key] = n.Value;
    }

    /// <summary>The connection settings with the bolt count of this design.</summary>
    public static ConnectionSettings For(this ConnectionSettings c, Truss t)
    {
        if (t.BoltsPerEnd() is not int n || n == c.BoltsPerEnd) return c;
        var k = c.Clone();
        k.BoltsPerEnd = n;
        return k;
    }

    /// <summary>The analysis settings with the bolt count of this design.</summary>
    public static AnalysisSettings For(this AnalysisSettings a, Truss t)
    {
        if (t.BoltsPerEnd() is not int n || n == a.Connections.BoltsPerEnd) return a;
        var k = a.Clone();
        k.Connections.BoltsPerEnd = n;
        return k;
    }
}

/// <summary>Member-end connection capacity (bolt shear, bearing, net section is in the member check) and connection mass.</summary>
public static class Connections
{
    /// <summary>Tensile stress area of a metric bolt [mm2].</summary>
    public static double StressArea(int d) => d switch
    {
        3 => 5.03, 4 => 8.78, 5 => 14.2, 6 => 20.1, 8 => 36.6, 10 => 58.0, 12 => 84.3, _ => 0.58 * d * d,
    };

    /// <summary>Approximate mass of bolt + nut + 2 washers [kg].</summary>
    public static double BoltSetMass(int d) => d switch { 3 => 0.0015, 4 => 0.0028, 5 => 0.0048, 6 => 0.0080, 8 => 0.018, _ => 0.00012 * d * d * d / 1.0 / 1.0 };

    /// <summary>Capacity [kN] of one member end. Double shear for back-to-back pairs (2L / 2U).
    /// Bolt shear: alpha_v * fub * As / gM2 per shear plane (alpha_v 0.5 for 10.9).
    /// Bearing: for a wall thinner than 3 mm EN 1993-1-3 table 8.4, F_b = 2.5 * alpha_b * k_t * fu * d * t / gM2 with
    /// alpha_b = min(1, e1 / (3 d)) and k_t = (0.8 t + 1.5) / 2.5 for t &lt;= 1.25 mm, else 1.0; otherwise EN 1993-1-8 table 3.4
    /// with alpha_b = min(e1 / (3 d0), fub / fu, 1). The net section is checked in the member check.</summary>
    public static ConnectionCheck EndCapacity(Profiel p, Materiaal mat, ConnectionSettings s)
    {
        const double gM2 = 1.25;
        int d = s.BoltDiameter;
        double d0 = d + s.HoleClearance;
        double t = p.T;
        int planes = p.Pieces >= 2 ? 2 : 1;
        double fv = s.AlphaV * s.BoltFub * StressArea(d) / gM2;                    // N per shear plane
        bool thin = t < 3.0;
        var notes = new List<string>();
        double fb;
        if (thin)
        {
            double ab = Math.Min(1.0, s.EndDistance / (3.0 * d));
            double kt = t <= 1.25 ? (0.8 * t + 1.5) / 2.5 : 1.0;
            fb = 2.5 * ab * kt * mat.Fu * d * t / gM2;
            if (d < 6) notes.Add($"M{d} is below the bolt sizes of EN 1993-1-3 table 8.4 (M6 to M16)");
            if (t < 0.75) notes.Add($"t = {t:0.##} mm is below the 0.75 mm of EN 1993-1-3 table 8.4");
            if (mat.Fu > 550) notes.Add($"fu = {mat.Fu:0} N/mm2 is above the 550 N/mm2 of EN 1993-1-3 table 8.4");
        }
        else
        {
            double ab = Math.Min(Math.Min(s.EndDistance / (3 * d0), s.BoltFub / Math.Max(mat.Fu, 1)), 1.0);
            fb = 2.5 * ab * mat.Fu * d * t / gM2;
        }
        fb *= Math.Max(1, p.Pieces);                                                // bearing in the member wall(s)
        if (thin)
        {
            // EN 1993-1-3 table 8.4 also asks e2 >= 1.5 d0 and p1 >= 3 d0 (more than the 1.2 d0 and 2.2 d0 of EN 1993-1-8 that
            // Manufacture uses for the face width and the pitch): the bolt sits in the middle of the face, so e2 = face / 2
            double e2 = Manufacture.BoltFace(p) / 2;
            if (!double.IsInfinity(e2) && e2 < 1.5 * d0 - 1e-9)
                notes.Add($"edge distance e2 = {e2:0.#} mm is below the {1.5 * d0:0.#} mm (1.5 d0) of EN 1993-1-3 table 8.4");
            if (s.BoltsPerEnd >= 2 && Manufacture.Pitch(s) < 3 * d0 - 1e-9)
                notes.Add($"pitch p1 = {Manufacture.Pitch(s):0.#} mm is below the {3 * d0:0.#} mm (3 d0) of EN 1993-1-3 table 8.4");
        }
        double e1Min = thin ? 1.0 * d0 : 1.2 * d0;
        if (s.EndDistance < e1Min) notes.Add($"end distance e1 = {s.EndDistance:0.#} mm is below the minimum {e1Min:0.#} mm ({(thin ? "1.0" : "1.2")} d0)");
        int n = Math.Max(1, s.BoltsPerEnd);
        double shear = n * fv * planes / 1000.0, bearing = n * fb / 1000.0;
        string rule = thin ? "EN 1993-1-3" : "EN 1993-1-8";
        var c = shear < bearing ? new ConnectionCheck(shear, "bolt shear", shear, bearing) : new ConnectionCheck(bearing, "bearing", shear, bearing);
        return c with { Rule = rule, Notes = notes };
    }

    /// <summary>Total connection mass [kg]: bolts at every member end; with gusset plates also the plates (nodes with 3+ members) and tabs.</summary>
    /// <param name="gussetThickness">Plate thickness [mm]; null = GussetThickness (see GussetCheck.Thickness for the sheet that exists).</param>
    public static double Mass(Truss t, ConnectionSettings s, double gussetDensity, double? gussetThickness = null)
    {
        double tp = gussetThickness ?? s.GussetThickness;
        if (!s.IncludeMass) return 0;
        double bolts = 2.0 * t.Members.Count * s.BoltsPerEnd * BoltSetMass(s.BoltDiameter);
        if (!s.GussetPlates) return bolts;                       // bolted directly: no plates, no tabs
        double gussets = 0;
        foreach (var n in t.NodeNames)
        {
            int k = t.Members.Count(m => m.Has(n) && !Manufacture.NeedsTabs(t, m));     // members in the truss plane; the others get bent tabs
            if (k >= 3) gussets += k * s.GussetAreaPerEnd * tp * 1e-9 * gussetDensity;
        }
        // 3D: bent tabs at both ends of every member that leaves the truss plane
        var (tw, tl) = Manufacture.TabSize(s, tp);
        double tabs = t.Members.Count(m => Manufacture.NeedsTabs(t, m)) * 2 * tw * tl * tp * 1e-9 * gussetDensity;
        return bolts + gussets + tabs;
    }
}
