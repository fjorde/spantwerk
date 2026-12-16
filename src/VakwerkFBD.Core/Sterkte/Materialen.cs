namespace VakwerkFBD.Core.Sterkte;

/// <summary>Materiaal: fy = vloeigrens, fu = treksterkte, E [N/mm2], rho [kg/m3], alpha/lam0 = knikkromme.
/// Project = plaatmateriaal uit het projectboekje (profielen worden uit een strook gezet).</summary>
public class Materiaal
{
    public string Naam { get; init; } = "";
    public double Fy { get; set; }
    public double Fu { get; set; }
    public double E { get; set; }
    public double Rho { get; init; }
    public double Alpha { get; init; }
    public double Lam0 { get; init; }
    public string Soort { get; init; } = "staal";        // "staal" of "alu"
    public string Kleur { get; init; } = "#4a6fa5";
    public string Opmerking { get; init; } = "";
    public bool Project { get; init; }
    public double[] Diktes { get; init; } = Array.Empty<double>();
    public string Code { get; init; } = "";
    public bool IsAlu => Soort == "alu";
    public override string ToString() => Naam;
}

/// <summary>Materialen, gelijk aan MATERIALS + vwp_project.MATERIALEN van de Python-versie.</summary>
public static class Materialen
{
    public const string AluProject = "Aluminium 1050A-H14 (project)";
    public const string StaalProject = "Staal DC01 (project)";

    public static readonly IReadOnlyList<Materiaal> Alle = new List<Materiaal>
    {
        new() { Naam = "S235 staal (koudgevormd)", Fy = 235, Fu = 360, Soort = "staal", E = 210000, Rho = 7850, Alpha = 0.49, Lam0 = 0.20, Kleur = "#4a6fa5",
                Opmerking = "Standaard constructiestaal, koudgevormde buis (kromme c)" },
        new() { Naam = "S355 staal (koudgevormd)", Fy = 355, Fu = 470, Soort = "staal", E = 210000, Rho = 7850, Alpha = 0.49, Lam0 = 0.20, Kleur = "#2f4f7f",
                Opmerking = "Hogere sterkte, zelfde stijfheid - loont bij trek, niet bij knik" },
        new() { Naam = "S235 staal (warmgewalst)", Fy = 235, Fu = 360, Soort = "staal", E = 210000, Rho = 7850, Alpha = 0.21, Lam0 = 0.20, Kleur = "#5b8bbf",
                Opmerking = "Warmgewalste holle sectie, gunstiger knikkromme a" },
        new() { Naam = "S355 staal (warmgewalst)", Fy = 355, Fu = 470, Soort = "staal", E = 210000, Rho = 7850, Alpha = 0.21, Lam0 = 0.20, Kleur = "#1f3a5f",
                Opmerking = "Beste combinatie sterkte/knik voor zware spanten" },
        new() { Naam = "Aluminium 6082-T6", Fy = 250, Fu = 290, Soort = "alu", E = 70000, Rho = 2700, Alpha = 0.20, Lam0 = 0.10, Kleur = "#9aa5b1",
                Opmerking = "Licht en corrosievast; 3x slapper -> knik maatgevend" },
        new() { Naam = "Aluminium 6063-T6", Fy = 160, Fu = 215, Soort = "alu", E = 70000, Rho = 2700, Alpha = 0.20, Lam0 = 0.10, Kleur = "#b9c2cc",
                Opmerking = "Kasprofielen/goten; lage sterkte, zeer goed extrudeerbaar" },
        new() { Naam = AluProject, Fy = 85, Fu = 105, Soort = "alu", E = 69000, Rho = 2705, Alpha = 0.34, Lam0 = 0.10, Kleur = "#b9c2cc", Project = true,
                Diktes = new[] { 1.0, 1.5, 2.0 }, Code = "AL",
                Opmerking = "Plaat 1000x500, H14: Rp0,2 min. 85, Rm 105-145 N/mm2. Zacht: knik en stuik in de bout maatgevend." },
        new() { Naam = StaalProject, Fy = 200, Fu = 270, Soort = "staal", E = 210000, Rho = 7850, Alpha = 0.49, Lam0 = 0.20, Kleur = "#4a6fa5", Project = true,
                Diktes = new[] { 1.0, 1.5 }, Code = "ST",
                Opmerking = "Koudgewalst DC01 (EN 10130): Re max. 280, Rm 270-410. Ontwerp op Re = 200 (voorzichtig); trekproef geeft de echte waarde." },
    };

    public static Materiaal Get(string naam) => Alle.FirstOrDefault(m => m.Naam == naam) ?? throw new KeyError($"Onbekend materiaal: {naam}");

    public static bool TryGet(string naam, out Materiaal m)
    {
        var x = Alle.FirstOrDefault(y => y.Naam == naam);
        m = x!;
        return x is not null;
    }
}

public class KeyError : Exception { public KeyError(string m) : base(m) { } }
