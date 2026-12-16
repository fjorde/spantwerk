using System.Text.Json;
using System.Text.Json.Serialization;
using VakwerkFBD.Core.Model;

namespace VakwerkFBD.Core.Project;

// Projecteisen (projectboekje SEM1 2026-2027). Zelfde JSON-namen als de Python-versie ("projecteisen" in .vwp).
public class Pallet { [JsonPropertyName("breedte")] public double Breedte { get; set; } = 1.2; [JsonPropertyName("diepte")] public double Diepte { get; set; } = 0.8; }

public class BuildSpace
{
    [JsonPropertyName("x0")] public double X0 { get; set; }
    [JsonPropertyName("x1")] public double X1 { get; set; } = 1.2;
    [JsonPropertyName("y_max")] public double YMax { get; set; } = 1.2;
}

public class FreeSpace
{
    [JsonPropertyName("naam")] public string Naam { get; set; } = "";
    [JsonPropertyName("x0")] public double X0 { get; set; }
    [JsonPropertyName("x1")] public double X1 { get; set; }
    [JsonPropertyName("y0")] public double Y0 { get; set; }
    [JsonPropertyName("y1")] public double Y1 { get; set; }
    /// <summary>Optional: the free space may slide sideways, its left edge anywhere from SchuifMin to SchuifMax [m] (KUBO: the 900 mm
    /// space lies somewhere between the two outer bolts, the walls beside it may be thick on one side and thin on the other).</summary>
    [JsonPropertyName("schuif_min")] public double SchuifMin { get; set; }
    [JsonPropertyName("schuif_max")] public double SchuifMax { get; set; }
    [JsonIgnore] public bool Schuift => SchuifMax > SchuifMin + 1e-9;
    public FreeSpace At(double x0) => new() { Naam = Naam, X0 = x0, X1 = x0 + (X1 - X0), Y0 = Y0, Y1 = Y1, SchuifMin = SchuifMin, SchuifMax = SchuifMax };
}

public class CircleSpace
{
    [JsonPropertyName("naam")] public string Naam { get; set; } = "";
    [JsonPropertyName("x")] public double X { get; set; }
    [JsonPropertyName("y")] public double Y { get; set; }
    [JsonPropertyName("d")] public double D { get; set; }
}

public class BasePlate
{
    [JsonPropertyName("naam")] public string Naam { get; set; } = "";
    [JsonPropertyName("x0")] public double X0 { get; set; }
    [JsonPropertyName("x1")] public double X1 { get; set; }
}

public class LoadPoint
{
    [JsonPropertyName("soort")] public string Soort { get; set; } = "haak";
    [JsonPropertyName("x")] public double X { get; set; }
    [JsonPropertyName("dx")] public double Dx { get; set; }
    [JsonPropertyName("y_min")] public double YMin { get; set; }
    /// <summary>Highest allowed height of the loaded nodes [m] (0 = no limit). KUBO: the heating element lies inside the truss on
    /// the bottom chord, so the loaded nodes are the bottom chord nodes under it.</summary>
    [JsonPropertyName("y_max")] public double YMax { get; set; }
    [JsonPropertyName("naam")] public string Naam { get; set; } = "";
}

/// <summary>A force on your own project: where it acts and how large it is (kg down and kg sideways, + = to the right).</summary>
public class PointLoad
{
    [JsonPropertyName("naam")] public string Naam { get; set; } = "";
    [JsonPropertyName("x")] public double X { get; set; }
    [JsonPropertyName("y")] public double Y { get; set; }
    /// <summary>Downward force [kg].</summary>
    [JsonPropertyName("kg")] public double Kg { get; set; }
    /// <summary>Sideways force [kg], + = to the right.</summary>
    [JsonPropertyName("kg_x")] public double KgX { get; set; }
    [JsonIgnore] public double Total => Math.Sqrt(Kg * Kg + KgX * KgX);
}

public record RequirementCheck(string Name, bool Ok, string Text, bool IsWarning);

