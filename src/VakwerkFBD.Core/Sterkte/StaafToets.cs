using VakwerkFBD.Core.Model;

namespace VakwerkFBD.Core.Sterkte;

public record Gat(int D, double D0, double Tp, int Snedes);

public record Klasse(int Nr, double Aeff, bool Toegestaan, string Tekst);

/// <summary>Uitkomst van de toets van een profiel op een normaalkracht (zoals check_profile in Python).</summary>
public class ToetsResultaat
{
    public Profiel Prof { get; init; } = null!;
    public bool Trek { get; init; }
    public double N { get; init; }
    public double L { get; init; }
    public double Lam { get; init; }
    public double LamBar { get; init; }
    public double Chi { get; init; }
    public bool Toegestaan { get; init; }
    public double Npl { get; init; }
    public double Nb { get; init; }
    public double Ncr { get; init; }
    public double Cap { get; init; }
    public double Util { get; init; }
    public bool LamOk { get; init; }
    public double LamLim { get; init; }
    public bool Ok { get; init; }
    public int KlasseNr { get; init; }
    public double Aeff { get; init; }
    public double Anet { get; init; }
    public double? Nu { get; init; }
    public string Maatgevend { get; init; } = "";
    public string KlasseTekst { get; init; } = "";
    public string Knikvorm { get; init; } = "";
    public double? NcrT { get; init; }
    public double Massa { get; init; }             // kg/m
}

/// <summary>Toets van een staaf (EN 1993-1-1 / EN 1999-1-1 / EN 1993-1-3), gelijk aan check_profile van de Python-versie:
/// trek (vloeien, netto doorsnede, excentrische aansluiting), druk (knik met knikkromme, doorsnedeklasse en plooien,
/// buig-wringknik van open plaatprofielen, excentriciteit in de knoop), slankheidsgrenzen 180 (druk) / 250 (trek).</summary>
public static class StaafToets
{
    public const double GammaM0 = 1.0, GammaM1 = 1.0, GammaM2Net = 1.25, GammaM2 = 1.25;
    public const double LambdaMaxDruk = 180.0, LambdaMaxTrek = 250.0;
    public const bool KokerPlat = false;
    /// <summary>Kracht [kN] waaronder een staaf als nulstaaf geldt (getoetst als drukstaaf), gelijk aan N_NUL in Python.</summary>
    public const double NNul = 1e-9;

    public static double BucklingChi(double lamBar, double alpha, double lam0 = 0.2)
    {
        if (lamBar <= lam0) return 1.0;
        double phi = 0.5 * (1.0 + alpha * (lamBar - lam0) + lamBar * lamBar);
        double chi = 1.0 / (phi + Math.Sqrt(Math.Max(phi * phi - lamBar * lamBar, 0.0)));
        return Math.Min(chi, 1.0);
    }

