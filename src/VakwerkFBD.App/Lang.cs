using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace VakwerkFBD.App;

/// <summary>Interface language. The program is written in English; with Dutch selected every text block, tooltip, header and
/// window title is translated when it appears on screen (one global hook), and drawn texts go through <see cref="T"/>.</summary>
public static class Lang
{
    public static readonly string[] Names = { "English", "Nederlands" };
    public static bool Dutch => AppSettings.Current.Language == "nl";

    /// <summary>Translate an English UI text (exact phrases first, then patterns with numbers or names).</summary>
    public static string T(string s)
    {
        if (!Dutch || string.IsNullOrEmpty(s)) return s;
        if (Nl.TryGetValue(s, out var d)) return d;
        string trimmed = s.Trim();
        if (trimmed != s && Nl.TryGetValue(trimmed, out var d2)) return s.Replace(trimmed, d2);
        foreach (var (rx, rep) in Patronen)
            if (rx.IsMatch(s)) return Woorden(rx.Replace(s, rep));
        return Woorden(s);
    }

    /// <summary>Recurring phrases inside longer, generated texts.</summary>
    static string Woorden(string s)
    {
        foreach (var (en, nl) in Zinsdelen)
            if (s.Contains(en)) s = s.Replace(en, nl);
        return s;
    }

    static readonly (string, string)[] Zinsdelen =
    {
        // template titles and load points (inside longer texts: window title, requirement rows); before the single words below
        ("KUBO greenhouse roof truss", "KUBO kasdakspant"), ("Octatube roof with cantilever", "Octatube-dak met uitkraging"),
        ("Mammoet quay crane", "Mammoet-kadekraan"),
        ("heating element (inside the truss, resting on the bottom chord)", "warmte-element (in het vakwerk, rustend op de onderrand)"),
        ("carabiner at the cantilever", "karabiner aan de uitkraging"), ("carabiner above the water", "karabiner boven het water"),
        (": node ", ": knoop "), (", total ", ", totaal "),
        ("below the 5 % value: weaker than 19 of 20 predicted copies (check the joints, the drilling and the material)", "onder de 5 %-waarde: zwakker dan 19 van de 20 voorspelde exemplaren (controleer de knopen, het boren en het materiaal)"), ("well above the prediction: stronger than calculated (the model is on the safe side)", "ruim boven de voorspelling: sterker dan berekend (het model zit aan de veilige kant)"), ("inside the predicted range", "binnen de voorspelde bandbreedte"), ("; the most frequent weak spot in the simulation was ", "; de vaakste zwakke plek in de simulatie was "), ("stiffer than calculated", "stijver dan berekend"), ("softer than calculated: bolts loose, holes too large or a joint gives way", "slapper dan berekend: bouten los, gaten te groot of een knoop geeft mee"), ("between elastic and all slip taken up, as expected", "tussen elastisch en alle speling opgenomen, zoals verwacht"), (" (required ", " (geëist "), ("Tensile test steel", "Trekproef staal"), ("Tensile test aluminium", "Trekproef aluminium"), (" × the assumed ", " × de aangenomen "), ("; used in the built copies.", "; gebruikt in de gebouwde exemplaren."), ("; limit ", "; grens "), (" mm met", " mm gehaald"), (" mm exceeded", " mm overschreden"), (", scatter ", ", spreiding "),
        ("flat face for M", "vlakke breedte voor M"), ("length for the bolt groups", "lengte voor de boutgroepen"),
        ("bearing in the plate", "stuik in de plaat"), ("plate around the hole", "plaat rond het gat"), ("tear-out", "uitscheuren"), ("yield of ", "vloeien over "),
        ("buckling over ", "knik over "), ("buckling, model length", "knik, modellengte"), ("second order N + M", "tweede orde N + M"),
        ("αcr: load factor to elastic buckling", "αcr: lastfactor tot elastische knik"), ("whole truss", "heel vakwerk"), ("with bolt slip (elastic ", "met boutspeling (elastisch "),
        (" splice(s)", " verlenging(en)"), ("no profile", "geen profiel"), ("net section", "netto doorsnede"),
        ("Node bolts: not checked separately with gusset plates (each member end has its own bolts).", "Knoopbouten: niet apart getoetst met knoopplaten (elk staafeinde heeft eigen bouten)."),
        ("Node bolts: only for 2D trusses (the bolted model is 2D).", "Knoopbouten: alleen voor 2D-vakwerken (het boutmodel is 2D)."),
        ("Node bolts: not checked: ", "Knoopbouten: niet getoetst: "), ("Stability: second order did not run: ", "Stabiliteit: tweede orde niet uitgevoerd: "),
        ("Stability: not in this overview for ", "Stabiliteit: niet in dit overzicht bij "), (" members (it takes minutes); run the stability check separately.", " staven (dat duurt minuten); voer de stabiliteitstoets apart uit."),
        ("Deflection: ", "Doorbuiging: "), ("Stability: ", "Stabiliteit: "),
        ("no member passes through the free space", "geen staaf door de vrij te houden ruimte"),
        (", free space at ", ", vrije ruimte op "), ("; it does not fit anywhere between the bolts either", "; hij past ook nergens tussen de bouten"),
        (", tower legs on the bolts (", ", torenpoten op de bouten ("), ("walls ", "wanden "), ("outer bolt left", "buitenste bout links"),
        ("outer bolt right", "buitenste bout rechts"),
        ("Statically INdeterminate, degree", "Statisch ONbepaald, graad"), ("Statically determinate", "Statisch bepaald"),
        ("MECHANISM (under-determined)", "MECHANISME (onderbepaald)"), ("unknown(s) short", "onbeke(n)de(n) tekort"), ("Empty model", "Leeg model"),
        (" nodes  ·  ", " knopen  ·  "), (" members  ·  ", " staven  ·  "), ("method of joints", "knopenmethode"), ("stiffness method", "stijfheidsmethode"),
        ("Solved with the", "Opgelost met de"), ("mass ", "massa "), ("failure load", "bezwijklast"), ("efficiency", "efficiëntie"),
        ("Optimized:", "Geoptimaliseerd:"), ("Optimizing", "Optimaliseren"), ("Iteration", "Iteratie"), ("member(s) changed", "staaf/staven gewijzigd"),
        ("Saved:", "Opgeslagen:"), ("Opened:", "Geopend:"), ("Undone", "Ongedaan gemaakt"), ("Redone", "Opnieuw gedaan"),
        ("Nothing to undo", "Niets om ongedaan te maken"), ("Nothing to redo", "Niets om opnieuw te doen"), (" placed at ", " geplaatst op "),
        ("The heating element starts in the middle of the pallet (x = 600 mm); drag it in the drawing to place it elsewhere, the load point goes with it.",
         "Het warmte-element begint midden op de pallet (x = 600 mm); sleep het in de tekening om het ergens anders te plaatsen, het lastpunt gaat mee."),
        ("The heating element stays in the middle of the pallet (x = 600 mm) wherever the free space lies.",
         "Het warmte-element blijft midden op de pallet (x = 600 mm), waar de vrije ruimte ook ligt."),
        (" added", " toegevoegd"), (" deleted", " verwijderd"), (" moved to ", " verplaatst naar "), (" updated", " bijgewerkt"),
        ("Symmetry on: axis at", "Symmetrie aan: as op"), ("Everything you draw is mirrored.", "Alles wat je tekent wordt gespiegeld."), ("Symmetry off", "Symmetrie uit"),
        ("Auto members:", "Autostaven:"), ("Minimal members:", "Minimale staven:"), ("The truss is stable.", "Het vakwerk is stabiel."),
        ("Not yet stable: add nodes, supports or members.", "Nog niet stabiel: voeg knopen, opleggingen of staven toe."),
        ("Deflection at the load:", "Doorbuiging bij de last:"), ("Safety factor", "Veiligheidsfactor"), ("self-weight", "eigen gewicht"),
        ("Draw a truss first", "Teken eerst een vakwerk"), ("Project template", "Projectsjabloon"), ("the requirements are shown in the drawing and on the right under Requirements",
        "de eisen staan in de tekening en rechts onder Eisen"), ("Welcome. Choose a start option, or draw with Node and Member.", "Welkom. Kies een startoptie, of teken met Knoop en Staaf."),
        ("Mirror node:", "Spiegelknoop:"), ("supports", "opleggingen"), ("top chord", "bovenrand"), ("bottom chord", "onderrand"), ("vertical", "verticaal"),
        ("diagonal", "diagonaal"), ("support leg", "poot"), ("tube holder", "buishouder"),("purlin", "gording"), ("bracing", "windverband"),
        ("yielding", "vloeien"), ("flexural buckling", "knik"), ("local buckling", "plooien"), ("torsional-flexural buckling", "buig-wringknik"),
        ("buckling + joint eccentricity", "knik + excentriciteit"), ("slenderness limit", "slankheidsgrens"), ("net section (bolt holes)", "netto doorsnede (boutgaten)"),
        ("eccentric end connection", "excentrische aansluiting"), ("bolt shear", "afschuiving bout"), ("bearing", "stuik"), ("(too slender)", "(te slank)"),
        ("no profile", "geen profiel"), (" 3D: two truss planes on the 250 × 250 mm bolt square, bolted supports, purlins and bracing outside the free space.", " 3D: twee vakwerkvlakken op het boutvierkant van 250 × 250 mm, geboute opleggingen, gordingen en windverband buiten de vrije ruimte."), ("Does NOT fit on the sheets: ", "Past NIET uit de platen: "), ("Fits on the sheets: ", "Past uit de platen: "), ("does not fit on the sheets", "past niet uit de platen"), ("steel not used", "staal niet gebruikt"), ("aluminium not used", "aluminium niet gebruikt"), (" of 1 sheet", " van 1 plaat"), (" of 2 sheets", " van 2 platen"), (" of 3 sheets", " van 3 platen"), (" extra sheet(s) needed", " extra plaat/platen nodig"), ("(strips; members bolted directly)", "(stroken; staven direct gebout)"), ("gusset plates (if used) cut from the sheets", "knoopplaten (indien gebruikt) uit de platen"), ("(strips and gusset plates)", "(stroken en knoopplaten)"), ("joints ", "verbindingen "), ("failure load / own weight", "bezwijklast / eigen gewicht"), (" planes ", " vlakken "), (" apart", " uit elkaar"), ("holds ", "draagt "), (", buildable", ", te bouwen"), ("(ongeldig: ", "(ongeldig: "), ("cannot be analysed", "niet te berekenen"), (", tower legs (", ", torenpoten ("), ("(not valid: ", "(ongeldig: "), ("cannot be built: ", "niet te bouwen: "), (", buildable", ", te bouwen"), ("Cannot be built: ", "Niet te bouwen: "), ("too narrow for M", "te smal voor M"), (" bolts (flat ", "-bouten (vlak "), ("needs ", "nodig "), ("too short for its bolts", "te kort voor de bouten"), ("splice plate yielding", "verlengplaat vloeit"), ("splice plate net section", "verlengplaat netto doorsnede"), ("splice: ", "verlenging: "), (" parts: ", " delen: "), ("splice plate", "verlengplaat"), ("splice use", "benutting verlenging"), ("Steel", "Staal"), ("Box", "Koker"),
        ("  ·  about ", "  ·  nog ongeveer "), (" left  ·  ", " over  ·  "), (" cores", " kernen"), ("(steel ", "(staal "), (", joints ", ", verbindingen "),
        ("fails at", "bezwijkt bij"), ("sheets: steel", "platen: staal"), (", flat · ", ", vlak · "), (", gable · ", ", zadeldak · "), (", arch · ", ", boog · "),
        (", tapered · ", ", taps · "), ("X-braced", "kruisverband"), ("· span ", "· overspanning "), (", bottom ", ", onderrand "), (", depth ", ", hoogte "),
        (" panels", " velden"), (", 4 legs", ", 4 poten"), ("· tower ", "· toren "), (", jib depth ", ", giekhoogte "), ("· left ", "· links "), (", support ", ", oplegging "),
    };

    static readonly System.Windows.Threading.DispatcherTimer Klok = new(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, string> Gezien = new();

    /// <summary>Start translating (call once at start-up): new texts on screen are translated as they appear
    /// (the tree of every open window is scanned a few times per second; unchanged texts are skipped).</summary>
    public static void Install()
    {
        if (!Dutch) return;
        Klok.Tick += (_, _) =>
        {
            if (Application.Current is null) return;
            foreach (Window w in Application.Current.Windows)
            {
                var t = T(w.Title);
                if (t != w.Title) w.Title = t;
                Loop(w);
            }
        };
        Klok.Start();
    }

    static void Loop(DependencyObject d)
    {
        Vertaal(d);
        int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);
        for (int i = 0; i < n; i++) Loop(System.Windows.Media.VisualTreeHelper.GetChild(d, i));
    }

    static bool Nieuw(object o, string tekst)
    {
        if (Gezien.TryGetValue(o, out var oud) && oud == tekst) return false;
        Gezien.AddOrUpdate(o, tekst);
        return true;
    }

    static void Vertaal(DependencyObject o)
    {
        if (o is TextBlock tb && tb.Inlines.Count <= 1 && !System.Windows.Data.BindingOperations.IsDataBound(tb, TextBlock.TextProperty)
            && tb.TemplatedParent is null && Nieuw(tb, tb.Text))
        {
            var t = T(tb.Text);
            if (t != tb.Text) { tb.Text = t; Gezien.AddOrUpdate(tb, t); }
        }
        if (o is FrameworkElement fe && fe.ToolTip is string tip)
        {
            var t = T(tip);
            if (t != tip) fe.ToolTip = t;
        }
        if (o is HeaderedContentControl h && h.Header is string hs)
        {
            var t = T(hs);
            if (t != hs) h.Header = t;
        }
        if (o is ContentControl cc && o is not Window && cc.Content is string cs)
        {
            var t = T(cs);
            if (t != cs) cc.Content = t;
        }
        if (o is ListView { View: GridView gv })
            foreach (var c in gv.Columns)
                if (c.Header is string ch && T(ch) is var t && t != ch) c.Header = t;
    }