public class Requirements
{
    [JsonPropertyName("project")] public string Project { get; set; } = "";
    [JsonPropertyName("titel")] public string Titel { get; set; } = "";
    [JsonPropertyName("opdracht")] public string Opdracht { get; set; } = "";
    [JsonPropertyName("pallet")] public Pallet Pallet { get; set; } = new();
    [JsonPropertyName("bouwruimte")] public BuildSpace Bouwruimte { get; set; } = new();
    [JsonPropertyName("vrije_ruimtes")] public List<FreeSpace> VrijeRuimtes { get; set; } = new();
    [JsonPropertyName("cirkels")] public List<CircleSpace> Cirkels { get; set; } = new();
    [JsonPropertyName("grondplaten")] public List<BasePlate> Grondplaten { get; set; } = new();
    [JsonPropertyName("lastpunt")] public LoadPoint Lastpunt { get; set; } = new();
    [JsonPropertyName("massa")] public double Massa { get; set; } = 70.0;
    [JsonPropertyName("doorzak_max")] public double DoorzakMax { get; set; } = 80.0;
    [JsonPropertyName("max_strook")] public double MaxStrook { get; set; } = 0.99;
    [JsonPropertyName("aannames")] public List<string> Aannames { get; set; } = new();
    /// <summary>The design must use both metals: members of steel DC01 and of aluminium 1050A (KUBO).</summary>
    [JsonPropertyName("beide_metalen")] public bool BothMetals { get; set; }
    /// <summary>Longest member [m] (0 = no limit): every member is cut from one strip without splices (KUBO: 0.50 m, the 50 cm strip).</summary>
    [JsonPropertyName("max_staaf")] public double MaxStaaf { get; set; }
    /// <summary>Your own project: the forces and where they act (empty for the booklet projects, which use the load point).</summary>
    [JsonPropertyName("krachten")] public List<PointLoad> Krachten { get; set; } = new();
    /// <summary>An own project (made in the project editor) instead of KUBO / Octatube / Mammoet.</summary>
    [JsonIgnore] public bool Eigen => Krachten.Count > 0;
    /// <summary>KUBO with the heating element inside the truss (booklet: "In het dakspant zit een ruimte waar een warmte element in
    /// geplaatst kan worden"): bottom chord under the tube, top chord over it, an open panel around it.</summary>
    [JsonIgnore] public bool TubeInside => !Eigen && Lastpunt.Soort == "buis" && Lastpunt.YMax > 0 && Cirkels.Count > 0;

    /// <summary>KUBO: distance of the outer bolts from the pallet edges [m].</summary>
    public const double KuboBout = 0.0525;
    /// <summary>Every support is a single bolt (base plates of at most 20 mm), not a wide plate: one support point per side.</summary>
    [JsonIgnore] public bool OnBolts => !Eigen && Grondplaten.Count > 0 && Grondplaten.All(g => g.X1 - g.X0 <= 0.02 + 1e-9);
    /// <summary>Centre of a base plate / bolt [m].</summary>
    public static double Mid(BasePlate g) => (g.X0 + g.X1) / 2;

    /// <summary>Starting point for a new own project: a 1200 mm wide build space, a base plate at each end, one keep-clear box and 70 kg.</summary>
    public static Requirements NewProject(string naam) => new()
    {
        Project = naam, Titel = naam,
        Opdracht = "Own project: lightest truss in the build space, around the keep-clear spaces, carrying the forces.",
        Pallet = new Pallet { Breedte = 1.2, Diepte = 0.8 },
        Bouwruimte = new BuildSpace { X0 = 0.0, X1 = 1.2, YMax = 1.0 },
        VrijeRuimtes = { new FreeSpace { Naam = "obstacle 1", X0 = 0.30, X1 = 0.90, Y0 = 0.0, Y1 = 0.50 } },
        Grondplaten = { new BasePlate { Naam = "support 1", X0 = 0.0, X1 = 0.20 }, new BasePlate { Naam = "support 2", X0 = 1.0, X1 = 1.2 } },
        Krachten = { new PointLoad { Naam = "load 1", X = 0.60, Y = 0.75, Kg = 70 } },
        Massa = 70, DoorzakMax = 80, MaxStaaf = 0.50,
    };

    static readonly JsonSerializerOptions Opts = new() { WriteIndented = false };

    public Requirements Clone() => JsonSerializer.Deserialize<Requirements>(JsonSerializer.Serialize(this, Opts), Opts)!;