    /// <summary>Doorsnedeklasse bij druk en effectieve oppervlakte (vwp_section.doorsnede_klasse).</summary>
    public static Klasse DoorsnedeKlasse(Profiel p, Materiaal mat)
    {
        double A = p.A, t = p.T;
        if (p.Project || p.Aeff is not null || t == 0)
        {
            double ae = p.Aeff ?? A;
            return new Klasse(ae < A - 1e-9 ? 4 : 3, ae, true, "projectprofiel");
        }
        bool rond = p.Fam.StartsWith("CHS");
        double fy = mat.Fy;
        if (mat.IsAlu)
        {
            double eps = Math.Sqrt(250.0 / fy);
            var grenzen = new[] { 11 * eps, 16 * eps, 22 * eps };
            var delen = new List<(double bt, double Adeel)>();
            if (rond) delen.Add((3.0 * Math.Sqrt(p.H / t), A));
            else
            {
                var hw = ((p.H - 2 * t) / t, (p.H - 2 * t) * t);
                var bw = ((p.B - 2 * t) / t, (p.B - 2 * t) * t);
                delen.AddRange(new[] { hw, hw, bw, bw });
            }
            int ks = 1;
            double Aeff = A;
            foreach (var (bt, Adeel) in delen)
            {
                int k = bt <= grenzen[0] ? 1 : bt <= grenzen[1] ? 2 : bt <= grenzen[2] ? 3 : 4;
                ks = Math.Max(ks, k);
                if (k == 4)
                {
                    if (rond) return new Klasse(4, A, false, $"buis klasse 4 (beta={bt:0.0} > {grenzen[2]:0.0}): niet toegelaten");
                    double x = bt / eps;
                    double rho = Math.Min(1.0, 32.0 / x - 220.0 / (x * x));
                    Aeff -= (1.0 - rho) * Adeel;
                }
            }
            return new Klasse(ks, Aeff, true, $"klasse {ks}" + (ks == 4 ? $", Aeff/A = {Aeff / A:0.00}" : ""));
        }
        double e = Math.Sqrt(235.0 / fy);
        if (rond)
        {
            double dt = p.H / t;
            int k = dt <= 50 * e * e ? 1 : dt <= 70 * e * e ? 2 : dt <= 90 * e * e ? 3 : 4;
            if (k == 4) return new Klasse(4, A, false, $"buis klasse 4 (d/t={dt:0} > {90 * e * e:0}): EN 1993-1-6 nodig, niet toegelaten");
            return new Klasse(k, A, true, $"klasse {k}");
        }
        int kls = 1;
        double Ae = A;
        foreach (var maat in new[] { p.H, p.H, p.B, p.B })
        {
            double c = maat - 3 * t, ct = c / t;
            int k = ct <= 33 * e ? 1 : ct <= 38 * e ? 2 : ct <= 42 * e ? 3 : 4;
            kls = Math.Max(kls, k);
            if (k == 4)
            {
                double lp = ct / (28.4 * e * 2.0);
                double rho = lp > 0.673 ? Math.Min(1.0, (lp - 0.22) / (lp * lp)) : 1.0;
                Ae -= (1.0 - rho) * c * t;
            }
        }
        return new Klasse(kls, Ae, true, $"klasse {kls}" + (kls == 4 ? $", Aeff/A = {Ae / A:0.00}" : ""));
    }

    public static double NettoOppervlak(Profiel p, Gat? gat)
    {
        if (gat is null || p.T == 0) return p.A;
        double af = 2.0 * gat.D0 * p.T;
        if (gat.Snedes == 2) af += 2.0 * (gat.Tp + 2.0) * p.T;
        return Math.Max(p.A - af, 0.0);
    }

    // ------------------------------------------------------------------ open plaatprofielen
    public record Torsie(double It, double Iw, double Y0, double ISym, double I02);

    public static Torsie? TorsieEigenschappen(Profiel p)
    {
        double t = p.T, h = p.H, b = p.B, It, Iw, y0, Isym;
        if (p.Vorm == "hoek")
        {
            double a = h - t;
            It = 2 * a * t * t * t / 3;
            Iw = 0.0;
            y0 = a * Math.Sqrt(2) / 4;
            Isym = p.Iy;
        }
        else if (p.Vorm == "U")
        {
            double hw = h - t, bf = b - t;
            It = (hw + 2 * bf) * t * t * t / 3;
            double e = 3 * bf * bf / (6 * bf + hw);
            double xc = bf * bf / (2 * bf + hw);
            y0 = xc + e;
            Iw = t * bf * bf * bf * hw * hw * (3 * bf + 2 * hw) / (12 * (6 * bf + hw));
            Isym = t * hw * hw * hw / 12 + 2 * bf * t * (hw / 2) * (hw / 2);
        }
        else return null;
        double i02 = (p.Iy + p.Iz) / p.A + y0 * y0;
        return new Torsie(It, Iw, y0, Isym, i02);
    }

