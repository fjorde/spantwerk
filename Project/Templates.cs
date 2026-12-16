using VakwerkFBD.Core.Model;

namespace VakwerkFBD.Core.Project;

/// <summary>Opbouwfamilie: parameters met hun waarden en een bouwfunctie (gooit een uitzondering als het niet past).</summary>
public record Family(string Name, IReadOnlyList<(string Param, double[] Values)> Space, Func<IReadOnlyDictionary<string, double>, Truss> Build);

/// <summary>Sjablonen, gelijk aan de Python-versie (tpl_warren, tpl_pratt, tpl_howe, tpl_kubo_portaal, tpl_octatube_dak,
/// tpl_mammoet_kraan, project_families, project_sjabloon). Eenheden m en kN.</summary>
public static class Templates
{
    const double G = 9.81;

    public static Truss Warren(double span = 12.0, double hoogte = 2.0, int velden = 4, double q = 10.0)
    {
        var t = new Truss(2) { Title = $"Warren truss {span:0.##} m" };
        double dx = span / velden;
        for (int i = 0; i <= velden; i++) t.AddNode($"O{i + 1}", i * dx, 0.0);
        for (int i = 0; i < velden; i++) t.AddNode($"B{i + 1}", (i + 0.5) * dx, hoogte);
        for (int i = 0; i < velden; i++) t.AddMember($"O{i + 1}", $"O{i + 2}");
        for (int i = 0; i < velden - 1; i++) t.AddMember($"B{i + 1}", $"B{i + 2}");
        for (int i = 0; i < velden; i++)
        {
            t.AddMember($"O{i + 1}", $"B{i + 1}");
            t.AddMember($"B{i + 1}", $"O{i + 2}");
        }
        t.AddSupport("O1", "scharnier");
        t.AddSupport($"O{velden + 1}", "rol-horizontaal");
        for (int i = 0; i < velden; i++) t.AddLoad($"B{i + 1}", 0.0, -q);
        return t;
    }

    public static Truss Pratt(double span = 12.0, double hoogte = 2.0, int velden = 4, double q = 10.0)
    {
        var t = new Truss(2) { Title = $"Pratt truss {span:0.##} m" };
        double dx = span / velden;
        for (int i = 0; i <= velden; i++)
        {
            t.AddNode($"O{i + 1}", i * dx, 0.0);
            t.AddNode($"B{i + 1}", i * dx, hoogte);
        }
        for (int i = 0; i < velden; i++)
        {
            t.AddMember($"O{i + 1}", $"O{i + 2}");
            t.AddMember($"B{i + 1}", $"B{i + 2}");
        }
        for (int i = 0; i <= velden; i++) t.AddMember($"O{i + 1}", $"B{i + 1}");
        double mid = velden / 2.0;
        for (int i = 0; i < velden; i++)
        {
            if (i < mid) t.AddMember($"B{i + 1}", $"O{i + 2}");
            else t.AddMember($"O{i + 1}", $"B{i + 2}");
        }
        t.AddSupport("O1", "scharnier");
        t.AddSupport($"O{velden + 1}", "rol-horizontaal");
        for (int i = 1; i < velden; i++) t.AddLoad($"B{i + 1}", 0.0, -q);
        return t;
    }

    public static Truss Howe(double span = 12.0, double hoogte = 2.0, int velden = 4, double q = 10.0)
    {
        var t = Pratt(span, hoogte, velden, q);
        t.Title = $"Howe truss {span:0.##} m";
        var diag = t.Members.Where(m => Math.Abs(t.P(m.A).X - t.P(m.B).X) > 1e-9 && Math.Abs(t.P(m.A).Y - t.P(m.B).Y) > 1e-9).ToList();
        foreach (var m in diag) t.RemoveMember(m);
        double mid = velden / 2.0;
        for (int i = 0; i < velden; i++)
        {
            if (i < mid) t.AddMember($"O{i + 1}", $"B{i + 2}");
            else t.AddMember($"B{i + 1}", $"O{i + 2}");
        }
        return t;
    }

