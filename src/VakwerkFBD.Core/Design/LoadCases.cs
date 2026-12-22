using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Design;

/// <summary>Kind of a load case (EN 1990): permanent, or one of the variable actions. Cases of the same kind are alternatives
/// (e.g. wind from the left / from the right): a combination takes at most one case of each kind.
/// Seismic is an accidental action (EN 1990 eq. 6.12b): its q is the horizontal design acceleration a/g of the equivalent
/// lateral force method (EN 1998-1 §4.3.3.2), acting on the permanent mass, the self-weight and ψ2 × the crop.</summary>
public enum LoadKind { Permanent, Crop, Snow, Wind, Maintenance, User, Seismic }

/// <summary>Where a distributed load goes: nowhere (only nodal loads), vertically on the top chord (snow, per metre of
/// horizontal projection), at right angles to the top chord (wind, per metre of member length, + = pressure), or vertically
/// on the bottom chord (crop hanging from it, per metre of horizontal projection). MovingBottom / MovingTop: a point load
/// q [kN] (a trolley, a person) that travels along the bottom or top chord; every chord node is a position, and the positions
/// are alternatives, so the envelope over all combinations is the influence envelope.</summary>
public enum Distribution { None, TopVertical, TopNormal, BottomVertical, MovingBottom, MovingTop }

/// <summary>One load case: nodal loads [kN] and/or a distributed line load q [kN/m] on the top or bottom chord.</summary>
public class LoadCase
{
    [JsonPropertyName("naam")] public string Name { get; set; } = "";
    [JsonPropertyName("soort")] public LoadKind Kind { get; set; } = LoadKind.User;
    /// <summary>Nodal loads [kN] (x, y, z).</summary>
    [JsonPropertyName("knooplasten")] public Dictionary<string, double[]> Nodal { get; set; } = new();
    [JsonPropertyName("verdeling")] public Distribution Distribution { get; set; } = Distribution.None;
    /// <summary>Line load [kN/m] for the distribution (snow: s × width; wind: w × width, + = pressure; crop: kg/m × g / 1000).</summary>
    [JsonPropertyName("q")] public double Q { get; set; }

    /// <summary>The nodal loads as text, e.g. "T3: 0; -0.5" (x; y in 2D, x; y; z in 3D) with a space and a slash between nodes: "T3: 0; -0.5 / T4: 1; 0".</summary>
    public string NodalText(int dim) => string.Join(" / ", Nodal.Select(kv => kv.Key + ": " +
        string.Join("; ", Enumerable.Range(0, dim).Select(i => kv.Value.ElementAtOrDefault(i).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)))));

    /// <summary>Reads <see cref="NodalText"/>. One number per node is a load straight down (0.5 = 0.5 kN down). Decimal point or comma.
    /// Throws FormatException with the part that cannot be read, or the node that does not exist.</summary>
    public static Dictionary<string, double[]> ParseNodal(string text, Truss t)
    {
        var uit = new Dictionary<string, double[]>();
        foreach (var deel in (text ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int k = deel.LastIndexOf(':');
            if (k <= 0) throw new FormatException(deel);
            string n = deel[..k].Trim();
            if (!t.HasNode(n)) throw new FormatException(n);
            var w = deel[(k + 1)..].Split(';', StringSplitOptions.TrimEntries).Select(x =>
                double.TryParse(x.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)
                    ? v : throw new FormatException(deel)).ToArray();
            var f = new double[3];
            if (w.Length == 1) f[t.Dim == 3 ? 2 : 1] = -w[0];
            else if (w.Length == t.Dim) w.CopyTo(f, 0);
            else throw new FormatException(deel);
            uit[n] = uit.TryGetValue(n, out var oud) ? oud.Zip(f, (a, b) => a + b).ToArray() : f;
        }
        return uit;
    }

    public LoadCase Clone() => new()
    {
        Name = Name, Kind = Kind, Distribution = Distribution, Q = Q,
        Nodal = Nodal.ToDictionary(kv => kv.Key, kv => (double[])kv.Value.Clone()),
    };
}