    /// <summary>Ncr,T en Ncr,TF [kN] (EN 1993-1-3 6.2.3), of null voor gesloten profielen.</summary>
    public static (double NcrT, double NcrTF)? Wringknik(Profiel p, double E, double Lmm, double nu = 0.3)
    {
        var te = TorsieEigenschappen(p);
        if (te is null || Lmm <= 0) return null;
        double G = E / (2 * (1 + nu));
        double NcrT = (G * te.It + Math.PI * Math.PI * E * te.Iw / (Lmm * Lmm)) / te.I02 / 1000.0;
        double Ncry = Math.PI * Math.PI * E * te.ISym / (Lmm * Lmm) / 1000.0;
        double beta = 1 - te.Y0 * te.Y0 / te.I02;
        double r = NcrT / Ncry;
        double NcrTF = Ncry / (2 * beta) * (1 + r - Math.Sqrt((1 - r) * (1 - r) + 4 * (te.Y0 * te.Y0 / te.I02) * r));
        return (NcrT, NcrTF);
    }

    public static (double e, double W) Excentriciteit(Profiel p, double? tp = null)
    {
        double t = p.T, h = p.H, b = p.B, tpp = tp ?? t;
        if (p.Vorm == "hoek")
        {
            double a = h - t, yb = a / 4;
            double I = t * a * a * a / 12 + a * t * (a / 2 - yb) * (a / 2 - yb) + a * t * yb * yb;
            return (yb + t / 2 + tpp / 2, I / (a - yb + t / 2));
        }
        if (p.Vorm == "U")
        {
            double hw = h - t, bf = b - t;
            double xb = bf * bf / (2 * bf + hw);
            double I = hw * t * xb * xb + 2 * (t * bf * bf * bf / 12 + bf * t * (bf / 2 - xb) * (bf / 2 - xb));
            return (xb + t / 2 + tpp / 2, I / (bf - xb + t / 2));
        }
        if (p.Vorm == "koker")
        {
            double I = Math.Min(p.Iy, p.Iz);
            return KokerPlat ? (t + tpp / 2, I / (b / 2)) : (b / 2 + tpp / 2, I / (b / 2));
        }
        if (p.Vorm == "strip")
        {
            // flat strip bolted flat against a gusset: bending about the weak axis, lever arm t/2 + tp/2
            return (t / 2 + tpp / 2, p.Imin / (t / 2));
        }
        return (0.0, 1.0);
    }

    public static double DrukMetExcentriciteit(double Nb, double Ncr, double e, double W, double fy)
    {
        if (e <= 0 || Nb <= 0) return Nb;
        double lo = 0.0, hi = Math.Min(Nb, 0.999 * Ncr);
        for (int k = 0; k < 60; k++)
        {
            double N = (lo + hi) / 2;
            double u = N / Nb + N * 1000.0 * e / (W * fy * Math.Max(1 - N / Ncr, 1e-9));
            if (u <= 1.0) lo = N; else hi = N;
        }
        return lo;
    }

    public static double? AansluitingExcentrisch(Profiel p, int d, int n, double fu)
    {
        double t = p.T, h = p.H, d0 = d + 1.0;
        if (p.Vorm == "hoek")
        {
            double Anet = p.A - d0 * t;
            double p1 = Math.Max(2.2 * d0, 3.0 * (d0 - 0.5));
            if (n <= 1)
            {
                double e2 = (h - t) / 2;
                return 2.0 * Math.Max(e2 - 0.5 * d0, 0.0) * t * fu / GammaM2 / 1000.0;
            }
            double beta = n == 2 ? 0.4 + 0.3 * Math.Min(Math.Max((p1 - 2.5 * d0) / (2.5 * d0), 0.0), 1.0)
                                 : 0.5 + 0.2 * Math.Min(Math.Max((p1 - 2.5 * d0) / (2.5 * d0), 0.0), 1.0);
            return beta * Anet * fu / GammaM2 / 1000.0;
        }
        if (p.Vorm == "U")
        {
            double Alijf = (h - t) * t, Afl = p.A - Alijf;
            double Aeff = Alijf - d0 * t + 0.5 * Afl;
            return 0.9 * Aeff * fu / GammaM2 / 1000.0;
        }
        if (p.Vorm == "strip")
            return 0.9 * Math.Max(p.H - d0, 0.0) * t * fu / GammaM2 / 1000.0;
        if (p.Vorm == "2L" || p.Vorm == "2U")
            return 0.9 * Math.Max(p.A - 2 * d0 * t, 0.0) * fu / GammaM2 / 1000.0;
        return null;
    }