    public static readonly string[] Algemeen =
    {
        "Test load at least 70 kg, static; failure = more than 80 mm deflection after first loading.",
        "Winner: highest carried load divided by own weight (efficiency).",
        "Per group one sheet of steel DC01 and one sheet of aluminium 1050A (2 mm), 1000 x 500 mm +/- 10 mm.",
        "Bolts M4 / M5 x 12 / 16 mm (8.8, socket head), nuts DIN 934, washers DIN 125/325.",
        "Machines: punch, press brake, guillotine. Strips max. 50 cm (booklet step 17; longer members: 2 or more parts).",
    };

    public static IReadOnlyList<string> ProjectNames { get; } = new[] { "KUBO", "Octatube", "Mammoet" };

    /// <summary>Standaardeisen uit het projectboekje (figuren niet op schaal: zie Aannames).</summary>
    public static Requirements Default(string naam)
    {
        switch (naam.ToLowerInvariant())
        {
            case "kubo":
                return new Requirements
                {
                    Project = "KUBO", Titel = "KUBO greenhouse roof truss",
                    Opdracht = "Lightest possible roof truss that rests on the ground on two sides and carries a heating element " +
                               "(70 kg, round wooden shape 250 x 250 mm) inside the truss. Free space 900 x 700 mm to keep clear, maximum height 1200 mm. " +
                               "Only the outer bolts (52.5 mm from each pallet edge) hold the structure; the free space may lie anywhere between them. " +
                               "The truss must use both metals: steel DC01 and aluminium 1050A. Every member is one strip of at most 50 cm.",
                    BothMetals = true,
                    MaxStaaf = 0.50,
                    Bouwruimte = new BuildSpace { X0 = 0.0, X1 = 1.2, YMax = 1.2 },
                    // 52.5 + 900 + 52.5 = 1005 of 1200 mm: the two walls beside the free space share 195 mm (97.5 + 97.5, 0 + 195, ...)
                    VrijeRuimtes = { new FreeSpace { Naam = "free space 900 x 700", X0 = 0.15, X1 = 1.05, Y0 = 0.0, Y1 = 0.70,
                                                     SchuifMin = KuboBout, SchuifMax = 1.2 - KuboBout - 0.90 } },
                    Cirkels = { new CircleSpace { Naam = "heating element d 250", X = 0.60, Y = 0.93, D = 0.25 } },
                    // a support must stand on an outer bolt (M10 hole, +/- 5 mm)
                    Grondplaten = { new BasePlate { Naam = "outer bolt left (M10)", X0 = KuboBout - 0.005, X1 = KuboBout + 0.005 },
                                    new BasePlate { Naam = "outer bolt right (M10)", X0 = 1.2 - KuboBout - 0.005, X1 = 1.2 - KuboBout + 0.005 } },
                    Lastpunt = new LoadPoint { Soort = "buis", X = 0.60, Dx = 0.15, YMin = 0.70, YMax = 0.80,
                                               Naam = "heating element (inside the truss, resting on the bottom chord)" },
                    Aannames = { "Height of the heating element centre 930 mm: measured from figure 5 (not to scale).",
                                 "The heating element lies INSIDE the truss (booklet: 'In het dakspant zit een ruimte waar een warmte element " +
                                 "in geplaatst kan worden'): bottom chord between the free space (700 mm) and the tube (805 mm), top chord " +
                                 "over it, an open panel of 250 + 2 x 20 mm around it; the weight acts on the two bottom chord nodes beside the tube.",
                                 "Supports only on the outer bolts, 52.5 mm from each pallet edge (one per side). The free space is 900 mm wide " +
                                 "and may lie anywhere between the bolts: the walls beside it share 195 mm (both 97.5, or one 0 and the other 195).",
                                 "The heating element starts in the middle of the pallet (x = 600 mm); drag it in the drawing to place it " +
                                 "elsewhere, the load point goes with it." },
                };
            case "octatube":
                return new Requirements
                {
                    Project = "Octatube", Titel = "Octatube roof with cantilever",
                    Opdracht = "Lightest possible roof structure (preferably 3D pyramid shapes) resting on the ground on two sides, with " +
                               "a cantilever on one side where 70 kg hangs from a carabiner. Free spaces 700 x 700 and 300 x 700 mm, " +
                               "at most 400 mm above the free space.",
                    Bouwruimte = new BuildSpace { X0 = 0.0, X1 = 1.2, YMax = 1.10 },
                    VrijeRuimtes = { new FreeSpace { Naam = "free space 700 x 700", X0 = 0.15, X1 = 0.85, Y0 = 0.0, Y1 = 0.70 },
                                     new FreeSpace { Naam = "free space 300 x 700", X0 = 0.90, X1 = 1.20, Y0 = 0.0, Y1 = 0.70 } },
                    Grondplaten = { new BasePlate { Naam = "base plate with bolts (M10)", X0 = 0.0, X1 = 0.15 },
                                    new BasePlate { Naam = "base plate between the spaces", X0 = 0.85, X1 = 0.90 } },
                    Lastpunt = new LoadPoint { Soort = "haak", X = 1.15, Dx = 0.05, YMin = 0.70, Naam = "carabiner at the cantilever" },
                    Aannames = { "Position of the free spaces and the second base plate: assumed from figure 7 (not to scale, the sizes " +
                                 "250 + 700 + 300 do not fit together on 1200 mm).",
                                 "Load point (carabiner) 50 mm from the end of the cantilever, above the 300 mm space." },
                };
            case "mammoet":
                return new Requirements
                {
                    Project = "Mammoet", Titel = "Mammoet quay crane",
                    Opdracht = "Lightest possible quay crane that lifts 70 kg (static) over the water. The ground is the ballast; the " +
                               "base plate (M10 in 250 x 250 mm) ends at 'the water'. Under the load a rotationally symmetric " +
                               "shape must hang free.",
                    Bouwruimte = new BuildSpace { X0 = 0.0, X1 = 0.90, YMax = 1.0 },
                    VrijeRuimtes = { new FreeSpace { Naam = "water (no supports or members)", X0 = 0.25, X1 = 0.90, Y0 = -0.05, Y1 = 0.0 },
                                     new FreeSpace { Naam = "free space under the load", X0 = 0.60, X1 = 0.90, Y0 = 0.0, Y1 = 0.40 } },
                    Grondplaten = { new BasePlate { Naam = "base plate (M10, 250 x 250)", X0 = 0.0, X1 = 0.25 } },
                    Lastpunt = new LoadPoint { Soort = "haak", X = 0.75, Dx = 0.03, YMin = 0.40, Naam = "carabiner above the water" },
                    Aannames = { "Figure 3 (Mammoet build space) is not in the booklet text: reach 500 mm beyond the " +
                                 "quay, hook at least 400 mm high, free space 300 mm wide under the hook and maximum height 1000 mm " +
                                 "are ASSUMPTIONS. Measure the test rig in the workshop." },
                };
            default:
                throw new ArgumentException($"Unknown project: {naam}");
        }
    }