/// <summary>One combination: factors on load cases, a factor on the self-weight, and whether it is a strength (ULS) or a
/// deflection (SLS) check. The booklet combination is the project's test load with the safety factor.</summary>
public record Combination(string Name, bool Uls, IReadOnlyList<(LoadCase Case, double Factor)> Terms, double SelfWeightFactor, bool Booklet = false);

/// <summary>Load cases of a model and the partial factors (EN 1990 eq. 6.10 by default; adjust them to EN 13031-1 for a
/// greenhouse class). Stored in the .vwp file under "belastinggevallen".</summary>
public class LoadSet
{
    public const string Key = "belastinggevallen";

    [JsonPropertyName("gevallen")] public List<LoadCase> Cases { get; set; } = new();
    /// <summary>Partial factor on permanent actions, unfavourable / favourable.</summary>
    [JsonPropertyName("gamma_g")] public double GammaG { get; set; } = 1.35;
    [JsonPropertyName("gamma_g_gunstig")] public double GammaGFavourable { get; set; } = 1.0;
    /// <summary>Partial factor on variable actions.</summary>
    [JsonPropertyName("gamma_q")] public double GammaQ { get; set; } = 1.5;
    /// <summary>Combination factors ψ0 per kind (EN 1990 table A1.1: snow 0.5, wind 0.6; crop and installations 0.7 as for
    /// imposed loads; maintenance 0).</summary>
    [JsonPropertyName("psi0")] public Dictionary<LoadKind, double> Psi0 { get; set; } = new()
    {
        [LoadKind.Crop] = 0.7, [LoadKind.Snow] = 0.5, [LoadKind.Wind] = 0.6, [LoadKind.Maintenance] = 0.0, [LoadKind.User] = 0.7,
    };
    /// <summary>Check every combination (else only the booklet test load).</summary>
    [JsonPropertyName("actief")] public bool Active { get; set; } = true;
    /// <summary>Quasi-permanent factors ψ2 per kind for the seismic combination (EN 1990 table A1.1: snow and wind 0; crop 0.8
    /// as stored goods, category E; maintenance 0; other imposed loads 0.3).</summary>
    [JsonPropertyName("psi2")] public Dictionary<LoadKind, double> Psi2 { get; set; } = new()
    {
        [LoadKind.Crop] = 0.8, [LoadKind.Snow] = 0.0, [LoadKind.Wind] = 0.0, [LoadKind.Maintenance] = 0.0, [LoadKind.User] = 0.3,
    };

    public bool HasCases => Active && Cases.Any(c => c.Nodal.Count > 0 || ((c.Distribution != Distribution.None || c.Kind == LoadKind.Seismic) && Math.Abs(c.Q) > 1e-12));

    public LoadSet Clone()
    {
        var s = (LoadSet)MemberwiseClone();
        s.Cases = Cases.Select(c => c.Clone()).ToList();
        s.Psi0 = new Dictionary<LoadKind, double>(Psi0);
        s.Psi2 = new Dictionary<LoadKind, double>(Psi2);
        return s;
    }

    static readonly JsonSerializerOptions Opts = new() { Converters = { new JsonStringEnumConverter() } };

    /// <summary>The load set of a model (null when it has none).</summary>
    public static LoadSet? Of(Truss t)
    {
        if (t.Extra?[Key] is not JsonNode n) return null;
        try { return n.Deserialize<LoadSet>(Opts); }
        catch (JsonException) { return null; }
    }

    public static void Store(Truss t, LoadSet? s)
    {
        if (s is null) { t.Extra?.Remove(Key); return; }
        t.Extra ??= new JsonObject();
        t.Extra[Key] = JsonSerializer.SerializeToNode(s, Opts);
    }

    /// <summary>Partial factors to start from. EN 13031-1:2019 has no fixed factors of its own any more: it refers to EN 1990 and the
    /// national annex, with an importance factor K_FI for the consequence class. Netherlands CC1 (K_FI = 0.9): γG 1.2 (eq. 6.10a) and
    /// γQ 1.35; using 1.2 together with the full variable load is on the safe side of the pair 6.10a / 6.10b.</summary>
    public static readonly (string Name, double G, double GFav, double Q)[] FactorPresets =
    {
        ("EN 1990 (building, CC2)", 1.35, 1.0, 1.5),
        ("Greenhouse, Netherlands (CC1)", 1.2, 0.9, 1.35),
    };

