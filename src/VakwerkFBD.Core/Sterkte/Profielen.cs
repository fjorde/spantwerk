using System.Globalization;

namespace VakwerkFBD.Core.Sterkte;

/// <summary>Profiel met doorsnede-eigenschappen in mm, mm2, mm4. Vorm: buis (CHS), koker (SHS/RHS en plaatkoker), U of hoek.</summary>
public class Profiel
{
    public string Naam { get; init; } = "";
    public string Fam { get; init; } = "";
    public string Vorm { get; init; } = "koker";
    public double A { get; init; }
    public double Iy { get; init; }
    public double Iz { get; init; }
    public double Imin { get; init; }
    public double I { get; init; }                 // kleinste traagheidsstraal [mm]
    public double H { get; init; }
    public double B { get; init; }
    public double T { get; init; }
    public double? Aeff { get; init; }             // plaatprofielen: effectieve oppervlakte (plooien)
    public bool Project { get; init; }
    public string? MatKey { get; init; }
    public double Strook { get; init; }            // plaatprofielen: strookbreedte [mm]
    public bool Open { get; init; }
    public bool Ext { get; init; }                 // extra wanddikte (alleen bij 'uitgebreid')
    /// <summary>Number of separate sheet pieces (2 for back-to-back 2L / 2U).</summary>
    public int Pieces { get; init; } = 1;
    public double MassaPerM(Materiaal m) => A * 1e-6 * m.Rho;
    public override string ToString() => Naam;
}

/// <summary>Profieldatabase en doorsnede-eigenschappen, gelijk aan de Python-versie (vwp_section, _build_profiles,
/// _uitgebreide_profielen, vwp_project.maak_profiel/plaatprofielen). Kokers met afgeronde hoeken (EN 10219-2).</summary>
public static class Profielen
{
    public const string FamCHS = "CHS (ronde buis)", FamSHS = "SHS (vierkante koker)", FamRHS = "RHS (rechth. koker)";
    public const string FamKoker = "Plaat koker (gesloten)", FamU = "Plaat U (open)", FamHoek = "Plaat hoek L (open)";
    public const string FamStrip = "Plaat strip (vlak)", Fam2L = "Plaat 2L (rug aan rug)", Fam2U = "Plaat 2U (rug aan rug)";
    public static readonly string[] Families = { FamCHS, FamSHS, FamRHS };
    public static readonly string[] FamiliesGesloten = { FamKoker };
    public static readonly string[] FamiliesAlle = { FamKoker, FamU, FamHoek };
    public const double PlaatNuttigB = 490.0;