    // ------------------------------------------------------------------ controle
    static (double x, double y) XY(Truss t, string n)
    {
        var p = t.P(n);
        return t.Dim == 3 ? (p.X, p.Z) : (p.X, p.Y);
    }

    /// <summary>Lengte van het deel van p-q strikt binnen de rechthoek (Liang-Barsky).</summary>
    public static double SegmentInRect((double x, double y) p, (double x, double y) q, double x0, double x1, double y0, double y1)
    {
        double t0 = 0, t1 = 1, dx = q.x - p.x, dy = q.y - p.y;
        foreach (var (pp, qq) in new[] { (-dx, p.x - x0), (dx, x1 - p.x), (-dy, p.y - y0), (dy, y1 - p.y) })
        {
            if (Math.Abs(pp) < 1e-15)
            {
                if (qq < 0) return 0.0;
            }
            else
            {
                double r = qq / pp;
                if (pp < 0) t0 = Math.Max(t0, r); else t1 = Math.Min(t1, r);
            }
        }
        return Math.Max(0.0, t1 - t0) * Math.Sqrt(dx * dx + dy * dy);
    }

    public static double SegmentPointDistance((double x, double y) p, (double x, double y) q, (double x, double y) c)
    {
        double dx = q.x - p.x, dy = q.y - p.y, L2 = dx * dx + dy * dy;
        double t = L2 < 1e-18 ? 0.0 : Math.Max(0.0, Math.Min(1.0, ((c.x - p.x) * dx + (c.y - p.y) * dy) / L2));
        double ex = p.x + t * dx - c.x, ey = p.y + t * dy - c.y;
        return Math.Sqrt(ex * ex + ey * ey);
    }