    /// <summary>Factor from the 50-year snow load to one with a return period of <paramref name="years"/> (EN 1991-1-3 annex D,
    /// Gumbel). V = coefficient of variation of the yearly maximum.</summary>
    public static double SnowReturn(double years, double v = 0.8)
    {
        double p = 1 / Math.Max(years, 1.0001);
        double S(double q) => 1 - v * Math.Sqrt(6) / Math.PI * (Math.Log(-Math.Log(1 - q)) + 0.57722);
        return S(p) / S(0.02);
    }

    /// <summary>Factor from the 50-year wind pressure to one with a return period of <paramref name="years"/>: c_prob² of
    /// EN 1991-1-4 eq. 4.2 (K = 0.2, n = 0.5).</summary>
    public static double WindReturn(double years, double k = 0.2)
    {
        double p = 1 / Math.Max(years, 1.0001);
        return (1 - k * Math.Log(-Math.Log(1 - p))) / (1 - k * Math.Log(-Math.Log(0.98)));
    }

    double Psi(LoadKind k) => Psi0.TryGetValue(k, out var v) ? v : 0.7;
    double Psi2Of(LoadKind k) => Psi2.TryGetValue(k, out var v) ? v : 0.3;

    static bool Moving(LoadCase c) => c.Distribution is Distribution.MovingBottom or Distribution.MovingTop;

    /// <summary>Positions of a moving load: the nodes of the bottom (or top) outline, sorted along x.</summary>
    public static List<string> MovingPositions(Truss t, bool boven) =>
        Outline(t, boven).SelectMany(m => new[] { m.A, m.B }).Distinct().OrderBy(n => t.P(n).X).ThenBy(n => t.P(n).Y).ToList();

    /// <summary>The cases with every moving load split into one case per position (the same kind, so they are alternatives).</summary>
    public List<LoadCase> Expanded(Truss t)
    {
        var uit = new List<LoadCase>();
        foreach (var c in Cases)
        {
            if (!Moving(c)) { uit.Add(c); continue; }
            int op = Op(t);
            foreach (var n in MovingPositions(t, c.Distribution == Distribution.MovingTop))
            {
                var f = new double[3];
                f[op] = -c.Q;
                var k = new LoadCase { Name = FormattableString.Invariant($"{c.Name} @ {n} (x = {t.P(n).X * 1000:0} mm)"), Kind = c.Kind };
                foreach (var kv in c.Nodal) k.Nodal[kv.Key] = (double[])kv.Value.Clone();
                k.Nodal[n] = k.Nodal.TryGetValue(n, out var v) ? v.Select((x, i) => x + f[i]).ToArray() : f;
                uit.Add(k);
            }
        }
        return uit;
    }

    /// <summary>The horizontal equivalent lateral forces [kN] of a seismic case in direction <paramref name="as_"/> (0 = x, 1 = y):
    /// q (= a/g) × the vertical weight at each node of the permanent cases, ψ2 × the other variable cases and the self-weight
    /// (when the material is given).</summary>
    public LoadCase SeismicCase(Truss t, LoadCase e, int as_, IEnumerable<LoadCase> cases, Materiaal? fallback, AnalysisSettings? a)
    {
        int op = Op(t);
        var gewicht = new Dictionary<string, double>();
        void Add(string n, double kN) => gewicht[n] = (gewicht.TryGetValue(n, out var v) ? v : 0) + kN;
        foreach (var c in cases.Where(c => c.Kind != LoadKind.Seismic))
        {
            double f = c.Kind == LoadKind.Permanent ? 1.0 : Psi2Of(c.Kind);
            if (f <= 0) continue;
            // of the alternatives of one variable kind take the first (the crop is usually one case)
            if (c.Kind != LoadKind.Permanent && cases.First(x => x.Kind == c.Kind) != c) continue;
            foreach (var kv in NodalLoads(t, c)) Add(kv.Key, -kv.Value[op] * f);
        }
        if (fallback is not null && (a?.IncludeSelfWeight ?? true) && t.Members.Count > 0 && t.Members.All(m => t.Profiles.ContainsKey(m)))
        {
            var s = a ?? new AnalysisSettings();
            foreach (var kv in DesignCheck.SelfWeightLoads(t, fallback, DesignCheck.MassConnections(t, fallback, s))) Add(kv.Key, -kv.Value[op]);
        }
        var k = new LoadCase { Name = e.Name + (as_ == 0 ? " x" : " y"), Kind = LoadKind.Seismic };
        foreach (var (n, w) in gewicht)
        {
            if (Math.Abs(w) < 1e-12) continue;
            var f = new double[3];
            f[as_] = e.Q * Math.Abs(w);
            k.Nodal[n] = f;
        }
        return k;
    }