    // ------------------------------------------------------------------ toets
    /// <summary>Toetst profiel p op N [kN] (trek +) over lengte L [m]. nBouten/dBout: aansluiting van plaatprofielen.</summary>
    /// <param name="extraExc">Extra joint eccentricity [mm] on top of the profile's own (robustness analysis of imperfect joints; 0 = none).</param>
    public static ToetsResultaat Toets(Profiel p, Materiaal mat, double N, double L, double beta = 1.0, Gat? gat = null, int nBouten = 2, int dBout = 4,
                                       double extraExc = 0)
    {
        double fy = mat.Fy, E = mat.E, A = p.A, i = p.I;
        bool trek = N > NNul;                      // nulstaaf (rekenruis +/- 1e-15) telt als druk: veilige kant (slankheid 180)
        var kl = DoorsnedeKlasse(p, mat);
        double Ac = trek ? A : (p.Aeff ?? kl.Aeff);
        double Lcr = beta * L * 1000.0;
        double lam = i > 0 ? Lcr / i : 1e9;
        double lam1 = E > 0 ? Math.PI * Math.Sqrt(E / fy) : 1.0;
        double lamBar = (lam1 > 0 ? lam / lam1 : 1e9) * Math.Sqrt(Ac / A);
        double Npl = Ac * fy / GammaM0 / 1000.0;
        double chi = BucklingChi(lamBar, mat.Alpha, mat.Lam0);
        double Nb = chi * Ac * fy / GammaM1 / 1000.0;
        double Ncr = Lcr > 0 ? Math.PI * Math.PI * E * p.Imin / (Lcr * Lcr) / 1000.0 : 1e9;
        double? NbT = null, chiT = null, NcrT = null;
        if (!trek && p.Project && (p.Vorm == "U" || p.Vorm == "hoek"))
        {
            var wk = Wringknik(p, E, Lcr, E < 100000 ? 0.33 : 0.3);
            if (wk.HasValue)
            {
                var (nt, ntf) = wk.Value;
                double ncrT = Math.Min(nt, ntf);
                NcrT = ncrT;
                double lamT = Math.Sqrt(Ac * fy / 1000.0 / Math.Max(ncrT, 1e-9));
                chiT = BucklingChi(lamT, Math.Max(mat.Alpha, 0.34), mat.Lam0);
                NbT = chiT * Ac * fy / GammaM1 / 1000.0;
            }
        }
        string knikvorm = "knik";
        if (!trek && p.Project && (p.Vorm == "U" || p.Vorm == "hoek" || p.Vorm == "koker" || p.Vorm == "strip"))
        {
            if (p.Vorm == "hoek" && nBouten >= 2)
            {
                double lamEff = 0.35 + 0.7 * lamBar;
                double chiE = BucklingChi(lamEff, mat.Alpha, mat.Lam0);
                Nb = chiE * Ac * fy / GammaM1 / 1000.0;
                chi = chiE;
                knikvorm = "knik (BB.1.2)";
            }
            else
            {
                var (eExc, wExc) = Excentriciteit(p);
                double NbE = DrukMetExcentriciteit(Nb, Ncr, eExc, wExc, fy);
                if (NbE < Nb - 1e-12)
                {
                    chi = chi * NbE / Math.Max(Nb, 1e-12);
                    Nb = NbE;
                    knikvorm = "knik + excentriciteit";
                }
            }
        }
        if (!trek && extraExc > 0)
        {
            // imperfect joint: the force enters off the member axis by extraExc -> extra bending about the weak axis
            double c = Math.Max(Math.Min(p.H, p.Vorm == "strip" ? p.T : p.B) / 2, p.T / 2);
            double NbE = DrukMetExcentriciteit(Nb, Ncr, extraExc, p.Imin / Math.Max(c, 1e-9), fy);
            if (NbE < Nb - 1e-12) { chi = chi * NbE / Math.Max(Nb, 1e-12); Nb = NbE; }
        }
        if (NbT is double nbt && nbt < Nb)
        {
            Nb = nbt;
            chi = chiT!.Value;
            knikvorm = "wringknik";
        }
        double Anet = A;
        double? Nu = null;
        if (trek && gat is not null && mat.Fu > 0 && !mat.Project)
        {
            Anet = NettoOppervlak(p, gat);
            Nu = 0.9 * Anet * mat.Fu / GammaM2Net / 1000.0;
        }
        else if (trek && p.Project && (p.Vorm is "U" or "hoek" or "strip" or "2L" or "2U") && mat.Fu > 0)
            Nu = AansluitingExcentrisch(p, dBout, nBouten, mat.Fu);
        double cap = trek ? (Nu is double nu ? Math.Min(Npl, nu) : Npl) : Nb;
        string maatg;
        if (trek)
            maatg = Nu is double nu2 && nu2 < Npl ? (p.Project ? "aansluiting (excentrisch)" : "netto doorsnede") : "vloei";
        else
            maatg = chi < 1.0 ? (kl.Nr == 4 ? "plooi+" : "") + knikvorm : (kl.Nr == 4 ? "plooien" : "vloei");
        double util = cap > 0 ? Math.Abs(N) / cap : 9.99;
        double lamLim = trek ? LambdaMaxTrek : LambdaMaxDruk;
        if (lam >= 0.9 * lamLim && util < 0.5) maatg = "slankheid";
        bool toegestaan = kl.Toegestaan || trek;
        return new ToetsResultaat
        {
            Prof = p, Trek = trek, N = N, L = L, Lam = lam, LamBar = lamBar, Chi = chi, Toegestaan = toegestaan, Npl = Npl, Nb = Nb, Ncr = Ncr,
            Cap = cap, Util = util, LamOk = lam <= lamLim, LamLim = lamLim, Ok = util <= 1.0 && lam <= lamLim && toegestaan,
            KlasseNr = kl.Nr, Aeff = Ac, Anet = Anet, Nu = Nu, Maatgevend = maatg, KlasseTekst = kl.Tekst, Knikvorm = knikvorm, NcrT = NcrT,
            Massa = p.A * 1e-6 * mat.Rho,
        };
    }

