using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Solver;

namespace VakwerkFBD.App;

/// <summary>"How it is calculated" (lesson material): the theory behind Spantwerk in chapters, from the assumptions of a truss to the
/// checks of a member, each with an example worked out on the design that is open (when it has been solved). The full theory with
/// the sources is in docs/REKENMODEL.md.</summary>
public sealed class LessonWindow : Window
{
    sealed record Hoofdstuk(string Titel, (string En, string Nl)[] Tekst, string[] Formules, Func<FrameworkElement?> Voorbeeld);

    readonly Truss _t;
    readonly TrussResult? _r;
    readonly DesignResult? _d;
    readonly AnalysisSettings _as;
    readonly Dictionary<Member, string> _labels;
    readonly ListBox _lijst = new() { BorderThickness = new Thickness(0), Width = 250 };
    readonly StackPanel _inhoud = new() { Margin = new Thickness(4, 0, 10, 10) };
    static readonly CultureInfo C = CultureInfo.InvariantCulture;
    static string T(string en, string nl) => Lang.Dutch ? nl : en;
    static string G(double v, string f = "0.###") => v.ToString(f, C);

    public LessonWindow(Window owner, Truss t, TrussResult? r, DesignResult? d, AnalysisSettings a, Dictionary<Member, string> labels)
    {
        Owner = owner;
        _t = t; _r = r; _d = d; _as = a; _labels = labels;
        Title = T("How it is calculated", "Zo wordt er gerekend");
        Width = 1040;
        Height = 720;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13.5;
        Icon = AppInfo.Icoon;

        var hoofdstukken = Hoofdstukken();
        for (int i = 0; i < hoofdstukken.Count; i++) _lijst.Items.Add(new ListBoxItem { Content = $"{i + 1}. {hoofdstukken[i].Titel}", Padding = new Thickness(8, 6, 8, 6) });
        var scroll = new ScrollViewer { Content = _inhoud, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        _lijst.SelectionChanged += (_, _) => { if (_lijst.SelectedIndex >= 0) { Toon(hoofdstukken[_lijst.SelectedIndex], _lijst.SelectedIndex + 1, hoofdstukken.Count); scroll.ScrollToTop(); } };

        var grid = new Grid { Margin = new Thickness(10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var links = new DockPanel();
        var onder = Stijl.Zacht(T("The full calculation model with the sources: docs/REKENMODEL.md in the repository.", "Het volledige rekenmodel met de bronnen: docs/REKENMODEL.md in de repository."));
        onder.Margin = new Thickness(4, 8, 4, 0);
        onder.Width = 240;
        DockPanel.SetDock(onder, Dock.Bottom);
        links.Children.Add(onder);
        links.Children.Add(_lijst);
        grid.Children.Add(Kaart(links));
        var rechts = new DockPanel();
        var nav = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        nav.Children.Add(Stijl.Tekstknop(T("Previous", "Vorige"), () => { if (_lijst.SelectedIndex > 0) _lijst.SelectedIndex--; }, breedte: 100));
        nav.Children.Add(new Border { Width = 8 });
        nav.Children.Add(Stijl.Tekstknop(T("Next", "Volgende"), () => { if (_lijst.SelectedIndex < hoofdstukken.Count - 1) _lijst.SelectedIndex++; }, accent: true, breedte: 100));
        DockPanel.SetDock(nav, Dock.Bottom);
        rechts.Children.Add(nav);
        rechts.Children.Add(scroll);
        var k = Kaart(rechts);
        Grid.SetColumn(k, 2);
        grid.Children.Add(k);
        Content = grid;
        Stijl.Toepassen(this);
        Loaded += (_, _) => _lijst.SelectedIndex = 0;
    }

    static Border Kaart(UIElement inhoud) => new()
    {
        Child = inhoud, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14, 10, 14, 10),
    };

    void Toon(Hoofdstuk h, int nr, int van)
    {
        _inhoud.Children.Clear();
        _inhoud.Children.Add(new TextBlock { Text = string.Format(C, T("Chapter {0} of {1}", "Hoofdstuk {0} van {1}"), nr, van), Foreground = Stijl.TekstZacht, FontSize = 12 });
        _inhoud.Children.Add(new TextBlock { Text = h.Titel, FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        foreach (var (en, nl) in h.Tekst)
            _inhoud.Children.Add(new TextBlock { Text = Lang.Dutch ? nl : en, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), LineHeight = 20 });
        if (h.Formules.Length > 0)
        {
            var fs = new StackPanel();
            foreach (var f in h.Formules)
                fs.Children.Add(new TextBlock { Text = f, FontFamily = new FontFamily("Cambria Math, Cambria, Segoe UI"), FontSize = 16, Margin = new Thickness(0, 3, 0, 3) });
            _inhoud.Children.Add(new Border { Child = fs, Background = Stijl.AccentZacht, CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 4, 0, 12) });
        }
        FrameworkElement? vb = null;
        try { vb = h.Voorbeeld(); }
        catch (Exception) { vb = null; }
        _inhoud.Children.Add(Stijl.Sectie(T("Example from your design", "Voorbeeld uit jouw ontwerp")));
        _inhoud.Children.Add(vb ?? Stijl.Zacht(T("Open or draw a truss and solve it (F5); for the member checks also Optimize (F6). Then this chapter shows the numbers of your own design.",
                                                 "Open of teken een vakwerk en los het op (F5); voor de staaftoetsen ook Optimaliseren (F6). Dan laat dit hoofdstuk de getallen van je eigen ontwerp zien.")));
    }

    static TextBlock Regel(string s, bool mono = false, bool vet = false) => new()
    {
        Text = s, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2), FontWeight = vet ? FontWeights.SemiBold : FontWeights.Normal,
        FontFamily = mono ? new FontFamily("Cascadia Mono, Consolas") : new FontFamily("Segoe UI"), FontSize = mono ? 12.5 : 13.5,
    };

    static StackPanel Blok(params TextBlock[] regels)
    {
        var sp = new StackPanel();
        foreach (var r in regels) sp.Children.Add(r);
        return sp;
    }

    string Lab(Member m) => _labels.TryGetValue(m, out var l) ? $"{l} ({m.A}-{m.B})" : $"{m.A}-{m.B}";

    List<Hoofdstuk> Hoofdstukken() => new()
    {
        new(T("What a truss is", "Wat een vakwerk is"), new[]
        {
            ("A truss is made of straight members joined at nodes. The calculation assumes that the nodes are hinges and that the loads act on the nodes. Then a member can only pull or push along its axis: it carries a normal force N and no bending.",
             "Een vakwerk bestaat uit rechte staven die in knopen aan elkaar zitten. De berekening neemt aan dat de knopen scharnieren zijn en dat de lasten op de knopen werken. Dan kan een staaf alleen trekken of duwen langs zijn as: hij draagt een normaalkracht N en geen buiging."),
            ("Triangles make a truss stiff: a triangle cannot change shape without a member getting longer or shorter. A rectangle without a diagonal can fold over.",
             "Driehoeken maken een vakwerk stijf: een driehoek kan niet van vorm veranderen zonder dat een staaf langer of korter wordt. Een rechthoek zonder diagonaal klapt om."),
            ("Statically determinate: every node gives 2 equations in 2D (3 in 3D). With m members and r support reactions there are m + r unknowns. If m + r = 2n, all forces follow from equilibrium alone. More: statically indeterminate (the stiffnesses decide). Fewer: a mechanism, it collapses.",
             "Statisch bepaald: elke knoop geeft 2 vergelijkingen in 2D (3 in 3D). Met m staven en r oplegreacties zijn er m + r onbekenden. Als m + r = 2n volgen alle krachten alleen uit evenwicht. Meer: statisch onbepaald (de stijfheden beslissen). Minder: een mechanisme, het valt om."),
        }, new[] { "m + r = 2n   (2D)", "m + r = 3n   (3D)" }, () =>
        {
            if (_t.NodeCount == 0) return null;
            var d = _t.GetDeterminacy();
            return Blok(Regel($"m + r − {_t.Dim}n = {d.Members} + {d.Reactions} − {d.Equations} = {d.Degree}", mono: true),
                        Regel(Lang.T(d.Text), vet: true));
        }),
        new(T("Support reactions", "Oplegreacties"), new[]
        {
            ("First look at the whole truss as one body. It is in equilibrium, so the sum of the horizontal forces, the sum of the vertical forces and the sum of the moments are zero. That gives the support reactions.",
             "Bekijk eerst het hele vakwerk als één lichaam. Het is in evenwicht, dus de som van de horizontale krachten, de som van de verticale krachten en de som van de momenten zijn nul. Daaruit volgen de oplegreacties."),
            ("Tip: take the moments about one support. Its reactions then have no arm and drop out, so the other reaction follows directly.",
             "Tip: neem de momenten om één oplegging. De reacties daar hebben dan geen arm en vallen weg, zodat de andere reactie direct volgt."),
            ("A hinge gives 2 reactions (horizontal and vertical), a roller 1 (perpendicular to its track).",
             "Een scharnier geeft 2 reacties (horizontaal en verticaal), een rol 1 (loodrecht op zijn baan)."),
        }, new[] { "ΣF_x = 0", "ΣF_y = 0", "ΣM = 0" }, () =>
        {
            if (_r is null || _r.Reactions.Count == 0) return null;
            var sp = Blok(_r.Reactions.Select(x => Regel($"{x.Label} = {G(x.Value)} kN", mono: true)).ToArray());
            double fy = _t.Loads.Values.Sum(v => _t.Dim == 2 ? v.Y : v.Z);
            double ry = _r.Reactions.Sum(x => x.Value * (_t.Dim == 2 ? x.Direction.Y : x.Direction.Z));
            sp.Children.Add(Regel(T($"Check: loads {G(fy)} kN + reactions {G(ry)} kN = {G(fy + ry, "0.######")} kN (vertical; self-weight not included here).",
                                    $"Controle: lasten {G(fy)} kN + reacties {G(ry)} kN = {G(fy + ry, "0.######")} kN (verticaal; eigen gewicht hier niet meegenomen).")));
            return sp;
        }),
        new(T("Method of joints", "Knopenmethode"), new[]
        {
            ("Cut one node loose. The members pull on it with their forces N (assume tension: away from the node), plus the load and any reactions. The node is in equilibrium: the sum of the x-components and of the y-components is zero.",
             "Knip één knoop los. De staven trekken eraan met hun kracht N (neem trek aan: van de knoop af), plus de last en eventuele reacties. De knoop is in evenwicht: de som van de x-componenten en van de y-componenten is nul."),
            ("Start at a node with at most 2 unknown members, then move on. A negative answer means compression. Spantwerk solves all nodes at once as one system of equations A·x = b.",
             "Begin bij een knoop met hoogstens 2 onbekende staven en werk dan verder. Een negatief antwoord betekent druk. Spantwerk lost alle knopen tegelijk op als één stelsel vergelijkingen A·x = b."),
            ("Zero members: a node with two members in line and a third without load: the third carries nothing. A node with only two members that are not in line and no load: both carry nothing.",
             "Nulstaven: een knoop met twee staven in lijn en een derde zonder last: de derde draagt niets. Een knoop met maar twee staven die niet in lijn liggen en geen last: beide dragen niets."),
        }, new[] { "Σ N_i · cos α_i + F_x = 0", "Σ N_i · sin α_i + F_y = 0" }, () =>
        {
            if (_r is null || _t.Dim != 2) return null;
            var n = _t.Loads.Keys.FirstOrDefault() ?? _t.NodeNames.FirstOrDefault();
            if (n is null) return null;
            var p = _t.P(n);
            var sp = Blok(Regel(T($"Node {n}:", $"Knoop {n}:"), vet: true));
            double sx = 0, sy = 0;
            foreach (var m in _t.Members.Where(m => m.Has(n)))
            {
                var o = _t.P(m.Other(n)); var e = (o - p) * (1 / (o - p).Length);
                double N = _r.Forces[m];
                sx += N * e.X; sy += N * e.Y;
                sp.Children.Add(Regel($"{Lab(m)}: N = {G(N)} kN, cos α = {G(e.X)}, sin α = {G(e.Y)}  →  ({G(N * e.X)}; {G(N * e.Y)})", mono: true));
            }
            if (_t.Loads.TryGetValue(n, out var f)) { sx += f.X; sy += f.Y; sp.Children.Add(Regel(T($"load: ({G(f.X)}; {G(f.Y)})", $"last: ({G(f.X)}; {G(f.Y)})"), mono: true)); }
            foreach (var x in _r.Reactions.Where(x => x.Node == n)) { sx += x.Value * x.Direction.X; sy += x.Value * x.Direction.Y; sp.Children.Add(Regel($"{x.Label}: {G(x.Value)} kN", mono: true)); }
            sp.Children.Add(Regel($"ΣF_x = {G(sx, "0.######")},  ΣF_y = {G(sy, "0.######")}", mono: true, vet: true));
            return sp;
        }),
        new(T("Method of sections (Ritter)", "Snedemethode (Ritter)"), new[]
        {
            ("For one member force you do not need all nodes. Cut the truss through three members, one of them the member you want. Look at one part: the loads and reactions on it are known.",
             "Voor één staafkracht heb je niet alle knopen nodig. Snijd het vakwerk door drie staven, waaronder de staaf die je wilt weten. Bekijk één deel: de lasten en reacties daarop zijn bekend."),
            ("Take moments about the point where the other two cut members cross (the Ritter point). Their forces then have no arm, and the moment equation gives the member force directly.",
             "Neem momenten om het punt waar de andere twee gesneden staven elkaar snijden (het Ritterpunt). Hun krachten hebben dan geen arm, en de momentvergelijking geeft de staafkracht direct."),
            ("This is how you check the computer by hand. Spantwerk does it for every member (Analysis > Hand calculation, Check all).",
             "Zo controleer je de computer met de hand. Spantwerk doet dat voor elke staaf (Berekenen > Handberekening, Alles controleren)."),
        }, new[] { "ΣM_Ritterpunt = 0  →  N · a + M_ext = 0", "N = − M_ext / a" }, () =>
        {
            if (_r is null || _t.Dim != 2 || _t.Members.Count == 0) return null;
            var m = _t.Members.OrderByDescending(x => Math.Abs(_r.Forces[x])).First();
            var c = Ritter.Cut(_t, _r, m);
            if (c is null) return null;
            var sp = Blok(Regel(T($"Member {Lab(m)} (the largest force):", $"Staaf {Lab(m)} (de grootste kracht):"), vet: true),
                          Regel(T($"cut through {string.Join(", ", c.Cut.Select(Lab))}; part with nodes {string.Join(", ", c.Side)}",
                                  $"snede door {string.Join(", ", c.Cut.Select(Lab))}; deel met knopen {string.Join(", ", c.Side)}"), mono: true));
            if (c.Point is Vec3 pt)
                sp.Children.Add(Regel($"Ritter point ({G(pt.X)}; {G(pt.Y)}) m,  M_ext = {G(c.MomentExt)} kNm,  a = {G(c.Arm)} m", mono: true));
            sp.Children.Add(Regel($"N = {G(c.N)} kN;  {T("solver", "rekenkern")}: {G(c.SolverN)} kN", mono: true, vet: true));
            return sp;
        }),
        new(T("Stiffness method and deflection", "Stijfheidsmethode en doorbuiging"), new[]
        {
            ("A member gets longer or shorter by ΔL = N·L / (E·A). Together these changes in length move the nodes: the truss deflects.",
             "Een staaf wordt ΔL = N·L / (E·A) langer of korter. Samen verplaatsen die lengteveranderingen de knopen: het vakwerk buigt door."),
            ("The stiffness method writes this as K·u = F: the stiffness matrix K of all members, the displacements u of the nodes and the loads F. It also works when the truss is statically indeterminate.",
             "De stijfheidsmethode schrijft dit als K·u = F: de stijfheidsmatrix K van alle staven, de verplaatsingen u van de knopen en de lasten F. Het werkt ook als het vakwerk statisch onbepaald is."),
            ("By hand: the unit-load method. Put 1 kN at the point and in the direction you want, find the forces n, then δ = Σ N·n·L / (E·A). Bolt holes give extra slip on top of this (Spantwerk: deflection with bolt slip).",
             "Met de hand: de eenheidslastmethode. Zet 1 kN op het punt en in de richting die je wilt, bepaal de krachten n, dan δ = Σ N·n·L / (E·A). Boutgaten geven daar nog speling bovenop (Spantwerk: doorbuiging met boutspeling)."),
        }, new[] { "ΔL = N · L / (E · A)", "K · u = F", "δ = Σ N · n · L / (E · A)" }, () =>
        {
            if (_d is not { AllProfiles: true }) return null;
            return Blok(Regel(T($"Deflection at the load: {G(_d.LoadPointDeflectionMm, "0.00")} mm (elastic, with the chosen profiles).",
                                $"Doorbuiging bij de last: {G(_d.LoadPointDeflectionMm, "0.00")} mm (elastisch, met de gekozen profielen)."), vet: true),
                        Regel(T("Analysis > Deflection > By hand shows the unit-load method with the share of every member.",
                                "Berekenen > Doorbuiging > Met de hand laat de eenheidslastmethode zien met het aandeel van elke staaf.")));
        }),
        new(T("Checking a member", "Een staaf toetsen"), new[]
        {
            ("The design force is the member force times the safety factor γ. A member in tension fails by yielding (N_pl = A·f_y) or by tearing at the bolt holes (net section). The weakest one counts.",
             "De rekenkracht is de staafkracht maal de veiligheidsfactor γ. Een staaf op trek bezwijkt door vloeien (N_pl = A·f_y) of door scheuren bij de boutgaten (netto doorsnede). De zwakste telt."),
            ("A member in compression buckles before it yields when it is slender. Euler gives the ideal buckling load; real members have imperfections, so EN 1993-1-1 reduces the strength with the factor χ from the slenderness λ̄.",
             "Een staaf op druk knikt al voordat hij vloeit als hij slank is. Euler geeft de ideale kniklast; echte staven hebben imperfecties, dus EN 1993-1-1 verlaagt de sterkte met de factor χ uit de slankheid λ̄."),
            ("Thin sheet sections can also buckle locally (plate buckling): then an effective area A_eff is used. The utilisation is design force / resistance; above 100 % the member does not meet the check.",
             "Dunne plaatprofielen kunnen ook plaatselijk plooien: dan telt een effectieve oppervlakte A_eff. De benutting is rekenkracht / weerstand; boven 100 % voldoet de staaf niet."),
        }, new[] { "N_Ed = |N| · γ", "N_pl,Rd = A · f_y / γ_M0", "N_cr = π² · E · I / L_k²", "λ̄ = √(A · f_y / N_cr)", "N_b,Rd = χ · A · f_y / γ_M1" }, () => Staaf()),
        new(T("Bolts", "Bouten"), new[]
        {
            ("At every member end the force goes through the bolts. A bolt can shear off (shear resistance of the bolt) or the sheet can tear or deform at the hole (bearing). For thin sheet EN 1993-1-3 gives the bearing rule.",
             "Bij elk staafeinde gaat de kracht door de bouten. Een bout kan afschuiven (afschuifweerstand van de bout) of de plaat kan bij het gat scheuren of vervormen (stuik). Voor dunne plaat geeft EN 1993-1-3 de stuikregel."),
            ("End distance and pitch matter: too close to the end and the sheet tears out. Spantwerk uses e1 ≥ 1.2·d0 and a pitch of at least 2.2·d0.",
             "Eindafstand en steek doen ertoe: te dicht bij het eind en de plaat scheurt uit. Spantwerk gebruikt e1 ≥ 1,2·d0 en een steek van minstens 2,2·d0."),
            ("The hole is a little larger than the bolt (M5 in 5.5 mm). Until the bolt bears, the members slip: that is the extra deflection from bolt slip.",
             "Het gat is iets groter dan de bout (M5 in 5,5 mm). Tot de bout gaat dragen, schuiven de staven: dat is de extra doorbuiging door boutspeling."),
        }, new[] { "F_v,Rd = α_v · f_ub · A_s / γ_M2", "F_b,Rd = 2.5 · α_b · k_t · f_u · d · t / γ_M2   (EN 1993-1-3)" }, () =>
        {
            var me = Meest();
            if (me?.Connection is not ConnectionCheck c) return null;
            return Blok(Regel(T($"Member {Lab(me.Member)}: connection {G(c.Capacity, "0.00")} kN ({Lang.T(c.Mode)}), bolt shear {G(c.BoltShear, "0.00")} kN, bearing {G(c.Bearing, "0.00")} kN.",
                                $"Staaf {Lab(me.Member)}: verbinding {G(c.Capacity, "0.00")} kN ({Lang.T(c.Mode)}), afschuiven bout {G(c.BoltShear, "0.00")} kN, stuik {G(c.Bearing, "0.00")} kN."), mono: true),
                        Regel(T($"Design force {G(Math.Abs(me.N) * _as.SafetyFactor, "0.00")} kN: use {G(me.UtilConnection * 100, "0")} %.",
                                $"Rekenkracht {G(Math.Abs(me.N) * _as.SafetyFactor, "0.00")} kN: benutting {G(me.UtilConnection * 100, "0")} %."), vet: true));
        }),
        new(T("Safety, scatter and the test day", "Veiligheid, spreiding en de testdag"), new[]
        {
            ("The checks use a safety factor γ on the load and partial factors γ_M on the strength. The predicted failure load on the test day is calculated without them: what the built truss will really do.",
             "De toetsen gebruiken een veiligheidsfactor γ op de last en materiaalfactoren γ_M op de sterkte. De voorspelde bezwijklast op de testdag wordt zonder die factoren berekend: wat het gebouwde spant echt zal doen."),
            ("No two built trusses are the same: sheet thickness, strength, hole positions and crooked members differ. Spantwerk builds 200 copies in the computer (Monte Carlo) and gives the range: 1 in 20 fails below P5.",
             "Geen twee gebouwde spanten zijn gelijk: plaatdikte, sterkte, gatposities en kromme staven verschillen. Spantwerk bouwt 200 exemplaren in de computer (Monte Carlo) en geeft de bandbreedte: 1 op de 20 bezwijkt onder P5."),
            ("A tensile test of your own sheet makes the prediction better (Test day > Tensile tests).",
             "Een trekproef van je eigen plaat maakt de voorspelling beter (Testdag > Trekproeven)."),
        }, new[] { T("P5: 5 % of the built copies fails below this load", "P5: 5 % van de gebouwde exemplaren bezwijkt onder deze last") }, () =>
        {
            if (_d is not { AllProfiles: true }) return null;
            return Blok(Regel(T($"Predicted failure load (as drawn, without safety factor): {G(_d.FailureLoadKg, "0")} kg; working load with safety factor: {G(_d.WorkingLoadKg, "0")} kg.",
                                $"Voorspelde bezwijklast (zoals getekend, zonder veiligheidsfactor): {G(_d.FailureLoadKg, "0")} kg; toelaatbare last met veiligheidsfactor: {G(_d.WorkingLoadKg, "0")} kg."), vet: true));
        }),
        new(T("Stability of the whole truss", "Stabiliteit van het hele spant"), new[]
        {
            ("Besides single members the whole truss can buckle sideways, or a group of members together. The buckling analysis finds the factor αcr by which the load can be multiplied before that happens.",
             "Behalve losse staven kan het hele spant zijdelings knikken, of een groep staven samen. De knikanalyse vindt de factor αcr waarmee de last vermenigvuldigd kan worden voordat dat gebeurt."),
            ("αcr ≥ 10: first-order analysis is enough. 3 ≤ αcr < 10: second-order effects count. αcr < 3: sensitive, the second-order check with imperfection decides; below 1 the truss buckles under the design load.",
             "αcr ≥ 10: eerste orde is genoeg. 3 ≤ αcr < 10: tweede-orde-effecten tellen mee. αcr < 3: gevoelig, de tweede-orde-toets met imperfectie beslist; onder 1 knikt het spant onder de rekenlast."),
        }, new[] { "(K + λ · K_G) · φ = 0", "αcr = λ_min" }, () => null),
    };

    MemberEval? Meest() => _d?.Members.Where(m => m.HasProfile).OrderByDescending(m => m.Util).FirstOrDefault();

    FrameworkElement? Staaf()
    {
        var me = Meest();
        if (me is null) return null;
        var sp = Blok(Regel(T($"Member {Lab(me.Member)}, the most used one ({G(me.Util * 100, "0")} %):", $"Staaf {Lab(me.Member)}, de meest benutte ({G(me.Util * 100, "0")} %):"), vet: true));
        foreach (var s in HandCalc.Member(me, _as, _t))
            sp.Children.Add(Regel($"{Lang.T(s.Title)}:  {s.Formula}  =  {Lang.T(s.Result)}", mono: true));
        return sp;
    }
}