    /// <summary>All combinations: the booklet test load (when the model has one), then per leading variable case the ULS
    /// combinations γG·G + γQ·Q_lead + Σ γQ·ψ0·Q_other (one case per other kind), with γG = 1.0 as well when the leading case is
    /// wind (suction, uplift), the permanent-only combination, and the characteristic SLS combinations for the deflection.</summary>
    public List<Combination> Combinations(Truss t, double safetyFactor, Materiaal? fallback = null, AnalysisSettings? a = null)
    {
        var uit = new List<Combination>();
        if (t.Loads.Values.Any(v => v.Length > 1e-12))
            uit.Add(new Combination(FormattableString.Invariant($"Test load × {safetyFactor:0.##}"), true, Array.Empty<(LoadCase, double)>(), 1.0, Booklet: true));
        if (!HasCases) return uit;
        var cases = Expanded(t);
        var perm = cases.Where(c => c.Kind == LoadKind.Permanent).ToList();
        var var = cases.Where(c => c.Kind is not LoadKind.Permanent and not LoadKind.Seismic).ToList();
        var seis = cases.Where(c => c.Kind == LoadKind.Seismic && Math.Abs(c.Q) > 1e-12).ToList();
        var soorten = var.GroupBy(c => c.Kind).ToList();
        IEnumerable<List<LoadCase>> Begeleidend(LoadKind zonder)
        {
            // every choice of one case (or none when ψ0 = 0) per other kind
            IEnumerable<List<LoadCase>> keuzes = new[] { new List<LoadCase>() };
            foreach (var g in soorten.Where(g => g.Key != zonder))
            {
                var opties = Psi(g.Key) > 0 ? g.Select(c => (LoadCase?)c).ToList() : new List<LoadCase?> { null };
                keuzes = keuzes.SelectMany(k => opties.Select(o => o is null ? k : k.Append(o).ToList())).ToList();
            }
            return keuzes;
        }
        string Naam(string kop, IEnumerable<(LoadCase c, double f)> termen, double gsw) =>
            FormattableString.Invariant($"{kop}: {gsw:0.##}·G") + string.Concat(termen.Select(x => FormattableString.Invariant($" + {x.f:0.##}·{x.c.Name}")));
        // ULS
        uit.Add(new Combination(Naam("ULS", perm.Select(c => (c, GammaG)), GammaG), true, perm.Select(c => (c, GammaG)).ToList(), GammaG));
        foreach (var lead in var)
        {
            var gammaGs = lead.Kind == LoadKind.Wind ? new[] { GammaG, GammaGFavourable } : new[] { GammaG };
            foreach (var gg in gammaGs)
                foreach (var begel in Begeleidend(lead.Kind))
                {
                    var termen = perm.Select(c => (c, gg)).Append((lead, GammaQ)).Concat(begel.Select(c => (c, GammaQ * Psi(c.Kind)))).ToList();
                    uit.Add(new Combination(Naam("ULS", termen, gg), true, termen, gg));
                    if (uit.Count > 300) break;
                }
        }
        // seismic (accidental, EN 1990 6.12b): G + AEd + Σ ψ2·Q, the earthquake in +x and -x (and ±y in 3D)
        foreach (var e in seis)
            foreach (int as_ in t.Dim == 3 ? new[] { 0, 1 } : new[] { 0 })
            {
                var ae = SeismicCase(t, e, as_, cases, fallback, a);
                var q2 = soorten.Where(g => Psi2Of(g.Key) > 0).Select(g => (c: g.First(), f: Psi2Of(g.Key))).ToList();
                foreach (double teken in new[] { 1.0, -1.0 })
                {
                    var termen = perm.Select(c => (c, 1.0)).Append((ae, teken)).Concat(q2).ToList();
                    uit.Add(new Combination(Naam("Seismic", termen, 1.0), true, termen, 1.0));
                }
            }
        // SLS (characteristic): deflection
        foreach (var lead in var)
            foreach (var begel in Begeleidend(lead.Kind))
            {
                var termen = perm.Select(c => (c, 1.0)).Append((lead, 1.0)).Concat(begel.Select(c => (c, Psi(c.Kind)))).ToList();
                uit.Add(new Combination(Naam("SLS", termen, 1.0), false, termen, 1.0));
                if (uit.Count > 400) break;
            }
        return uit;
    }