    public static bool Toegestaan(Profiel p, Materiaal mat, IEnumerable<string> families, bool uitgebreid = false)
    {
        if (!families.Contains(p.Fam) || p.Project != mat.Project) return false;
        if (p.MatKey is not null && p.MatKey != mat.Naam) return false;
        return uitgebreid || !p.Ext;
    }

    /// <summary>Lichtste profiel dat voldoet, of null.</summary>
    public static ToetsResultaat? Kies(Materiaal mat, double N, double L, double beta, IReadOnlyCollection<string> families, double utilMax, Gat? gat, bool uitgebreid)
    {
        ToetsResultaat? beste = null;
        foreach (var p in Profielen.Alle)
        {
            if (!Toegestaan(p, mat, families, uitgebreid)) continue;
            var r = Toets(p, mat, N, L, beta, gat);
            if (r.Util <= utilMax && r.LamOk && r.Toegestaan && (beste is null || r.Massa < beste.Massa * (1 - 1e-9))) beste = r;
        }
        return beste;
    }

    /// <summary>Gatafname uit de boutinstellingen van de Python-versie (kleinste bout M10, knoopplaat 8 mm, gesleufde buis).</summary>
    public static Gat? GatStandaard(Materiaal mat) => mat.Project ? null : new Gat(10, 11.0, 8.0, 2);
}

public record AdviesRij(Member Mem, double N, double L, ToetsResultaat? Res);

