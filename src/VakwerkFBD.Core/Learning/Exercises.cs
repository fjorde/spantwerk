using System.Globalization;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.Core.Learning;

public enum ExerciseKind { Reaction, MemberForce, TensionOrCompression, Stress, Buckling }

/// <summary>One exercise for the test: a small truss, a question and its answer, with hints and a worked solution.</summary>
public sealed class Exercise
{
    public ExerciseKind Kind { get; init; }
    public int Seed { get; init; }
    public Truss Truss { get; init; } = new();
    public string Title { get; init; } = "";
    public string Question { get; init; } = "";
    /// <summary>The numerical answer (for multiple choice: the index of the right choice).</summary>
    public double Answer { get; init; }
    public string Unit { get; init; } = "";
    /// <summary>Allowed difference: relative, with an absolute lower bound in the unit of the answer.</summary>
    public double RelTolerance { get; init; } = 0.02;
    public double AbsTolerance { get; init; } = 0.05;
    /// <summary>Choices for a multiple-choice question; null for a numerical one.</summary>
    public IReadOnlyList<string>? Choices { get; init; }
    /// <summary>Given data shown with the question (profile, E, ...).</summary>
    public List<string> Given { get; } = new();
    public List<string> Hints { get; } = new();
    public List<string> Solution { get; } = new();
    /// <summary>Member and node to highlight in the drawing.</summary>
    public Member? Member { get; init; }
    public string? Node { get; init; }
    public string AnswerText { get; init; } = "";
}

/// <summary>Practice for the statics and strength test (README backlog: "oefenen voor de toets"). Random small trusses (a triangle,
/// a Warren or a Pratt truss with 2 to 4 panels, round sizes and loads in whole kN, a hinge and a roller) with five kinds of question:
/// a support reaction, a member force (method of sections, Ritter), tension or compression, the stress N / A in a given profile and
/// the Euler buckling load π²EI / L². The answers come from the solver; the worked solution follows the hand method.</summary>
public static class Exercises
{
    static readonly CultureInfo C = CultureInfo.InvariantCulture;
    static string G(double v, string f = "0.##") => v.ToString(f, C);