    // ------------------------------------------------------------------ patterns (texts with numbers / names)
    static readonly (Regex, string)[] Patronen =
    {
        (new(@"^Member groups \((\w+)\): (\d+) group\(s\) with one profile each\.$"), "Staafgroepen ($1): $2 groep(en) met elk één profiel."),
        (new(@"^anchor (\d+) × M(\d+): shear (\S+) kN \+ tension (\S+) kN$"), "anker $1 × M$2: afschuiving $3 kN + trek $4 kN"),
        (new(@"^anchor (\d+) × M(\d+): shear (\S+) kN$"), "anker $1 × M$2: afschuiving $3 kN"),
        (new(@"^the support pulls down \((\S+) kN\): the anchor must be tightened, the foot cannot just rest on the plate$"), "de oplegging trekt omlaag ($1 kN): de ankerbout moet vastgezet worden, de voet kan niet los op de plaat staan"),
        (new(@"^Supports: (.+) pull down \(uplift\): bolt these feet to the base plate\.$"), "Opleggingen: $1 trekken omlaag (opwaartse kracht): bout deze voeten vast op de voetplaat."),
        (new(@"^Stability: stiffer profiles did not help \(max (\S+) % against (\S+) %\); the design is kept as it was\.$"), "Stabiliteit: stijvere profielen hielpen niet (max $1 % tegen $2 %); het ontwerp blijft zoals het was."),
        (new(@"^(.+): the gusset plate \((\S+) mm (.+)\) is too weak at these member ends\. Use a thicker plate, more bolts per member end, or a layout with smaller forces in these members\.$"), "$1: de knoopplaat ($2 mm $3) is te zwak aan deze staafeinden. Gebruik een dikkere plaat, meer bouten per staafeinde of een vorm met kleinere krachten in deze staven."),
        (new(@"^(.+): no angle or strip can carry the force in bearing on the one M(\d+) node bolt\. Use gusset plates at these nodes \(Loads & safety > Joints\), a bigger bolt, or a layout with smaller forces in these members\.$"), "$1: geen hoek of strip kan de kracht in stuik op de ene M$2-knoopbout dragen. Gebruik knoopplaten in deze knopen (Lasten & veiligheid > Knopen), een grotere bout of een vorm met kleinere krachten in deze staven."),
        (new(@"^Only angles and strips: the members are bolted directly onto each other \(no gusset plates\), so (.+) cannot be joined at the nodes\.$"), "Alleen hoeken en strips: de staven worden direct op elkaar gebout (geen knoopplaten), dus $1 kunnen niet in de knopen verbonden worden."),
        (new(@"^The highest stack \(node (.+)\) is (\S+) mm: the bolts must be at least (\S+) mm long\.$"), "De hoogste stapel (knoop $1) is $2 mm: de bouten moeten minstens $3 mm lang zijn."),
        (new(@"^The deflection per kg is from the load on the drawing \((\S+) kg\) and scaled linearly to the load steps; self-weight and bolt slip are included\.$"), "De doorzakking per kg komt van de last op de tekening ($1 kg) en is lineair geschaald naar de laststappen; eigen gewicht en boutspeling zijn meegenomen."),
        (new(@"^failed at (\S+) kg; predicted 5 % (\S+) kg, 50 % (\S+) kg: (.+)$"), "bezweken bij $1 kg; voorspeld 5 % $2 kg, 50 % $3 kg: $4"),
        (new(@"^failed at (.+); the most frequent weak spot in the simulation was (.+)$"), "bezweken bij $1; de vaakste zwakke plek in de simulatie was $2"),
        (new(@"^carried (\S+) kg without failing(.*); predicted 5 % (\S+) kg$"), "$1 kg gedragen zonder te bezwijken$2; voorspeld 5 % $3 kg"),
        (new(@"^measured (\S+) mm; elastic (\S+) mm, with slip (\S+) mm, worst (\S+) mm: (.+)$"), "gemeten $1 mm; elastisch $2 mm, met speling $3 mm, ongunstigst $4 mm: $5"),
        (new(@"^Could not bring the design back to (\d+) different profiles\.$"), "Het ontwerp kon niet terug naar $1 verschillende profielen."),
        (new(@"^Not every load combination is carried: (\S+) at (\S+) % in (.+)\.$"), "Niet elke belastingcombinatie wordt gedragen: $1 op $2 % in $3."),
        (new(@"^Deflection (\S+) mm in (.+) \(limit (\S+) mm\)\.$"), "Doorbuiging $1 mm in $2 (grens $3 mm)."),
        (new(@"^(\d+) member\(s\) have no profile that is strong enough: (.+)$"), "$1 staaf/staven hebben geen profiel dat sterk genoeg is: $2"),
        (new(@"^(\d+) nodes and (\d+) members deleted$"), "$1 knopen en $2 staven verwijderd"),
        (new(@"^(\d+) nodes moved by \((.+)\) mm$"), "$1 knopen verschoven over ($2) mm"),
        (new(@"^Load moved from (\S+) to (\S+)$"), "Last verplaatst van $1 naar $2"),
        (new(@"^Heating element moved to \((.+)\) mm$"), "Warmte-element verplaatst naar ($1) mm"),
        (new(@"^Node (\S+)$"), "Knoop $1"),
        (new(@"^Member (\S+)$"), "Staaf $1"),
        (new(@"^Support (\S+)$"), "Oplegging $1"),
        (new(@"^Load on (\S+)$"), "Belasting op $1"),
        (new(@"^All (\S+) members$"), "Alle $1-staven"),
        (new(@"^(.*), from node (\S+) to (\S+)$"), "$1, van knoop $2 naar $3"),
        (new(@"^(\d+) nodes$"), "$1 knopen"),
        (new(@"^members (.+) \+ joints (.+)$"), "staven $1 + verbindingen $2"),
        (new(@"^first: (.+)$"), "eerst: $1"),
        (new(@"^limit (\d+) mm, max (.+)$"), "grens $1 mm, max. $2"),
        (new(@"^limit (\d+) mm$"), "grens $1 mm"),
        (new(@"^failure load / SF (.+)$"), "bezwijklast / VF $1"),
        (new(@"^fails at (.+)$"), "bezwijkt bij $1"),
        (new(@"^member (\S+) \(buckling!\)$"), "staaf $1 (knik!)"),
        (new(@"^member (\S+)$"), "staaf $1"),
        (new(@"^(\d+) steel, (\d+) alu members$"), "$1 staal-, $2 alu-staven"),
        (new(@"^(\d+) member\(s\) not OK$"), "$1 staaf/staven voldoen niet"),
        (new(@"^Solved with the (.+) in (.+) ms\.(.*)$"), "Opgelost met de $1 in $2 ms.$3"),
        (new(@"^Solved with the (.+) in (.+) ms(.*)$"), "Opgelost met de $1 in $2 ms$3"),
        (new(@"^Utilisation \(forces × safety factor (.+)\)$"), "Benutting (krachten × veiligheidsfactor $1)"),
        (new(@"^Utilisation \(× safety factor (.+)\)$"), "Benutting (× veiligheidsfactor $1)"),
        (new(@"^Green < 85 %, orange 85-100 %, red > 100 % \(forces × SF (.+)\)\. Click a row to select the member\.$"),
         "Groen < 85 %, oranje 85-100 %, rood > 100 % (krachten × VF $1). Klik een regel om de staaf te selecteren."),
        (new(@"^Displacement: (.+)$"), "Verplaatsing: $1"),
        (new(@"^Mirror node: (\S+) \(moves along when you drag\)\.$"), "Spiegelknoop: $1 (beweegt mee bij slepen)."),
        (new(@"^✔  Meets the requirements of (.+)$"), "✔  Voldoet aan de eisen van $1"),
        (new(@"^✖  Does not meet (\d+) requirements? of (.+)$"), "✖  Voldoet niet aan $1 eis(en) van $2"),
        (new(@"^Test load (.+) kg, max\. deflection (.+) mm\. Load capacity and deflection are checked once every member has a profile \(Optimize, F6\)\.$"),
            "Testlast $1 kg, max. doorbuiging $2 mm. Draagkracht en doorbuiging worden getoetst zodra elke staaf een profiel heeft (Optimaliseren, F6)."),
        (new(@"^Test load (.+) kg, max\. deflection (.+) mm\.(.*)$"), "Testlast $1 kg, max. doorbuiging $2 mm.$3"),
        (new(@"^Project requirements (.+)$"), "Projecteisen $1"),
        (new(@"^Cutting plan - (.+)$"), "Snijplan - $1"),
        (new(@"^(.+) simulation$"), "$1-simulatie"),
        (new(@"^Version (.+)$"), "Versie $1"),
        (new(@"^Generating (\S+) designs \.\.\.$"), "$1-ontwerpen genereren ..."),
        (new(@"^Generating (\S+) designs in 3D \.\.\.$"), "$1-ontwerpen genereren in 3D ..."),
        (new(@"^Twisting moment M = (.+) N·m \((.+) kg × (.+) mm\)\. The generator and the optimizer design for it; the shown design is re-checked live\.$"),
         "Torsiemoment M = $1 N·m ($2 kg × $3 mm). De generator en de optimalisatie ontwerpen hiervoor; het getoonde ontwerp wordt direct opnieuw getoetst."),
        (new(@"^(.+)  ·  torsion e = (.+) mm \(M = (.+)\)$"), "$1  ·  torsie e = $2 mm (M = $3)"),
        (new(@"^Done: (\d+) (\S+) designs carry the load$"), "Klaar: $1 $2-ontwerpen dragen de last"),
        (new(@"^(.+): left \[mm\]$"), "$1: links [mm]"), (new(@"^(.+): right \[mm\]$"), "$1: rechts [mm]"), (new(@"^(.+): bottom \[mm\]$"), "$1: onderkant [mm]"),
        (new(@"^(.+): top \[mm\]$"), "$1: bovenkant [mm]"), (new(@"^(.+): centre x \[mm\]$"), "$1: midden x [mm]"), (new(@"^(.+): centre height \[mm\]$"), "$1: hoogte midden [mm]"),
        (new(@"^(.+): diameter \[mm\]$"), "$1: diameter [mm]"), (new(@"^(.+): from \[mm\]$"), "$1: van [mm]"), (new(@"^(.+): to \[mm\]$"), "$1: tot [mm]"),
        (new(@"^Project requirements (\S+)$"), "Projecteisen $1"),
        (new(@"^symmetry  x = (-?\d+) mm$"), "symmetrie  x = $1 mm"),
        (new(@"^load (\d+): (.+)$"), "last $1: $2"), (new(@"^load (\d+)$"), "last $1"),
        (new(@"^drag to move$"), "slepen om te verplaatsen"),
        (new(@"^(\d+) mm is longer than one strip of (\d+) mm: add a node \(no splices\)$"), "$1 mm is langer dan één strook van $2 mm: voeg een knoop toe (geen lassen)"),
        (new(@"^Stopped: (\d+) (\S+) designs carry the load$"), "Gestopt: $1 $2-ontwerpen dragen de last"),
        (new(@"^(\d+) / (\d+) designs tested  ·  (\d+) carry the load  ·  (\S+) elapsed(.*)$"), "$1 / $2 ontwerpen getest  ·  $3 dragen de last  ·  $4 verstreken$5"),
        (new(@"^(\d+) layouts fit the build space; each is optimized for (\d+) sheet thickness combination\(s\)\.(.*)$"),
         "$1 opbouwen passen in de bouwruimte; elk wordt geoptimaliseerd voor $2 combinatie(s) van plaatdiktes.$3"),
        (new(@"^Lightest so far: (.+)$"), "Lichtste tot nu toe: $1"),
        (new(@"^Robustness check — (.+)$"), "Robuustheidscontrole — $1"),
        (new(@"^Most robust: (.+)$"), "Meest robuust: $1"),
        (new(@"^Most robust design: (.+)$"), "Meest robuuste ontwerp: $1"),
        (new(@"^Done: (\d+) (\S+) designs carry the load; the best (\d+) ranked by robust score$"), "Klaar: $1 $2-ontwerpen dragen de last; de beste $3 gerangschikt op robuuste score"),
        (new(@"^(\d+) copies built\.$"), "$1 exemplaren gebouwd."),
        (new(@"^Best score so far: (.+)$"), "Beste score tot nu toe: $1"),
        (new(@"^Best generated design \(booklet score\): (.+)$"), "Beste gegenereerde ontwerp (boekje-score): $1"),
        (new(@"^Lightest generated design: (.+)$"), "Lichtste gegenereerde ontwerp: $1"),
        (new(@"^Testing design (\d+): (.+)$"), "Ontwerp $1 wordt getest: $2"),
        (new(@"^max\. height (\d+) mm$"), "max. hoogte $1 mm"),
        (new(@"^keep clear (.+)$"), "vrij houden $1"),
        (new(@"^bolt ([\d.,]+)$"), "bout $1"), (new(@"^wall ([\d.,]+)$"), "wand $1"),
        (new(@"^may lie anywhere between the bolts$"), "mag overal tussen de bouten liggen"),
        (new(@"^symmetry  x = (.+)$"), "symmetrie  x = $1"),
        (new(@"^(\d+) points? of attention \(orange\)\.$"), "$1 aandachtspunt(en) (oranje)."),
        (new(@"^all nodes within (.+), height (.+)$"), "alle knopen binnen $1, hoogte $2"),
        (new(@"^(\d+) supports, all on a base plate$"), "$1 opleggingen, alle op een grondplaat"),
        (new(@"^longer than the sheet \(two parts needed\): (.+)$"), "langer dan de plaat (twee delen nodig): $1"),
        (new(@"^all members fit on a 1000 mm sheet$"), "alle staven passen uit een plaat van 1000 mm"),
        (new(@"^(.+) \(template with requirements\)(.*)$"), "$1 (sjabloon met eisen)$2"),
        (new(@"^Spantwerk  -  (.+)$"), "Spantwerk  -  $1"),
        (new(@"^undeformed      deformed × (.+)$"), "onvervormd      vervormd × $1"),
        (new(@"^How (.+) works$"), "Zo werkt $1"),
        (new(@"^About (.+)$"), "Over $1"),
        (new(@"^(.+): \{0\}$"), "$1"),
    };