    // ------------------------------------------------------------------ loads on the chords
    /// <summary>Vertical axis of the model: y in 2D, z in 3D.</summary>
    static int Op(Truss t) => t.Dim == 3 ? 2 : 1;

    static (double x, double h) XH(Truss t, string n) { var p = t.P(n); return (p.X, t.Dim == 3 ? p.Z : p.Y); }

    /// <summary>Members of the top (or bottom) outline: at their middle no other non-vertical member lies higher (lower) in the
    /// same truss plane. In 3D per plane (same y).</summary>
    public static List<Member> Outline(Truss t, bool boven)
    {
        var uit = new List<Member>();
        var kandidaten = t.Members.Where(m => Math.Abs(XH(t, m.A).x - XH(t, m.B).x) > 1e-6
                                              && (t.Dim == 2 || Math.Abs(t.P(m.A).Y - t.P(m.B).Y) < 1e-6)).ToList();
        foreach (var m in kandidaten)
        {
            var (xa, ha) = XH(t, m.A);
            var (xb, hb) = XH(t, m.B);
            double xm = (xa + xb) / 2, hm = (ha + hb) / 2, vlak = t.Dim == 3 ? t.P(m.A).Y : 0;
            bool uiterst = true;
            foreach (var o in kandidaten)
            {
                if (o == m || (t.Dim == 3 && Math.Abs(t.P(o.A).Y - vlak) > 1e-6)) continue;
                var (x1, h1) = XH(t, o.A);
                var (x2, h2) = XH(t, o.B);
                if (xm < Math.Min(x1, x2) - 1e-9 || xm > Math.Max(x1, x2) + 1e-9) continue;
                double h = h1 + (h2 - h1) * (xm - x1) / (x2 - x1);
                if (boven ? h > hm + 1e-6 : h < hm - 1e-6) { uiterst = false; break; }
            }
            if (uiterst) uit.Add(m);
        }
        return uit;
    }