public class Advies
{
    public Materiaal Mat { get; init; } = null!;
    public List<AdviesRij> Rijen { get; } = new();
    public double Totaal { get; set; }                  // kg
    public Profiel? Uniform { get; set; }
    public double? UniformMassa { get; set; }
    public List<Member> Ontbreekt { get; } = new();
    public string[] Families { get; init; } = Array.Empty<string>();
    public double Beta { get; init; } = 1.0;
    public bool Uitgebreid { get; init; }
}

/// <summary>Materiaaladvies (F6): per staaf het lichtste passende profiel en een uniform profiel voor alle staven.</summary>
public static class MateriaalAdvies
{
    public static Advies Bereken(Truss t, IReadOnlyDictionary<Member, double> krachten, Materiaal mat, IEnumerable<string>? families = null,
                                 double beta = 1.0, double utilMax = 1.0, bool uitgebreid = false, bool zetProfielen = true)
    {
        var fams = (families ?? Array.Empty<string>()).ToArray();
        if (mat.Project) fams = fams.Length > 0 && fams.All(f => f.StartsWith("Plaat")) ? fams : Profielen.FamiliesGesloten;
        else if (fams.Length == 0 || fams.Any(f => f.StartsWith("Plaat"))) fams = Profielen.Families;
        var gat = StaafToets.GatStandaard(mat);
        var adv = new Advies { Mat = mat, Families = fams, Beta = beta, Uitgebreid = uitgebreid };
        foreach (var m in t.Members)
        {
            double L = t.Length(m);
            double N = krachten.TryGetValue(m, out var n) ? n : 0.0;
            var r = StaafToets.Kies(mat, N, L, beta, fams, utilMax, gat, uitgebreid);
            adv.Rijen.Add(new AdviesRij(m, N, L, r));
            if (r is null) adv.Ontbreekt.Add(m);
            else
            {
                adv.Totaal += r.Massa * L;
                if (zetProfielen) t.Profiles[m] = r.Prof.Naam;
            }
        }
        foreach (var p in Profielen.Alle)
        {
            if (!StaafToets.Toegestaan(p, mat, fams, uitgebreid)) continue;
            bool ok = true;
            foreach (var m in t.Members)
            {
                var c = StaafToets.Toets(p, mat, krachten.TryGetValue(m, out var n) ? n : 0.0, t.Length(m), beta, gat);
                if (c.Util > utilMax || !c.LamOk || !c.Toegestaan) { ok = false; break; }
            }
            if (ok) { adv.Uniform = p; break; }
        }
        if (adv.Uniform is not null) adv.UniformMassa = adv.Uniform.A * 1e-6 * mat.Rho * t.Members.Sum(m => t.Length(m));
        return adv;
    }

    /// <summary>Toets van de huidige profielkeuze (t.Profiles) met dit materiaal, voor de tabel.</summary>
    public static Advies Toets(Truss t, IReadOnlyDictionary<Member, double> krachten, Materiaal mat, double beta = 1.0)
    {
        var gat = StaafToets.GatStandaard(mat);
        var adv = new Advies { Mat = mat, Beta = beta };
        foreach (var m in t.Members)
        {
            double L = t.Length(m);
            double N = krachten.TryGetValue(m, out var n) ? n : 0.0;
            var p = t.Profiles.TryGetValue(m, out var naam) ? Profielen.Zoek(naam) : null;
            var r = p is null ? null : StaafToets.Toets(p, MateriaalVan(p, mat), N, L, beta, gat);
            adv.Rijen.Add(new AdviesRij(m, N, L, r));
            if (r is null) adv.Ontbreekt.Add(m); else adv.Totaal += r.Massa * L;
        }
        return adv;
    }

    /// <summary>Materiaal van een plaatprofiel (staal of aluminium), anders het gekozen materiaal.</summary>
    public static Materiaal MateriaalVan(Profiel p, Materiaal standaard) =>
        p.MatKey is not null && Materialen.TryGet(p.MatKey, out var m) ? m : standaard;
}
