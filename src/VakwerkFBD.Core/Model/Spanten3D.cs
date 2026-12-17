using System.Globalization;

namespace VakwerkFBD.Core.Model;

public record Spanten3DInfo(int Gordingen, int Verband, bool Stabiel, string Tekst);

/// <summary>2D-spant naar 3D: meerdere spanten achter elkaar (in y), met gordingen en het minimale verband zodat het geheel
/// stabiel en statisch bepaald is. Gelijk aan spanten_naar_3d / vul_aan_tot_bepaald van de Python-versie.</summary>
public static class Spanten3D
{
    /// <summary>"4" of "4; 4,5; 4" -> lijst met aantal-1 afstanden [m]. Een enkele waarde geldt voor alle velden.</summary>
    public static List<double> ParseStappen(string tekst, int aantal)
    {
        var t = tekst.Trim();
        var delen = (t.Contains(';') ? t.Split(';') : t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                    .Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        var w = new List<double>();
        foreach (var d in delen)
        {
            if (!double.TryParse(d.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                throw new ArgumentException("Distances unreadable: use for example 4 or 4; 4.5; 4.");
            w.Add(v);
        }
        if (w.Count == 0 || w.Any(x => x <= 0)) throw new ArgumentException("Distances between trusses must be greater than 0.");
        if (w.Count == 1) w = Enumerable.Repeat(w[0], aantal - 1).ToList();
        if (w.Count != aantal - 1) throw new ArgumentException($"Give 1 distance or {aantal - 1} distances separated by ';'.");
        return w;
    }

    /// <summary>Knopen op de bovenrand (geen staaf erboven) en onderrand (geen staaf eronder), gesorteerd op x.</summary>
    public static (List<string> boven, List<string> onder) BovenOnder(Truss t2, double tol = 1e-6)
    {
        double ZOp(Member m, double x, bool hoog)
        {
            var a = t2.P(m.A);
            var b = t2.P(m.B);
            if (Math.Abs(b.X - a.X) < tol) return hoog ? Math.Max(a.Y, b.Y) : Math.Min(a.Y, b.Y);
            return a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X);
        }
        var boven = new List<string>();
        var onder = new List<string>();
        foreach (var kv in t2.Nodes)
        {
            double x = kv.Value.X, z = kv.Value.Y;
            bool heeftBoven = false, heeftOnder = false;
            foreach (var m in t2.Members)
            {
                double xa = t2.P(m.A).X, xb = t2.P(m.B).X;
                if (!(Math.Min(xa, xb) - tol <= x && x <= Math.Max(xa, xb) + tol)) continue;
                if (ZOp(m, x, true) > z + tol) heeftBoven = true;
                if (ZOp(m, x, false) < z - tol) heeftOnder = true;
            }
            if (!heeftBoven) boven.Add(kv.Key);
            if (!heeftOnder) onder.Add(kv.Key);
        }
        List<string> Sorteer(List<string> l) => l.OrderBy(n => t2.P(n).X).ThenBy(n => t2.P(n).Y).ToList();
        return (Sorteer(boven), Sorteer(onder));
    }

    static string Naam(string nm, int k) => k == 0 ? nm : $"{nm}_{k}";

    public static (Truss model, Spanten3DInfo info) Maak(Truss t2, int aantal, IList<double> stappen, bool verband = true)
    {
        if (t2.Dim != 2) throw new ArgumentException("Only a 2D truss can be converted to 3D.");
        if (aantal < 2) throw new ArgumentException("Number of trusses must be at least 2.");
        if (stappen.Count != aantal - 1) throw new ArgumentException("Number of distances must be number of trusses - 1.");
        var (boven, onder) = BovenOnder(t2);
        var ys = new List<double> { 0.0 };
        foreach (var st in stappen) ys.Add(ys[^1] + st);
        var uit = new Truss(3) { Title = $"{t2.Title} x{aantal} (3D)", ForceUnit = t2.ForceUnit, Eisen = t2.Eisen?.Clone() };
        for (int k = 0; k < aantal; k++)
        {
            foreach (var kv in t2.Nodes) uit.AddNode(Naam(kv.Key, k), kv.Value.X, ys[k], kv.Value.Y);
            foreach (var m in t2.Members) uit.AddMember(Naam(m.A, k), Naam(m.B, k));
            foreach (var kv in t2.Loads) uit.AddLoad(Naam(kv.Key, k), kv.Value.X, 0.0, kv.Value.Y);
        }
        var sup = t2.SupportsByNode.Keys.OrderBy(n => t2.P(n).X).ToList();
        for (int k = 0; k < aantal; k++)
            for (int j = 0; j < sup.Count; j++)
            {
                string typ = k > 0 ? "rol-vlak" : j == 0 ? "kogel" : j == sup.Count - 1 ? "rol-lijn-X" : "rol-vlak";
                uit.AddSupport(Naam(sup[j], k), typ);
            }
        if (!verband)
            return (uit, new Spanten3DInfo(0, 0, false, "Only the trusses were placed; add purlins and bracing yourself."));

        var bovenSet = new HashSet<string>(boven);
        var onderSet = new HashSet<string>(onder);
        var web = t2.Members.Where(m => !(bovenSet.Contains(m.A) && bovenSet.Contains(m.B)) && !(onderSet.Contains(m.A) && onderSet.Contains(m.B))).ToList();
        var velden = Enumerable.Range(0, aantal - 1).ToList();
        var volgorde = velden.OrderBy(k => Math.Min(k, aantal - 2 - k)).ToList();      // eindvelden eerst (stabiel sorteren)
        var kand = new List<(string soort, string a, string b)>();
        foreach (int k in velden)
            foreach (var nm in boven) kand.Add(("gording", Naam(nm, k), Naam(nm, k + 1)));
        foreach (int k in velden)
            foreach (var nm in onder)
                if (!bovenSet.Contains(nm)) kand.Add(("gording", Naam(nm, k), Naam(nm, k + 1)));
        // cross bracing in the outline panels: only between outline nodes that a member joins (a chord member), or that lie at the
        // same height (e.g. two supports on the floor). Consecutive outline nodes by x are not always neighbours: with tower legs
        // the bottom outline runs from the foot of a leg up to the bottom chord, and a brace there crosses the whole structure.
        var staafPaar = new HashSet<(string, string)>(t2.Members.SelectMany(m => new[] { (m.A, m.B), (m.B, m.A) }));
        bool Rand(string a, string b) => staafPaar.Contains((a, b)) || Math.Abs(t2.P(a).Y - t2.P(b).Y) < 1e-6;
        foreach (var rij in new[] { boven, onder })
            foreach (int k in volgorde)
                for (int i = 0; i + 1 < rij.Count; i++)
                {
                    if (!Rand(rij[i], rij[i + 1])) continue;
                    kand.Add(("verband", Naam(rij[i], k), Naam(rij[i + 1], k + 1)));
                    kand.Add(("verband", Naam(rij[i + 1], k), Naam(rij[i], k + 1)));
                }
        foreach (int k in volgorde)
            foreach (var m in web)
            {
                kand.Add(("verband", Naam(m.A, k), Naam(m.B, k + 1)));
                kand.Add(("verband", Naam(m.B, k), Naam(m.A, k + 1)));
            }
        // floor bracing between neighbouring supports at the same height (a leg foot on a roller is otherwise free to swing)
        foreach (int k in volgorde)
            for (int j = 0; j + 1 < sup.Count; j++)
                if (Math.Abs(t2.P(sup[j]).Y - t2.P(sup[j + 1]).Y) < 1e-6)
                {
                    kand.Add(("verband", Naam(sup[j], k), Naam(sup[j + 1], k + 1)));
                    kand.Add(("verband", Naam(sup[j + 1], k), Naam(sup[j], k + 1)));
                }
        // last resort, only used where the above leave a mechanism (e.g. the inner nodes of tower legs): a purlin at every other
        // node and a brace along every chord member that is not yet a candidate
        foreach (int k in velden)
            foreach (var nm in t2.NodeNames)
                if (!bovenSet.Contains(nm) && !onderSet.Contains(nm)) kand.Add(("gording", Naam(nm, k), Naam(nm, k + 1)));
        foreach (int k in volgorde)
            foreach (var m in t2.Members.Except(web))
            {
                kand.Add(("verband", Naam(m.A, k), Naam(m.B, k + 1)));
                kand.Add(("verband", Naam(m.B, k), Naam(m.A, k + 1)));
            }
        // with project requirements: no purlin or brace through a free space or the load shape (e.g. KUBO walls right against the free space)
        if (uit.Eisen is not null) kand = kand.Where(c => !uit.HasNode(c.a) || !uit.HasNode(c.b) || AutoMembers.Allowed(uit, c.a, c.b)).ToList();
        var (g, v, volledig) = VulAanTotBepaald(uit, kand);
        var det = uit.GetDeterminacy();
        // stable = no mechanism (full rank). A statically indeterminate 3D model is stable too: with tower legs the trusses
        // themselves are already indeterminate, and the purlins and bracing only make the whole determinate on top of that.
        bool stabiel = volledig;
        string tekst = $"{aantal} trusses, {g} purlins, {v} bracing members. {det.Text}.";
        if (!stabiel) tekst += " Not all nodes could be stabilised: add bracing yourself.";
        else if (det.Degree > 0) tekst += " Stable: the extra members are in the trusses themselves (they are already statically indeterminate in 2D).";
        return (uit, new Spanten3DInfo(g, v, stabiel, tekst));
    }

    /// <summary>Voegt kandidaat-staven toe als ze lineair onafhankelijk zijn van wat er al is (staven en opleggingen),
    /// tot het stelsel vol rang heeft (statisch bepaald). Gram-Schmidt, twee keer orthogonaliseren.</summary>
    public static (int gordingen, int verband, bool volledig) VulAanTotBepaald(Truss t, IEnumerable<(string soort, string a, string b)> kandidaten)
    {
        var idx = new Dictionary<string, int>();
        for (int i = 0; i < t.NodeNames.Count; i++) idx[t.NodeNames[i]] = i;
        int N = 3 * t.NodeCount;
        var basis = new List<double[]>();

        double[] Staaf(string a, string b)
        {
            var c = new double[N];
            var u = t.Unit(a, b);
            for (int k = 0; k < 3; k++) { c[3 * idx[a] + k] = u[k]; c[3 * idx[b] + k] = -u[k]; }
            return c;
        }
        static double Norm(double[] x) => Math.Sqrt(x.Sum(v => v * v));
        bool Probeer(double[] c)
        {
            var r = (double[])c.Clone();
            for (int herhaal = 0; herhaal < 2; herhaal++)
                foreach (var q in basis)
                {
                    double d = 0;
                    for (int i = 0; i < N; i++) d += q[i] * r[i];
                    if (d == 0) continue;
                    for (int i = 0; i < N; i++) r[i] -= q[i] * d;
                }
            double nr = Norm(r);
            if (nr > 1e-7 * Math.Max(1.0, Norm(c)))
            {
                for (int i = 0; i < N; i++) r[i] /= nr;
                basis.Add(r);
                return true;
            }
            return false;
        }
        foreach (var m in t.Members) Probeer(Staaf(m.A, m.B));
        foreach (var kv in t.SupportsByNode)
            foreach (var d in Supports.Directions(3, kv.Value))
            {
                var c = new double[N];
                for (int k = 0; k < 3; k++) c[3 * idx[kv.Key] + k] = d[k];
                Probeer(c);
            }
        int g = 0, v = 0;
        foreach (var (soort, a, b) in kandidaten)
        {
            if (basis.Count >= N) break;
            if (!t.HasNode(a) || !t.HasNode(b) || t.Length(a, b) < 1e-9) continue;
            if (Probeer(Staaf(a, b)) && t.AddMember(a, b))
            {
                if (soort == "gording") g++; else v++;
            }
        }
        return (g, v, basis.Count >= N);
    }
}
