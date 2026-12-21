namespace VakwerkFBD.Core.Learning;

/// <summary>One frequently asked question, in English and Dutch, with the topic it belongs to.</summary>
public sealed record FaqItem(string Topic, string Question, string Answer, string TopicNl, string QuestionNl, string AnswerNl)
{
    public string TopicIn(bool dutch) => dutch ? TopicNl : Topic;
    public string QuestionIn(bool dutch) => dutch ? QuestionNl : Question;
    public string AnswerIn(bool dutch) => dutch ? AnswerNl : Answer;

    /// <summary>True when every word of the query is found in the question, the answer or the topic.</summary>
    public bool Matches(string query, bool dutch)
    {
        var tekst = (TopicIn(dutch) + " " + QuestionIn(dutch) + " " + AnswerIn(dutch)).ToLowerInvariant();
        return query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).All(tekst.Contains);
    }
}

/// <summary>Frequently asked questions about Spantwerk, shown under Learn > FAQ.</summary>
public static class Faq
{
    public static readonly IReadOnlyList<FaqItem> Items = new FaqItem[]
    {
        new("Getting started", "How do I start a new truss?",
            "On the start screen pick a project template (KUBO, Octatube, Mammoet), a generator, or an empty sheet. Draw with Node (N) and Member (B), add supports and the load, then press F5 to solve.",
            "Beginnen", "Hoe begin ik een nieuw vakwerk?",
            "Kies op het startscherm een projectsjabloon (KUBO, Octatube, Mammoet), een generator of een leeg blad. Teken met Knoop (N) en Staaf (B), zet de opleggingen en de last erop en druk op F5 om op te lossen."),
        new("Getting started", "Why does it say the truss is unstable (mechanism)?",
            "A pin-jointed truss needs m + r = 2j in 2D (3j in 3D) and no loose parts. Too few members or supports leaves a mechanism. The status line names the free node; add a diagonal there, or use Auto members (A).",
            "Beginnen", "Waarom staat er dat het vakwerk labiel is (mechanisme)?",
            "Een scharnierend vakwerk heeft in 2D m + r = 2k nodig (3k in 3D) en geen losse delen. Te weinig staven of opleggingen geeft een mechanisme. De statusregel noemt de vrije knoop; zet daar een diagonaal bij, of gebruik Auto staven (A)."),
        new("Getting started", "Do I draw in metres or millimetres?",
            "Coordinates are in metres (0.25 = 250 mm). Profiles, plate thickness and bolts are in millimetres. Forces are in kN; the 70 kg test load is 0.687 kN times the safety factor.",
            "Beginnen", "Teken ik in meters of millimeters?",
            "Coordinaten zijn in meters (0,25 = 250 mm). Profielen, plaatdikte en bouten zijn in millimeters. Krachten zijn in kN; de testlast van 70 kg is 0,687 kN maal de veiligheidsfactor."),
        new("Calculation", "Why is a member in compression weaker than in tension?",
            "In compression a slender member buckles before the steel yields. Spantwerk checks buckling with the Euler force and the EN 1993 buckling curve; a shorter member or a stiffer profile (bigger i) helps. In tension only the net section counts.",
            "Rekenen", "Waarom is een staaf op druk zwakker dan op trek?",
            "Op druk knikt een slanke staaf voordat het staal gaat vloeien. Spantwerk toetst knik met de Eulerkracht en de knikkromme van EN 1993; een kortere staaf of een stijver profiel (grotere i) helpt. Op trek telt alleen de netto doorsnede."),
        new("Calculation", "What does the utilisation percentage mean?",
            "Utilisation = design force / capacity. Below 100 % the member passes. The colour scale goes from green (easy) to red (critical). The capacity is the lowest of yielding, net section, buckling and the bolt bearing.",
            "Rekenen", "Wat betekent het percentage benutting?",
            "Benutting = rekenkracht / capaciteit. Onder 100 % voldoet de staaf. De kleurschaal loopt van groen (ruim) naar rood (kritiek). De capaciteit is de laagste van vloeien, netto doorsnede, knik en stuik bij de bout."),
        new("Calculation", "Why are the member forces different from my hand calculation?",
            "Check that the supports and the load point are the same, and whether self-weight and the dynamic factor are switched on (Loads & safety). Learn > Hand calculation writes out the method of sections with the real numbers of your design.",
            "Rekenen", "Waarom wijken de staafkrachten af van mijn handberekening?",
            "Kijk of de opleggingen en het lastpunt gelijk zijn, en of eigen gewicht en de dynamische factor aan staan (Belasting en veiligheid). Leren > Handberekening schrijft de snedemethode uit met de echte getallen van je ontwerp."),
        new("Calculation", "What is the stability factor (alpha cr)?",
            "The buckling analysis finds the load factor at which the whole truss buckles (global) or one member buckles (local). Alpha cr above 10 means second-order effects can be ignored; below 3 the design is too soft.",
            "Rekenen", "Wat is de stabiliteitsfactor (alfa cr)?",
            "De knikanalyse zoekt de lastfactor waarbij het hele vakwerk knikt (globaal) of een staaf knikt (lokaal). Alfa cr boven 10 betekent dat tweede-orde-effecten verwaarloosd mogen worden; onder 3 is het ontwerp te slap."),
        new("Optimizing", "Why does F6 only use angles and strips?",
            "Without gusset plates all members at a node are clamped by one bolt, and only angles and flat strips can lie flat against each other. Switch on gusset plates under Loads & safety > Joints to allow U, box and double profiles.",
            "Optimaliseren", "Waarom gebruikt F6 alleen hoeken en strippen?",
            "Zonder knoopplaten klemt een bout alle staven in een knoop, en alleen hoeken en platte strippen kunnen plat tegen elkaar liggen. Zet knoopplaten aan onder Belasting en veiligheid > Verbindingen om ook U, koker en dubbele profielen toe te laten."),
        new("Optimizing", "F6 finds no solution. What now?",
            "Read the warnings: they name the members that fail and why (the node bolt, the gusset plate or buckling). Use gusset plates, a bigger bolt, a lower truss with shorter diagonals, or try the generator for a layout with smaller forces.",
            "Optimaliseren", "F6 vindt geen oplossing. Wat nu?",
            "Lees de waarschuwingen: die noemen de staven die falen en waarom (de knoopbout, de knoopplaat of knik). Gebruik knoopplaten, een grotere bout, een lager vakwerk met kortere diagonalen, of zoek met de generator een indeling met kleinere krachten."),
        new("Optimizing", "Can members share one profile?",
            "Yes. In the F6 dialog, 'Same profile for' gives mirror images, each role (chords, diagonals, verticals, legs) or all members one profile. That is heavier but easier to make.",
            "Optimaliseren", "Kunnen staven hetzelfde profiel krijgen?",
            "Ja. In het F6-venster geeft 'Zelfde profiel voor' spiegelbeelden, elke rol (randstaven, diagonalen, verticalen, poten) of alle staven een profiel. Dat is zwaarder maar makkelijker te maken."),
        new("Optimizing", "Lightest or cheapest?",
            "F6 looks for the lowest mass. The simulation lab can rank designs by cost. Report > Cost estimates material, cutting, folding, holes, bolts and assembly with your own prices, so you can compare two designs on cost as well.",
            "Optimaliseren", "Lichtste of goedkoopste?",
            "F6 zoekt de laagste massa. Het simulatielab kan ontwerpen op kosten rangschikken. Rapport > Kosten raamt materiaal, knippen, zetten, gaten, bouten en montage met je eigen prijzen, zodat je twee ontwerpen ook op kosten kunt vergelijken."),
        new("Joints and supports", "How many bolts per member end do I need?",
            "The bolt check takes shear in the bolt and bearing in the thin sheet. In 1 mm sheet bearing governs nearly always. More bolts, a thicker strip or a gusset plate raise the capacity; the edge distance must be at least 1.2 d0.",
            "Verbindingen en opleggingen", "Hoeveel bouten per staafeind heb ik nodig?",
            "De boutcontrole neemt afschuiving in de bout en stuik in de dunne plaat. Bij 1 mm plaat is stuik bijna altijd maatgevend. Meer bouten, een dikkere strip of een knoopplaat verhogen de capaciteit; de randafstand moet minstens 1,2 d0 zijn."),
        new("Joints and supports", "A support pulls upwards. Is that a problem?",
            "Uplift means that foot must be bolted down. The support check in the calculation report gives the reaction, the uplift and the utilisation of the anchor bolts (size, class and number under Loads & safety).",
            "Verbindingen en opleggingen", "Een oplegging trekt omhoog. Is dat erg?",
            "Opwaartse kracht betekent dat die voet vastgebout moet worden. De opleggingstoets in het rekenverslag geeft de reactie, de opwaartse kracht en de benutting van de ankerbouten (maat, klasse en aantal onder Belasting en veiligheid)."),
        new("Making it", "How do I get the parts out of the sheet?",
            "Optimize > Cutting plan nests the strips on the steel and aluminium sheets and shows folds and holes. Report > Workshop drawings gives one drawing per part; the assembly guide gives the order, the bolts and the node cards.",
            "Maken", "Hoe krijg ik de onderdelen uit de plaat?",
            "Optimaliseren > Snijplan legt de strippen op de staal- en aluminiumplaten en toont zettingen en gaten. Rapport > Werktekeningen geeft een tekening per onderdeel; de montagehandleiding geeft de volgorde, de bouten en de knoopkaarten."),
        new("Making it", "Can I open the design in SolidWorks?",
            "Yes. Report > SolidWorks writes a macro that builds the parts and the assembly with the member names; open it in SolidWorks with Tools > Macro > Run.",
            "Maken", "Kan ik het ontwerp in SolidWorks openen?",
            "Ja. Rapport > SolidWorks schrijft een macro die de onderdelen en de samenstelling met de staafnamen bouwt; open die in SolidWorks met Extra > Macro > Uitvoeren."),
        new("Learning", "How do I practise for the test?",
            "Learn > Practice gives exercises on reactions, member forces, tension or compression, stress and buckling, with hints and worked solutions. Learn > Practice test gives ten questions without hints and a grade at the end.",
            "Leren", "Hoe oefen ik voor de toets?",
            "Leren > Oefenen geeft opgaven over reacties, staafkrachten, trek of druk, spanning en knik, met hints en uitgewerkte oplossingen. Leren > Oefentoets geeft tien vragen zonder hints en een cijfer aan het eind."),
        new("Learning", "Where is the theory behind the calculation?",
            "Learn > How it is calculated explains every step in chapters, each with an example from your own design. The full model with sources is in docs/REKENMODEL.md in the repository.",
            "Leren", "Waar staat de theorie achter de berekening?",
            "Leren > Zo wordt er gerekend legt elke stap uit in hoofdstukken, elk met een voorbeeld uit je eigen ontwerp. Het volledige rekenmodel met bronnen staat in docs/REKENMODEL.md in de repository."),
    };

    /// <summary>The items that match the query (all items for an empty query).</summary>
    public static IEnumerable<FaqItem> Search(string? query, bool dutch) =>
        string.IsNullOrWhiteSpace(query) ? Items : Items.Where(i => i.Matches(query, dutch));
}