    public static Truss KuboPortaal(double pallet = 1.2, double span = 1.0, double hOnder = 1.07, double hTop = 1.20, int velden = 2,
                                    double massa = 70.0, int benen = 3, double gat = 0.125, bool open = false,
                                    double yOverBuis = 0)
    {
        var t = new Truss(2) { Title = $"KUBO roof truss {span * 1000:0} mm" };
        double xl = (pallet - span) / 2.0, xr = xl + span, midden = pallet / 2.0;
        int k = Math.Max(1, velden);
        var xs = new List<double>();
        for (int i = 0; i <= k; i++) xs.Add(xl + (midden - gat - xl) * i / k);
        for (int i = 0; i <= k; i++) xs.Add(midden + gat + (xr - midden - gat) * i / k);
        int N = xs.Count - 1;
        for (int i = 0; i < xs.Count; i++)
        {
            t.AddNode($"B{i}", xs[i], hOnder);
            t.AddNode($"T{i}", xs[i], hTop);
        }
        for (int i = 0; i < N; i++)
        {
            t.AddMember($"B{i}", $"B{i + 1}");
            t.AddMember($"T{i}", $"T{i + 1}");
        }
        for (int i = 0; i <= N; i++) t.AddMember($"B{i}", $"T{i}");
        int mid = N / 2;
        for (int i = 0; i < N; i++)
        {
            if (i < mid) t.AddMember($"T{i}", $"B{i + 1}");
            else t.AddMember($"B{i}", $"T{i + 1}");
        }
        t.AddNode("V1", xl, 0.0);
        t.AddNode("V2", xr, 0.0);
        t.AddMember("V1", "B0");
        t.AddMember("V2", $"B{N}");
        t.AddSupport("V1", "scharnier");
        t.AddSupport("V2", "scharnier");
        t.AddNode("V3", 0.0, 0.0);
        t.AddMember("V3", "B0");
        t.AddSupport("V3", "scharnier");
        if (benen >= 4)
        {
            t.AddNode("V4", pallet, 0.0);
            t.AddMember("V4", $"B{N}");
            t.AddSupport("V4", "scharnier");
        }
        if (open)
        {
            // tube inside the truss: no diagonal through it; each half is held against turning by a slanting leg to its top chord
            Design.DesignGenerator.OpenPanel(t, $"B{mid}", $"B{mid + 1}", $"T{mid}", $"T{mid + 1}");
            if (yOverBuis > 0)
                Design.DesignGenerator.StiffenOpenPanel(t, $"B{mid}", $"B{mid + 1}", $"T{mid}", $"T{mid + 1}", $"T{mid - 1}", $"T{mid + 2}", yOverBuis);
            t.AddMember("V3", "T0");
            if (benen >= 4) t.AddMember("V4", $"T{N}");
        }
        double F = massa * G / 1000.0 / 2.0;
        t.AddLoad($"B{mid}", 0.0, -F);
        t.AddLoad($"B{mid + 1}", 0.0, -F);
        return t;
    }

    public static Truss OctatubeDak(double pallet = 1.2, double xLinks = 0.10, double xSteun = 0.875, double xTip = 1.15, double hOnder = 0.75,
                                    double hTop = 1.10, int velden = 3, double massa = 70.0)
    {
        var t = new Truss(2) { Title = $"Octatube roof {xTip * 1000:0} mm, cantilever" };
        int k = Math.Max(1, velden);
        var xs = new List<double>();
        for (int i = 0; i <= k; i++) xs.Add(xLinks + (xSteun - xLinks) * i / k);
        xs.Add(xTip);
        int N = xs.Count - 1;
        for (int i = 0; i < xs.Count; i++)
        {
            t.AddNode($"B{i}", xs[i], hOnder);
            t.AddNode($"T{i}", xs[i], hTop);
        }
        for (int i = 0; i < N; i++)
        {
            t.AddMember($"B{i}", $"B{i + 1}");
            t.AddMember($"T{i}", $"T{i + 1}");
        }
        for (int i = 0; i <= N; i++) t.AddMember($"B{i}", $"T{i}");
        for (int i = 0; i < N; i++)
        {
            if (i % 2 == 0 && i != N - 1) t.AddMember($"B{i}", $"T{i + 1}");
            else t.AddMember($"T{i}", $"B{i + 1}");
        }
        t.AddNode("V1", xLinks, 0.0);
        t.AddNode("V3", 0.0, 0.0);
        t.AddNode("V2", xSteun, 0.0);
        t.AddMember("V1", "B0");
        t.AddMember("V3", "B0");
        t.AddMember("V2", $"B{k}");
        foreach (var v in new[] { "V1", "V2", "V3" }) t.AddSupport(v, "scharnier");
        t.AddLoad($"B{N}", 0.0, -massa * G / 1000.0);
        return t;
    }