    /// <summary>Nodal loads [kN] of one case: its nodal loads plus its distributed load lumped to the chord nodes (half of each
    /// member to each end).</summary>
    public static Dictionary<string, Vec3> NodalLoads(Truss t, LoadCase c, Member? only = null)
    {
        var uit = new Dictionary<string, Vec3>();
        void Add(string n, Vec3 f) => uit[n] = (uit.TryGetValue(n, out var v) ? v : Vec3.Zero) + f;
        foreach (var kv in c.Nodal)
            if (t.HasNode(kv.Key)) Add(kv.Key, new Vec3(kv.Value.ElementAtOrDefault(0), kv.Value.ElementAtOrDefault(1), kv.Value.ElementAtOrDefault(2)));
        if (c.Distribution is Distribution.None or Distribution.MovingBottom or Distribution.MovingTop || c.Kind == LoadKind.Seismic || Math.Abs(c.Q) < 1e-12) return uit;
        int op = Op(t);
        Vec3 Omlaag(double kN) => op == 2 ? new Vec3(0, 0, -kN) : new Vec3(0, -kN, 0);
        foreach (var m in only is Member een ? new List<Member> { een } : Outline(t, c.Distribution != Distribution.BottomVertical))
        {
            var (xa, ha) = XH(t, m.A);
            var (xb, hb) = XH(t, m.B);
            if (c.Distribution == Distribution.TopNormal)
            {
                // perpendicular to the member, pressure (+) pushes into the truss (downwards on the roof)
                double L = Math.Sqrt((xb - xa) * (xb - xa) + (hb - ha) * (hb - ha));
                double nx = -(hb - ha) / L, nh = (xb - xa) / L;                       // normal of the member in its plane
                if (nh < 0) { nx = -nx; nh = -nh; }                                   // the outward (upward) normal
                var f = (op == 2 ? new Vec3(-nx, 0, -nh) : new Vec3(-nx, -nh, 0)) * (c.Q * L / 2);
                Add(m.A, f);
                Add(m.B, f);
            }
            else
            {
                double kN = c.Q * Math.Abs(xb - xa) / 2;                              // per metre of horizontal projection
                Add(m.A, Omlaag(kN));
                Add(m.B, Omlaag(kN));
            }
        }
        return uit;
    }

    /// <summary>The distributed loads of a combination as line loads on the members [kN per metre of member length], for the frame
    /// analysis (there they bend the chord between its nodes); they add up to the same total as <see cref="NodalLoads"/>.</summary>
    public static Dictionary<Member, Vec3> LineLoads(Truss t, Combination c)
    {
        var uit = new Dictionary<Member, Vec3>();
        foreach (var (lc, f) in c.Terms)
        {
            if (!IsLine(lc)) continue;
            var zonder = lc.Clone();
            zonder.Nodal.Clear();
            foreach (var m in Outline(t, lc.Distribution != Distribution.BottomVertical))
            {
                var los = NodalLoads(t, zonder, m);                       // half of the member's load at each end
                double L = t.Length(m);
                if (L > 1e-9) uit[m] = (uit.TryGetValue(m, out var v) ? v : Vec3.Zero) + los.Values.Aggregate(Vec3.Zero, (a, b) => a + b) * (f / L);
            }
        }
        return uit;
    }

    static bool IsLine(LoadCase c) => c.Kind != LoadKind.Seismic && Math.Abs(c.Q) > 1e-12
                                      && c.Distribution is Distribution.TopVertical or Distribution.TopNormal or Distribution.BottomVertical;

    /// <summary>The model with only the nodal part of a combination (the rest is in <see cref="LineLoads"/>).</summary>
    public static Truss NodalOnly(Truss t, Combination c)
    {
        if (c.Booklet) return t;
        var terms = c.Terms.Select(x =>
        {
            if (!IsLine(x.Case)) return x;
            var k = x.Case.Clone();
            k.Distribution = Distribution.None;
            return (k, x.Factor);
        }).ToList();
        return Loaded(t, c with { Terms = terms });
    }

    /// <summary>The model loaded with one combination (the booklet combination keeps the model's own test load).</summary>
    public static Truss Loaded(Truss t, Combination c)
    {
        if (c.Booklet) return t;
        var k = t.Clone();
        k.Loads.Clear();
        foreach (var (lc, f) in c.Terms)
            foreach (var kv in NodalLoads(t, lc))
                k.Loads[kv.Key] = (k.Loads.TryGetValue(kv.Key, out var v) ? v : Vec3.Zero) + kv.Value * f;
        return k;
    }

    /// <summary>Analysis settings for a combination: the loads are already factored, so no safety or dynamic factor; the
    /// self-weight gets its own factor. The booklet combination keeps the settings as they are.</summary>
    public static AnalysisSettings SettingsFor(AnalysisSettings a, Combination c)
    {
        if (c.Booklet) return a;
        var k = a.Clone();
        k.SafetyFactor = 1.0;
        k.DynamicFactor = 1.0;
        k.SelfWeightFactor = c.SelfWeightFactor;
        return k;
    }
}