    /// <summary>Toetst het vakwerk aan de eisen (zelfde regels als de Python-versie). voorspeldKg / doorzakMm optioneel
    /// (na de testdag-toets).</summary>
    public List<RequirementCheck> Check(Truss t, double? voorspeldKg = null, double? doorzakMm = null, double marge = 0.003) =>
        Check(t, voorspeldKg, doorzakMm, marge, null);

    /// <summary>The nodes and members each failed check is about (check name -> items), to highlight them in the drawing.</summary>
    public Dictionary<string, (List<string> Nodes, List<Member> Members)> Offenders(Truss t)
    {
        var d = new Dictionary<string, (List<string>, List<Member>)>();
        Check(t, null, null, 0.003, d);
        return d;
    }

    List<RequirementCheck> Check(Truss t, double? voorspeldKg, double? doorzakMm, double marge,
                                 Dictionary<string, (List<string> Nodes, List<Member> Members)>? items)
    {
        void Zet(string naam, IEnumerable<string>? ns, IEnumerable<Member>? ms)
        {
            if (items is null) return;
            var a = ns?.Distinct().ToList() ?? new();
            var b = ms?.Distinct().ToList() ?? new();
            if (a.Count + b.Count > 0) items[naam] = (a, b);
        }
        var uit = new List<RequirementCheck>();
        if (t.NodeCount == 0) { uit.Add(new RequirementCheck("model", false, "No nodes yet.", false)); return uit; }
        var pts = t.NodeNames.ToDictionary(n => n, n => XY(t, n));
        var b = Bouwruimte;
        var buiten = pts.Where(kv => kv.Value.x < b.X0 - 1e-6 || kv.Value.x > b.X1 + 1e-6 || kv.Value.y < -1e-6 || kv.Value.y > b.YMax + 1e-6)
                        .Select(kv => kv.Key).ToList();
        Zet("Bouwruimte", buiten, null);
        double hoog = pts.Values.Max(p => p.y);
        uit.Add(new RequirementCheck("Bouwruimte", buiten.Count == 0,
            buiten.Count == 0
                ? $"all nodes within {b.X0 * 1000:0}-{b.X1 * 1000:0} mm, height {hoog * 1000:0} mm (max. {b.YMax * 1000:0})"
                : "nodes outside the build space: " + string.Join(", ", buiten.Take(8)) + (buiten.Count > 8 ? " ..." : ""), false));

        var conf = new List<string>();
        var confM = new List<Member>();
        var ruimtes = PlacedFreeSpaces(t, marge, out var schuif);
        foreach (var m in t.Members)
        {
            var p = pts[m.A];
            var q = pts[m.B];
            bool raak = false;
            foreach (var r in ruimtes)
            {
                if (Hits(r, p, q, marge))
                {
                    conf.Add($"{m.A}-{m.B} through {r.Naam}");
                    confM.Add(m);
                    raak = true;
                    break;
                }
            }
            if (raak) continue;
            foreach (var c in Cirkels)
            {
                double dist = SegmentPointDistance(p, q, (c.X, c.Y));
                if (dist < c.D / 2 + marge)
                {
                    conf.Add($"{m.A}-{m.B} through {c.Naam} ({dist * 1000:0} mm from the centre)");
                    confM.Add(m);
                    break;
                }
            }
        }
        Zet("Vrije ruimte", null, confM);
        uit.Add(new RequirementCheck("Vrije ruimte", conf.Count == 0,
            conf.Count == 0 ? "no member passes through the free space" + schuif
                            : string.Join("; ", conf.Take(6)) + (conf.Count > 6 ? $" (and {conf.Count - 6} more)" : "") +
                              (schuif.Length > 0 ? "; it does not fit anywhere between the bolts either" : ""), false));

        var fout = new List<string>();
        var foutN = new List<string>();
        foreach (var n in t.SupportsByNode.Keys)
        {
            var (x, y) = pts[n];
            if (Math.Abs(y) > 0.005 || !Grondplaten.Any(g => g.X0 - 1e-6 <= x && x <= g.X1 + 1e-6))
            {
                fout.Add($"{n} ({x * 1000:0}; {y * 1000:0})");
                foutN.Add(n);
            }
        }
        Zet("Opleggingen op de grondplaten", foutN, null);
        uit.Add(new RequirementCheck("Opleggingen op de grondplaten", t.SupportsByNode.Count > 0 && fout.Count == 0,
            t.SupportsByNode.Count == 0 ? "no supports"
            : fout.Count == 0 ? $"{t.SupportsByNode.Count} supports, all on a base plate"
            : "not on a base plate: " + string.Join(", ", fout.Take(6)), false));

        if (Krachten.Count > 0)
        {
            // own project: every force must act on a node at its own point
            var mis = new List<string>();
            foreach (var k in Krachten)
            {
                var n = t.NodeNames.FirstOrDefault(x => Math.Abs(pts[x].x - k.X) < 0.005 && Math.Abs(pts[x].y - k.Y) < 0.005);
                if (n is null || !t.Loads.TryGetValue(n, out var f) || f.Length < 1e-9) mis.Add($"{(k.Naam.Length > 0 ? k.Naam : "load")} ({k.X * 1000:0}; {k.Y * 1000:0})");
            }
            uit.Add(new RequirementCheck("Last op het lastpunt", mis.Count == 0,
                mis.Count == 0 ? $"all {Krachten.Count} force(s) act on a node at their point" : "no node with the force at: " + string.Join(", ", mis.Take(6)), false));
        }
        else
        {
        var lp = Lastpunt;
        var lasten = t.Loads.Where(kv => kv.Value.Length > 1e-9).ToDictionary(kv => kv.Key, kv => kv.Value);
        var verkeerd = lasten.Keys.Where(k => Math.Abs(pts[k].x - lp.X) > lp.Dx + 1e-6 || pts[k].y < lp.YMin - 1e-6
                                              || (lp.YMax > 0 && pts[k].y > lp.YMax + 1e-6)).ToList();
        Zet("Last op het lastpunt", verkeerd, null);
        double ftot = lasten.Values.Sum(v => v.Length);
        double feis = Massa * 9.81 / 1000.0;
        string lt;
        if (lasten.Count == 0) lt = "no load on the model";
        else if (verkeerd.Count == 0)
            lt = $"{lp.Naam}: node {string.Join(", ", lasten.Keys.OrderBy(k => k, StringComparer.Ordinal))}, total {ftot:0.000} kN" +
                 (Math.Abs(ftot - feis) > 0.002 * feis ? $" (required {feis:0.000} kN = {Massa:0.#} kg)" : "");
        else
            lt = $"load at the wrong place: {string.Join(", ", verkeerd)} (load point x = {lp.X * 1000:0} +/- {lp.Dx * 1000:0} mm, " +
                 (lp.YMax > 0 ? $"height {lp.YMin * 1000:0}-{lp.YMax * 1000:0} mm)" : $"height >= {lp.YMin * 1000:0} mm)");
        uit.Add(new RequirementCheck("Last op het lastpunt", lasten.Count > 0 && verkeerd.Count == 0, lt, false));
        }

        var lang = t.Members.Where(m => t.Length(m) > MaxStrook - 0.02).ToList();
        Zet("Strooklengte", null, lang);
        uit.Add(new RequirementCheck("Strooklengte", lang.Count == 0,
            lang.Count == 0 ? "all members fit on a 1000 mm sheet"
                            : "longer than the sheet (two parts needed): " + string.Join(", ", lang.Take(5).Select(m => $"{m.A}-{m.B} {t.Length(m) * 1000:0} mm")),
            true));
        if (voorspeldKg is double mv)
            uit.Add(new RequirementCheck("Draagt de testlast", mv >= Massa, $"predicted {mv:0} kg (required {Massa:0.#} kg)", false));
        if (doorzakMm is double z)
            uit.Add(new RequirementCheck("Doorzakking", z <= DoorzakMax, $"{z:0.0} mm at the test load (max. {DoorzakMax:0.#} mm)", false));
        return uit;
    }