    public static Truss MammoetKraan(double basis = 0.25, double hoogte = 0.70, double reikwijdte = 0.50, double jibHoogte = 0.15,
                                     int veldenToren = 3, int veldenJib = 3, double massa = 70.0)
    {
        var t = new Truss(2) { Title = $"Mammoet quay crane {reikwijdte * 1000:0} mm reach" };
        int n = Math.Max(1, veldenToren);
        for (int k = 0; k <= n; k++)
        {
            double y = hoogte * k / n;
            t.AddNode($"L{k}", 0.0, y);
            t.AddNode($"R{k}", basis, y);
        }
        for (int k = 0; k < n; k++)
        {
            t.AddMember($"L{k}", $"L{k + 1}");
            t.AddMember($"R{k}", $"R{k + 1}");
            t.AddMember($"L{k}", $"R{k}");
            if (k % 2 == 0) t.AddMember($"L{k}", $"R{k + 1}");
            else t.AddMember($"R{k}", $"L{k + 1}");
        }
        t.AddMember($"L{n}", $"R{n}");
        int m = Math.Max(1, veldenJib);
        t.AddNode("U0", 0.0, hoogte + jibHoogte);
        t.AddNode("U1", basis, hoogte + jibHoogte);
        t.AddMember($"L{n}", "U0");
        t.AddMember($"R{n}", "U1");
        t.AddMember("U0", "U1");
        t.AddMember($"L{n}", "U1");
        string pb = $"R{n}", pt = "U1";
        for (int i = 0; i < m; i++)
        {
            double x = basis + reikwijdte * (i + 1) / m;
            string j = $"J{i + 1}", w = $"W{i + 1}";
            t.AddNode(j, x, hoogte);
            t.AddNode(w, x, hoogte + jibHoogte);
            t.AddMember(pb, j);
            t.AddMember(pt, w);
            t.AddMember(j, w);
            if (i % 2 == 0) t.AddMember(pt, j); else t.AddMember(pb, w);
            pb = j;
            pt = w;
        }
        t.AddSupport("L0", "scharnier");
        t.AddSupport("R0", "rol-horizontaal");
        t.AddLoad($"J{m}", 0.0, -massa * G / 1000.0);
        return t;
    }