    public static Exercise Generate(int seed, ExerciseKind kind, bool dutch)
    {
        var rng = new Random(seed);
        string T(string en, string nl) => dutch ? nl : en;
        var t = MakeTruss(rng);
        var r = TrussSolver.SolveEquilibrium(t);
        string Naam(Member m) => $"{m.A}-{m.B}";
        double L(Member m) => t.Length(m);

        switch (kind)
        {
            case ExerciseKind.Reaction:
            {
                var sup = t.SupportsByNode.Keys.OrderBy(n => t.P(n).X).ToList();
                string a = sup[0], b = sup[^1];
                string vraag = rng.Next(2) == 0 ? a : b;
                double span = t.P(b).X - t.P(a).X;
                var lasten = t.Loads.Select(kv => (n: kv.Key, f: -kv.Value.Y, x: t.P(kv.Key).X - t.P(a).X)).Where(l => Math.Abs(l.f) > 1e-12).ToList();
                double rb = lasten.Sum(l => l.f * l.x) / span, ra = lasten.Sum(l => l.f) - rb;
                double ant = vraag == a ? ra : rb;
                var e = new Exercise
                {
                    Kind = kind, Seed = seed, Truss = t, Node = vraag, Answer = Math.Round(ant, 3), Unit = "kN",
                    Title = T("Support reaction", "Oplegreactie"),
                    Question = T($"Calculate the vertical support reaction at {vraag} (upwards positive).", $"Bereken de verticale oplegreactie in {vraag} (omhoog positief)."),
                    AnswerText = $"R_{vraag} = {G(ant)} kN",
                };
                e.Hints.Add(T("Take moments about the other support: then its reaction drops out.", "Neem momenten om de andere oplegging: dan valt die reactie weg."));
                e.Hints.Add(T("Moment = force × horizontal distance to the point (for vertical loads).", "Moment = kracht × horizontale afstand tot het punt (bij verticale lasten)."));
                e.Solution.Add(T($"ΣM about {a} = 0:  R_{b} · {G(span)} = " + string.Join(" + ", lasten.Select(l => $"{G(l.f)} · {G(l.x)}")),
                                 $"ΣM om {a} = 0:  R_{b} · {G(span)} = " + string.Join(" + ", lasten.Select(l => $"{G(l.f)} · {G(l.x)}"))));
                e.Solution.Add($"R_{b} = {G(lasten.Sum(l => l.f * l.x), "0.###")} / {G(span)} = {G(rb)} kN");
                e.Solution.Add(T($"ΣF_vertical = 0:  R_{a} = {G(lasten.Sum(l => l.f))} − {G(rb)} = {G(ra)} kN",
                                 $"ΣF_verticaal = 0:  R_{a} = {G(lasten.Sum(l => l.f))} − {G(rb)} = {G(ra)} kN"));
                e.Solution.Add(T("Check: the solver gives the same reactions.", "Controle: de rekenkern geeft dezelfde reacties."));
                return e;
            }
            case ExerciseKind.MemberForce:
            case ExerciseKind.TensionOrCompression:
            {
                // a member with a clear force (not ~0) for the force question; any member for tension / compression
                var kandidaten = t.Members.Where(m => kind == ExerciseKind.TensionOrCompression || Math.Abs(r.Forces[m]) > 0.05).ToList();
                var m = kandidaten[rng.Next(kandidaten.Count)];
                double n = r.Forces[m];
                var cut = Ritter.Cut(t, r, m);
                var e = kind == ExerciseKind.MemberForce
                    ? new Exercise
                    {
                        Kind = kind, Seed = seed, Truss = t, Member = m, Answer = Math.Round(n, 3), Unit = "kN",
                        Title = T("Member force", "Staafkracht"),
                        Question = T($"Calculate the force in member {Naam(m)} (tension positive, compression negative).",
                                     $"Bereken de normaalkracht in staaf {Naam(m)} (trek positief, druk negatief)."),
                        AnswerText = $"N_{Naam(m)} = {G(n)} kN ({(n >= 0 ? T("tension", "trek") : T("compression", "druk"))})",
                    }
                    : new Exercise
                    {
                        Kind = kind, Seed = seed, Truss = t, Member = m, Unit = "",
                        Answer = Math.Abs(n) < 1e-6 ? 2 : n > 0 ? 0 : 1,
                        Choices = new[] { T("tension", "trek"), T("compression", "druk"), T("zero member (no force)", "nulstaaf (geen kracht)") },
                        Title = T("Tension or compression", "Trek of druk"),
                        Question = T($"Is member {Naam(m)} in tension or in compression?", $"Staat staaf {Naam(m)} op trek of op druk?"),
                        AnswerText = Math.Abs(n) < 1e-6 ? T("zero member", "nulstaaf") : $"{(n > 0 ? T("tension", "trek") : T("compression", "druk"))}, N = {G(n)} kN",
                    };
                if (kind == ExerciseKind.TensionOrCompression)
                {
                    e.Hints.Add(T("Imagine the member removed: would its two nodes move apart (then it was pulling: tension) or towards each other (compression)?",
                                  "Denk de staaf weg: gaan de twee knopen uit elkaar (dan trok hij: trek) of naar elkaar toe (druk)?"));
                    e.Hints.Add(T("In a simply supported truss under downward loads the top chord is in compression and the bottom chord in tension.",
                                  "In een vakwerk op twee steunpunten met lasten omlaag staat de bovenrand op druk en de onderrand op trek."));
                    e.Hints.Add(T("A node with three members, two in line and no load: the third member is a zero member.",
                                  "Een knoop met drie staven waarvan twee in lijn en geen last: de derde staaf is een nulstaaf."));
                }
                else
                {
                    e.Hints.Add(T("First the support reactions (moments about one support).", "Eerst de oplegreacties (momenten om één oplegging)."));
                    e.Hints.Add(cut is { Point: not null }
                        ? T("Make a cut through three members, one of them this member, and take moments about the point where the other two cross (Ritter).",
                            "Maak een snede door drie staven, waaronder deze, en neem momenten om het punt waar de andere twee elkaar snijden (Ritter).")
                        : T("Look at a node where only this member and one other are unknown: ΣF_x = 0 and ΣF_y = 0.",
                            "Kijk naar een knoop waar alleen deze staaf en één andere onbekend zijn: ΣF_x = 0 en ΣF_y = 0."));
                    e.Hints.Add(T("Assume tension (force pulling away from the node); a negative answer means compression.",
                                  "Neem trek aan (kracht van de knoop af); een negatief antwoord betekent druk."));
                }
                foreach (var rc in r.Reactions.Where(x => Math.Abs(x.Value) > 1e-9))
                    e.Solution.Add(T($"Support reaction {rc.Label}: {G(rc.Value)} kN", $"Oplegreactie {rc.Label}: {G(rc.Value)} kN"));
                if (cut is not null)
                {
                    e.Solution.Add(T($"Cut through {string.Join(", ", cut.Cut.Select(Naam))}; look at the part with nodes {string.Join(", ", cut.Side)}.",
                                     $"Snede door {string.Join(", ", cut.Cut.Select(Naam))}; bekijk het deel met knopen {string.Join(", ", cut.Side)}."));
                    if (cut.Point is Vec3 p)
                    {
                        e.Solution.Add(T($"Ritter point (the other two cut members cross): ({G(p.X)}; {G(p.Y)}) m.", $"Ritterpunt (snijpunt van de andere twee gesneden staven): ({G(p.X)}; {G(p.Y)}) m."));
                        e.Solution.Add(T($"Moment of the loads and reactions on this part about it: M = {G(cut.MomentExt, "0.###")} kNm; lever arm of {Naam(m)}: {G(cut.Arm, "0.###")} m.",
                                         $"Moment van de lasten en reacties op dit deel daarom: M = {G(cut.MomentExt, "0.###")} kNm; arm van {Naam(m)}: {G(cut.Arm, "0.###")} m."));
                        e.Solution.Add($"N = −M / {T("arm", "arm")} = {G(-cut.MomentExt, "0.###")} / {G(cut.Arm, "0.###")} = {G(cut.N)} kN");
                    }
                    else
                    {
                        e.Solution.Add(T($"Force balance on this part ({cut.Method}): N = {G(cut.N)} kN.", $"Krachtenevenwicht op dit deel ({(cut.Method == "parallel members" ? "evenwijdige staven" : "twee gesneden staven")}): N = {G(cut.N)} kN."));
                    }
                }
                e.Solution.Add(T($"Answer: N = {G(n)} kN, so {(Math.Abs(n) < 1e-6 ? "a zero member" : n > 0 ? "tension" : "compression")}.",
                                 $"Antwoord: N = {G(n)} kN, dus {(Math.Abs(n) < 1e-6 ? "een nulstaaf" : n > 0 ? "trek" : "druk")}."));
                return e;
            }
            case ExerciseKind.Stress:
            {
                var m = t.Members.OrderByDescending(x => Math.Abs(r.Forces[x])).ElementAt(rng.Next(Math.Min(3, t.Members.Count)));
                double n = r.Forces[m];
                var p = Profielen.MaakPlaat(rng.Next(2) == 0 ? "koker" : "U", 30, 20, rng.Next(2) == 0 ? 1.0 : 1.5, Materialen.Alle.First(x => x.Project && !x.IsAlu));
                double A = Math.Round(p.A, 1);
                double s = n * 1000 / A;
                var e = new Exercise
                {
                    Kind = kind, Seed = seed, Truss = t, Member = m, Answer = Math.Round(s, 2), Unit = "N/mm²", AbsTolerance = 0.5,
                    Title = T("Stress", "Spanning"),
                    Question = T($"Member {Naam(m)} carries N = {G(n)} kN. Calculate the normal stress σ in it.", $"Staaf {Naam(m)} draagt N = {G(n)} kN. Bereken de normaalspanning σ erin."),
                    AnswerText = $"σ = {G(s, "0.#")} N/mm²",
                };
                e.Given.Add(T($"Profile: {p.Naam}, A = {G(A, "0.#")} mm²", $"Profiel: {p.Naam}, A = {G(A, "0.#")} mm²"));
                e.Hints.Add(T("σ = N / A. Watch the units: 1 kN = 1000 N.", "σ = N / A. Let op de eenheden: 1 kN = 1000 N."));
                e.Solution.Add($"σ = N / A = {G(n)} · 1000 / {G(A, "0.#")} = {G(s, "0.#")} N/mm²");
                e.Solution.Add(T($"{(s >= 0 ? "Tension" : "Compression")}; compare with f_y = {G(p.MatKey is null ? 0 : Materialen.Alle.First(x => x.Naam == p.MatKey).Fy, "0")} N/mm² of the sheet.",
                                 $"{(s >= 0 ? "Trek" : "Druk")}; vergelijk met f_y = {G(p.MatKey is null ? 0 : Materialen.Alle.First(x => x.Naam == p.MatKey).Fy, "0")} N/mm² van de plaat."));
                return e;
            }
            default:
            {
                var druk = t.Members.Where(x => r.Forces[x] < -0.05).ToList();
                var m = (druk.Count > 0 ? druk : t.Members)[rng.Next(druk.Count > 0 ? druk.Count : t.Members.Count)];
                bool alu = rng.Next(2) == 0;
                double E = alu ? 70000 : 210000;
                var p = Profielen.MaakPlaat("koker", 20, 20, 1.0, Materialen.Alle.First(x => x.Project && x.IsAlu == alu));
                double I = Math.Round(p.Imin, 0), Lmm = L(m) * 1000;
                double ncr = Math.PI * Math.PI * E * I / (Lmm * Lmm) / 1000;
                var e = new Exercise
                {
                    Kind = kind, Seed = seed, Truss = t, Member = m, Answer = Math.Round(ncr, 3), Unit = "kN",
                    Title = T("Buckling (Euler)", "Knik (Euler)"),
                    Question = T($"Calculate the Euler buckling load of member {Naam(m)} (pinned at both ends, buckling length = member length).",
                                 $"Bereken de Euler-kniklast van staaf {Naam(m)} (scharnierend aan beide einden, kniklengte = staaflengte)."),
                    AnswerText = $"N_cr = {G(ncr)} kN",
                };
                e.Given.Add(T($"Profile: {p.Naam}, I = {G(I, "0")} mm⁴, E = {G(E, "0")} N/mm², L = {G(Lmm, "0")} mm",
                              $"Profiel: {p.Naam}, I = {G(I, "0")} mm⁴, E = {G(E, "0")} N/mm², L = {G(Lmm, "0")} mm"));
                e.Hints.Add("N_cr = π² · E · I / L_k²");
                e.Hints.Add(T("With E in N/mm², I in mm⁴ and L in mm the answer is in N; divide by 1000 for kN.",
                              "Met E in N/mm², I in mm⁴ en L in mm komt het antwoord in N; deel door 1000 voor kN."));
                e.Solution.Add($"N_cr = π² · {G(E, "0")} · {G(I, "0")} / {G(Lmm, "0")}² = {G(ncr * 1000, "0")} N = {G(ncr)} kN");
                double n = r.Forces[m];
                if (n < 0)
                    e.Solution.Add(T($"The member carries {G(-n)} kN compression: {(ncr > -n ? $"N_cr is {G(ncr / -n, "0.0")} × larger." : "it would buckle!")} (The check in Spantwerk also uses imperfections, EN 1993-1-1 6.3.)",
                                     $"De staaf draagt {G(-n)} kN druk: {(ncr > -n ? $"N_cr is {G(ncr / -n, "0.0")} × zo groot." : "hij zou knikken!")} (De toets in Spantwerk rekent ook met imperfecties, EN 1993-1-1 6.3.)"));
                return e;
            }
        }
    }

    /// <summary>A practice test: n questions, the kinds spread evenly (each kind about n / 5 times) in a random order, each on its own
    /// truss. The same seed gives the same test.</summary>
    public static List<Exercise> Exam(int seed, bool dutch, int n = 10)
    {
        var rng = new Random(seed);
        var soorten = Enum.GetValues<ExerciseKind>();
        var lijst = Enumerable.Range(0, n).Select(i => soorten[i % soorten.Length]).OrderBy(_ => rng.Next()).ToList();
        return lijst.Select(k => Generate(rng.Next(1, int.MaxValue), k, dutch)).ToList();
    }

    /// <summary>Dutch school grade from the number right: 1 + 9 × right / total, one decimal (10 = all right, 5.5 = pass).</summary>
    public static double Grade(int right, int total) => total <= 0 ? 1 : Math.Round(1 + 9.0 * right / total, 1);

    /// <summary>Is the given answer right? Numbers with a point or a comma; for a choice the index as text.</summary>
    public static bool Check(Exercise e, string input)
    {
        if (e.Choices is not null) return int.TryParse(input, out int k) && k == (int)e.Answer;
        if (!TryNumber(input, out double v)) return false;
        return Math.Abs(v - e.Answer) <= Math.Max(e.RelTolerance * Math.Abs(e.Answer), e.AbsTolerance);
    }

    public static bool TryNumber(string s, out double v) =>
        double.TryParse((s ?? "").Trim().Replace(',', '.').Replace("−", "-"), NumberStyles.Float, C, out v);

    /// <summary>A small statically determinate truss with round sizes, a hinge on the left, a roller on the right and 1 or 2 vertical loads.</summary>
    public static Truss MakeTruss(Random rng)
    {
        var t = new Truss(2) { Title = "Oefening" };
        int soort = rng.Next(3);
        double a = new[] { 1.0, 1.5, 2.0 }[rng.Next(3)], h = new[] { 1.0, 1.5, 2.0 }[rng.Next(3)];
        char next = 'A';
        string Nieuw(double x, double y) { string n = (next++).ToString(); t.AddNode(n, x, y); return n; }
        var onder = new List<string>();
        var boven = new List<string>();
        if (soort == 0)
        {
            double span = 2 * a;
            onder.Add(Nieuw(0, 0)); onder.Add(Nieuw(span, 0));
            boven.Add(Nieuw(rng.Next(2) == 0 ? span / 2 : a / 2 * (1 + rng.Next(3)), h));
            t.AddMember(onder[0], onder[1]); t.AddMember(onder[0], boven[0]); t.AddMember(onder[1], boven[0]);
        }
        else if (soort == 1)
        {
            int n = 2 + rng.Next(2);                                  // Warren: n panels, n top nodes in the middle of the panels
            for (int i = 0; i <= n; i++) onder.Add(Nieuw(i * a, 0));
            for (int i = 0; i < n; i++) boven.Add(Nieuw((i + 0.5) * a, h));
            for (int i = 0; i < n; i++) { t.AddMember(onder[i], onder[i + 1]); t.AddMember(onder[i], boven[i]); t.AddMember(boven[i], onder[i + 1]); }
            for (int i = 0; i < n - 1; i++) t.AddMember(boven[i], boven[i + 1]);
        }
        else
        {
            int n = 3 + rng.Next(2);                                  // Pratt with sloped ends: n panels
            for (int i = 0; i <= n; i++) onder.Add(Nieuw(i * a, 0));
            for (int i = 1; i < n; i++) boven.Add(Nieuw(i * a, h));
            for (int i = 0; i < n; i++) t.AddMember(onder[i], onder[i + 1]);
            for (int i = 0; i < boven.Count - 1; i++) t.AddMember(boven[i], boven[i + 1]);
            for (int i = 1; i < n; i++) t.AddMember(onder[i], boven[i - 1]);           // verticals
            t.AddMember(onder[0], boven[0]); t.AddMember(onder[n], boven[^1]);         // end diagonals
            for (int i = 1; i < n - 1; i++)                                             // interior diagonals, down towards the middle
                if (i < n / 2.0) t.AddMember(boven[i - 1], onder[i + 1]); else t.AddMember(boven[i], onder[i]);
        }
        t.AddSupport(onder[0], "scharnier");
        t.AddSupport(onder[^1], "rol-horizontaal");
        var plekken = boven.Concat(onder.Skip(1).Take(onder.Count - 2)).ToList();
        int lasten = plekken.Count > 1 && rng.Next(2) == 0 ? 2 : 1;
        foreach (var n in plekken.OrderBy(_ => rng.Next()).Take(lasten))
            t.Loads[n] = new Vec3(0, -(2 + rng.Next(19)), 0);
        return t;
    }
}