    public bool GeometryOk(Truss t) => Check(t).Where(c => !c.IsWarning).All(c => c.Ok);

    static bool Hits(FreeSpace r, (double x, double y) p, (double x, double y) q, double marge)
    {
        double y0 = r.Y0 + (r.Y0 > -1e-9 ? marge : -1.0);
        return SegmentInRect(p, q, r.X0 + marge, r.X1 - marge, y0, r.Y1 - marge) > 1e-6;
    }

    /// <summary>The free spaces where they lie for this model: a sliding one (<see cref="FreeSpace.Schuift"/>) is put at the first
    /// position no member passes through (its own position first, then the nearest ones, in 2.5 mm steps), then centred in that
    /// gap so the clearance to the members (or bolts) is the same on the left and the right; if none fits it stays.
    /// <paramref name="tekst"/> names the position of a sliding space (", free space at 52-952 mm") or is empty.</summary>
    public List<FreeSpace> PlacedFreeSpaces(Truss t, double marge, out string tekst)
    {
        tekst = "";
        if (!VrijeRuimtes.Any(r => r.Schuift) || t.NodeCount == 0) return VrijeRuimtes.ToList();
        var segs = t.Members.Select(m => (XY(t, m.A), XY(t, m.B))).ToList();
        var uit = new List<FreeSpace>();
        foreach (var r in VrijeRuimtes)
        {
            if (!r.Schuift) { uit.Add(r); continue; }
            int n = (int)Math.Round((r.SchuifMax - r.SchuifMin) / 0.0025);
            var kand = new[] { Math.Clamp(r.X0, r.SchuifMin, r.SchuifMax) }
                .Concat(Enumerable.Range(0, n + 1).Select(i => i == n ? r.SchuifMax : r.SchuifMin + i * 0.0025).OrderBy(x => Math.Abs(x - r.X0)));
            bool Vrij(double x0) => !segs.Any(s => Hits(r.At(x0), s.Item1, s.Item2, marge));
            var start = kand.Select(x => (double?)x).FirstOrDefault(x => Vrij(x!.Value));
            if (start is not double x0v) { uit.Add(r); continue; }
            // centre it in the gap it lies in: as far from the members (or the bolts) on the left as on the right
            double lo = Rand(x0v, -1), hi = Rand(x0v, +1);
            double mid = Math.Clamp(Math.Round((lo + hi) / 2 * 2000) / 2000, lo, hi);     // 0.5 mm grid
            var plek = r.At(Vrij(mid) ? mid : x0v);
            uit.Add(plek);

            // the last free position from x0 in this direction (2.5 mm walk, then halving to 0.1 mm)
            double Rand(double x, int dir)
            {
                double grens = dir < 0 ? r.SchuifMin : r.SchuifMax;
                double ok = x;
                while (dir * (grens - ok) > 1e-9)
                {
                    double v = dir < 0 ? Math.Max(grens, ok - 0.0025) : Math.Min(grens, ok + 0.0025);
                    if (!Vrij(v))
                    {
                        double slecht = v;
                        while (Math.Abs(slecht - ok) > 0.0001) { double m = (ok + slecht) / 2; if (Vrij(m)) ok = m; else slecht = m; }
                        return ok;
                    }
                    ok = v;
                }
                return ok;
            }
            tekst += $", free space at {plek.X0 * 1000:0.#}-{plek.X1 * 1000:0.#} mm";
        }
        return uit;
    }

    public List<FreeSpace> PlacedFreeSpaces(Truss t) => PlacedFreeSpaces(t, 0.003, out _);

    /// <summary>Stores the positions <see cref="PlacedFreeSpaces(Truss)"/> finds (use on the model's own copy of the requirements).</summary>
    public void PlaceFreeSpaces(Truss t)
    {
        var p = PlacedFreeSpaces(t);
        for (int i = 0; i < VrijeRuimtes.Count; i++) { VrijeRuimtes[i].X0 = p[i].X0; VrijeRuimtes[i].X1 = p[i].X1; }
    }
}