    // ------------------------------------------------------------------ projectfamilies (zoals project_families)
    /// <summary>Afronden zoals Python round(): op de exacte waarde van het getal, bij precies de helft naar even.
    /// (Math.Round(0.9725, 3) geeft 0.972, Python 0.973 omdat 0.9725 als double net iets groter is.)</summary>
    public static double PyRound(double x, int nd)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var d = decimal.Parse(x.ToString("G17", inv), System.Globalization.NumberStyles.Float, inv);
        return (double)Math.Round(d, nd, MidpointRounding.ToEven);
    }

    /// <summary>n gelijk verdeelde waarden van a tot en met b, afgerond op nd decimalen (zoals vwp_projecten.reeks).</summary>
    public static double[] Reeks(double a, double b, int n, int nd = 3)
    {
        if (n <= 1 || Math.Abs(b - a) < 1e-12) return new[] { PyRound(a, nd) };
        return Enumerable.Range(0, n).Select(i => PyRound(a + (b - a) * i / (n - 1), nd)).Distinct().OrderBy(v => v).ToArray();
    }

    static double[] Plus(double basis, IEnumerable<double> d) => d.Select(x => PyRound(basis + x, 3)).Distinct().OrderBy(v => v).ToArray();

    public static List<Family> ProjectFamilies(Requirements e, int grondig = 2)
    {
        int n = grondig switch { 1 => 3, 3 => 6, _ => 4 };
        double P = e.Pallet.Breedte, yMax = e.Bouwruimte.YMax, m = e.Massa;
        var lp = e.Lastpunt;
        var fam = new List<Family>();
        switch (e.Project)
        {
            case "KUBO":
            {
                var vr = e.VrijeRuimtes[0];
                var c = e.Cirkels.Count > 0 ? e.Cirkels[0] : new CircleSpace { X = P / 2, Y = 0.93, D = 0.25 };
                double top = c.Y + c.D / 2.0;
                if (e.TubeInside)
                {
                    double lo = vr.Y1 + 0.006, hi = c.Y - c.D / 2 - 0.006, gat = c.D / 2 + 0.02;
                    if (hi < lo) break;
                    fam.Add(new Family("KUBO-portaal, buis in het spant", new List<(string, double[])>
                    {
                        ("span", Reeks(Math.Max(vr.X1 - vr.X0 + 0.01, P - 2 * 0.24), P - 0.04, n + 1)),
                        ("h_onder", Reeks(lo, hi, n)),
                        ("h_top", Reeks(Design.DesignGenerator.OverTubeHeight(e) + Design.DesignGenerator.KuboMinMember, yMax, n)),
                        ("velden", new double[] { 1, 2, 3, 4 }.Take(Math.Max(2, n)).ToArray()),
                        ("benen", new double[] { 3, 4 }),
                    }, p => KuboPortaal(P, p["span"], p["h_onder"], p["h_top"], (int)p["velden"], m, (int)p["benen"], gat, open: true,
                                        yOverBuis: Design.DesignGenerator.OverTubeHeight(e))));
                    break;
                }
                fam.Add(new Family("KUBO-portaal met tralie", new List<(string, double[])>
                {
                    ("span", Reeks(Math.Max(vr.X1 - vr.X0 + 0.01, P - 2 * 0.24), P - 0.04, n + 1)),
                    ("h_onder", Plus(top, new[] { 0.006, 0.02, 0.04, 0.07, 0.10 }.Take(n + 1))),
                    ("dh", Reeks(0.06, Math.Max(0.07, yMax - top - 0.01), n)),
                    ("velden", new double[] { 1, 2, 3, 4 }.Take(Math.Max(2, n)).ToArray()),
                    ("benen", new double[] { 3, 4 }),
                }, p =>
                {
                    if (p["h_onder"] + p["dh"] > yMax + 1e-9) throw new InvalidOperationException("higher than the build space");
                    return KuboPortaal(P, p["span"], p["h_onder"], p["h_onder"] + p["dh"], (int)p["velden"], m, (int)p["benen"]);
                }));
                break;
            }
            case "Octatube":
            {
                var gp = e.Grondplaten.OrderBy(g => g.X0).ToList();
                double yVrij = e.VrijeRuimtes.Max(r => r.Y1);
                fam.Add(new Family("Dak met overhang (tralie)", new List<(string, double[])>
                {
                    ("x_links", Reeks(0.03, Math.Max(0.035, gp[0].X1 - 0.01), n)),
                    ("x_steun", Reeks(gp[^1].X0 + 0.006, gp[^1].X1 - 0.006, Math.Max(2, n - 1))),
                    ("h_onder", Plus(yVrij, new[] { 0.01, 0.03, 0.06, 0.10, 0.15, 0.20 }.Take(n + 1))),
                    ("dh", Reeks(0.08, Math.Max(0.09, yMax - yVrij - 0.02), n + 1)),
                    ("velden", new double[] { 2, 3, 4, 5 }.Take(Math.Max(2, n)).ToArray()),
                }, p =>
                {
                    if (p["h_onder"] + p["dh"] > yMax + 1e-9) throw new InvalidOperationException("higher than the build space");
                    return OctatubeDak(P, p["x_links"], p["x_steun"], lp.X, p["h_onder"], p["h_onder"] + p["dh"], (int)p["velden"], m);
                }));
                break;
            }
            case "Mammoet":
            {
                var gp = e.Grondplaten[0];
                double basis = gp.X1 - gp.X0;
                fam.Add(new Family("Kraan: toren met uitlegger", new List<(string, double[])>
                {
                    ("hoogte", Reeks(lp.YMin + 0.02, Math.Max(lp.YMin + 0.03, yMax - 0.10), n + 1)),
                    ("jib_hoogte", Reeks(0.08, 0.30, n + 1)),
                    ("velden_toren", new double[] { 2, 3, 4, 5 }.Take(Math.Max(2, n)).ToArray()),
                    ("velden_jib", new double[] { 2, 3, 4, 5 }.Take(Math.Max(2, n)).ToArray()),
                }, p =>
                {
                    if (p["hoogte"] + p["jib_hoogte"] > yMax + 1e-9) throw new InvalidOperationException("higher than the build space");
                    var t = MammoetKraan(basis, p["hoogte"], lp.X - gp.X1, p["jib_hoogte"], (int)p["velden_toren"], (int)p["velden_jib"], m);
                    if (gp.X0 != 0.0)
                        foreach (var kv in t.Nodes.ToList()) t.MoveNode(kv.Key, kv.Value + new Vec3(gp.X0, 0, 0));
                    return t;
                }));
                break;
            }
        }
        return fam;
    }

    /// <summary>Alle combinaties van de parameterruimte, de laatste parameter het snelst (zoals itertools.product).</summary>
    public static IEnumerable<Dictionary<string, double>> Combinations(IReadOnlyList<(string Param, double[] Values)> space)
    {
        var idx = new int[space.Count];
        if (space.Any(s => s.Values.Length == 0)) yield break;
        while (true)
        {
            var d = new Dictionary<string, double>();
            for (int i = 0; i < space.Count; i++) d[space[i].Param] = space[i].Values[idx[i]];
            yield return d;
            int k = space.Count - 1;
            while (k >= 0)
            {
                idx[k]++;
                if (idx[k] < space[k].Values.Length) break;
                idx[k] = 0;
                k--;
            }
            if (k < 0) yield break;
        }
    }

    /// <summary>Startmodel voor een project (zoals project_sjabloon): eerst de middelste waarden, anders de eerste combinatie
    /// die aan de geometrie-eisen voldoet. De eisen gaan mee in het model.</summary>
    public static Truss Project(Requirements e)
    {
        if (e.Eigen)
        {
            // own project: the first regular layout (towers + truss) that meets the requirements, or an empty model
            var t = Design.DesignGenerator.Layouts(e, 1).Select(x => x.Model).FirstOrDefault() ?? new Truss(2);
            t.Eisen = e.Clone();
            t.Title = e.Titel + " (own project)";
            return t;
        }
        if (e.OnBolts)
        {
            // standing on single bolts (KUBO): a generated layout with the free space where the requirements put it (in the
            // middle), a flat truss if there is one
            var lay = Design.DesignGenerator.Layouts(e, 1);
            double x0 = e.VrijeRuimtes.Count > 0 ? e.VrijeRuimtes[0].X0 : 0;
            var t = lay.OrderBy(l => l.Model.Eisen is { VrijeRuimtes.Count: > 0 } r ? Math.Round(Math.Abs(r.VrijeRuimtes[0].X0 - x0), 4) : 0)
                       .ThenBy(l => l.Shape == "flat" ? 0 : 1)
                       .Select(l => l.Model).FirstOrDefault();
            if (t is null) { t = new Truss(2); t.Eisen = e.Clone(); }
            t.Title = e.Titel + " (template with requirements)";
            return t;
        }
        Truss? beste = null;
        var fams = ProjectFamilies(e, 2);
        if (fams.Count > 0)
        {
            var f = fams[0];
            var midden = f.Space.ToDictionary(s => s.Param, s => s.Values[s.Values.Length / 2]);
            foreach (var p in new[] { midden }.Concat(Combinations(f.Space)))
            {
                Truss t;
                try { t = f.Build(p); }
                catch (InvalidOperationException) { continue; }
                if (e.GeometryOk(t)) { beste = t; break; }
            }
        }
        beste ??= new Truss(2);
        beste.Eisen = e.Clone();
        beste.Title = e.Titel + " (template with requirements)";
        return beste;
    }

    public static Truss Project(string naam) => Project(Requirements.Default(naam));
}