    // ------------------------------------------------------------------ exact phrases
    static readonly Dictionary<string, string> Nl = new()
    {
        // project booklet (Requirements.cs): general rules, assignments and assumptions per template
        ["Test load at least 70 kg, static; failure = more than 80 mm deflection after first loading."] =
            "Testlast minstens 70 kg, statisch; bezwijken = meer dan 80 mm doorbuiging na de eerste belasting.",
        ["Winner: highest carried load divided by own weight (efficiency)."] = "Winnaar: hoogste gedragen last gedeeld door het eigen gewicht (efficiëntie).",
        ["Per group one sheet of steel DC01 and one sheet of aluminium 1050A (2 mm), 1000 x 500 mm +/- 10 mm."] =
            "Per groep één plaat staal DC01 en één plaat aluminium 1050A (2 mm), 1000 x 500 mm +/- 10 mm.",
        ["Bolts M4 / M5 x 12 / 16 mm (8.8, socket head), nuts DIN 934, washers DIN 125/325."] =
            "Bouten M4 / M5 x 12 / 16 mm (8.8, binnenzeskant), moeren DIN 934, ringen DIN 125/325.",
        ["Machines: punch, press brake, guillotine. Strips max. 50 cm (booklet step 17; longer members: 2 or more parts)."] =
            "Machines: pons, kantbank, guillotine. Stroken max. 50 cm (boekje stap 17; langere staven: 2 of meer delen).",
        ["Lightest possible roof truss that rests on the ground on two sides and carries a heating element " +
         "(70 kg, round wooden shape 250 x 250 mm) inside the truss. Free space 900 x 700 mm to keep clear, maximum height 1200 mm. " +
         "Only the outer bolts (52.5 mm from each pallet edge) hold the structure; the free space may lie anywhere between them. " +
         "The truss must use both metals: steel DC01 and aluminium 1050A. Every member is one strip of at most 50 cm."] =
            "Zo licht mogelijk dakspant dat aan twee kanten op de grond rust en een warmte-element (70 kg, rond houten vorm 250 x 250 mm) " +
            "in het vakwerk draagt. Vrije ruimte 900 x 700 mm vrijhouden, maximale hoogte 1200 mm. Alleen de buitenste bouten (52,5 mm " +
            "van elke palletrand) houden de constructie vast; de vrije ruimte mag overal daartussen liggen. Het vakwerk moet beide metalen " +
            "gebruiken: staal DC01 en aluminium 1050A. Elke staaf is één strook van hoogstens 50 cm.",
        ["Height of the heating element centre 930 mm: measured from figure 5 (not to scale)."] =
            "Hoogte van het midden van het warmte-element 930 mm: gemeten uit figuur 5 (niet op schaal).",
        ["The heating element lies INSIDE the truss (booklet: 'In het dakspant zit een ruimte waar een warmte element " +
         "in geplaatst kan worden'): bottom chord between the free space (700 mm) and the tube (805 mm), top chord " +
         "over it, an open panel of 250 + 2 x 20 mm around it; the weight acts on the two bottom chord nodes beside the tube."] =
            "Het warmte-element ligt IN het vakwerk (boekje: 'In het dakspant zit een ruimte waar een warmte element in geplaatst kan " +
            "worden'): onderrand tussen de vrije ruimte (700 mm) en de buis (805 mm), bovenrand erover, een open vak van 250 + 2 x 20 mm " +
            "eromheen; het gewicht werkt op de twee onderrandknopen naast de buis.",
        ["Supports only on the outer bolts, 52.5 mm from each pallet edge (one per side). The free space is 900 mm wide " +
         "and may lie anywhere between the bolts: the walls beside it share 195 mm (both 97.5, or one 0 and the other 195)."] =
            "Opleggingen alleen op de buitenste bouten, 52,5 mm van elke palletrand (één per kant). De vrije ruimte is 900 mm breed " +
            "en mag overal tussen de bouten liggen: de wanden ernaast delen 195 mm (beide 97,5, of de een 0 en de ander 195).",
        ["Lightest possible roof structure (preferably 3D pyramid shapes) resting on the ground on two sides, with " +
         "a cantilever on one side where 70 kg hangs from a carabiner. Free spaces 700 x 700 and 300 x 700 mm, " +
         "at most 400 mm above the free space."] =
            "Zo licht mogelijke dakconstructie (bij voorkeur 3D-piramidevormen) die aan twee kanten op de grond rust, met aan één kant " +
            "een uitkraging waar 70 kg aan een karabiner hangt. Vrije ruimtes 700 x 700 en 300 x 700 mm, hoogstens 400 mm boven de vrije ruimte.",
        ["Position of the free spaces and the second base plate: assumed from figure 7 (not to scale, the sizes " +
         "250 + 700 + 300 do not fit together on 1200 mm)."] =
            "Plaats van de vrije ruimtes en de tweede grondplaat: aangenomen uit figuur 7 (niet op schaal, de maten 250 + 700 + 300 " +
            "passen samen niet op 1200 mm).",
        ["Load point (carabiner) 50 mm from the end of the cantilever, above the 300 mm space."] =
            "Lastpunt (karabiner) 50 mm van het eind van de uitkraging, boven de ruimte van 300 mm.",
        ["Lightest possible quay crane that lifts 70 kg (static) over the water. The ground is the ballast; the " +
         "base plate (M10 in 250 x 250 mm) ends at 'the water'. Under the load a rotationally symmetric " +
         "shape must hang free."] =
            "Zo licht mogelijke kadekraan die 70 kg (statisch) boven het water tilt. De grond is de ballast; de grondplaat " +
            "(M10 in 250 x 250 mm) eindigt bij 'het water'. Onder de last moet een rotatiesymmetrische vorm vrij hangen.",
        ["Figure 3 (Mammoet build space) is not in the booklet text: reach 500 mm beyond the " +
         "quay, hook at least 400 mm high, free space 300 mm wide under the hook and maximum height 1000 mm " +
         "are ASSUMPTIONS. Measure the test rig in the workshop."] =
            "Figuur 3 (bouwruimte Mammoet) staat niet in de tekst van het boekje: een reikwijdte van 500 mm voorbij de kade, de haak " +
            "minstens 400 mm hoog, een vrije ruimte van 300 mm breed onder de haak en een maximale hoogte van 1000 mm zijn AANNAMES. " +
            "Meet de proefopstelling in de werkplaats op.",
        // ribbon and panel tooltips
        ["Only the members needed for a stable, statically determinate truss"] = "Alleen de staven die nodig zijn voor een stabiel, statisch bepaald vakwerk",
        ["Make the model symmetric about the axis (adds the missing mirror nodes and members)"] =
            "Maak het model symmetrisch om de as (voegt de ontbrekende spiegelknopen en -staven toe)",
        ["Set the x position of the symmetry axis"] = "Stel de x-positie van de symmetrieas in",
        ["Rename nodes logically (S = support, T = top, B = bottom), left to right"] =
            "Knopen logisch hernoemen (S = oplegging, T = boven, B = onder), van links naar rechts",
        ["Rename nodes logically: S = support, T = top chord, B = bottom chord"] = "Knopen logisch hernoemen: S = oplegging, T = bovenrand, B = onderrand",
        ["Add a node by coordinates"] = "Voeg een knoop toe met coördinaten", ["Add a member between two nodes"] = "Voeg een staaf toe tussen twee knopen",
        ["Title of the model"] = "Titel van het model", ["Warren, Pratt, Howe, K-truss, Fink, arch ..."] = "Warren, Pratt, Howe, K-vakwerk, Fink, boog ...",
        ["Turn the 2D truss into a 3D model: trusses side by side with purlins and bracing"] =
            "Maak van het 2D-vakwerk een 3D-model: spanten naast elkaar met gordingen en windverband",
        ["Back to the start screen (templates, simulations, recent files)"] = "Terug naar het startscherm (sjablonen, simulaties, recente bestanden)",
        ["Test the KUBO / Octatube / Mammoet trusses with different profiles"] = "Test de vakwerken van KUBO / Octatube / Mammoet met andere profielen",
        ["Check the model against the project requirements"] = "Toets het model aan de eisen van het project",
        ["Enter the dimensions of the test rig (mm)"] = "Vul de maten van de proefopstelling in (mm)",
        ["Find the lightest profile for every member (steel and aluminium, all shapes)"] =
            "Zoek voor elke staaf het lichtste profiel (staal en aluminium, alle vormen)",
        ["Give every member the same profile"] = "Geef elke staaf hetzelfde profiel",
        ["Strips on the sheets (nesting) and cutting list"] = "Stroken op de platen (nesting) en snijlijst",
        // ribbon tabs and groups
        ["Design"] = "Ontwerp", ["Analysis"] = "Berekenen", ["Optimize"] = "Optimaliseren", ["View"] = "Beeld", ["Report"] = "Rapport", ["Settings"] = "Instellingen",
        ["FILE"] = "BESTAND", ["DRAW"] = "TEKENEN", ["DRAWING AIDS"] = "TEKENHULP", ["EDIT"] = "BEWERKEN", ["MODEL"] = "MODEL", ["ANALYSIS"] = "BEREKENING",
        ["LOADS & SAFETY"] = "LASTEN & VEILIGHEID", ["DEFLECTION"] = "DOORBUIGING", ["REQUIREMENTS"] = "EISEN", ["PROFILES"] = "PROFIELEN",
        ["DESIGN SEARCH"] = "ONTWERP ZOEKEN", ["MANUFACTURING"] = "PRODUCTIE", ["VIEW"] = "WEERGAVE", ["COLOUR"] = "KLEUR", ["SHOW"] = "TONEN",
        ["BACKGROUND"] = "ACHTERGROND", ["REPORT"] = "RAPPORT", ["EXPORT"] = "EXPORT", ["HELP"] = "HELP", ["LANGUAGE"] = "TAAL", ["START-UP"] = "OPSTARTEN",
        ["DEFAULTS"] = "STANDAARDWAARDEN", ["PROGRAM"] = "PROGRAMMA",
        // ribbon buttons
        ["Start"] = "Start", ["New"] = "Nieuw", ["Open"] = "Openen", ["Save"] = "Opslaan", ["Select"] = "Selecteren", ["Node"] = "Knoop", ["Member"] = "Staaf",
        ["Support"] = "Oplegging", ["Load"] = "Belasting", ["Delete"] = "Verwijderen", ["Auto\nmembers"] = "Auto-\nstaven", ["Symmetry"] = "Symmetrie",
        ["Auto-\nconnect"] = "Auto-\nverbinden", ["Minimal members"] = "Minimale staven", ["Mirror model"] = "Model spiegelen", ["Symmetry axis..."] = "Symmetrieas...",
        ["Snap"] = "Vangen", ["Undo"] = "Ongedaan", ["Redo"] = "Opnieuw", ["Tidy names"] = "Namen opschonen", ["Add node..."] = "Knoop toevoegen...",
        ["Add member..."] = "Staaf toevoegen...", ["Title..."] = "Titel...", ["Truss\ngenerator"] = "Vakwerk-\ngenerator", ["2D to 3D"] = "2D naar 3D",
        ["Solve"] = "Oplossen", ["Model\ncheck"] = "Model-\ncontrole", ["Test load"] = "Testlast", ["Show\ndeflection"] = "Doorbuiging\ntonen", ["Animate"] = "Animeren",
        ["Scale"] = "Schaal", ["Check\nrequirements"] = "Eisen\ntoetsen", ["Edit\ndimensions"] = "Maten\naanpassen", ["Optimize\n(lightest)"] = "Optimaliseren\n(lichtst)",
        ["Same profile for all..."] = "Zelfde profiel voor alle...", ["Standard sections..."] = "Standaardprofielen...", ["Clear profiles"] = "Profielen wissen",
        ["Simulation\nlab"] = "Simulatie-\nlab", ["Cutting\nplan"] = "Snij-\nplan", ["Sheets..."] = "Platen...", ["3D view"] = "3D-weergave", ["Fit all"] = "Alles in beeld",
        ["Colour members by"] = "Staven kleuren naar", ["Labels"] = "Labels", ["Member\nnames"] = "Staaf-\nnamen", ["Forces"] = "Krachten", ["Require-\nments"] = "Eisen",
        ["Profiles"] = "Profielen", ["Test rig\nin 3D"] = "Proefopstelling\nin 3D", ["Environment"] = "Omgeving", ["Image..."] = "Afbeelding...",
        ["Calculation\nreport"] = "Reken-\nverslag", ["Bill of\nmaterials"] = "Stuk-\nlijst", ["Cutting\nlist"] = "Snij-\nlijst", ["Solid-\nWorks"] = "Solid-\nWorks",
        ["Build in\nSolidWorks"] = "Bouwen in\nSolidWorks", ["Build in SolidWorks"] = "Bouwen in SolidWorks",
        ["Model built and checked."] = "Model gebouwd en gecontroleerd.",
        ["Stopped. SolidWorks may still have the unfinished model open."] = "Gestopt. SolidWorks kan het onafgemaakte model nog open hebben.",
        ["This truss cannot be built as a bolted model (see the problems)."] = "Dit vakwerk kan niet als gebout model gebouwd worden (zie de problemen).",
        ["The model was built but did not pass all checks (see above)."] = "Het model is gebouwd maar haalt niet alle controles (zie boven).",
        ["Bolted model in SolidWorks (angles, M5 bolts, mates) with checks, parts list and workshop drawings"] =
            "Gebout model in SolidWorks (hoekprofielen, M5-bouten, mates) met controles, stuklijst en werktekeningen",
        ["Output folder"] = "Uitvoermap", ["Browse..."] = "Bladeren...", ["Drawings"] = "Tekeningen", ["Build"] = "Bouwen", ["Stop"] = "Stoppen",
        ["Open folder"] = "Map openen", ["Ready to build"] = "Klaar om te bouwen", ["Building ..."] = "Bezig met bouwen ...",
        ["All drawings (assembly + every piece)"] = "Alle tekeningen (samenstelling + elk stuk)", ["Assembly drawing only"] = "Alleen de samenstellingstekening",
        ["No drawings (model only)"] = "Geen tekeningen (alleen het model)",
        ["Drawings (double-click to open the PDF)"] = "Tekeningen (dubbelklik om de PDF te openen)",
        ["The build is still running. Stop it?"] = "Het bouwen loopt nog. Stoppen?",
        ["SolidWorks is not installed on this PC."] = "SolidWorks is niet geïnstalleerd op deze pc.",
        ["The SolidWorks builder (SolidWorksBuild.exe) is not installed next to Spantwerk."] = "Het SolidWorks-bouwprogramma (SolidWorksBuild.exe) staat niet naast Spantwerk.",
        ["Builds the bolted model in SolidWorks: sheet metal angles driven by a design table, one M5 10.9 bolt per joint with nut and washers, all mates, then checks it. Optionally the workshop drawings (assembly with balloons and parts list, one drawing per piece, also as PDF). It uses the SolidWorks that is open, or starts it: save your own work in SolidWorks first. A full build with drawings takes about 15-20 minutes."] =
            "Bouwt het geboute model in SolidWorks: hoekprofielen van plaat, gestuurd door een ontwerptabel, één M5 10.9-bout per knoop met moer en ringen, alle mates, en controleert het. Desgewenst ook de werktekeningen (samenstelling met ballonnen en stuklijst, één tekening per stuk, ook als PDF). Het gebruikt de SolidWorks die open is, of start die: sla eerst je eigen werk in SolidWorks op. Een volledige bouw met tekeningen duurt ongeveer 15-20 minuten.",
        ["How it\nworks"] = "Zo werkt\nhet", ["Shortcuts"] = "Sneltoetsen", ["About"] = "Over", ["Language"] = "Taal",
        ["Updates"] = "Updates", ["Look for a newer version of Spantwerk"] = "Zoek naar een nieuwere versie van Spantwerk",
        ["Check for updates"] = "Updates\nzoeken", ["Look for a newer version on GitHub when the program starts"] = "Bij het starten op GitHub zoeken naar een nieuwere versie",
        ["Start screen"] = "Startscherm", ["Simulation lab"] = "Simulatielab", ["How it works"] = "Zo werkt het",
        ["Show start screen"] = "Startscherm\ntonen", ["Show guide"] = "Uitleg\ntonen", ["Loads &\nsafety..."] = "Lasten &\nveiligheid...", ["Sheets\n..."] = "Platen\n...",
        ["Reset\nsettings"] = "Instellingen\nherstellen", ["Settings\nfolder"] = "Instellingen-\nmap",
        // ribbon tooltips (most used)
        ["Start screen: new, templates, simulations, recent files"] = "Startscherm: nieuw, sjablonen, simulaties, recente bestanden",
        ["New 2D truss (Ctrl+N)"] = "Nieuw 2D-vakwerk (Ctrl+N)", ["Open a project (.vwp) (Ctrl+O)"] = "Project openen (.vwp) (Ctrl+O)", ["Save (Ctrl+S)"] = "Opslaan (Ctrl+S)",
        ["Click a node or member to see or change it; drag a node to move it (Esc)"] = "Klik een knoop of staaf om hem te bekijken of te wijzigen; sleep een knoop om hem te verplaatsen (Esc)",
        ["Click in the grid to place a node (snaps to grid, nodes and alignment guides)"] = "Klik in het raster om een knoop te plaatsen (vangt op raster, knopen en hulplijnen)",
        ["Click node after node to connect them; Shift = 15° steps; Esc stops"] = "Klik knoop na knoop om ze te verbinden; Shift = stappen van 15°; Esc stopt",
        ["Click a node to choose its support (pinned, roller)"] = "Klik een knoop om de oplegging te kiezen (scharnier, rol)",
        ["Click a node to enter the load (kN or kg)"] = "Klik een knoop om de last in te vullen (kN of kg)",
        ["Click a node or member to delete it"] = "Klik een knoop of staaf om hem te verwijderen",
        ["Connect all nodes automatically (triangulation, skips the keep-clear space)  (A)"] = "Verbind alle knopen automatisch (driehoeken, slaat de vrije ruimte over)  (A)",
        ["Mirror axis (dashed line): every node and member you draw is mirrored; dragging moves both (M)"] = "Spiegelas (stippellijn): elke knoop en staaf die je tekent wordt gespiegeld; slepen verplaatst beide (M)",
        ["New nodes are connected to the nearest nodes automatically"] = "Nieuwe knopen worden automatisch met de dichtstbijzijnde knopen verbonden",
        ["Member forces, reactions, utilisation, failure load and deflection (F5)"] = "Staafkrachten, reacties, benutting, bezwijklast en doorbuiging (F5)",
        ["For every member the lightest profile: steel and aluminium, strip / L / U / box / 2L / 2U (F6)"] = "Per staaf het lichtste profiel: staal en aluminium, strip / L / U / koker / 2L / 2U (F6)",
        ["Utilisation = heat map of how hard each member works"] = "Benutting = kleurenkaart van hoe zwaar elke staaf belast wordt",
        ["Scene behind the truss"] = "Omgeving achter het vakwerk",
        // panels
        ["Results"] = "Resultaten", ["Members & profiles"] = "Staven & profielen", ["Requirements"] = "Eisen", ["Info"] = "Info", ["Properties"] = "Eigenschappen",
        ["Support reactions"] = "Oplegreacties", ["Nodes  (double-click to edit)"] = "Knopen  (dubbelklik = wijzigen)",
        ["Click a node or a member in the drawing to see and change its data here."] = "Klik een knoop of staaf in de tekening om hier de gegevens te zien en te wijzigen.",
        ["MODEL"] = "MODEL", ["MEMBER NAMES"] = "STAAFNAMEN", ["ASSIGN PROFILE"] = "PROFIEL TOEWIJZEN",
        ["Title"] = "Titel", ["Type"] = "Soort", ["Nodes"] = "Knopen", ["Members"] = "Staven", ["Stability"] = "Stabiliteit", ["Safety factor"] = "Veiligheidsfactor",
        ["Loads & safety..."] = "Lasten & veiligheid...", ["Tidy node names"] = "Knoopnamen opschonen", ["Name"] = "Naam", ["Length"] = "Lengte", ["Force"] = "Kracht",
        ["Profile"] = "Profiel", ["Section"] = "Doorsnede", ["Mass"] = "Massa", ["Flat strip"] = "Vlakke strook", ["Utilisation"] = "Benutting", ["Capacity"] = "Capaciteit",
        ["Bolts"] = "Bouten", ["Fails at"] = "Bezwijkt bij", ["Shape"] = "Vorm", ["Metal"] = "Metaal", ["h / width [mm]"] = "h / breedte [mm]", ["flange b [mm]"] = "flens b [mm]",
        ["This member"] = "Deze staaf", ["Delete member"] = "Staaf verwijderen", ["Apply"] = "Toepassen", ["tension"] = "trek", ["compression"] = "druk",
        ["compression (buckling!)"] = "druk (knik!)", ["zero-force member"] = "nulstaaf", ["zero"] = "nul", ["not solved yet (F5)"] = "nog niet berekend (F5)",
        ["2D truss"] = "2D-vakwerk", ["3D truss"] = "3D-vakwerk",
        ["TC = top chord, BC = bottom chord, V = vertical, D = diagonal, LG = support leg; in 3D also C = chord, P = purlin, X = bracing. Numbered from left to right."] =
            "TC = bovenrand, BC = onderrand, V = verticaal, D = diagonaal, LG = poot naar de oplegging; in 3D ook C = rand, P = gording, X = windverband. Genummerd van links naar rechts.",
        ["Structure mass"] = "Massa constructie", ["Predicted failure load"] = "Voorspelde bezwijklast", ["Efficiency"] = "Efficiëntie",
        ["carried load / own weight"] = "gedragen last / eigen gewicht", ["Highest utilisation"] = "Hoogste benutting", ["Deflection at load"] = "Doorbuiging bij de last",
        ["Working load"] = "Toelaatbare last", ["Largest tension"] = "Grootste trek", ["Largest compression"] = "Grootste druk", ["Max. displacement"] = "Max. verplaatsing",
        ["all members OK"] = "alle staven voldoen", ["Check again"] = "Opnieuw toetsen", ["Edit dimensions..."] = "Maten aanpassen...", ["Optimize (F6)"] = "Optimaliseren (F6)",
        ["Cutting plan"] = "Snijplan", ["Node"] = "Knoop", ["x [mm]"] = "x [mm]", ["Support / load"] = "Oplegging / last", ["L [mm]"] = "L [mm]", ["Reaction"] = "Reactie",
        ["Value [kN]"] = "Waarde [kN]", ["Requirement"] = "Eis", ["Details"] = "Toelichting", ["Util."] = "Benut.", ["Governing"] = "Maatgevend", ["Mass [g]"] = "Massa [g]",
        ["No model yet. Choose a template on the start screen or draw one yourself."] = "Nog geen model. Kies een sjabloon op het startscherm of teken zelf.",
        ["Not solved yet. Press Solve (F5) to see member forces, reactions and deflection."] = "Nog niet berekend. Klik Oplossen (F5) voor staafkrachten, reacties en doorbuiging.",
        ["Ready"] = "Klaar",
        // start screen
        ["New 2D truss"] = "Nieuw 2D-vakwerk", ["New 3D truss"] = "Nieuw 3D-vakwerk", ["Open project..."] = "Project openen...", ["Welcome"] = "Welkom",
        ["Design, calculate and optimize the lightest truss for your project."] = "Ontwerp, bereken en optimaliseer het lichtste vakwerk voor je project.",
        ["Go to the editor  →"] = "Naar de editor  →", ["Create"] = "Maken", ["Build your own truss"] = "Zelf een vakwerk bouwen",
        ["Empty 2D drawing: place nodes, connect members, use symmetry and auto members."] = "Lege 2D-tekening: knopen plaatsen, staven verbinden, symmetrie en autostaven gebruiken.",
        ["Empty 3D model; or draw in 2D and use '2D to 3D'."] = "Leeg 3D-model; of teken in 2D en gebruik '2D naar 3D'.",
        ["Truss generator"] = "Vakwerkgenerator", ["Warren, Pratt, Howe, K-truss, Fink or arch with your own span and height."] = "Warren, Pratt, Howe, K-vakwerk, Fink of boog met eigen overspanning en hoogte.",
        ["Open a project"] = "Project openen", ["A .vwp file from Spantwerk or VakwerkFBD."] = "Een .vwp-bestand van Spantwerk of VakwerkFBD.",
        ["Build from a project template  (SEM1, with the requirements of the project booklet)"] = "Bouwen vanuit een projectsjabloon  (SEM1, met de eisen uit het projectboekje)",
        ["Greenhouse roof truss over a 900 × 700 mm free space, heating element of 70 kg in the middle."] = "Kasdakspant over een vrije ruimte van 900 × 700 mm, verwarmingselement van 70 kg in het midden.",
        ["Roof with a cantilever; 70 kg hangs from a carabiner at the tip."] = "Dak met overstek; 70 kg hangt aan een karabijnhaak aan het eind.",
        ["Quay crane that lifts 70 kg over the water; the base plate is the only support."] = "Kadekraan die 70 kg boven het water tilt; de basisplaat is de enige oplegging.",
        ["Open template"] = "Sjabloon openen  →", ["Open template  →"] = "Sjabloon openen  →", ["Open in the lab  →"] = "Openen in het lab  →",
        ["Simulations  (test profiles, search the lightest layout)"] = "Simulaties  (profielen testen, lichtste opbouw zoeken)",
        ["Load the project truss with strip, L, U, box, 2L or 2U profiles in steel or aluminium, compare mass, failure load and efficiency, or let the lab search all layouts."] =
            "Belast het projectvakwerk met strip-, L-, U-, koker-, 2L- of 2U-profielen in staal of aluminium, vergelijk massa, bezwijklast en efficiëntie, of laat het lab alle opbouwen doorzoeken.",
        ["Truss types"] = "Vakwerksoorten", ["Recent"] = "Recent", ["Tips"] = "Tips", ["Show this screen at start-up"] = "Dit scherm tonen bij het opstarten",
        ["No recent projects yet. Saved projects appear here."] = "Nog geen recente projecten. Opgeslagen projecten verschijnen hier.",
        ["•  Press M to switch the symmetry line on: everything you draw is mirrored."] = "•  Druk op M voor de symmetrielijn: alles wat je tekent wordt gespiegeld.",
        ["•  Place a few nodes and press A (Auto members) to connect them."] = "•  Plaats een paar knopen en druk op A (Autostaven) om ze te verbinden.",
        ["•  Colour by Utilisation shows where the weak spots are."] = "•  Kleuren naar Benutting laat zien waar de zwakke plekken zitten.",
        ["•  Optimize (F6) compares steel and aluminium for every member."] = "•  Optimaliseren (F6) vergelijkt staal en aluminium per staaf.",
        ["•  Analysis > Show deflection animates how far the truss bends."] = "•  Berekenen > Doorbuiging tonen laat zien hoe ver het vakwerk doorbuigt.",
        // how it works
        ["From an idea to the lightest truss that carries the test load, in five steps."] = "Van idee naar het lichtste vakwerk dat de testlast draagt, in vijf stappen.",
        ["Supports and load"] = "Opleggingen en last", ["Solve (F5)"] = "Oplossen (F5)", ["Check and build"] = "Controleren en bouwen", ["Got it"] = "Begrepen",
        ["Don't show this again at start-up"] = "Niet meer tonen bij het opstarten",
        ["Pick a project template (KUBO, Octatube, Mammoet) or a truss generator on the start screen, or draw yourself: Node, then Member. Symmetry (M) mirrors everything you draw; Auto members (A) connects your nodes."] =
            "Kies een projectsjabloon (KUBO, Octatube, Mammoet) of een vakwerkgenerator op het startscherm, of teken zelf: Knoop, dan Staaf. Symmetrie (M) spiegelt alles wat je tekent; Autostaven (A) verbindt je knopen.",
        ["Choose Support or Load and click a node. Analysis > Test load puts the 70 kg on the load point."] = "Kies Oplegging of Belasting en klik een knoop. Berekenen > Testlast zet de 70 kg op het lastpunt.",
        ["Member forces, reactions and deflection. Colour by Utilisation shows a heat map from green (easy) to red (critical), with a legend."] =
            "Staafkrachten, reacties en doorbuiging. Kleuren naar Benutting geeft een kleurenkaart van groen (licht) tot rood (kritiek), met legenda.",
        ["Every member gets the lightest profile in steel or aluminium: flat strip, L, U, box, 2L or 2U, with safety factor, buckling, bolts and the available sheets taken into account. Click a member to change its profile yourself."] =
            "Elke staaf krijgt het lichtste profiel in staal of aluminium: strip, L, U, koker, 2L of 2U, rekening houdend met veiligheidsfactor, knik, bouten en de beschikbare platen. Klik een staaf om zelf het profiel te wijzigen.",
        ["Requirements shows what the project demands. Cutting plan nests the strips on the sheets; Report makes the calculation report, bill of materials, cutting list and a SolidWorks export."] =
            "Eisen toont wat het project vraagt. Snijplan legt de stroken op de platen; Rapport maakt het rekenverslag, de stuklijst, de snijlijst en een SolidWorks-export.",
        ["Mouse: wheel = zoom, right-drag = pan; in 3D left-drag = rotate.  Shortcuts: Report > Shortcuts."] = "Muis: wieltje = zoomen, rechts slepen = schuiven; in 3D links slepen = draaien.  Sneltoetsen: Rapport > Sneltoetsen.",
        // dialogs
        ["OK"] = "OK", ["Cancel"] = "Annuleren", ["Loads & safety"] = "Lasten & veiligheid", ["Available sheets"] = "Beschikbare platen",
        ["Optimize: lightest profile per member"] = "Optimaliseren: lichtste profiel per staaf", ["Same profile for all members"] = "Zelfde profiel voor alle staven",
        ["Standard sections"] = "Standaardprofielen", ["Symmetry axis"] = "Symmetrieas", ["Add node"] = "Knoop toevoegen", ["Add member"] = "Staaf toevoegen",
        ["From node"] = "Van knoop", ["To node"] = "Naar knoop", ["Truss type"] = "Vakwerksoort", ["Span [mm]"] = "Overspanning [mm]", ["Height [mm]"] = "Hoogte [mm]",
        ["Number of panels"] = "Aantal velden", ["Mass [kg]"] = "Massa [kg]", ["Remove other loads"] = "Andere lasten verwijderen",
        ["Steel (DC01 sheet)"] = "Staal (DC01-plaat)", ["Aluminium (1050A sheet)"] = "Aluminium (1050A-plaat)", ["Sheet thickness [mm]"] = "Plaatdikte [mm]",
        ["Smallest profile size [mm]"] = "Kleinste profielmaat [mm]", ["Largest profile size [mm]"] = "Grootste profielmaat [mm]", ["Size step [mm]"] = "Maatstap [mm]",
        ["Maximum utilisation (1.0 = 100 %)"] = "Maximale benutting (1,0 = 100 %)", ["Stay within the available sheets"] = "Binnen de beschikbare platen blijven",
        ["Safety factor (forces × SF must be below the capacity)"] = "Veiligheidsfactor (krachten × VF moeten onder de capaciteit blijven)",
        ["Dynamic load factor (1.0 = static)"] = "Dynamische factor (1,0 = statisch)", ["Include self-weight (members and joints)"] = "Eigen gewicht meenemen (staven en verbindingen)",
        ["Buckling length factor β (1.0 = pinned ends)"] = "Kniklengtefactor β (1,0 = scharnierend)", ["Deflection limit at the load [mm]"] = "Doorbuigingsgrens bij de last [mm]",
        ["Check bolts (shear and bearing)"] = "Bouten toetsen (afschuiving en stuik)", ["Bolt size"] = "Boutmaat", ["Bolts per member end"] = "Bouten per staafeinde",
        ["End distance e1 [mm]"] = "Eindafstand e1 [mm]", ["Count bolts and gusset plates in the mass"] = "Bouten en knoopplaten meetellen in de massa",
        ["Gusset area per member end [mm²]"] = "Knoopplaat per staafeinde [mm²]", ["Box (closed, folded)"] = "Koker (gesloten, gezet)", ["U-profile (channel)"] = "U-profiel",
        ["L-profile (angle)"] = "L-profiel (hoek)", ["2L (two angles back to back)"] = "2L (twee hoeken rug aan rug)", ["2U (two channels back to back)"] = "2U (twee U's rug aan rug)",
        // simulation lab / cutting plan
        ["Set-up"] = "OPSTELLING", ["SET-UP"] = "OPSTELLING", ["TEST ONE PROFILE FOR ALL MEMBERS"] = "EEN PROFIEL VOOR ALLE STAVEN TESTEN", ["OPTIMIZE"] = "OPTIMALISEREN",
        ["USE THE RESULT"] = "RESULTAAT GEBRUIKEN", ["Truss"] = "Vakwerk", ["Test load [kg]"] = "Testlast [kg]", ["Run test"] = "Test uitvoeren",
        ["Compare all profiles"] = "Alle profielen vergelijken", ["Optimize per member"] = "Per staaf optimaliseren", ["Search all layouts"] = "Alle opbouwen doorzoeken",
        ["Stop search"] = "Zoeken stoppen", ["Colour by"] = "Kleuren naar", ["Show deflection"] = "Doorbuiging tonen", ["Open in the editor"] = "Openen in de editor",
        ["Comparison  (click a row to show it)"] = "Vergelijking  (klik een regel om hem te tonen)", ["Verdict"] = "Oordeel", ["Design"] = "Ontwerp",
        ["Test a project truss with different profiles and metals, or let the lab search all layouts for the lightest design."] =
            "Test een projectvakwerk met verschillende profielen en metalen, of laat het lab alle opbouwen doorzoeken naar het lichtste ontwerp.",
        ["Piece"] = "Stuk", ["Strip width"] = "Strookbreedte", ["Folding"] = "Zetten", ["Save cutting list (CSV)"] = "Snijlijst opslaan (CSV)",
        ["✔  All strips fit on the available sheets"] = "✔  Alle stroken passen op de beschikbare platen", ["✖  The strips do NOT fit on the available sheets"] = "✖  De stroken passen NIET op de beschikbare platen",
        ["Deflection"] = "Doorbuiging", ["Steel (DC01)"] = "Staal (DC01)", ["Aluminium (1050A)"] = "Aluminium (1050A)",
        // canvas
        ["Start here"] = "Begin hier", ["Material"] = "Materiaal", ["Steel"] = "Staal", ["Aluminium"] = "Aluminium", ["No profile"] = "Geen profiel",
        ["Axial force  (blue = compression, red = tension)"] = "Normaalkracht  (blauw = druk, rood = trek)",
        ["Axial force: blue = compression, red = tension"] = "Normaalkracht: blauw = druk, rood = trek",
        ["Relative load  |N| / |N|max  (no profiles yet)"] = "Relatieve belasting  |N| / |N|max  (nog geen profielen)", ["Relative load |N| / |N|max"] = "Relatieve belasting |N| / |N|max",
        ["Pick a template on the Home screen (KUBO, Octatube, Mammoet, or a truss generator),\nor click  Node  and click in the grid, then  Member  to connect nodes.\nTip: place a few nodes and press  Auto members  to connect them for you."] =
            "Kies een sjabloon op het startscherm (KUBO, Octatube, Mammoet of een vakwerkgenerator),\nof klik op  Knoop  en klik in het raster, daarna  Staaf  om knopen te verbinden.\nTip: plaats een paar knopen en druk op  Autostaven  om ze te laten verbinden.",
        ["Node: click in the grid  ·  snaps to grid, nodes and dashed alignment guides"] = "Knoop: klik in het raster  ·  vangt op raster, knopen en hulplijnen",
        ["Member: click node after node (empty spot = new node)  ·  Shift = 15° steps  ·  Esc = stop"] = "Staaf: klik knoop na knoop (lege plek = nieuwe knoop)  ·  Shift = 15°-stappen  ·  Esc = stoppen",
        ["Support: click a node"] = "Oplegging: klik een knoop", ["Load: click a node"] = "Belasting: klik een knoop", ["Delete: click a node or member"] = "Verwijderen: klik een knoop of staaf",
        ["Select: click a node or member  ·  drag to move  ·  wheel = zoom, right-drag = pan"] = "Selecteren: klik een knoop of staaf  ·  slepen = verplaatsen  ·  wieltje = zoomen, rechts slepen = schuiven",
        // settings tab
        ["Interface language"] = "Taal van het programma", ["Restart now?"] = "Nu opnieuw starten?",
        ["Reset all settings to their defaults? The program restarts."] = "Alle instellingen terugzetten naar de standaard? Het programma start opnieuw.",
        ["Unexpected error"] = "Onverwachte fout",
        ["Bolts &\ngussets"] = "Bouten &\nknoopplaten", ["Bolts & gusset plates in 3D"] = "Bouten & knoopplaten in 3D",
        ["3D: gusset plates, bolts, washers and nuts at every joint (bolt size and number from Loads & safety)"] = "3D: knoopplaten, bouten, ringen en moeren bij elke verbinding (boutmaat en aantal uit Lasten & veiligheid)",
        // sheets
        ["SHEETS (PROJECT BOOKLET)"] = "PLATEN (PROJECTBOEKJE)", ["Sheets (project booklet)"] = "Platen (projectboekje)", ["Steel DC01"] = "Staal DC01",
        ["Design must fit on the sheets"] = "Ontwerp moet uit de platen passen", ["More sheet options..."] = "Meer plaatopties...",
        ["1 or 1.5 mm (choose the best)"] = "1 of 1,5 mm (beste kiezen)", ["1, 1.5 or 2 mm (choose the best)"] = "1, 1,5 of 2 mm (beste kiezen)",
        ["Booklet: 1 steel + 1 aluminium sheet, 1000 × 500 mm"] = "Boekje: 1 staal- + 1 aluminiumplaat, 1000 × 500 mm",
        ["Booklet, smallest within tolerance: 990 × 490 mm"] = "Boekje, kleinste binnen tolerantie: 990 × 490 mm",
        ["Booklet + third sheet (steel)"] = "Boekje + derde plaat (staal)", ["Booklet + third sheet (aluminium)"] = "Boekje + derde plaat (aluminium)",
        ["Custom sizes"] = "Eigen maten", ["Steel DC01 thickness"] = "Dikte staal DC01", ["Aluminium 1050A thickness"] = "Dikte aluminium 1050A",
        ["Steel DC01 sheet thickness"] = "Plaatdikte staal DC01", ["Aluminium 1050A sheet thickness"] = "Plaatdikte aluminium 1050A",
        ["The design must fit on these sheets"] = "Het ontwerp moet uit deze platen passen", ["Cut the gusset plates from the sheets too"] = "Knoopplaten ook uit de platen knippen",
        ["Must fit on the sheets (all cut pieces)"] = "Moet uit de platen passen (alle gesneden delen)",
        ["Custom: steel sheet length [mm]"] = "Eigen maten: lengte staalplaat [mm]", ["Custom: steel sheet width [mm]"] = "Eigen maten: breedte staalplaat [mm]",
        ["Custom: number of steel sheets"] = "Eigen maten: aantal staalplaten", ["Custom: aluminium sheet length [mm]"] = "Eigen maten: lengte aluminiumplaat [mm]",
        ["Custom: aluminium sheet width [mm]"] = "Eigen maten: breedte aluminiumplaat [mm]", ["Custom: number of aluminium sheets"] = "Eigen maten: aantal aluminiumplaten",
        ["Cutting loss between strips [mm]"] = "Snijverlies tussen stroken [mm]", ["Longest strip the shear can cut [mm]"] = "Langste strook die de knipbank kan knippen [mm]",
        ["Made of"] = "Bestaat uit", ["3D (two planes + bracing)"] = "3D (twee vlakken + verband)",
        ["Robustness check"] = "Robuustheidscontrole", ["Robustness\ncheck"] = "Robuustheids-\ncontrole", ["ROBUSTNESS"] = "ROBUUSTHEID", ["Check robustness"] = "Robuustheid controleren",
        ["Run again"] = "Opnieuw uitvoeren", ["Scatter settings..."] = "Spreiding instellen...", ["Scatter settings"] = "Spreiding",
        ["Calculated (nominal)"] = "Berekend (nominaal)", ["perfect material and joints"] = "perfect materiaal en verbindingen",
        ["5 % lower bound"] = "5 %-ondergrens", ["19 of 20 built copies carry at least this"] = "19 van de 20 gebouwde exemplaren dragen minstens dit",
        ["Median / 95 %"] = "Mediaan / 95 %", ["Robust score"] = "Robuuste score", ["5 % lower bound / own weight"] = "5 %-ondergrens / eigen gewicht",
        ["Booklet score (nominal)"] = "Boekje-score (nominaal)", ["Chance below the test load"] = "Kans onder de testlast",
        ["FAILURE LOAD OF THE BUILT COPIES"] = "BEZWIJKLAST VAN DE GEBOUWDE EXEMPLAREN", ["WHERE IT FAILS FIRST"] = "WAAR HET EERST BEZWIJKT",
        ["Robust score (5 % lower bound ÷ own weight)"] = "Robuuste score (5 %-ondergrens ÷ eigen gewicht)",
        ["Checking robustness of the best designs ..."] = "Robuustheid van de beste ontwerpen controleren ...",
        ["Every member needs a profile first (Optimize, F6)."] = "Elke staaf heeft eerst een profiel nodig (Optimaliseren, F6).",
        ["Real strength / assumed minimum (mean)"] = "Echte sterkte / aangenomen minimum (gemiddeld)", ["Strength scatter per sheet (CoV)"] = "Spreiding sterkte per plaat (VC)",
        ["Stiffness scatter (CoV)"] = "Spreiding stijfheid (VC)", ["Sheet thickness tolerance [mm]"] = "Diktetolerantie plaat [mm]",
        ["Crooked strips: imperfection factor up to"] = "Kromme stroken: imperfectiefactor tot", ["Joint: force off-centre up to [mm]"] = "Verbinding: kracht uit het midden tot [mm]",
        ["Joint: bolt group at least this strong (0-1)"] = "Verbinding: boutgroep minstens zo sterk (0-1)", ["Node position error [mm] (standard deviation)"] = "Fout in knooppositie [mm] (standaardafwijking)",
        ["Number of copies"] = "Aantal exemplaren", ["Rank by"] = "Rangschikken op", ["Lightest (own mass)"] = "Lichtste (eigen massa)", ["Booklet score (load ÷ own weight)"] = "Boekje-score (last ÷ eigen gewicht)", ["overloaded or too slender"] = "overbelast of te slank", ["deflects too much"] = "buigt te ver door", ["does not fit on the sheets"] = "past niet uit de platen", ["Workshop"] = "Werkplaats", ["Different profiles"] = "Verschillende profielen", ["no limit"] = "geen grens",
        ["NOT BUILDABLE: "] = "NIET TE BOUWEN: ", ["Max. different profiles (0 = no limit)"] = "Max. verschillende profielen (0 = geen grens)",
        ["None of the designs fits on the sheets with buildable bolted profiles. Try a third sheet (the booklet allows one), a single truss plane (2D), or allow more different profiles."] =
            "Geen enkel ontwerp past uit de platen met bouwbare geboute profielen. Probeer een derde plaat (het boekje staat er een toe), één vakwerkvlak (2D), of sta meer verschillende profielen toe.",
        // torsion
        ["Torsion (load off-centre)"] = "Torsie (last uit het midden)",
        ["Centred load: no twist (the static test case)."] = "Last in het midden: geen torsie (de statische testsituatie).",
        ["Works on 3D designs (two truss planes): generate in 3D or open a 3D design. The generator then optimizes every design for this twist."] =
            "Werkt op 3D-ontwerpen (twee vakwerkvlakken): genereer in 3D of open een 3D-ontwerp. De generator optimaliseert dan elk ontwerp voor deze torsie.",
        ["Shifts the test load sideways between the two truss planes. The structure is twisted by M = F × e; the bracing between the planes has to carry it. 0 = centred static load."] =
            "Verschuift de testlast zijwaarts tussen de twee vakwerkvlakken. De constructie wordt getordeerd met M = F × e; het verband tussen de vlakken moet dat opnemen. 0 = statische last in het midden.",
        ["3D (two planes + bracing)"] = "3D (twee vlakken + verband)", ["2D (one truss plane)"] = "2D (één vakwerkvlak)",
        // design generator
        ["GENERATE DESIGNS"] = "ONTWERPEN GENEREREN", ["Generate designs"] = "Ontwerpen genereren", ["Search depth"] = "Zoekdiepte", ["Metals"] = "Metalen",
        ["Quick"] = "Snel", ["Normal"] = "Normaal", ["Thorough"] = "Grondig", ["Stop"] = "Stoppen",
        ["Steel + aluminium"] = "Staal + aluminium", ["Steel only"] = "Alleen staal", ["Aluminium only"] = "Alleen aluminium",
        ["Joints"] = "Verbindingen", ["Bolted directly (no gusset plates)"] = "Direct gebout (geen knoopplaten)", ["With gusset plates"] = "Met knoopplaten",
        ["This project must use both steel and aluminium: allow both metals."] = "Dit project moet staal en aluminium gebruiken: sta beide metalen toe.",
        ["KUBO must use both steel and aluminium: choose Steel + aluminium under Metals."] = "KUBO moet staal en aluminium gebruiken: kies Staal + aluminium bij Metalen.",
        ["each at least 20 % of the length"] = "elk minstens 20 % van de lengte", ["each at least 30 % of the length"] = "elk minstens 30 % van de lengte",
        ["each at least 40 % of the length"] = "elk minstens 40 % van de lengte", ["half steel, half aluminium"] = "half staal, half aluminium",
        ["at least 2 members each"] = "elk minstens 2 staven", ["Steel / alu (KUBO)"] = "Staal / alu (KUBO)",
        ["KUBO must use steel and aluminium: the smallest share of the total member length in each metal"] = "KUBO moet staal en aluminium gebruiken: het kleinste aandeel van de totale staaflengte per metaal",
        ["2D is for comparing only: a single truss plane on legs falls over sideways. To build it, generate in 3D (two planes + bracing)."] =
            "2D is alleen om te vergelijken: één vakwerkvlak op poten valt zijwaarts om. Om te bouwen: genereer in 3D (twee vlakken + schoren).",
        ["A buildable KUBO in 3D (two planes, braced legs on both sides, 50 cm strips) needs about 1 m² of strips: more than two sheets hold. Choose Sheets > Booklet + third sheet (aluminium); the booklet allows a third sheet."] =
            "Een bouwbare KUBO in 3D (twee vlakken, geschoorde poten aan beide kanten, stroken van 50 cm) heeft ongeveer 1 m² aan stroken nodig: meer dan twee platen. Kies Platen > Boekje + derde plaat (aluminium); het boekje staat een derde plaat toe.",
        ["KUBO: every member must be one strip of at most 50 cm, so single legs of about 1 m are not possible. Choose Legs and towers or Only towers."] =
            "KUBO: elke staaf moet één strook van maximaal 50 cm zijn, dus losse poten van ongeveer 1 m kunnen niet. Kies Poten en torens of Alleen torens.",
        ["Max. deflection [mm]"] = "Max. doorbuiging [mm]", ["Build space left [mm]"] = "Bouwruimte links [mm]", ["Build space right [mm]"] = "Bouwruimte rechts [mm]",
        ["Maximum height [mm]"] = "Maximale hoogte [mm]", ["Load point: x [mm]"] = "Lastpunt: x [mm]", ["Load point: tolerance x [mm]"] = "Lastpunt: tolerantie x [mm]",
        ["Load point: minimum height [mm]"] = "Lastpunt: minimale hoogte [mm]",
        ["Load point: maximum height [mm] (0 = none)"] = "Lastpunt: maximale hoogte [mm] (0 = geen)", ["Project requirements"] = "Projecteisen",
        ["Dimensions in mm, from the left edge and the top of the pallet."] = "Maten in mm, vanaf de linkerrand en de bovenkant van de pallet.",
        ["Pallet width [mm]"] = "Palletbreedte [mm]", ["Pallet depth [mm]"] = "Palletdiepte [mm]", ["Must use steel and aluminium"] = "Moet staal en aluminium gebruiken",
        ["Longest member, one strip [mm] (0 = no limit, longer members spliced)"] = "Langste staaf, één strook [mm] (0 = geen grens, langere staven gebout verlengd)",
        ["The build space must have a width and a height, and the test load must be more than 0 kg."] = "De bouwruimte moet een breedte en hoogte hebben, en de testlast moet meer dan 0 kg zijn.",
        ["Edit requirements..."] = "Eisen aanpassen...", ["Reset to booklet"] = "Terug naar boekje", ["Open design..."] = "Ontwerp openen...", ["Own design"] = "Eigen ontwerp",
        ["Project type"] = "Soort project", ["Requirements: your own"] = "Eisen: eigen", ["Requirements: project booklet"] = "Eisen: projectboekje", ["build space"] = "bouwruimte",
        ["Requirements: none (your own design without project requirements)."] = "Eisen: geen (eigen ontwerp zonder projecteisen).",
        ["Your own build space, free space, base plates, load point, test load and rules"] = "Eigen bouwruimte, vrije ruimte, grondplaten, lastpunt, testlast en regels",
        ["Use the requirements of the project booklet again"] = "Weer de eisen uit het projectboekje gebruiken", ["Load your own design (.vwp) into the lab"] = "Je eigen ontwerp (.vwp) in het lab laden",
        ["Your own design has no project requirements yet. Click Edit requirements... and choose the project type (KUBO, Octatube or Mammoet) whose layouts the generator should build."] =
            "Je eigen ontwerp heeft nog geen projecteisen. Klik op Eisen aanpassen... en kies het soort project (KUBO, Octatube of Mammoet) waarvan de generator opbouwen moet maken.",
        ["Your own design has no requirements yet. Start from the requirements of which project? You can change every dimension next."] =
            "Je eigen ontwerp heeft nog geen eisen. Beginnen met de eisen van welk project? Daarna kun je elke maat aanpassen.",
        ["New project"] = "Nieuw project", ["Edit project"] = "Project bewerken", ["New project..."] = "Nieuw project...", ["My project"] = "Mijn project",
        ["Describe the test rig: where the truss may stand, what it must keep clear and which forces act on it. The generator builds the lightest trusses around it."] =
            "Beschrijf de testopstelling: waar het vakwerk mag staan, wat het vrij moet houden en welke krachten erop werken. De generator bouwt er de lichtste vakwerken omheen.",
        ["Project"] = "Project", ["Name"] = "Naam", ["Width of the build space [mm]"] = "Breedte van de bouwruimte [mm]", ["Depth (for 3D) [mm]"] = "Diepte (voor 3D) [mm]",
        ["Supports (base plates on the floor)"] = "Opleggingen (grondplaten op de vloer)", ["Obstacles: keep clear (rectangles)"] = "Obstakels: vrijhouden (rechthoeken)",
        ["Obstacles: keep clear (circles)"] = "Obstakels: vrijhouden (cirkels)", ["Forces"] = "Krachten", ["Rules"] = "Regels",
        ["From x [mm]"] = "Van x [mm]", ["To x [mm]"] = "Tot x [mm]", ["Left [mm]"] = "Links [mm]", ["Right [mm]"] = "Rechts [mm]", ["Bottom [mm]"] = "Onder [mm]", ["Top [mm]"] = "Boven [mm]",
        ["Centre x [mm]"] = "Midden x [mm]", ["Centre y [mm]"] = "Midden y [mm]", ["Diameter [mm]"] = "Diameter [mm]", ["x [mm]"] = "x [mm]", ["y [mm]"] = "y [mm]",
        ["kg down"] = "kg omlaag", ["kg sideways (+ = right)"] = "kg opzij (+ = rechts)", ["Longest member, one strip [mm] (0 = no limit)"] = "Langste staaf, één strook [mm] (0 = geen grens)",
        ["x from the left edge of the build space, y from the floor. Add a row in the empty bottom line of a table; select a row and press Delete to remove it."] =
            "x vanaf de linkerrand van de bouwruimte, y vanaf de vloer. Voeg een regel toe in de lege onderste regel van een tabel; selecteer een regel en druk op Delete om hem te verwijderen.",
        ["Delete project"] = "Project verwijderen", ["Save"] = "Opslaan", ["Show optimal layout"] = "Optimale opbouw tonen", ["Preview"] = "Voorbeeld",
        ["The load path the generator finds around the obstacles (the start for the Simulation lab)"] = "Het krachtenpad dat de generator om de obstakels vindt (het begin voor het simulatielab)",
        ["Enter numbers in mm."] = "Vul getallen in mm in.", ["Give the project a name."] = "Geef het project een naam.",
        ["KUBO, Octatube and Mammoet are the booklet projects: choose another name."] = "KUBO, Octatube en Mammoet zijn de projecten uit het boekje: kies een andere naam.",
        ["The build space needs a width and a height."] = "De bouwruimte heeft een breedte en hoogte nodig.", ["Add at least one support (base plate)."] = "Voeg minstens één oplegging (grondplaat) toe.",
        ["Add at least one force."] = "Voeg minstens één kracht toe.", ["outside the build space."] = "buiten de bouwruimte.",
        ["inside an obstacle: the truss cannot reach it."] = "binnen een obstakel: het vakwerk kan er niet bij.", ["has no force (kg)."] = "heeft geen kracht (kg).",
        ["One narrow support: the truss can only stand if the support is wide enough (two supports are safer)."] = "Eén smalle oplegging: het vakwerk staat alleen als de oplegging breed genoeg is (twee opleggingen zijn veiliger).",
        ["The project is complete. Show optimal layout shows the load path; Save to use it in the Simulation lab."] = "Het project is compleet. Optimale opbouw tonen laat het krachtenpad zien; Opslaan om het in het simulatielab te gebruiken.",
        ["Searching the load path around the obstacles ..."] = "Krachtenpad om de obstakels zoeken ...",
        ["No stable truss found: check that the forces can be reached from the supports past the obstacles, or allow longer members."] = "Geen stabiel vakwerk gevonden: controleer of de krachten vanaf de opleggingen langs de obstakels bereikbaar zijn, of sta langere staven toe.",
        ["Optimal layout"] = "Optimale opbouw", ["nodes"] = "knopen", ["members"] = "staven", ["The Simulation lab optimizes the profiles and tries more variants."] = "Het simulatielab optimaliseert de profielen en probeert meer varianten.",
        ["Delete this project? This cannot be undone."] = "Dit project verwijderen? Dit kan niet ongedaan worden.",
        ["Own project"] = "Eigen project", ["support(s)"] = "oplegging(en)", ["obstacle(s)"] = "obstakel(s)", ["force(s)"] = "kracht(en)",
        ["Your own project: build space, supports, obstacles and forces; the generator builds around them"] = "Eigen project: bouwruimte, opleggingen, obstakels en krachten; de generator bouwt eromheen",
        ["For your own project, use Generate designs: it searches the load paths around your obstacles."] = "Gebruik voor je eigen project Ontwerpen genereren: dat zoekt de krachtenpaden om je obstakels.",
        ["Lightest truss of a quick search"] = "Lichtste vakwerk van een snelle zoektocht", ["The Simulation lab tries many more variants, also in 3D."] = "Het simulatielab probeert veel meer varianten, ook in 3D.",
        ["No truss found that carries the forces: check that the forces can be reached from the supports past the obstacles, or allow longer members."] =
            "Geen vakwerk gevonden dat de krachten draagt: controleer of de krachten vanaf de opleggingen langs de obstakels bereikbaar zijn, of sta langere staven toe.",
        ["A quick search: the lightest truss the generator builds around the obstacles"] = "Een snelle zoektocht: het lichtste vakwerk dat de generator om de obstakels bouwt",
        ["No profiles yet: run a test with one profile, compare all profiles, or optimize per member."] = "Nog geen profielen: test met één profiel, vergelijk alle profielen of optimaliseer per staaf.",
        ["The project is complete. Show optimal layout shows the lightest truss of a quick search; Save to use it in the Simulation lab."] =
            "Het project is compleet. Optimale opbouw tonen laat het lichtste vakwerk van een snelle zoektocht zien; Opslaan om het in het simulatielab te gebruiken.",
        ["0 layouts"] = "0 opbouwen",
        ["No layout fits this project: the generator needs a support (base plate) on which a tower fits beside the obstacles, and every force reachable from a truss over the obstacles with members of at most one strip. Check the supports, the obstacles and the forces (all sizes in mm) in Edit requirements..."] =
            "Geen opbouw past bij dit project: de generator heeft een oplegging (grondplaat) nodig waarop een toren naast de obstakels past, en elke kracht moet bereikbaar zijn vanaf een vakwerk over de obstakels met staven van hooguit één strook. Controleer de opleggingen, obstakels en krachten (alle maten in mm) bij Eisen aanpassen...",
        ["No layout fits the build space with these settings."] = "Geen opbouw past in de bouwruimte met deze instellingen.",
        ["No design is strong enough: even the strongest sheet profiles cannot carry these forces over these lengths (they buckle or the bolts tear out). Make the forces smaller, the project smaller (all sizes are in mm), or allow longer members and thicker sheets."] =
            "Geen ontwerp is sterk genoeg: zelfs de sterkste plaatprofielen kunnen deze krachten over deze lengtes niet dragen (ze knikken of de bouten scheuren uit). Maak de krachten kleiner, het project kleiner (alle maten in mm), of sta langere staven en dikkere platen toe.",
        ["designs too weak"] = "ontwerpen te zwak", ["designs do not fit on the sheets"] = "ontwerpen passen niet uit de platen",
        ["The designs are strong enough but need more material than the sheets have. For a project this size, switch off Design must fit on the sheets, or add sheets under More sheet options."] =
            "De ontwerpen zijn sterk genoeg maar hebben meer materiaal nodig dan de platen hebben. Zet bij een project van deze grootte Ontwerp moet uit de platen passen uit, of voeg platen toe bij Meer plaatopties.",
        ["No starting truss for this project yet: Generate designs builds the trusses (if none fits, the message there says why)."] =
            "Nog geen startvakwerk voor dit project: Ontwerpen genereren bouwt de vakwerken (als er geen past, staat daar waarom).",
        ["they overlap and are used as one support."] = "ze overlappen en worden als één oplegging gebruikt.", ["Large project"] = "Groot project",
        ["the booklet material (1-2 mm sheet profiles, strips of 50 cm) is meant for about 1 m. This gives hundreds of members, takes long to generate and the thin profiles are probably too weak. Check the units: all sizes are in mm."] =
            "het materiaal uit het boekje (plaatprofielen van 1-2 mm, stroken van 50 cm) is bedoeld voor ongeveer 1 m. Dit geeft honderden staven, het genereren duurt lang en de dunne profielen zijn waarschijnlijk te zwak. Controleer de eenheden: alle maten zijn in mm.",
        ["Large forces for 1-2 mm sheet profiles"] = "Grote krachten voor plaatprofielen van 1-2 mm", ["the generator may find no design that is strong enough."] = "de generator vindt misschien geen ontwerp dat sterk genoeg is.",
        ["Load cases and combinations"] = "Belastinggevallen en combinaties", ["Load\ncases"] = "Belasting-\ngevallen", ["Load cases"] = "Belastinggevallen",
        ["Frame analysis (bending)"] = "Raamwerkberekening (buiging)", ["Frame analysis"] = "Raamwerkberekening", ["Frame\nanalysis"] = "Raamwerk-\nberekening",
        ["Members as beams: bending from self-weight and stiff joints (hinged, bolt groups or rigid); N + M check per member"] =
            "Staven als liggers: buiging door eigen gewicht en stijve knopen (scharnierend, boutgroepen of star); toets N + M per staaf",
        ["Hinged (truss: axial forces only)"] = "Scharnierend (vakwerk: alleen normaalkrachten)", ["Semi-rigid (bolt groups)"] = "Semi-star (boutgroepen)",
        ["Rigid (welded / continuous)"] = "Star (gelast / doorgaand)", ["Joints"] = "Knopen", ["Check"] = "Toets", ["Analyse"] = "Bereken",
        ["Show in the drawing"] = "Toon in de tekening", ["M end [Nm]"] = "M eind [Nm]", ["Bolts"] = "Bouten",
        ["The truss analysis assumes hinges: only axial forces. Here every member is a beam: self-weight along the members and stiff joints give bending moments as well."] =
            "De vakwerkberekening gaat uit van scharnieren: alleen normaalkrachten. Hier is elke staaf een ligger: eigen gewicht langs de staven en stijve knopen geven ook buigende momenten.",
        ["1 bolt per member end: the joint can turn around the bolt, so semi-rigid is the same as hinged."] =
            "1 bout per staafeinde: de verbinding kan om de bout draaien, dus semi-star is hetzelfde als scharnierend.",
        ["{0} bolts per member end, pitch {1:0} mm: rotational stiffness k = k_b·Σr² = {2:0.00} kNm/rad (k_b = 16·d²·f_ub/d_M16 = {3:0} N/mm per bolt, EN 1993-1-8 table 6.11)."] =
            "{0} bouten per staafeinde, steek {1:0} mm: rotatiestijfheid k = k_b·Σr² = {2:0.00} kNm/rad (k_b = 16·d²·f_ub/d_M16 = {3:0} N/mm per bout, EN 1993-1-8 tabel 6.11).",
        ["N·SF/N_Rd + k·My·SF/My,Rd + k·Mz·SF/Mz,Rd ≤ 1 (EN 1993-1-1 6.3.3 / EN 1999-1-1 6.3.3, simplified): N_Rd with buckling, M_Rd = W_el·fy, k = 1/(1 − N·SF/Ncr) in compression. Bolts: the end moment loads the outer bolt with M·r/Σr², together with N/n."] =
            "N·SF/N_Rd + k·My·SF/My,Rd + k·Mz·SF/Mz,Rd ≤ 1 (EN 1993-1-1 6.3.3 / EN 1999-1-1 6.3.3, vereenvoudigd): N_Rd met knik, M_Rd = W_el·fy, k = 1/(1 − N·SF/Ncr) bij druk. Bouten: het eindmoment belast de buitenste bout met M·r/Σr², samen met N/n.",
        ["Limits: linear elastic, no second-order effects yet (4.3), bolt hole clearance not included (makes real joints softer), Iy is the strong axis in the plane of the truss."] =
            "Grenzen: lineair elastisch, nog geen tweede-orde-effecten (4.3), gatspeling niet meegenomen (maakt echte verbindingen slapper), Iy is de sterke as in het vlak van het vakwerk.",
        ["Bending moments (size per member; click a member in the list to highlight it)"] = "Buigende momenten (grootte per staaf; klik een staaf in de lijst om hem te markeren)",
        ["Every member carries N + M"] = "Elke staaf draagt N + M", ["Not every member carries N + M"] = "Niet elke staaf draagt N + M",
        ["truss analysis (hinges)"] = "vakwerkberekening (scharnieren)", ["largest moment"] = "grootste moment", ["deflection at the load"] = "doorbuiging bij de last",
        ["Stability"] = "Stabiliteit", ["Stability: buckling and second order"] = "Stabiliteit: knik en tweede orde",
        ["Buckling modes and αcr, buckling lengths from the model, second-order (P-Δ) check with imperfections"] =
            "Knikvormen en αcr, kniklengtes uit het model, tweede-orde-toets (P-Δ) met imperfecties",
        ["Every member is split into 2 to 4 beam parts so it can bow between its nodes. Under the design load (forces × safety factor) Spantwerk finds the load factors λ at which the structure buckles, the buckling length of every compressed member, and the forces with second-order effects."] =
            "Elke staaf wordt in 2 tot 4 liggerdelen verdeeld zodat hij tussen zijn knopen kan uitbuigen. Onder de rekenlast (krachten × veiligheidsfactor) zoekt Spantwerk de lastfactoren λ waarbij de constructie knikt, de kniklengte van elke drukstaaf en de krachten met tweede-orde-effecten.",
        ["Methods"] = "Methoden", ["Analysing..."] = "Bezig met rekenen...",
        ["Then check bending and stability of the best designs"] = "Daarna buiging en stabiliteit van de beste ontwerpen toetsen",
        ["Semi-rigid bolted joints, self-weight along the members, buckling modes and a second-order check with a sway imperfection. Designs that pass go first."] =
            "Semi-starre boutverbindingen, eigen gewicht langs de staven, knikvormen en een tweede-orde-toets met scheefstand. Ontwerpen die voldoen komen eerst.",
        ["Checking bending and stability of the best designs ..."] = "Buiging en stabiliteit van de beste ontwerpen toetsen ...",
        ["unstable"] = "instabiel", ["not checked"] = "niet getoetst", ["Done"] = "Klaar", ["designs carry the load"] = "ontwerpen dragen de last",
        ["of the best also pass bending and stability (semi-rigid joints, second order)"] = "van de beste voldoen ook aan buiging en stabiliteit (semi-starre knopen, tweede orde)",
        ["None of the best designs passes bending and stability, even with stiffer profiles where needed. Choose Bending reserve (for example 15 %) and generate again, or try more panels or tower legs."] =
            "Geen van de beste ontwerpen voldoet aan buiging en stabiliteit, ook niet met stijvere profielen waar nodig. Kies Reserve buiging (bijvoorbeeld 15 %) en genereer opnieuw, of probeer meer velden of torenpoten.",
        ["of them after stiffer profiles where needed"] = "daarvan na stijvere profielen waar nodig",
        ["strengthened for stability"] = "versterkt voor stabiliteit",
        ["Lightest design that passes bending and stability"] = "Lichtste ontwerp dat voldoet aan buiging en stabiliteit",
        // deflection by hand, buckling cards, info tab
        ["Deflection by hand"] = "Doorbuiging met de hand",
        ["The program finds the deflection with the stiffness method. Here the same deflection is worked out the way you would do it by hand, so you can check it and see where it comes from."] =
            "Het programma vindt de doorbuiging met de stijfheidsmethode. Hier wordt dezelfde doorbuiging uitgerekend zoals je het met de hand doet, zodat je het kunt controleren en ziet waar het vandaan komt.",
        ["1. Superposition"] = "1. Superpositie",
        ["The structure is linear elastic, so every load can be applied on its own and the deflections added up: δ = δ₁ + δ₂ + … + δ_self-weight. The table at the top shows each part."] =
            "De constructie is lineair-elastisch, dus elke last mag apart worden aangebracht en de doorbuigingen opgeteld: δ = δ₁ + δ₂ + … + δ_eigen gewicht. De bovenste tabel toont elk deel.",
        ["2. Unit-load method (virtual work)"] = "2. Eenheidslastmethode (virtuele arbeid)",
        ["Put a force of 1 at the node in the direction it moves: this gives member forces n. Then δ = Σ N·n·L / (E·A), with N the member forces of the real load. Members with a large share make the truss soft: a bigger profile there reduces the deflection most."] =
            "Zet een kracht van 1 op de knoop in de richting waarin hij beweegt: dat geeft staafkrachten n. Dan is δ = Σ N·n·L / (E·A), met N de staafkrachten van de echte last. Staven met een groot aandeel maken het vakwerk slap: daar helpt een groter profiel het meest.",
        ["Limits: linear elastic truss analysis (pinned joints), service load = applied load × dynamic factor + self-weight, no safety factor. Bolt hole clearance makes the real truss softer."] =
            "Grenzen: lineair-elastische vakwerkberekening (scharnierende knopen), gebruikslast = aangebrachte last × dynamische factor + eigen gewicht, zonder veiligheidsfactor. Speling in de boutgaten maakt het echte vakwerk slapper.",
        ["Share"] = "Aandeel", ["TOO MUCH"] = "TE VEEL", ["load on"] = "last op", ["self-weight (members and joints)"] = "eigen gewicht (staven en knopen)", ["Total (sum)"] = "Totaal (som)",
        ["1. Superposition: deflection from each load on its own"] = "1. Superpositie: doorbuiging door elke last apart",
        ["2. Unit-load method: share of every member (largest first)"] = "2. Eenheidslastmethode: aandeel van elke staaf (grootste eerst)",
        ["Cannot be calculated: "] = "Niet te berekenen: ",
        ["Deflection of {0}: {1:0.00} mm in direction {2} (limit {3:0} mm): {4}"] = "Doorbuiging van {0}: {1:0.00} mm in richting {2} (grens {3:0} mm): {4}",
        ["Check: stiffness method {0:0.000} mm · superposition {1:0.000} mm · unit-load method {2:0.000} mm."] =
            "Controle: stijfheidsmethode {0:0.000} mm · superpositie {1:0.000} mm · eenheidslastmethode {2:0.000} mm.",
        ["{0} member(s) without a profile: calculated with A = 1000 mm² steel, so only indicative."] = "{0} staaf/staven zonder profiel: gerekend met A = 1000 mm² staal, dus alleen indicatief.",
        ["Put a load on the model first."] = "Zet eerst een last op het model.",
        ["load point"] = "lastpunt", ["Unit-load method (virtual work)"] = "Eenheidslastmethode (virtuele arbeid)", ["Deflection of node"] = "Doorbuiging van knoop", ["Superposition"] = "Superpositie", ["Unit-load method"] = "Eenheidslastmethode",
        ["sum of every load on its own"] = "som van elke last apart", ["How to do it by hand"] = "Zo reken je het met de hand",
        ["Red bar: adds to the deflection. Blue bar: works against it."] = "Rode balk: draagt bij aan de doorbuiging. Blauwe balk: werkt ertegenin.",
        ["limit {0:0} mm · direction of movement {1} · stiffness method"] = "grens {0:0} mm · bewegingsrichting {1} · stijfheidsmethode",
        ["Total (sum): δ = {0:0.000} mm"] = "Totaal (som): δ = {0:0.000} mm",
        ["Total (sum): δ = Σ N·n·L/(E·A) = {0:0.000} mm"] = "Totaal (som): δ = Σ N·n·L/(E·A) = {0:0.000} mm",
        ["+ {0} other member(s) with less than 0.5 % each (together {1:0.000} mm): {2}"] = "+ {0} andere staaf/staven met minder dan 0,5 % elk (samen {1:0.000} mm): {2}",
        // editing in the 3D view
        ["Front"] = "Voor", ["Side"] = "Zij", ["Top"] = "Boven", ["Fit"] = "Passend", ["plane"] = "vlak",
        ["Node: click to place a node on the work plane (blue) · click a node to move the work plane there · Shift = horizontal plane"] =
            "Knoop: klik om een knoop op het werkvlak (blauw) te zetten · klik een knoop om het werkvlak daarheen te verplaatsen · Shift = horizontaal vlak",
        ["Member: click node after node (empty spot = new node on the work plane) · Esc = stop"] =
            "Staaf: klik knoop na knoop (lege plek = nieuwe knoop op het werkvlak) · Esc = stoppen",
        ["Support: click a node"] = "Oplegging: klik een knoop", ["Load: click a node"] = "Belasting: klik een knoop", ["Delete: click a node or member"] = "Verwijderen: klik een knoop of staaf",
        ["Select: click a node or member · drag a node to move it (Shift = horizontal) · right-drag = rotate, wheel = zoom, middle-drag = pan"] =
            "Selecteren: klik een knoop of staaf · sleep een knoop om hem te verplaatsen (Shift = horizontaal) · rechts slepen = draaien, wieltje = zoomen, middelste knop slepen = schuiven",
        ["Click in the 3D view; the blue plane is the work plane. Click a node to move the plane there."] =
            "Klik in de 3D-weergave; het blauwe vlak is het werkvlak. Klik een knoop om het vlak daarheen te verplaatsen.",
        // optimizer result window
        ["everything OK"] = "alles OK", ["check the warnings"] = "bekijk de waarschuwingen", ["Total mass"] = "Totale massa", ["members {0} · joints {1}"] = "staven {0} · verbindingen {1}",
        ["Failure load"] = "Bezwijklast", ["efficiency {0:0}× own weight"] = "efficiëntie {0:0}× eigen gewicht", ["Highest utilisation"] = "Hoogste benutting",
        ["with safety factor {0:0.##}"] = "met veiligheidsfactor {0:0.##}", ["Deflection at the load"] = "Doorbuiging bij de last", ["limit {0:0} mm"] = "grens {0:0} mm",
        ["Members"] = "Staven", ["{0} steel, {1} aluminium"] = "{0} staal, {1} aluminium", ["Sheet thickness"] = "Plaatdikte", ["steel"] = "staal", ["aluminium"] = "aluminium",
        ["(best of {0} combinations)"] = "(beste van {0} combinaties)", ["{0} {1:0} cm² on {2} of {3} sheet"] = "{0} {1:0} cm² op {2} van {3} plaat", ["{0} {1:0} cm² on {2} of {3} sheets"] = "{0} {1:0} cm² op {2} van {3} platen",
        ["Sheets"] = "Platen", ["fits"] = "past", ["does NOT fit"] = "past NIET", ["Bolts per member end"] = "Bouten per staafeinde",
        ["{0}  (1 bolt: {1}, {2} bolts: {3})"] = "{0}  (1 bout: {1}, {2} bouten: {3})", ["Material and sheets"] = "Materiaal en platen",
        ["These members were made of aluminium so that the steel parts fit on the steel sheet."] = "Deze staven zijn van aluminium gemaakt, zodat de stalen delen op de staalplaat passen.",
        ["These members were made of steel so that the aluminium parts fit on the aluminium sheet."] = "Deze staven zijn van staal gemaakt, zodat de aluminium delen op de aluminiumplaat passen.",
        ["These members were made of aluminium because the project must use both metals."] = "Deze staven zijn van aluminium gemaakt, omdat het project beide metalen moet gebruiken.",
        ["These members were made of steel because the project must use both metals."] = "Deze staven zijn van staal gemaakt, omdat het project beide metalen moet gebruiken.",
        ["{0} member(s) to aluminium"] = "{0} staaf/staven naar aluminium", ["{0} member(s) to steel"] = "{0} staaf/staven naar staal",
        ["Highest utilisation {0:0} %: not every member is strong enough."] = "Hoogste benutting {0:0} %: niet elke staaf is sterk genoeg.",
        ["Warnings"] = "Waarschuwingen", ["{0} candidate profiles compared, {1} analysis iterations."] = "{0} kandidaat-profielen vergeleken, {1} rekenrondes.",
        ["Both sheets are full: the design cannot be fitted by changing metals."] = "Beide platen zijn vol: het ontwerp past niet door van metaal te wisselen.",
        ["The strips and gusset plates need more area than the sheets have."] = "De stroken en knoopplaten hebben meer oppervlak nodig dan de platen hebben.",
        ["The steel sheet is full and no member can move to the other material."] = "De staalplaat is vol en geen staaf kan naar het andere materiaal.",
        ["The aluminium sheet is full and no member can move to the other material."] = "De aluminiumplaat is vol en geen staaf kan naar het andere materiaal.",
        ["This project must use both steel and aluminium: allow both metals."] = "Dit project moet staal én aluminium gebruiken: sta beide metalen toe.",
        ["This project must use both steel and aluminium, but no member could be given the other metal."] = "Dit project moet staal én aluminium gebruiken, maar geen staaf kon het andere metaal krijgen.",
        ["The design does not fit on the available sheets (all cut pieces)."] = "Het ontwerp past niet uit de beschikbare platen (alle snijdelen).",
        ["No candidate profiles: allow at least one material and one shape."] = "Geen kandidaat-profielen: sta minstens één materiaal en één vorm toe.",
        ["Watch out: the separate loads give up to {0:0.0} mm, with opposite signs, and only cancel out because the load is exactly balanced. The truss is very soft for a one-sided load: if the load is a little off-centre, the deflection is much larger. Add a diagonal or stiffer members where the unit-load table shows the largest shares."] =
            "Let op: de lasten apart geven tot {0:0.0} mm, met tegengesteld teken, en heffen elkaar alleen op omdat de last precies in balans is. Het vakwerk is erg slap voor een eenzijdige last: ligt de last een beetje uit het midden, dan wordt de doorbuiging veel groter. Voeg een diagonaal of stijvere staven toe waar de eenheidslasttabel de grootste aandelen toont.",
        ["By\nhand"] = "Met de\nhand",
        ["Deflection worked out by hand: superposition of the loads and the unit-load method (δ = Σ N·n·L / EA), with the share of every member"] =
            "Doorbuiging met de hand uitgerekend: superpositie van de lasten en de eenheidslastmethode (δ = Σ N·n·L / EA), met het aandeel van elke staaf",
        ["Deflection by hand (superposition / unit load)..."] = "Doorbuiging met de hand (superpositie / eenheidslast)...",
        ["Buckling"] = "Knik", ["none"] = "geen", ["{0} buckles"] = "{0} knikt", ["{0} buckle"] = "{0} knikken", ["{0} too weak"] = "{0} te zwak",
        ["no member in compression"] = "geen staaf op druk", ["most loaded: {0} at {1:0} %"] = "zwaarst belast: {0} op {1:0} %",
        ["limit {0:0} mm: {1}"] = "grens {0:0} mm: {1}", ["Strength (other)"] = "Sterkte (overig)", ["all OK"] = "alles OK",
        ["{0} member(s) too weak"] = "{0} staaf/staven te zwak",
        ["{0} × buckling: red dashed line = buckled shape"] = "{0} × knik: rode stippellijn = knikvorm", ["tension, bolts, splices"] = "trek, bouten, verlengingen", ["buckles"] = "knikt",
        ["Determinacy"] = "Bepaaldheid", ["Solved"] = "Opgelost", ["{0} in {1:0.0} ms (residual {2:G3})"] = "{0} in {1:0.0} ms (residu {2:G3})",
        ["Attention"] = "Let op", ["Analysis settings"] = "Rekeninstellingen", ["Dynamic factor"] = "Dynamische factor", ["Self-weight"] = "Eigen gewicht",
        ["included"] = "meegenomen", ["not included"] = "niet meegenomen", ["Buckling length factor β"] = "Kniklengtefactor β",
        ["from the stability analysis (per member)"] = "uit de stabiliteitsberekening (per staaf)", ["Deflection limit"] = "Doorbuigingsgrens",
        ["{0} × M{1} ({3}), end distance {2:0} mm"] = "{0} × M{1} ({3}), randafstand {2:0} mm", ["Joint allowance"] = "Knoopmarge", ["off"] = "uit", ["Bolt class"] = "Boutklasse",
        ["Joint allowance e_j: force off the member axis [mm] (0 = off)"] = "Knoopmarge e_j: kracht naast de staafas [mm] (0 = uit)",
        ["Optimized; checking the stability of the whole truss ..."] = "Geoptimaliseerd; stabiliteit van het hele vakwerk wordt getoetst ...",
        ["the truss buckles as a whole before the design load is reached (αcr = {0:0.00}, it must be above 1)"] = "het vakwerk knikt als geheel uit voordat de rekenlast bereikt is (αcr = {0:0.00}, dat moet boven 1 liggen)",
        ["the second-order check with the sway imperfection reaches {0:0} % (αcr = {1:0.00})"] = "de tweede-ordetoets met de scheefstandsimperfectie komt op {0:0} % (αcr = {1:0.00})",
        ["Every member is strong enough on its own, but the stability check of the whole truss does not pass:"] = "Elke staaf is op zich sterk genoeg, maar de stabiliteitstoets van het hele vakwerk voldoet niet:",
        ["Make the members that take part in the buckling mode stiffer automatically? The design gets a little heavier. With No you keep the lightest design and can look at it in Analysis > Stability."] = "De staven die meedoen in de knikvorm automatisch stijver maken? Het ontwerp wordt iets zwaarder. Met Nee houd je het lichtste ontwerp en kun je het bekijken onder Berekenen > Stabiliteit.",
        ["Stability after Optimize"] = "Stabiliteit na optimaliseren", ["Making the design stiffer ..."] = "Ontwerp wordt stijver gemaakt ...",
        ["Optimized, but the stability check does not pass (see Analysis > Stability)"] = "Geoptimaliseerd, maar de stabiliteitstoets voldoet niet (zie Berekenen > Stabiliteit)",
        ["Stiffened: {0} profile change(s), +{1:0} g; stability check passes (αcr = {2:0.00})"] = "Verstijfd: {0} profielwijziging(en), +{1:0} g; stabiliteitstoets voldoet (αcr = {2:0.00})",
        ["Stiffened: {0} profile change(s), +{1:0} g; the stability check still does not pass (αcr = {2:0.00}): change the geometry or add bracing"] = "Verstijfd: {0} profielwijziging(en), +{1:0} g; de stabiliteitstoets voldoet nog steeds niet (αcr = {2:0.00}): pas de vorm aan of voeg verbanden toe",
        ["19 of 20 built copies carry {0:0} kg; the test asks {1:0} kg. Chance that a copy fails below the test load: {2:0.#} %."] = "19 van de 20 gebouwde exemplaren dragen {0:0} kg; de test vraagt {1:0} kg. Kans dat een exemplaar bezwijkt onder de testlast: {2:0.#} %.",
        ["19 of 20 copies carry this"] = "19 van de 20 exemplaren dragen dit",
        ["5 % value"] = "5 %-waarde",
        ["A 2D truss only vibrates in its own plane here; sideways modes need the 3D model."] = "Een 2D-vakwerk trilt hier alleen in zijn eigen vlak; zijdelingse vormen vragen het 3D-model.",
        ["As drawn"] = "Zoals getekend",
        ["Calculate again"] = "Opnieuw berekenen",
        ["Calculating (200 built copies) ..."] = "Bezig met berekenen (200 gebouwde exemplaren) ...",
        ["Calculating ..."] = "Bezig met berekenen ...",
        ["Carries the load, but not every check passes"] = "Draagt de last, maar niet alle toetsen voldoen",
        ["Check all (Ritter)"] = "Alles controleren (Ritter)",
        ["Collapse (50 %)"] = "Instorten (50 %)",
        ["Copy"] = "Kopiëren",
        ["Copy summary"] = "Samenvatting kopiëren",
        ["Cut"] = "Snede",
        ["Cut the truss through this member and two others. Moment equilibrium of one part about the point where the other two members meet gives the member force directly: N = M_ext / arm."] = "Snijd het vakwerk door deze staaf en twee andere. Het momentevenwicht van één deel om het punt waar de twee andere staven samenkomen geeft direct de staafkracht: N = M_ext / arm.",
        ["Deflection at the test load"] = "Doorbuiging bij de testlast",
        ["Design checks (with safety factor)"] = "Toetsen (met veiligheidsfactor)",
        ["Direction"] = "Richting",
        ["Draw a truss first (at least 2 nodes and 1 member)"] = "Teken eerst een vakwerk (minstens 2 knopen en 1 staaf)",
        ["Draw a truss with a load first."] = "Teken eerst een vakwerk met een belasting.",
        ["Elastic"] = "Elastisch",
        ["Elastic, with the bolts in the middle of their holes, and the worst case with all bolt slip taken up. Tighten the bolts well."] = "Elastisch, met de bouten midden in hun gaten, en het ongunstigste geval met alle boutspeling opgenomen. Draai de bouten goed vast.",
        ["Expected to pass the test"] = "Haalt naar verwachting de test",
        ["Failure load (without safety factor)"] = "Bezwijklast (zonder veiligheidsfactor)",
        ["Free vibration of the pin-jointed truss: half of each member's mass at each end node, the bolts and plates spread over the nodes, and the test load as a mass at its node. K φ = ω² M φ, f = ω / 2π."] = "Vrije trilling van het scharnierende vakwerk: de helft van de staafmassa in elke eindknoop, de bouten en platen verdeeld over de knopen, en de testlast als massa in zijn knoop. K φ = ω² M φ, f = ω / 2π.",
        ["Hand calculation"] = "Handberekening",
        ["Include the mass of the test load"] = "Massa van de testlast meenemen",
        ["Lever arm of the member force"] = "Arm van de staafkracht",
        ["Limit"] = "Grens",
        ["Lowest frequency {0:0.0} Hz"] = "Laagste frequentie {0:0.0} Hz",
        ["Mass {0:0.000} kg."] = "Massa {0:0.000} kg.",
        ["Member check by hand"] = "Staaftoets met de hand",
        ["Member force"] = "Staafkracht",
        ["Moment of the loads and reactions on the free body"] = "Moment van de lasten en reacties op het vrije deel",
        ["Moves most at node"] = "Beweegt het meest in knoop",
        ["Natural frequencies"] = "Eigenfrequenties",
        ["No cut through three members separates the truss here (e.g. K-truss): check this member with the method of joints."] = "Geen snede door drie staven deelt het vakwerk hier (bijv. K-vakwerk): controleer deze staaf met de knopenmethode.",
        ["No vibration modes (is the truss stable?)"] = "Geen trillingsvormen (is het vakwerk stabiel?)",
        ["Only for 2D trusses."] = "Alleen voor 2D-vakwerken.",
        ["Requirements of the brief"] = "Eisen uit de opdracht",
        ["Risk of failing the test"] = "Kans dat de test mislukt",
        ["Ritter point"] = "Ritterpunt",
        ["Solver"] = "Rekenkern",
        ["Statics check: method of sections (Ritter)"] = "Staticacontrole: snedemethode (Ritter)",
        ["Test day prediction"] = "Testdagvoorspelling",
        ["The design is built 200 times with realistic deviations (material, thickness, crooked strips, joints). 19 of 20 built copies carry at least the 5 % value."] = "Het ontwerp wordt 200 keer gebouwd met realistische afwijkingen (materiaal, dikte, kromme stroken, knopen). 19 van de 20 gebouwde exemplaren dragen minstens de 5 %-waarde.",
        ["The same numbers as the program: design force × safety factor, cross-section, tension or buckling, bolts and gusset plate. Use it to check one member by hand in the report."] = "Dezelfde getallen als het programma: rekenkracht × veiligheidsfactor, doorsnede, trek of knik, bouten en knoopplaat. Gebruik dit om in het verslag één staaf met de hand te controleren.",
        ["This model has no project brief."] = "Dit model heeft geen projectopdracht.",
        ["Typical (50 %)"] = "Gemiddeld (50 %)",
        ["Weak spot"] = "Zwakke plek",
        ["With bolt slip"] = "Met boutspeling",
        ["With joint flexibility"] = "Met knoopvervorming",
        ["Worst case"] = "Ongunstigst",
        ["after the forces redistribute"] = "na herverdeling van de krachten",
        ["all slip taken up"] = "alle speling opgenomen",
        ["at node"] = "in knoop",
        ["bolts fit exactly"] = "bouten passen precies",
        ["bolts in the middle of the holes"] = "bouten midden in de gaten",
        ["copied"] = "gekopieerd",
        ["different: check the model"] = "verschillend: controleer het model",
        ["equilibrium of the forces on the free body"] = "krachtenevenwicht van het vrije deel",
        ["exact sizes, minimum strengths"] = "exacte maten, minimale sterktes",
        ["first member fails"] = "eerste staaf bezwijkt",
        ["free body"] = "vrij deel",
        ["load on the drawing"] = "last op de tekening",
        ["required by the brief"] = "geëist door de opdracht",
        ["sideways (out of plane)"] = "zijwaarts (uit het vlak)",
        ["slip and flexible bolted ends"] = "speling en verende boutverbindingen",
        ["the same: the analysis is correct"] = "gelijk: de berekening klopt",
        ["where {0} meet: x = {1:0} mm, y = {2:0} mm"] = "waar {0} samenkomen: x = {1:0} mm, y = {2:0} mm",
        ["{0} of {1} members checked with a cut; {2} agree with the solver."] = "{0} van {1} staven gecontroleerd met een snede; {2} komen overeen met de rekenkern.",
        ["αcr of the whole truss: {0:0.00}"] = "αcr van het hele vakwerk: {0:0.00}",
        ["Low: the structure is soft, a load that swings or is set down with a jolt can make it vibrate (dynamic factor above 1)."] = "Laag: de constructie is slap; een slingerende of met een schok neergezette last kan hem laten trillen (dynamische factor boven 1).",
        ["Well above the rhythm of a swinging or bumped load: a static calculation is fine."] = "Ruim boven het ritme van een slingerende of gestoten last: een statische berekening volstaat.",
        ["All checks pass."] = "Alle toetsen voldoen.",
        ["Not every check passes: see Analysis > Checks."] = "Niet alle toetsen voldoen: zie Berekenen > Checks.",
        ["buckles as a whole below the design load"] = "knikt als geheel uit onder de rekenlast",
        ["sensitive to sway (second order decides)"] = "gevoelig voor scheefstand (tweede orde beslist)",
        ["stiff enough, first order is fine"] = "stijf genoeg, eerste orde volstaat",
        ["vertical"] = "verticaal",
        ["horizontal"] = "horizontaal",
        ["horizontal (along the span)"] = "horizontaal (langs de overspanning)",
        ["meets"] = "voldoet",
        ["attention"] = "let op",
        ["does not meet"] = "voldoet niet",
        ["Hand\ncalculation"] = "Hand-\nberekening",
        ["Test\nday"] = "Test-\ndag",
        ["Natural\nfrequencies"] = "Eigen-\nfrequenties",
        ["The member check written out step by step with the real numbers, and the statics check with the method of sections (Ritter)"] = "De staaftoets stap voor stap uitgeschreven met de echte getallen, en de staticacontrole met de snedemethode (Ritter)",
        ["What the test will show: failure load as a range over built copies, deflection with bolt slip against the limit, governing check, αcr and the requirements"] = "Wat de test laat zien: bezwijklast als bandbreedte over gebouwde exemplaren, doorbuiging met boutspeling tegen de grens, maatgevende toets, αcr en de eisen",
        ["Lowest vibration modes with and without the test load (pin-jointed, lumped masses)"] = "Laagste trillingsvormen met en zonder testlast (scharnierend, geconcentreerde massa's)",
        ["Tensile tests..."] = "Trekproeven...",
        ["Test result..."] = "Testresultaat...",
        ["Measured: tensile tests and the test itself"] = "Gemeten: trekproeven en de test zelf",
        ["A tensile test of your own sheet replaces the assumed strength in the built copies. After the test, enter what happened to compare it with the prediction. Saved with the design."] = "Een trekproef van je eigen plaat vervangt de aangenomen sterkte in de gebouwde exemplaren. Vul na de test in wat er gebeurde om het met de voorspelling te vergelijken. Wordt bij het ontwerp opgeslagen.",
        ["Nothing measured yet."] = "Nog niets gemeten.",
        ["Tensile test {0}: {1:0.##} × {2:0.#} mm, F_max {3:0} N → f_u = {4:0} N/mm²"] = "Trekproef {0}: {1:0.##} × {2:0.#} mm, F_max {3:0} N → f_u = {4:0} N/mm²",
        ["failed at {0:0} kg"] = "bezweken bij {0:0} kg",
        ["carried {0:0} kg without failing"] = "{0:0} kg gedragen zonder te bezwijken",
        [", deflection {0:0.0} mm"] = ", doorbuiging {0:0.0} mm",
        ["Test"] = "Proef",
        ["metal"] = "metaal",
        ["thickness t [mm] (measured)"] = "dikte t [mm] (gemeten)",
        ["width b [mm] (measured)"] = "breedte b [mm] (gemeten)",
        ["highest force F_max [N]"] = "hoogste kracht F_max [N]",
        ["force at yield (Rp0.2) [N], empty if not read off"] = "kracht bij vloeien (Rp0,2) [N], leeg als niet afgelezen",
        ["Tensile tests of the own sheet"] = "Trekproeven van de eigen plaat",
        ["Measure t and b of each strip with a calliper before the test. f_u = F_max / (t·b). With the yield force as well, the prediction uses f_y. Two tests or more per metal also give the scatter."] = "Meet t en b van elke strook met een schuifmaat vóór de proef. f_u = F_max / (t·b). Met ook de vloeikracht rekent de voorspelling met f_y. Twee of meer proeven per metaal geven ook de spreiding.",
        ["Enter t, b and F_max for every test that has a metal."] = "Vul t, b en F_max in voor elke proef met een metaal.",
        ["Test result"] = "Testresultaat",
        ["Date"] = "Datum",
        ["Highest load on the truss [kg]"] = "Hoogste last op het vakwerk [kg]",
        ["Did it fail at that load?"] = "Bezweek het bij die last?",
        ["Where did it fail (member, node, bolt)?"] = "Waar bezweek het (staaf, knoop, bout)?",
        ["Measured deflection at the test load [mm]"] = "Gemeten doorbuiging bij de testlast [mm]",
        ["Leave the load empty if the test has not been done yet."] = "Laat de last leeg als de test nog niet gedaan is.",
        ["Test result removed"] = "Testresultaat verwijderd",
        ["Test result saved in the design (save the project to keep it)"] = "Testresultaat opgeslagen in het ontwerp (sla het project op om het te bewaren)",
        ["Where"] = "Waar",
        ["Check overview"] = "Toetsoverzicht", ["Checks"] = "Toetsen", ["Checking ..."] = "Bezig met toetsen ...", ["All checks pass"] = "Alle toetsen voldoen", ["Not every check passes"] = "Niet alle toetsen voldoen",
        ["{0} checks, highest use {1:0} %"] = "{0} toetsen, hoogste benutting {1:0} %", ["{0} of {1} checks fail"] = "{0} van {1} toetsen voldoen niet", ["{0} of {1} fail"] = "{0} van {1} voldoen niet",
        ["All"] = "Alles", ["Group"] = "Groep", ["Item"] = "Onderdeel", ["Design value"] = "Rekenwaarde", ["Resistance"] = "Weerstand", ["Use"] = "Benutting", ["Rule"] = "Regel", ["Remarks"] = "Opmerkingen", ["Unit"] = "Eenheid",
        ["Member end"] = "Staafeinde", ["Splice"] = "Verlenging (gebout)", ["Gusset plate"] = "Knoopplaat", ["Node bolt"] = "Knoopbout", ["Check again"] = "Opnieuw toetsen", ["Copy table"] = "Tabel kopiëren", ["table copied"] = "tabel gekopieerd",
        ["Every check of the program has been carried out."] = "Alle toetsen van het programma zijn uitgevoerd.", ["Not checked or simplified:"] = "Niet getoetst of vereenvoudigd:",
        ["Design values are the member forces × safety factor (load × dynamic factor + self-weight). Use = design value / resistance; green < 85 %, orange 85-100 %, red > 100 %."] = "Rekenwaarden zijn de staafkrachten × veiligheidsfactor (belasting × dynamische factor + eigen gewicht). Benutting = rekenwaarde / weerstand; groen < 85 %, oranje 85-100 %, rood > 100 %.",
        ["All checks of the design in one overview: members, member ends, splices, gusset plates, node bolts, deflection with bolt slip and stability"] = "Alle toetsen van het ontwerp in één overzicht: staven, staafeinden, verlengingen, knoopplaten, knoopbouten, doorbuiging met boutspeling en stabiliteit", ["Nodes / members / reactions"] = "Knopen / staven / reacties",
        ["Model limits (be aware)"] = "Grenzen van het model (let op)",
        ["Solve uses pin-jointed bars (truss analysis). Bending from joint eccentricity is in the member check; bending from stiff joints and self-weight is in Frame analysis."] =
            "Berekenen gaat uit van scharnierende staven (vakwerk). Buiging door excentrische aansluitingen zit in de staaftoets; buiging door stijve knopen en eigen gewicht zit in Raamwerkberekening.",
        ["Buckling of the whole structure and second-order effects: see Stability. Buckling of each member on its own is in every member check (χ)."] =
            "Knik van de hele constructie en tweede-orde-effecten: zie Stabiliteit. Knik van elke staaf op zich zit in elke staaftoets (χ).",
        ["Material properties of the project sheets are assumed minimum values (DC01 Re = 200, 1050A-H14 Rp0.2 = 85 N/mm²): verify them with a tensile test before the test day."] =
            "De materiaaleigenschappen van de projectplaten zijn aangenomen minimumwaarden (DC01 Re = 200, 1050A-H14 Rp0,2 = 85 N/mm²): controleer ze met een trekproef vóór de testdag.",
        ["Bolt hole clearance is not included: the real truss deflects more than calculated."] = "Speling in de boutgaten is niet meegenomen: het echte vakwerk buigt meer door dan berekend.",
        ["General rules (project booklet)"] = "Algemene regels (projectboekje)", ["Project {0}"] = "Project {0}", ["Assumptions"] = "Aannames",
        ["Check them in the workshop; change them under Requirements > Edit dimensions."] = "Controleer ze in de werkplaats; pas ze aan onder Eisen > Afmetingen aanpassen.",
        ["Bending reserve"] = "Reserve buiging", ["none (N up to 100 %)"] = "geen (N tot 100 %)", ["10 % (N up to 90 %)"] = "10 % (N tot 90 %)",
        ["15 % (N up to 85 %)"] = "15 % (N tot 85 %)", ["20 % (N up to 80 %)"] = "20 % (N tot 80 %)",
        ["Room left in every member for the bending moments of bolted joints and for second-order effects"] = "Ruimte in elke staaf voor de buigende momenten van boutverbindingen en voor tweede-orde-effecten", ["Mode"] = "Vorm", ["β model"] = "β model", ["2nd order"] = "2e orde", ["Buckling mode"] = "Knikvorm",
        ["β = 1: the normal member check (pinned ends, system length). β model: N_cr = λ·N_Ed of the lowest mode the member takes part in, β = π·√(E·I_min/N_cr)/L (in 2D out-of-plane buckling stays β = 1). 2nd order: P-Δ analysis with the sway imperfection in the shape of the lowest global mode, then N + M with β = 1 (EN 1993-1-1 5.2.2(7)b). The verdict uses the second-order check."] =
            "β = 1: de normale staaftoets (scharnierende einden, systeemlengte). β model: N_cr = λ·N_Ed van de laagste knikvorm waar de staaf aan meedoet, β = π·√(E·I_min/N_cr)/L (in 2D blijft knik uit het vlak β = 1). 2e orde: P-Δ-berekening met de scheefstand-imperfectie in de vorm van de laagste globale knikvorm, daarna N + M met β = 1 (EN 1993-1-1 5.2.2(7)b). Het oordeel gebruikt de tweede-orde-toets.",
        ["Use buckling lengths in Solve"] = "Kniklengtes gebruiken bij Oplossen", ["Back to β = 1"] = "Terug naar β = 1",
        ["global"] = "globaal", ["member"] = "staaf", ["members"] = "staven",
        ["Stable, and every member carries the second-order forces"] = "Stabiel, en elke staaf draagt de tweede-orde-krachten",
        ["Not stable enough or a member is overloaded"] = "Niet stabiel genoeg of een staaf is overbelast",
        ["Design load = (load × dynamic factor + self-weight) × safety factor"] = "Rekenlast = (last × dynamische factor + eigen gewicht) × veiligheidsfactor",
        ["Second order"] = "Tweede orde", ["Imperfection"] = "Imperfectie", ["iterations"] = "iteraties", ["not converged"] = "niet geconvergeerd",
        ["displacements × "] = "verplaatsingen × ", ["Model: {0} parts per member, {1} unknowns, {2:0} ms."] = "Model: {0} delen per staaf, {1} onbekenden, {2:0} ms.",
        ["Member checks with β = 1 again"] = "Staaftoetsen weer met β = 1", ["Solved with the buckling lengths from the stability analysis"] = "Opgelost met de kniklengtes uit de stabiliteitsberekening",
        ["buckling lengths from the model"] = "kniklengtes uit het model",
        ["truss"] = "vakwerk", ["compression + bending"] = "druk + buiging", ["tension + bending"] = "trek + buiging", ["bolts: N + end moment"] = "bouten: N + eindmoment",
        ["Snow, wind, crop and other loads; EN 1990 combinations; every member checked for the governing one"] = "Sneeuw, wind, gewas en andere lasten; combinaties volgens EN 1990; elke staaf getoetst op de maatgevende",
        ["The test load of the project stays the booklet check (× safety factor). Add snow, wind, crop and other loads here: Spantwerk makes the combinations of EN 1990 and checks every member for the governing one."] =
            "De testlast van het project blijft de boekje-toets (× veiligheidsfactor). Voeg hier sneeuw, wind, gewas en andere lasten toe: Spantwerk maakt de combinaties volgens EN 1990 en toetst elke staaf op de maatgevende.",
        ["Kind"] = "Soort", ["Applied to"] = "Aangrijpend op", ["Permanent"] = "Permanent", ["Crop"] = "Gewas", ["Snow"] = "Sneeuw", ["Wind"] = "Wind", ["Maintenance"] = "Onderhoud", ["User"] = "Eigen",
        ["Only nodal loads"] = "Alleen knooplasten", ["Top chord, vertical (per m horizontal)"] = "Bovenrand, verticaal (per m horizontaal)",
        ["Top chord, perpendicular (+ pressure, − suction)"] = "Bovenrand, loodrecht (+ druk, − zuiging)", ["Bottom chord, vertical (per m horizontal)"] = "Onderrand, verticaal (per m horizontaal)",
        ["q is a line load along the chord of this truss: snow s or wind w [kN/m²] × the spacing between trusses [m]; crop kg/m × 0.00981. Cases of the same kind are alternatives (wind from the left or from the right)."] =
            "q is een lijnlast langs de rand van dit vakwerk: sneeuw s of wind w [kN/m²] × de afstand tussen de spanten [m]; gewas kg/m × 0,00981. Gevallen van dezelfde soort zijn alternatieven (wind van links of van rechts).",
        ["load [kN/m²]"] = "last [kN/m²]", ["× spacing [m]"] = "× hart-op-hart [m]", ["Add example: snow + wind"] = "Voorbeeld toevoegen: sneeuw + wind",
        ["Snow 0.5 kN/m² and wind pressure and suction 0.4 kN/m² on trusses 250 mm apart"] = "Sneeuw 0,5 kN/m² en winddruk en -zuiging 0,4 kN/m² op spanten 250 mm uit elkaar",
        ["snow"] = "sneeuw", ["wind pressure"] = "winddruk", ["wind suction"] = "windzuiging", ["case"] = "geval",
        ["Partial factors (EN 1990, eq. 6.10)"] = "Partiële factoren (EN 1990, vgl. 6.10)", ["permanent, unfavourable"] = "permanent, ongunstig", ["permanent, favourable"] = "permanent, gunstig",
        ["variable"] = "veranderlijk", ["crop"] = "gewas", ["wind"] = "wind", ["maintenance"] = "onderhoud", ["own loads"] = "eigen lasten",
        ["Defaults of EN 1990 (table A1.1). For a greenhouse, take the factors of EN 13031-1 for its class (A15 / A10)."] = "Standaardwaarden van EN 1990 (tabel A1.1). Neem voor een kas de factoren van EN 13031-1 voor de klasse (A15 / A10).",
        ["Check all combinations (Solve and Optimize)"] = "Alle combinaties toetsen (Berekenen en Optimaliseren)", ["Check all combinations"] = "Alle combinaties toetsen",
        ["Combination"] = "Combinatie", ["Type"] = "Type", ["Util."] = "Benut.", ["Defl."] = "Doorb.", ["Governing combination"] = "Maatgevende combinatie", ["Check"] = "Toets",
        ["Combinations (click one to show it in the drawing)"] = "Combinaties (klik er een om hem in de tekening te tonen)", ["Members: governing combination (envelope)"] = "Staven: maatgevende combinatie (omhullende)",
        ["Add load cases and click Check all combinations."] = "Voeg belastinggevallen toe en klik op Alle combinaties toetsen.",
        ["Every combination is carried"] = "Elke combinatie wordt gedragen", ["Not every combination is carried"] = "Niet elke combinatie wordt gedragen", ["combinations"] = "combinaties",
        ["highest utilisation"] = "hoogste benutting", ["deflection"] = "doorbuiging", ["limit"] = "grens", ["Showing combination"] = "Getoonde combinatie",
        ["combinations could not be analysed"] = "combinaties niet te berekenen", ["Give every load case its own name."] = "Geef elk belastinggeval een eigen naam.",
        ["Not buildable as drawn (independent of the loads)"] = "Niet te bouwen zoals getekend (los van de lasten)",
        ["Legs and towers"] = "Poten en torens", ["Only single legs"] = "Alleen losse poten", ["Only towers"] = "Alleen torens", ["Legs (KUBO)"] = "Poten (KUBO)",
        ["In 3D every tower is a box with 4 posts: about 1.1 m² of strips, more than the two booklet sheets together. Towers in 3D need the third sheet."] =
            "In 3D is elke toren een koker met 4 staanders: ongeveer 1,1 m² aan stroken, meer dan de twee boekje-platen samen. Torens in 3D hebben de derde plaat nodig.",
        ["KUBO: single legs (3 or 4) or braced tower legs on the base plates"] = "KUBO: losse poten (3 of 4) of geschoorde torenpoten op de grondplaten",
        ["Show each design while it is tested"] = "Elk ontwerp tonen terwijl het getest wordt",
        ["Builds many different trusses for the project (Pratt, Howe, Warren, X-braced; flat, gable, arch; spans, heights, panels), gives each the lightest profiles and ranks the ones that carry the load by their own mass."] =
            "Maakt veel verschillende vakwerken voor het project (Pratt, Howe, Warren, kruisverband; vlak, zadeldak, boog; overspanningen, hoogtes, velden), geeft elk de lichtste profielen en rangschikt de ontwerpen die de last dragen op eigen massa.",
        ["dots = designs that carry the load (own mass), line = lightest so far"] = "stippen = ontwerpen die de last dragen (eigen massa), lijn = lichtste tot nu toe",
        ["No design carries the load yet ..."] = "Nog geen ontwerp draagt de last ...", ["Building the layouts ..."] = "Opbouwen maken ...",
        ["Choose KUBO, Octatube or Mammoet to generate designs."] = "Kies KUBO, Octatube of Mammoet om ontwerpen te genereren.",
        ["The design generator works for the KUBO, Octatube and Mammoet projects."] = "De ontwerpgenerator werkt voor de projecten KUBO, Octatube en Mammoet.",
        ["Generate, optimize and rank many trusses on all processor cores"] = "Veel vakwerken genereren, optimaliseren en rangschikken op alle processorkernen",
        ["Stop generating (the designs found so far are kept)"] = "Stoppen met genereren (de gevonden ontwerpen blijven bewaard)", ["Language changed"] = "Taal gewijzigd", ["Language / Taal"] = "Taal / Language",
        // pop-up messages
        ["The model has unsaved changes. Save first?"] = "Het model heeft niet-opgeslagen wijzigingen. Eerst opslaan?",
        ["Opening failed"] = "Openen mislukt", ["Saving failed"] = "Opslaan mislukt", ["Export for SolidWorks"] = "Opslaan voor SolidWorks",
        ["Export for SolidWorks failed"] = "Opslaan voor SolidWorks mislukt", ["Enter numbers."] = "Vul getallen in.", ["Enter valid numbers."] = "Vul geldige getallen in.",
        ["Enter a number everywhere."] = "Vul overal een getal in.",
        ["Enter numbers everywhere (point or comma) and a unique name."] = "Vul overal getallen in (punt of komma) en een unieke naam.",
        ["Enter valid sizes: h and b larger than 2 × t."] = "Vul geldige maten in: h en b groter dan 2 × t.",
        ["Enter valid sizes: h larger than 2 × t."] = "Vul geldige maten in: h groter dan 2 × t.",
        ["Enter a new (unique) name and numbers."] = "Vul een nieuwe (unieke) naam en getallen in.",
        ["Enter valid numbers (panels at least 1)."] = "Vul geldige getallen in (minstens 1 veld).",
        ["Allow at least one metal and one shape."] = "Sta minstens een metaal en een vorm toe.",
        ["Put a load on the truss first (Load, or Analysis > Test load)."] = "Zet eerst een last op het vakwerk (Belasting, of Berekenen > Testlast).",
        ["Optimize: result"] = "Optimaliseren: resultaat", ["Model check"] = "Modelcontrole", ["No warnings."] = "Geen waarschuwingen.", ["Keyboard shortcuts"] = "Sneltoetsen",
        ["Tip: use Auto members to add the missing members."] = "Tip: gebruik Autostaven om de ontbrekende staven toe te voegen.",
        ["Tip: use Auto members to make the truss stable."] = "Tip: gebruik Autostaven om het vakwerk stabiel te maken.",
        ["There are no sheet profiles yet. Press Optimize (F6) or assign profiles first."] = "Er zijn nog geen plaatprofielen. Klik eerst Optimaliseren (F6) of kies profielen.",
        ["This image could not be read."] = "Deze afbeelding kon niet gelezen worden.", ["Background"] = "Achtergrond",
        ["The truss needs at least two supports."] = "Het vakwerk heeft minstens twee opleggingen nodig.",
        ["Draw or open a 2D truss first. This function turns it into a 3D model."] = "Teken of open eerst een 2D-vakwerk. Deze functie maakt er een 3D-model van.",
        ["Solve"] = "Oplossen", ["Cutting list"] = "Snijlijst", ["Sheets"] = "Platen", ["Optimize"] = "Optimaliseren",
        ["System cannot be solved: rank"] = "Stelsel niet oplosbaar: rang",
        ["Check the supports and whether all nodes are sufficiently connected (triangulated)."] = "Controleer de opleggingen en of alle knopen voldoende verbonden (verdriehoekt) zijn.",
        ["The structure is not stable in all directions (too few members or supports, or a node without a member)."] = "De constructie is niet in alle richtingen stabiel (te weinig staven of opleggingen, of een knoop zonder staaf).",
        ["Mechanism: the stiffness matrix is singular."] = "Mechanisme: de stijfheidsmatrix is singulier.",
        ["The structure is not stable (too few members or supports, or a node without a member)."] = "De constructie is niet stabiel (te weinig staven of opleggingen, of een knoop zonder staaf).",
        // display names (supports, metals, checks, requirements)
        ["pinned"] = "scharnier", ["roller (slides horizontally)"] = "rol (schuift horizontaal)", ["roller (slides vertically)"] = "rol (schuift verticaal)",
        ["pinned (x, y, z fixed)"] = "scharnier (x, y, z vast)", ["roller (z fixed only)"] = "rol (alleen z vast)", ["roller along x"] = "rol langs x",
        ["roller along y"] = "rol langs y", ["roller along z"] = "rol langs z", ["(none)"] = "(geen)",
        ["Round tube"] = "Ronde buis", ["member"] = "staaf", ["-"] = "-",
        ["Build space"] = "Bouwruimte", ["Free space"] = "Vrije ruimte", ["Supports on the base plates"] = "Opleggingen op de grondplaten",
        ["Load at the load point"] = "Last op het lastpunt", ["Strip length"] = "Strooklengte", ["Carries the test load"] = "Draagt de testlast", ["Model"] = "Model",
        ["no member passes through the free space"] = "geen staaf door de vrij te houden ruimte",
        ["Design, analyse and optimize trusses"] = "Vakwerken ontwerpen, berekenen en optimaliseren",
        ["New 2D truss"] = "Nieuw 2D-vakwerk", ["New 3D truss"] = "Nieuw 3D-vakwerk",
        ["Load capacity and deflection are checked once every member has a profile (Optimize, F6)."] = "Draagkracht en doorbuiging worden getoetst zodra elke staaf een profiel heeft (Optimaliseren, F6).",
        ["This model has no project requirements. Choose KUBO, Octatube or Mammoet on the start screen, or click 'Check again' to pick a project."] =
            "Dit model heeft geen projecteisen. Kies KUBO, Octatube of Mammoet op het startscherm, of klik 'Opnieuw toetsen' om een project te kiezen.",
        ["No profiles yet. Press Optimize (F6): every member gets the lightest profile (steel or aluminium; strip, L, U, box, 2L or 2U) that carries its force with the safety factor. Or click a member and assign a profile yourself."] =
            "Nog geen profielen. Klik Optimaliseren (F6): elke staaf krijgt het lichtste profiel (staal of aluminium; strip, L, U, koker, 2L of 2U) dat zijn kracht met de veiligheidsfactor draagt. Of klik een staaf en kies zelf een profiel.",
        ["Profiles chosen; solve the model (F5) to see the utilisation."] = "Profielen gekozen; los het model op (F5) om de benutting te zien.",
        ["Same profile for all..."] = "Zelfde profiel voor alle...",
        ["none yet: choose below or Optimize (F6)"] = "nog geen: kies hieronder of Optimaliseren (F6)",
        ["Downward load = negative Fy. 70 kg = 0.687 kN."] = "Last omlaag = negatieve Fy. 70 kg = 0,687 kN.",
        ["Downward load = negative Fz. 70 kg = 0.687 kN."] = "Last omlaag = negatieve Fz. 70 kg = 0,687 kN.",
        ["without profiles: A = 1000 mm², steel"] = "zonder profielen: A = 1000 mm², staal",
        ["(plane y = {0} mm)"] = "(vlak y = {0} mm)",
        ["A few spare bolts, nuts and washers (they get lost)"] = "Een paar reservebouten, -moeren en -ringen (ze raken zoek)",
        ["After the test: enter the result and the tensile tests in Test day, so the prediction can be compared with what happened."] = "Na de test: vul het resultaat en de trekproeven in bij Testdag, dan wordt de voorspelling vergeleken met wat er gebeurde.",
        ["Assembly guide"] = "Montagehandleiding",
        ["Assembly guide and measuring plan"] = "Montagehandleiding en meetplan",
        ["Assembly guide saved"] = "Montagehandleiding opgeslagen",
        ["Assembly order"] = "Montagevolgorde",
        ["Between"] = "Tussen",
        ["Check dimensions before the test"] = "Controlematen voor de test",
        ["Coordinates from the left support, in mm."] = "Coördinaten vanaf de linkeroplegging, in mm.",
        ["Deflection limit of the brief: {0} mm."] = "Grens voor de doorzakking volgens de opdracht: {0} mm.",
        ["Dimension"] = "Maat",
        ["Elastic [mm]"] = "Elastisch [mm]",
        ["Every member end has its own bolts: {0} per end."] = "Elk staafeinde heeft eigen bouten: {0} per eind.",
        ["Expected, bolts centred [mm]"] = "Verwacht, bouten midden in het gat [mm]",
        ["Filler washers"] = "Vulringen",
        ["Have ready"] = "Klaarleggen",
        ["Holes Ø {0} mm, end distance {1} mm, pitch {2} mm."] = "Gaten Ø {0} mm, eindafstand {1} mm, steek {2} mm.",
        ["Layers (bottom to top)"] = "Lagen (van onder naar boven)",
        ["Layers on the bolt from bottom to top. Orange: filler washers in a gap between layers. Coordinates from the left support, in mm."] = "Lagen op de bout van onder naar boven. Oranje: vulringen in een gat tussen twee lagen. Coördinaten vanaf de linkeroplegging, in mm.",
        ["Length node to node [mm]"] = "Lengte knoop tot knoop [mm]",
        ["Load [kg]"] = "Last [kg]",
        ["Load test"] = "Belastingproef",
        ["Made with {0}. Print as PDF: Ctrl+P in the browser, choose 'Save as PDF'."] = "Gemaakt met {0}. Afdrukken als PDF: Ctrl+P in de browser, kies 'Opslaan als PDF'.",
        ["Measure the supports ({0}) as well and subtract their settlement."] = "Meet ook de opleggingen ({0}) en trek hun zakking ervan af.",
        ["Measure the vertical deflection at node {0} against a fixed reference (a ruler on a separate stand, or a dial gauge)."] = "Meet de verticale doorzakking bij knoop {0} ten opzichte van een vast punt (een liniaal op een los statief, of een meetklok).",
        ["Measure with all bolts hand-tight and again after tightening. Tolerance ± {0} mm."] = "Meet met alle bouten handvast en nog eens na het aandraaien. Tolerantie ± {0} mm.",
        ["Measured [mm]"] = "Gemeten [mm]",
        ["Measuring plan"] = "Meetplan",
        ["Much more than the upper value: stop and look for a loose bolt or a bent member before going on."] = "Veel meer dan de bovengrens: stop en zoek een losse bout of een verbogen staaf voordat je verdergaat.",
        ["Node cards"] = "Knoopkaarten",
        ["Nominal [mm]"] = "Nominaal [mm]",
        ["Notes"] = "Opmerkingen",
        ["Number"] = "Aantal",
        ["One bolt in every node clamps all members that meet there, stacked flat in layers (see the node cards)."] = "Eén bout in elke knoop klemt alle staven die daar samenkomen, plat in lagen gestapeld (zie de knoopkaarten).",
        ["Overview"] = "Overzicht",
        ["Parts"] = "Onderdelen",
        ["Pieces"] = "Stukken",
        ["Pieces to cut"] = "Stukken te knippen",
        ["Put on a small load first to settle the bolts, take it off and set the reading to zero. Then load in steps and read each step after the truss has stopped moving."] = "Zet eerst een kleine last erop zodat de bouten gaan zitten, haal hem eraf en zet de meting op nul. Belast daarna in stappen en lees elke stap af als het spant stilstaat.",
        ["Role"] = "Functie",
        ["Save assembly guide"] = "Montagehandleiding opslaan",
        ["Stack [mm]"] = "Stapel [mm]",
        ["Steel ruler or tape measure, square, marker; the drawing at scale 1:1 or the node coordinates below"] = "Stalen liniaal of rolmaat, winkelhaak, stift; de tekening op schaal 1:1 of de knoopcoördinaten hieronder",
        ["There is no model yet"] = "Er is nog geen model",
        ["Tick each step off when it is done. Keep the bolts hand-tight until the last step."] = "Vink elke stap af als hij klaar is. Houd de bouten handvast tot de laatste stap.",
        ["Two spanners {0} mm (or a spanner and a socket)"] = "Twee steeksleutels {0} mm (of een sleutel en een dop)",
        ["Upper value, all slip [mm]"] = "Bovengrens, alle speling [mm]",
        ["Web page (*.html)|*.html"] = "Webpagina (*.html)|*.html",
        ["Within tolerance"] = "Binnen tolerantie",
        ["after unloading"] = "na ontlasten",
        ["assembly guide"] = "montagehandleiding",
        ["fillers in the stacks"] = "vulling in de stapels",
        ["load"] = "last",
        ["measuring point"] = "meetpunt",
        ["remaining = slip and yielding"] = "wat overblijft = speling en vloeien",
        ["support"] = "oplegging",
        ["under head and nut"] = "onder kop en moer",
        ["washers {0} mm"] = "ringen {0} mm",
        ["{0} parts; splice plate {1} × {2} mm, {3} bolts each side"] = "{0} delen; verlengplaat {1} × {2} mm, {3} bouten aan elke kant",
        ["Assembly\nguide"] = "Montage-\nhandleiding",
        ["Parts, bolts, assembly order, node cards and the measuring plan of the test (web page, print as PDF)"] = "Onderdelen, bouten, montagevolgorde, knoopkaarten en het meetplan van de test (webpagina, af te drukken als PDF)",
        ["span"] = "overspanning",
        ["total length"] = "totale lengte",
        ["total height"] = "totale hoogte",
        ["total width"] = "totale breedte",
        ["chord"] = "rand",
        ["Splice the long members"] = "Lange staven verlengen",
        ["Lay the parts of each long member in line, butt to butt, and bolt the splice plate over the joint. Check the length node to node before bolting the member into the truss."] = "Leg de delen van elke lange staaf in lijn, kop tegen kop, en bout de verlengplaat over de naad. Controleer de lengte knoop tot knoop voordat de staaf in het spant gaat.",
        ["Bottom chord"] = "Onderrand",
        ["Lay the bottom chord flat on the table on the drawing (scale 1:1 or with the node coordinates) and fix the support nodes. Put the bolts in by hand, do not tighten yet."] = "Leg de onderrand plat op tafel op de tekening (schaal 1:1 of met de knoopcoördinaten) en zet de opleggingsknopen vast. Steek de bouten er met de hand in, nog niet aandraaien.",
        ["Web members from left to right"] = "Wandstaven van links naar rechts",
        ["Add the verticals and diagonals panel by panel from left to right, in the layer order of the node cards. Each panel forms a triangle with the chord, so the truss keeps its shape while you work."] = "Zet de verticalen en diagonalen vak voor vak van links naar rechts erop, in de laagvolgorde van de knoopkaarten. Elk vak vormt een driehoek met de rand, zodat het spant zijn vorm houdt terwijl je werkt.",
        ["Top chord"] = "Bovenrand",
        ["Place the top chord on the web members and put in the bolts of every node."] = "Leg de bovenrand op de wandstaven en steek de bouten van elke knoop erin.",
        ["Connect the truss planes"] = "Spantvlakken verbinden",
        ["Stand the plane trusses up at their distance and connect them with the cross members, first at the supports, then towards the middle."] = "Zet de vlakke spanten rechtop op hun afstand en verbind ze met de dwarsstaven, eerst bij de opleggingen, dan naar het midden toe.",
        ["Bracing between the planes"] = "Verband tussen de vlakken",
        ["Add the bracing between the planes; it keeps the truss square. Measure both diagonals of each braced panel before tightening."] = "Zet het verband tussen de vlakken erop; het houdt het spant haaks. Meet beide diagonalen van elk vak met verband voor het aandraaien.",
        ["Check and tighten"] = "Controleren en aandraaien",
        ["Measure the check dimensions of the measuring plan with everything hand-tight. Within tolerance: tighten every bolt snug (firmly by hand with a normal spanner, not preloaded), working from the middle to the ends. Check the dimensions again afterwards."] = "Meet de controlematen van het meetplan met alles handvast. Binnen tolerantie: draai elke bout stevig aan (flink met de hand met een gewone sleutel, niet voorgespannen), van het midden naar de uiteinden. Controleer de maten daarna nog eens.",
        ["100 mm at scale 1:{0}: measure this after printing"] = "100 mm op schaal 1:{0}: meet dit na het afdrukken",
        ["Dimensions in mm. Sharp edges deburred."] = "Maten in mm. Scherpe randen ontbramen.",
        ["Fold {0}× 90°, all to the same side, on the blue lines; inner bend radius = thickness (faces on the right from fold line to fold line)."] = "{0}× 90° zetten, allemaal naar dezelfde kant, op de blauwe lijnen; binnenstraal = plaatdikte (vlakken rechts van zetlijn tot zetlijn).",
        ["Folds"] = "Zetlijnen",
        ["Folds: all 90° to the same side, inner bend radius = thickness. Holes: drill the size given on the sheet; deburr."] = "Zetten: allemaal 90° naar dezelfde kant, binnenstraal = plaatdikte. Gaten: boor de maat op het blad; ontbramen.",
        ["Holes"] = "Gaten",
        ["In total {0} pieces to cut."] = "In totaal {0} stukken te knippen.",
        ["List of pieces"] = "Stukkenlijst",
        ["Notch: cut the standing leg away from x = {0} to {1} mm."] = "Uitsparing: knip het staande been weg van x = {0} tot {1} mm.",
        ["Print at 100 % (actual size, not 'fit to page') on A3 landscape; then the drawings at scale 1:1 can be used as a template. Check the 100 mm scale bar on each sheet."] = "Druk af op 100 % (werkelijke grootte, niet 'aanpassen aan pagina') op A3 liggend; dan kunnen de tekeningen op schaal 1:1 als mal dienen. Controleer de schaalbalk van 100 mm op elk blad.",
        ["Save workshop drawings"] = "Werktekeningen opslaan",
        ["Section after folding (not to scale)"] = "Doorsnede na het zetten (niet op schaal)",
        ["Sheet"] = "Blad",
        ["There are no sheet profiles yet (Optimize, F6)."] = "Er zijn nog geen plaatprofielen (Optimaliseren, F6).",
        ["Width × length [mm]"] = "Breedte × lengte [mm]",
        ["Workshop drawings"] = "Werktekeningen",
        ["Workshop drawings saved"] = "Werktekeningen opgeslagen",
        ["flat strip {0} × {1} mm"] = "vlakke strook {0} × {1} mm",
        ["fold 90°"] = "zetten 90°",
        ["make {0}"] = "maak {0}",
        ["splice plate"] = "verlengplaat",
        ["workshop drawings"] = "werktekeningen",
        ["{0} holes Ø {1} mm; x from the left end (dimensions above), y = {2} mm from the top edge."] = "{0} gaten Ø {1} mm; x vanaf het linkereind (maten boven), y = {2} mm vanaf de bovenrand.",
        ["Closed box: the two long edges meet at the seam; join them as in the design (folded lap or rivets)."] = "Gesloten koker: de twee lange randen komen samen in de naad; verbind ze zoals in het ontwerp (gezette overlap of popnagels).",
        ["Workshop\ndrawings"] = "Werk-\ntekeningen",
        ["A3 drawing per piece: flat strip with folds, holes and notches, to scale (web page, print as PDF at 100 %)"] = "A3-tekening per stuk: vlakke strook met zetlijnen, gaten en uitsparingen, op schaal (webpagina, als PDF afdrukken op 100 %)",
        ["A factor 1000 off: check the units."] = "Een factor 1000 ernaast: controleer de eenheden.",
        ["Answer"] = "Antwoord",
        ["Buckling (Euler)"] = "Knik (Euler)",
        ["Hint"] = "Hint",
        ["Hints"] = "Hints",
        ["Mixed"] = "Gemengd",
        ["New exercise"] = "Nieuwe opgave",
        ["Not right yet."] = "Nog niet goed.",
        ["Practice for the test"] = "Oefenen voor de toets",
        ["Right!"] = "Goed!",
        ["Show solution"] = "Toon uitwerking",
        ["Stress"] = "Spanning",
        ["Support reaction"] = "Oplegreactie",
        ["Tension or compression"] = "Trek of druk",
        ["The size is right, the sign is not: tension or compression?"] = "De grootte klopt, het teken niet: trek of druk?",
        ["Try again, take a hint or look at the solution."] = "Probeer opnieuw, neem een hint of bekijk de uitwerking.",
        ["Worked solution"] = "Uitwerking",
        ["{0} of {1} right"] = "{0} van {1} goed",
        ["Learn"] = "Leren",
        ["How it is\ncalculated"] = "Zo wordt er\ngerekend",
        ["Practice"] = "Oefenen",
        ["Tour"] = "Rondleiding",
        ["The theory in chapters, each with an example from your own design"] = "De theorie in hoofdstukken, elk met een voorbeeld uit je eigen ontwerp",
        ["Exercises for the test: reactions, member forces, tension or compression, stress and buckling, with hints and worked solutions"] = "Opgaven voor de toets: oplegreacties, staafkrachten, trek of druk, spanning en knik, met hints en uitwerkingen",
        ["A guided tour through Spantwerk in ten steps"] = "Een rondleiding door Spantwerk in tien stappen",
        ["Type a number (a comma or a point both work)."] = "Typ een getal (een komma of een punt mag allebei).",
        ["Choose an answer."] = "Kies een antwoord.",
        ["Check answer"] = "Controleer",
        ["Next"] = "Volgende",
        ["Finish"] = "Afronden",
        ["Review"] = "Nakijken",
        ["Theory"] = "Theorie",
        ["Guide"] = "Wegwijs",
        ["Practice test"] = "Oefentoets",
        ["Practice\ntest"] = "Oefen-\ntoets",
        ["New test"] = "Nieuwe toets",
        ["Your answer"] = "Jouw antwoord",
        ["Right answer"] = "Goede antwoord",
        ["Test finished"] = "Toets klaar",
        ["Question {0} of {1}"] = "Vraag {0} van {1}",
        ["How it is calculated"] = "Zo wordt er gerekend",
        ["Pass. Look at the questions you got wrong below."] = "Voldoende. Bekijk hieronder de vragen die fout gingen.",
        ["Not a pass yet. Practise the kinds you got wrong and take a new test."] = "Nog onvoldoende. Oefen de soorten die fout gingen en maak een nieuwe toets.",
        ["Ten questions of every kind, one answer each and no hints; at the end the score, a grade and the worked solutions"] = "Tien vragen van elke soort, één antwoord per vraag en geen hints; aan het eind de score, een cijfer en de uitwerkingen",
        ["Learn  (theory, practice and a practice test with a grade)"] = "Leren  (theorie, oefenen en een oefentoets met cijfer)",
        ["The theory in chapters: equilibrium, method of joints and sections, stress, buckling, bolts."] = "De theorie in hoofdstukken: evenwicht, knopenmethode en snedemethode, spanning, knik, bouten.",
        ["A new small truss each time with a question, hints and the worked solution."] = "Steeds een nieuw klein vakwerk met een vraag, hints en de uitwerking.",
        ["Ten questions, no hints, then your score, a grade and the worked solutions."] = "Tien vragen, geen hints, daarna je score, een cijfer en de uitwerkingen.",
        ["From an idea to a built truss in ten steps, on the KUBO template."] = "Van idee tot gebouwd spant in tien stappen, op het KUBO-sjabloon.",
        ["Some members carry more than one node bolt can take in bearing, so this truss cannot be built with the members bolted directly onto each other."] = "Sommige staven dragen meer dan één knoopbout in stuik kan hebben. Dit vakwerk kan dus niet gebouwd worden met de staven direct op elkaar gebout.",
        ["Optimize again with gusset plates at the nodes? The joints setting (Loads & safety) is then set to 'With gusset plates'."] = "Opnieuw optimaliseren met knoopplaten in de knopen? De instelling Knopen (Lasten & veiligheid) wordt dan 'Met knoopplaten'.",
        ["Optimizing with gusset plates ..."] = "Optimaliseren met knoopplaten ...",
        ["With gusset plates no better design was found either; the design without gusset plates is kept."] = "Ook met knoopplaten is geen beter ontwerp gevonden; het ontwerp zonder knoopplaten blijft staan.",
        ["Joints set to gusset plates: with the members bolted directly onto each other no valid design was found."] = "Knopen op knoopplaten gezet: met de staven direct op elkaar gebout was er geen geldig ontwerp.",
        ["kg per sheet"] = "kg per plaat",
        ["gusset plates (if used) cut from the sheets"] = "knoopplaten (indien gebruikt) uit de platen gesneden",
        ["Every member gets the lightest profile that carries its force × safety factor {0:0.##} (yielding, net section, buckling, torsional buckling, local buckling, joint eccentricity, bolts). Steel and aluminium are compared per member, the analysis is repeated with the new stiffness and self-weight until nothing changes, and members move to the other metal if a sheet is full."] = "Elke staaf krijgt het lichtste profiel dat zijn kracht × veiligheidsfactor {0:0.##} draagt (vloeien, netto doorsnede, knik, wringknik, plooien, excentriciteit in de knoop, bouten). Staal en aluminium worden per staaf vergeleken, de berekening wordt herhaald met de nieuwe stijfheid en het eigen gewicht tot er niets meer verandert, en staven gaan naar het andere metaal als een plaat vol is.",
        ["With gusset plates the plate at each member end is checked too."] = "Met knoopplaten wordt ook de plaat aan elk staafeinde getoetst.",
        ["Bolted directly (no gusset plates): only angles and strips, each strong enough on its one node bolt."] = "Direct gebout (geen knoopplaten): alleen hoeken en strips, elk sterk genoeg op zijn ene knoopbout.",
        ["Anchor bolt on the base plate"] = "Ankerbout op de voetplaat",
        ["Anchor bolt class"] = "Klasse ankerbout",
        ["Anchor bolts per support"] = "Ankerbouten per oplegging",
        ["Same profile for"] = "Zelfde profiel voor",
        ["each member its own"] = "elke staaf een eigen",
        ["mirror images"] = "spiegelbeelden",
        ["each role (chords, diagonals, verticals, legs)"] = "elke rol (randen, diagonalen, stijlen, poten)",
        ["all members"] = "alle staven",
    };
}