/// <summary>The governing result of one member over all strength combinations.</summary>
public record MemberEnvelope(Member Member, string Label, double Util, string Combination, string Governing, double NTension, double NCompression);

/// <summary>Results of all combinations: per combination the full design check, per member the governing combination.</summary>
public class EnvelopeResult
{
    public List<(Combination Combination, DesignResult Result)> PerCombination { get; } = new();
    public Dictionary<Member, MemberEnvelope> Members { get; } = new();
    public double MaxUtil => Members.Count == 0 ? 0 : Members.Values.Max(m => m.Util);
    public MemberEnvelope? Critical => Members.Values.OrderByDescending(m => m.Util).FirstOrDefault();
    /// <summary>Largest deflection [mm] of the deflection (SLS) combinations and the booklet test, and in which combination.</summary>
    public double MaxDeflectionMm { get; set; }
    public string? DeflectionCombination { get; set; }
    public double DeflectionLimitMm { get; set; }
    /// <summary>Every strength combination is carried (utilisation, slenderness, cross-section class). Whether the members can be
    /// built (strip length, bolts) does not depend on the loads: see <see cref="Unbuildable"/> and the design check itself.</summary>
    public bool StrengthOk => PerCombination.Where(x => x.Combination.Uls).All(x => Carried(x.Result));
    public static bool Carried(DesignResult d) => d.Members.All(m => m.HasProfile && m.Util <= 1.0 + 1e-9 && m.SlenderOk && (m.Check?.Toegestaan ?? true));
    /// <summary>Members that cannot be built as drawn (the same in every combination).</summary>
    public IEnumerable<MemberEval> Unbuildable => PerCombination.Count == 0 ? Enumerable.Empty<MemberEval>() : PerCombination[0].Result.Members.Where(m => !m.Buildable);
    public bool DeflectionOk => MaxDeflectionMm <= DeflectionLimitMm + 1e-9;
    public bool Ok => StrengthOk && DeflectionOk;
    /// <summary>The booklet test (failure load, efficiency), when the model has a test load.</summary>
    public DesignResult? Booklet => PerCombination.FirstOrDefault(x => x.Combination.Booklet).Result;
}

/// <summary>Checks a design for every load combination and keeps, per member, the governing one (the envelope).</summary>
public static class LoadCombinations
{
    public static EnvelopeResult Run(Truss t, Materiaal fallback, AnalysisSettings a, LoadSet set, IReadOnlyDictionary<Member, string>? labels = null,
                                     SheetSettings? sheets = null)
    {
        var uit = new EnvelopeResult { DeflectionLimitMm = a.MaxDeflectionMm };
        labels ??= Naming.MemberLabels(t);
        foreach (var c in set.Combinations(t, a.SafetyFactor, fallback, a))
        {
            var d = DesignCheck.Run(LoadSet.Loaded(t, c), fallback, LoadSet.SettingsFor(a, c), labels, sheets);
            uit.PerCombination.Add((c, d));
            if (!c.Uls || c.Booklet)
            {
                // deflection: the characteristic combinations and the booklet test load (without safety factor)
                double df = c.Booklet ? d.LoadPointDeflectionMm : d.MaxDeflectionMm;
                if (df > uit.MaxDeflectionMm) { uit.MaxDeflectionMm = df; uit.DeflectionCombination = c.Name; }
            }
            if (!c.Uls) continue;
            foreach (var me in d.Members)
            {
                double nEd = me.N * (c.Booklet ? a.SafetyFactor : 1.0);           // design force (the booklet check has the safety factor on top)
                double nt = Math.Max(0, nEd), nc = Math.Min(0, nEd);
                if (!uit.Members.TryGetValue(me.Member, out var oud))
                    uit.Members[me.Member] = new MemberEnvelope(me.Member, me.Label, me.Util, c.Name, me.Governing, nt, nc);
                else
                    uit.Members[me.Member] = (me.Util > oud.Util ? oud with { Util = me.Util, Combination = c.Name, Governing = me.Governing } : oud)
                                             with { NTension = Math.Max(oud.NTension, nt), NCompression = Math.Min(oud.NCompression, nc) };
            }
        }
        return uit;
    }
}
