using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>English display names for keys that the calculation core keeps in their original form
/// (file format and reference tests): support types, profile names, materials, governing checks, requirement names.</summary>
public static class Tr
{
    static readonly Dictionary<string, string> SupportNames = new()
    {
        ["scharnier"] = "pinned", ["rol-horizontaal"] = "roller (slides horizontally)", ["rol-verticaal"] = "roller (slides vertically)",
        ["kogel"] = "pinned (x, y, z fixed)", ["rol-vlak"] = "roller (z fixed only)", ["rol-lijn-X"] = "roller along x",
        ["rol-lijn-Y"] = "roller along y", ["rol-lijn-Z"] = "roller along z",
    };

    public static string Support(string key) => Lang.T(SupportNames.TryGetValue(key, out var s) ? s : key);
    public static string SupportKey(string display) => SupportNames.FirstOrDefault(kv => kv.Value == display || Lang.T(kv.Value) == display).Key ?? display;

    static readonly Dictionary<string, string> ShapeNames = new()
    {
        ["koker"] = "Box", ["U"] = "U", ["hoek"] = "L", ["strip"] = "Strip", ["2L"] = "2L", ["2U"] = "2U", ["buis"] = "Tube",
    };

    public static string Shape(string vorm) => ShapeNames.TryGetValue(vorm, out var s) ? s : vorm;

    public static string ShapeLong(string vorm) => Lang.T(vorm switch
    {
        "koker" => "Box (closed, folded)", "U" => "U-profile (channel)", "hoek" => "L-profile (angle)", "strip" => "Flat strip",
        "2L" => "2L (two angles back to back)", "2U" => "2U (two channels back to back)", "buis" => "Round tube", _ => vorm,
    });

    /// <summary>"AL koker 20x20x1.5" -> "Alu Box 20x20x1.5"; standard sections unchanged.</summary>
    public static string Profile(string? naam)
    {
        if (string.IsNullOrEmpty(naam)) return "-";
        var d = naam.Split(' ');
        if (d.Length == 3 && (d[0] == "AL" || d[0] == "ST"))
            return $"{(d[0] == "AL" ? "Alu" : "Steel")} {Shape(d[1])} {d[2].Replace("x", "×")}";
        return naam;
    }

    public static string ProfileShort(Profiel p) => $"{Shape(p.Vorm)} {(p.Vorm == "strip" ? $"{p.H:0.#}×{p.T:0.#}" : p.Vorm is "2L" or "hoek" ? $"{p.H:0.#}×{p.T:0.#}" : $"{p.H:0.#}×{(p.Vorm == "2U" ? (p.B - Profielen.GapBackToBack) / 2 : p.B):0.#}×{p.T:0.#}")}";

    public static string Material(Materiaal m) => m.Naam switch
    {
        Materialen.AluProject => "Aluminium 1050A-H14 (project sheet)",
        Materialen.StaalProject => "Steel DC01 (project sheet)",
        "S235 staal (koudgevormd)" => "S235 steel (cold-formed)",
        "S355 staal (koudgevormd)" => "S355 steel (cold-formed)",
        "S235 staal (warmgewalst)" => "S235 steel (hot-rolled)",
        "S355 staal (warmgewalst)" => "S355 steel (hot-rolled)",
        _ => m.Naam,
    };

    public static string MaterialShort(Materiaal? m) => Lang.T(m is null ? "-" : m.IsAlu ? "Aluminium" : "Steel");

    public static string Governing(string? g) => Lang.T(GovEn(g));

    static string GovEn(string? g) => g switch
    {
        null or "" => "-",
        "vloei" => "yielding",
        "plooien" => "local buckling",
        "knik" => "flexural buckling",
        "knik (BB.1.2)" => "flexural buckling (angle, BB.1.2)",
        "knik + excentriciteit" => "buckling + joint eccentricity",
        "wringknik" => "torsional-flexural buckling",
        "slankheid" => "slenderness limit",
        "netto doorsnede" => "net section (bolt holes)",
        "aansluiting (excentrisch)" => "eccentric end connection",
        _ when g.StartsWith("plooi+") => "local + " + GovEn(g[6..]),
        _ => g,
    };

    public static string Method(string m) => m.Contains("knopen") ? "method of joints" : m.Contains("stijf") ? "stiffness method (K u = F)" : m;

    static readonly Dictionary<string, string> ReqNames = new()
    {
        ["Bouwruimte"] = "Build space", ["Vrije ruimte"] = "Free space", ["Opleggingen op de grondplaten"] = "Supports on the base plates",
        ["Last op het lastpunt"] = "Load at the load point", ["Strooklengte"] = "Strip length", ["Draagt de testlast"] = "Carries the test load",
        ["Doorzakking"] = "Deflection", ["model"] = "Model",
    };

    public static string Requirement(string n) => Lang.T(ReqNames.TryGetValue(n, out var s) ? s : n);

    public static string Role(string label)
    {
        string code = new(label.TakeWhile(char.IsLetter).ToArray());
        return Lang.T(Naming.RoleNames.TryGetValue(code, out var r) ? r : "member");
    }

    public static string Family(string fam) => fam switch
    {
        Profielen.FamCHS => "CHS (round tube)", Profielen.FamSHS => "SHS (square hollow)", Profielen.FamRHS => "RHS (rectangular hollow)",
        Profielen.FamKoker => "Sheet box (closed)", Profielen.FamU => "Sheet U (open)", Profielen.FamHoek => "Sheet L (open)",
        Profielen.FamStrip => "Flat strip", Profielen.Fam2L => "2L back to back", Profielen.Fam2U => "2U back to back", _ => fam,
    };
}