    static string G(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ kokers en buizen
    public static (double ro, double ri) TubeRadii(double t)
    {
        double ro = t <= 6.0 ? 2.0 * t : (t <= 10.0 ? 2.5 * t : 3.0 * t);
        return (ro, Math.Max(ro - t, 0.0));
    }

    static double Rad(double deg) => deg * Math.PI / 180.0;

    static List<(double u, double v)> RoundedRect(double b, double h, double r, int n = 48)
    {
        r = Math.Max(Math.Min(Math.Min(r, b / 2.0), h / 2.0), 0.0);
        if (r == 0.0)
            return new List<(double, double)> { (b / 2.0, 0.0), (b / 2.0, h / 2.0), (0.0, h / 2.0), (-b / 2.0, h / 2.0), (-b / 2.0, 0.0),
                                                (-b / 2.0, -h / 2.0), (0.0, -h / 2.0), (b / 2.0, -h / 2.0) };
        var pts = new List<(double u, double v)> { (b / 2.0, 0.0) };
        void Boog(double cx, double cy, double a0, double a1)
        {
            for (int k = 0; k <= n; k++)
            {
                double a = Rad(a0 + (a1 - a0) * k / n);
                pts.Add((cx + r * Math.Cos(a), cy + r * Math.Sin(a)));
            }
        }
        Boog(b / 2.0 - r, h / 2.0 - r, 0, 90);
        pts.Add((0.0, h / 2.0));
        Boog(-b / 2.0 + r, h / 2.0 - r, 90, 180);
        pts.Add((-b / 2.0, 0.0));
        Boog(-b / 2.0 + r, -h / 2.0 + r, 180, 270);
        pts.Add((0.0, -h / 2.0));
        Boog(b / 2.0 - r, -h / 2.0 + r, 270, 360);
        return pts;
    }

    static (double A, double Iy, double Iz) Poly(List<(double u, double v)> pts)
    {
        double A = 0, Iy = 0, Iz = 0;
        int n = pts.Count;
        for (int k = 0; k < n; k++)
        {
            var (u0, v0) = pts[k];
            var (u1, v1) = pts[(k + 1) % n];
            double c = u0 * v1 - u1 * v0;
            A += c;
            Iy += c * (v0 * v0 + v0 * v1 + v1 * v1);
            Iz += c * (u0 * u0 + u0 * u1 + u1 * u1);
        }
        return (A / 2.0, Iy / 12.0, Iz / 12.0);
    }

    /// <summary>A, Iy, Iz van een koker h x b x t met afgeronde hoeken.</summary>
    public static (double A, double Iy, double Iz) Koker(double h, double b, double t)
    {
        var (ro, ri) = TubeRadii(t);
        var o = Poly(RoundedRect(b, h, ro));
        var i = Poly(RoundedRect(b - 2 * t, h - 2 * t, ri));
        return (o.A - i.A, o.Iy - i.Iy, o.Iz - i.Iz);
    }

    public static (double A, double I) Buis(double D, double t)
    {
        double di = D - 2 * t;
        return (Math.PI / 4 * (D * D - di * di), Math.PI / 64 * (Math.Pow(D, 4) - Math.Pow(di, 4)));
    }

    static Profiel Standaard(string naam, string fam, double h, double b, double t, bool ext)
    {
        double A, Iy, Iz;
        if (fam == FamCHS) { (A, Iy) = Buis(h, t); Iz = Iy; }
        else (A, Iy, Iz) = Koker(h, b, t);
        double Imin = Math.Min(Iy, Iz);
        return new Profiel
        {
            Naam = naam, Fam = fam, Vorm = fam == FamCHS ? "buis" : "koker", A = A, Iy = Iy, Iz = Iz, Imin = Imin, I = Math.Sqrt(Imin / A),
            H = h, B = b, T = t, Ext = ext,
        };
    }

    // ------------------------------------------------------------------ plaatprofielen (uit een strook gezet)
    static (double A, double Imax, double Imin) Dunwandig(List<((double x, double y) p, (double x, double y) q)> seg, double t)
    {
        double A = 0, sx = 0, sy = 0;
        foreach (var ((x1, y1), (x2, y2)) in seg)
        {
            double l = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
            A += l * t;
            sx += l * t * (x1 + x2) / 2;
            sy += l * t * (y1 + y2) / 2;
        }
        double cx = sx / A, cy = sy / A;
        double Ixx = 0, Iyy = 0, Ixy = 0;
        foreach (var ((x1, y1), (x2, y2)) in seg)
        {
            double l = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
            double c = (x2 - x1) / l, s = (y2 - y1) / l;
            double mx = (x1 + x2) / 2 - cx, my = (y1 + y2) / 2 - cy;
            double il = t * l * l * l / 12.0, it = l * t * t * t / 12.0, a = l * t;
            Ixx += il * s * s + it * c * c + a * my * my;
            Iyy += il * c * c + it * s * s + a * mx * mx;
            Ixy += (il - it) * c * s + a * mx * my;
        }
        double m = (Ixx + Iyy) / 2, d = Math.Sqrt((Ixx - Iyy) * (Ixx - Iyy) / 4 + Ixy * Ixy);
        return (A, m + d, m - d);
    }

    static double RhoPlooi(double c, double t, double fy, bool buiten)
    {
        double eps = Math.Sqrt(235.0 / fy);
        double k = buiten ? 0.43 : 4.0;
        double lam = (c / t) / (28.4 * eps * Math.Sqrt(k));
        if (buiten) return lam <= 0.748 ? 1.0 : Math.Min(1.0, (lam - 0.188) / (lam * lam));
        return lam <= 0.673 ? 1.0 : Math.Min(1.0, (lam - 0.055 * (3 + 1.0)) / (lam * lam));
    }

    /// <summary>Profiel gezet uit een strook: vorm "koker", "U" of "hoek" (zoals vwp_project.maak_profiel).</summary>
    public static Profiel MaakPlaat(string vorm, double h, double b, double t, Materiaal mat)
    {
        double fy = mat.Fy;
        List<((double, double), (double, double))> seg;
        string fam, naam;
        double strook, verlies;
        bool gesloten;
        if (vorm == "koker")
        {
            seg = new() { ((0, 0), (b - t, 0)), ((b - t, 0), (b - t, h - t)), ((b - t, h - t), (0, h - t)), ((0, h - t), (0, 0)) };
            fam = FamKoker; gesloten = true;
            strook = 2 * ((h - t) + (b - t));
            verlies = 2 * (1 - RhoPlooi(h - 3 * t, t, fy, false)) * (h - 3 * t) * t + 2 * (1 - RhoPlooi(b - 3 * t, t, fy, false)) * (b - 3 * t) * t;
            naam = $"{mat.Code} koker {G(h)}x{G(b)}x{G(t)}";
        }
        else if (vorm == "U")
        {
            seg = new() { ((b - t, 0), (0, 0)), ((0, 0), (0, h - t)), ((0, h - t), (b - t, h - t)) };
            fam = FamU; gesloten = false;
            strook = (h - t) + 2 * (b - t);
            verlies = (1 - RhoPlooi(h - 2 * t, t, fy, false)) * (h - 2 * t) * t + 2 * (1 - RhoPlooi(b - t, t, fy, true)) * (b - t) * t;
            naam = $"{mat.Code} U {G(h)}x{G(b)}x{G(t)}";
        }
        else if (vorm == "strip")
        {
            // flat strip: h = width, b = thickness (shown as w x t)
            double w = h;
            seg = new() { ((0, 0), (w, 0)) };
            fam = FamStrip; gesloten = false;
            strook = w;
            verlies = 0.0;
            b = t;
            naam = $"{mat.Code} strip {G(w)}x{G(t)}";
        }
        else if (vorm == "2L")
        {
            // two equal angles back to back with a gusset gap between the vertical legs
            double a = h, g = GapBackToBack / 2;
            seg = new()
            {
                ((g, a - t), (g, 0)), ((g, 0), (g + a - t, 0)),
                ((-g, a - t), (-g, 0)), ((-g, 0), (-g - (a - t), 0)),
            };
            fam = Fam2L; gesloten = false;
            strook = 2 * (a - t);
            verlies = 4 * (1 - RhoPlooi(a - t, t, fy, true)) * (a - t) * t;
            b = 2 * a + GapBackToBack;
            naam = $"{mat.Code} 2L {G(a)}x{G(a)}x{G(t)}";
        }
        else if (vorm == "2U")
        {
            // two channels back to back (web to web): an I-like section
            double g = GapBackToBack / 2;
            seg = new()
            {
                ((g + b - t, 0), (g, 0)), ((g, 0), (g, h - t)), ((g, h - t), (g + b - t, h - t)),
                ((-g - (b - t), 0), (-g, 0)), ((-g, 0), (-g, h - t)), ((-g, h - t), (-g - (b - t), h - t)),
            };
            fam = Fam2U; gesloten = false;
            strook = (h - t) + 2 * (b - t);
            verlies = 2 * ((1 - RhoPlooi(h - 2 * t, t, fy, false)) * (h - 2 * t) * t + 2 * (1 - RhoPlooi(b - t, t, fy, true)) * (b - t) * t);
            naam = $"{mat.Code} 2U {G(h)}x{G(b)}x{G(t)}";
            b = 2 * b + GapBackToBack;
        }
        else
        {
            double a = h;
            seg = new() { ((0, a - t), (0, 0)), ((0, 0), (a - t, 0)) };
            fam = FamHoek; gesloten = false;
            strook = 2 * (a - t);
            verlies = 2 * (1 - RhoPlooi(a - t, t, fy, true)) * (a - t) * t;
            b = a;
            naam = $"{mat.Code} hoek {G(a)}x{G(a)}x{G(t)}";
        }
        var (A, Imax, Imin) = Dunwandig(seg.Select(s => ((s.Item1.Item1, s.Item1.Item2), (s.Item2.Item1, s.Item2.Item2))).ToList(), t);
        return new Profiel
        {
            Naam = naam, Fam = fam, Vorm = vorm, A = A, Iy = Imax, Iz = Imin, Imin = Imin, I = Math.Sqrt(Imin / A), H = h, B = b, T = t,
            Project = true, MatKey = mat.Naam, Strook = strook, Open = !gesloten, Aeff = Math.Max(A - verlies, 0.2 * A),
            Pieces = vorm == "2L" || vorm == "2U" ? 2 : 1,
        };
    }

    /// <summary>Gap between back-to-back profiles (gusset plate) [mm].</summary>
    public const double GapBackToBack = 2.0;

    static readonly System.Text.RegularExpressions.Regex NameRx =
        new(@"^(?<code>[A-Z]{2}) (?<shape>koker|U|hoek|strip|2L|2U) (?<d>[0-9.]+(?:x[0-9.]+){1,2})$");
    // lock-free cache: the generator looks profiles up by name thousands of times per design on all cores at once
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Profiel> _custom = new();

    /// <summary>Sheet-metal profile of any size (not only the fixed list), e.g. "ST U 30x20x2" or "AL strip 25x2".
    /// Created on demand and cached, so files can store any size the optimizer chose.</summary>
    public static Profiel? Parse(string naam)
    {
        if (_custom.TryGetValue(naam, out var c)) return c;
        var m = NameRx.Match(naam);
        if (!m.Success) return null;
        var mat = Materialen.Alle.FirstOrDefault(x => x.Project && x.Code == m.Groups["code"].Value);
        if (mat is null) return null;
        var d = m.Groups["d"].Value.Split('x').Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        string shape = m.Groups["shape"].Value;
        Profiel? p = shape switch
        {
            "strip" => MaakPlaat("strip", d[0], d[0], d[^1], mat),
            "hoek" or "2L" => MaakPlaat(shape, d[0], d[0], d[^1], mat),
            _ when d.Length == 3 => MaakPlaat(shape, d[0], d[1], d[2], mat),
            _ => null,
        };
        return p is null ? null : _custom.GetOrAdd(naam, p);      // the first one stored wins, so every thread gets the same object
    }

    /// <summary>Make (and cache) a sheet profile so <see cref="Zoek"/> finds it by name.</summary>
    public static Profiel Maak(string vorm, double h, double b, double t, Materiaal mat)
    {
        var p = MaakPlaat(vorm, h, b, t, mat);
        if (_opNaam is not null && _opNaam.TryGetValue(p.Naam, out var vast)) return vast;
        return _custom.GetOrAdd(p.Naam, p);
    }

    static List<Profiel> PlaatProfielen()
    {
        var uit = new List<Profiel>();
        foreach (var mat in Materialen.Alle.Where(m => m.Project))
            foreach (var t in mat.Diktes)
            {
                foreach (var (h, b) in new[] { (15.0, 15.0), (20, 20), (25, 25), (30, 30), (40, 40), (50, 50), (20, 30), (25, 40), (30, 50) })
                    uit.Add(MaakPlaat("koker", h, b, t, mat));
                foreach (var (h, b) in new[] { (20.0, 15.0), (30, 20), (40, 25), (50, 30), (60, 30) })
                    uit.Add(MaakPlaat("U", h, b, t, mat));
                foreach (var a in new[] { 15.0, 20, 25, 30, 40 })
                    uit.Add(MaakPlaat("hoek", a, a, t, mat));
            }
        return uit.Where(p => p.Strook <= PlaatNuttigB + 1e-9).OrderBy(p => p.A).ToList();
    }

    static List<Profiel> Bouw()
    {
        var profs = new List<Profiel>();
        foreach (var (d, t) in new[] { (26.9, 2.3), (33.7, 2.6), (42.4, 2.6), (48.3, 3.2), (60.3, 3.2), (76.1, 3.6), (88.9, 4.0), (101.6, 4.0),
                                       (114.3, 5.0), (139.7, 5.0), (168.3, 6.3), (219.1, 8.0) })
            profs.Add(Standaard($"CHS {G(d)}x{G(t)}", FamCHS, d, d, t, false));
        foreach (var (h, t) in new[] { (30.0, 3.0), (40, 3), (50, 3), (60, 3), (60, 4), (70, 4), (80, 4), (90, 5), (100, 5), (120, 5), (140, 6), (150, 8), (180, 8) })
            profs.Add(Standaard($"SHS {G(h)}x{G(h)}x{G(t)}", FamSHS, h, h, t, false));
        foreach (var (h, b, t) in new[] { (50.0, 30.0, 3.0), (60, 40, 3), (80, 40, 4), (100, 50, 4), (120, 60, 5), (140, 80, 5), (160, 80, 6), (200, 100, 6) })
            profs.Add(Standaard($"RHS {G(h)}x{G(b)}x{G(t)}", FamRHS, h, b, t, false));
        profs = profs.OrderBy(p => p.A).ToList();
        var namen = new HashSet<string>(profs.Select(p => p.Naam));
        void Ext(string naam, string fam, double h, double b, double t)
        {
            if (!namen.Add(naam)) return;
            profs.Add(Standaard(naam, fam, h, b, t, true));
        }
        foreach (var d in new[] { 21.3, 26.9, 33.7, 42.4, 48.3, 60.3, 76.1, 88.9, 101.6, 114.3, 139.7, 168.3, 219.1 })
            foreach (var t in new[] { 1.5, 2.0, 2.6, 3.2, 4.0, 5.0, 6.3, 8.0, 10.0 })
                if ((d / 30.0 <= t && t <= d / 6.0) || (t == 1.5 && d <= 60.3))
                    Ext($"CHS {G(d)}x{G(t)}", FamCHS, d, d, t);
        foreach (var h in new[] { 20.0, 25, 30, 40, 50, 60, 70, 80, 90, 100, 120, 140, 150, 160, 180, 200 })
            foreach (var t in new[] { 1.5, 2.0, 2.5, 3.0, 4.0, 5.0, 6.0, 8.0, 10.0 })
                if (h / 50.0 <= t && t <= h / 6.0)
                    Ext($"SHS {G(h)}x{G(h)}x{G(t)}", FamSHS, h, h, t);
        foreach (var (h, b) in new[] { (40.0, 20.0), (50, 30), (60, 40), (80, 40), (100, 50), (100, 60), (120, 60), (120, 80), (140, 80), (150, 100), (160, 80), (200, 100) })
            foreach (var t in new[] { 1.5, 2.0, 2.5, 3.0, 4.0, 5.0, 6.0, 8.0 })
                if (h / 50.0 <= t && t <= b / 5.0)
                    Ext($"RHS {G(h)}x{G(b)}x{G(t)}", FamRHS, h, b, t);
        profs.AddRange(PlaatProfielen());
        // vaste volgorde, ook bij (bijna) gelijke oppervlakte: zoals Python sort(key=(round(A, 6), naam))
        return profs.OrderBy(p => Project.Templates.PyRound(p.A, 6)).ThenBy(p => p.Naam, StringComparer.Ordinal).ToList();
    }

    static List<Profiel>? _alle;
    static Dictionary<string, Profiel>? _opNaam;

    /// <summary>Alle profielen, gesorteerd op oppervlakte (lichtste eerst).</summary>
    public static IReadOnlyList<Profiel> Alle => _alle ??= Bouw();

    public static Profiel? Zoek(string? naam)
    {
        if (naam is null) return null;
        _opNaam ??= Alle.GroupBy(p => p.Naam).ToDictionary(g => g.Key, g => g.First());     // built once (a race only builds the same index twice)
        return _opNaam.TryGetValue(naam, out var p) ? p : Parse(naam);
    }
}
