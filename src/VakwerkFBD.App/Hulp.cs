namespace VakwerkFBD.App;

/// <summary>Help per input field: what the value means, what is usual and what it does to the result. Found by the English label of
/// the field; shown in <see cref="InvoerVenster"/> at the question mark beside the label.</summary>
public static class Hulp
{
    public static string? Voor(string label) => Tekst.TryGetValue(label, out var t) ? (Lang.Dutch ? t.Nl : t.En) : null;

    static readonly Dictionary<string, (string En, string Nl)> Tekst = new()
    {
        // loads & safety
        ["Safety factor (forces × SF must be below the capacity)"] = ("Every member and bolt must carry the force of the test load times this factor. 1.5 is usual: the truss then fails at about 1.5 × the test load on paper. Higher is heavier.",
            "Elke staaf en bout moet de kracht van de testlast maal deze factor dragen. 1,5 is gebruikelijk: op papier bezwijkt het spant dan bij ongeveer 1,5 × de testlast. Hoger is zwaarder."),
        ["Dynamic load factor (1.0 = static)"] = ("Use 1.0 when the load is put on slowly. A load that drops or swings works harder: 1.1 to 1.5, and 2.0 for a load that is let go all at once.",
            "Neem 1,0 als de last rustig wordt aangebracht. Een last die valt of slingert werkt zwaarder: 1,1 tot 1,5, en 2,0 voor een last die in één keer wordt losgelaten."),
        ["Include self-weight (members and joints)"] = ("Adds the weight of the truss itself to the load. Leave it on; it matters little for a small truss and more for a large one.",
            "Telt het gewicht van het spant zelf bij de last op. Laat dit aan; bij een klein spant maakt het weinig uit, bij een groot spant meer."),
        ["Buckling length factor β (1.0 = pinned ends)"] = ("Buckling length = β × member length. 1.0 fits bolted ends that can turn and is on the safe side. Lower values only when the ends really cannot turn. Analysis > Stability calculates β per member.",
            "Kniklengte = β × staaflengte. 1,0 past bij geboute einden die kunnen draaien en is veilig. Neem alleen een lagere waarde als de einden echt niet kunnen draaien. Berekenen > Stabiliteit rekent β per staaf uit."),
        ["Deflection limit at the load [mm]"] = ("How far the loaded node may go down under the test load. 80 mm is the limit used for KUBO; see the requirements of your project.",
            "Hoe ver de belaste knoop onder de testlast mag zakken. Voor KUBO wordt 80 mm gebruikt; kijk in de eisen van je project."),
        ["Joint allowance e_j: force off the member axis [mm] (0 = off)"] = ("Holes are never exactly on the centre line, so the force pushes a little beside it and also bends the member. 1 mm is a reasonable allowance for careful drilling.",
            "Gaten zitten nooit precies op de hartlijn, dus de kracht drukt er iets naast en buigt de staaf ook. 1 mm is een redelijke marge bij zorgvuldig boren."),
        ["Load hangs beside its place [mm] (0 = off)"] = ("The test load is also checked this far to both sides of its place. 10 mm is a project choice, not a rule of the standard.",
            "De testlast wordt ook getoetst als hij zo ver naar beide kanten naast zijn plek hangt. 10 mm is een projectkeuze, geen regel uit de norm."),
        ["Load pulls off the vertical [°] (0 = off)"] = ("The test load is also checked when it pulls askew by this angle, in both directions. For a truss in 3D this matters a lot. 2° is a project choice.",
            "De testlast wordt ook getoetst als hij onder deze hoek scheef trekt, in beide richtingen. Voor een spant in 3D maakt dit veel uit. 2° is een projectkeuze."),
        ["Check bolts (shear and bearing)"] = ("Checks whether the bolts shear off and whether the hole in the thin sheet stretches. In thin sheet the hole usually fails first, so leave this on.",
            "Toetst of de bouten afschuiven en of het gat in de dunne plaat uitrekt. In dunne plaat bezwijkt meestal eerst het gat, dus laat dit aan."),
        ["Bolt size"] = ("Diameter of the bolts in the joints. A bigger bolt carries more, but needs a wider profile and a larger end distance.",
            "Diameter van de bouten in de knopen. Een grotere bout draagt meer, maar vraagt een breder profiel en meer eindafstand."),
        ["Bolt class"] = ("Strength of the bolt steel, printed on the head. 8.8 is usual, 10.9 is stronger. In thin sheet the class seldom governs.",
            "Sterkte van het boutstaal, staat op de kop. 8.8 is gebruikelijk, 10.9 is sterker. In dunne plaat is de klasse zelden maatgevend."),
        ["Bolts per member end"] = ("1 bolt is a real hinge and light, but loads an angle more off-centre. With 2 bolts the end is stiffer and the force is shared.",
            "1 bout is een echt scharnier en licht, maar belast een hoekprofiel meer uit het midden. Met 2 bouten is het einde stijver en wordt de kracht verdeeld."),
        ["End distance e1 [mm]"] = ("From the centre of the last hole to the end of the strip. Too short and the bolt tears out. At least 1.2 × the hole, better 2 × the bolt diameter or more.",
            "Van het hart van het laatste gat tot het einde van de strip. Te kort en de bout scheurt uit. Minstens 1,2 × het gat, liever 2 × de boutdiameter of meer."),
        ["Joints"] = ("Bolted directly: the members lie on each other on one bolt per node; only angles and strips fit. With gusset plates every member has its own bolts in a plate, which carries more and is heavier.",
            "Direct gebout: de staven liggen op elkaar op één bout per knoop; dan passen alleen hoeken en strips. Met knoopplaten heeft elke staaf eigen bouten in een plaat; dat draagt meer en is zwaarder."),
        ["Count bolts and gusset plates in the mass"] = ("On: the own weight in the score includes the bolts and plates, as on the scales.", "Aan: het eigen gewicht in de score telt bouten en platen mee, zoals op de weegschaal."),
        ["Gusset area per member end [mm²]"] = ("Estimated plate area per connected member end, for the mass of the gusset plates.", "Geschatte plaatoppervlakte per aangesloten staafeinde, voor het gewicht van de knoopplaten."),
        ["Anchor bolt on the base plate"] = ("The bolts that hold the supports to the base plate or pallet.", "De bouten waarmee de opleggingen op de grondplaat of pallet vastzitten."),
        ["Anchor bolt class"] = ("Strength of the anchor bolts, printed on the head.", "Sterkte van de ankerbouten, staat op de kop."),
        ["Anchor bolts per support"] = ("How many anchor bolts share the reaction of one support.", "Hoeveel ankerbouten samen de reactie van één oplegging dragen."),
        // optimize
        ["Optimize which members"] = ("Choose one part of the truss, for example the diagonals, or select members in the drawing first. All other members keep their profile, even if they are not strong enough yet.",
            "Kies één onderdeel van het spant, bijvoorbeeld de diagonalen, of selecteer eerst staven in de tekening. Alle andere staven houden hun profiel, ook als ze nog niet sterk genoeg zijn."),
        ["Steel DC01 sheet thickness"] = ("One thickness, or a range: then every thickness is tried and the best one is kept.", "Eén dikte, of een reeks: dan wordt elke dikte geprobeerd en blijft de beste over."),
        ["Aluminium 1050A sheet thickness"] = ("One thickness, or a range: then every thickness is tried and the best one is kept.", "Eén dikte, of een reeks: dan wordt elke dikte geprobeerd en blijft de beste over."),
        ["Smallest profile size [mm]"] = ("Legs smaller than this are not used. The bolt must fit too: a 12 × 12 angle just takes an M4.", "Kleinere benen worden niet gebruikt. De bout moet ook passen: een hoek 12 × 12 kan net een M4 hebben."),
        ["Largest profile size [mm]"] = ("Upper limit of the search. Raise it when members have no profile that is strong enough.", "Bovengrens van het zoeken. Verhoog deze als staven geen profiel hebben dat sterk genoeg is."),
        ["Size step [mm]"] = ("Sizes above 20 mm go in these steps. A smaller step gives a slightly lighter design and takes longer.", "Maten boven 20 mm gaan met deze stap. Een kleinere stap geeft een iets lichter ontwerp en duurt langer."),
        ["Maximum utilisation (1.0 = 100 %)"] = ("0.9 keeps 10 % of every member in reserve, on top of the safety factor.", "0,9 houdt van elke staaf 10 % achter de hand, boven op de veiligheidsfactor."),
        ["Max. different profiles (0 = no limit)"] = ("Fewer different profiles is less work in the workshop and fewer mistakes, but a little heavier.", "Minder verschillende profielen is minder werk in de werkplaats en geeft minder fouten, maar is iets zwaarder."),
        ["Must fit on the sheets (all cut pieces)"] = ("Moves members to the other metal when a sheet is full.", "Zet staven over naar het andere metaal als een plaat vol is."),
        ["Same profile for"] = ("Members of one group get the same profile. Mirror images is easy to build and costs little mass.", "Staven van één groep krijgen hetzelfde profiel. Spiegelbeelden is makkelijk te bouwen en kost weinig gewicht."),
        ["Choose the profiles on"] = ("Lowest cost uses your prices (Report > Cost). Watch out: a design that is a little cheaper can be a lot heavier, because flat strips need no folding. For the booklet score choose lowest mass.",
            "Laagste kosten gebruikt jouw prijzen (Rapport > Kosten). Let op: een ontwerp dat iets goedkoper is, kan veel zwaarder zijn, want vlakke strips hoeven niet gezet te worden. Kies voor de score uit het boekje laagste gewicht."),
        ["Make the whole truss stable automatically"] = ("After the profiles are chosen the truss is checked as a whole. If it buckles or sways, members get stiffer profiles and are then made as light as possible again. Can take a minute or more in 3D. Off: Spantwerk asks first.",
            "Na het kiezen van de profielen wordt het spant als geheel getoetst. Knikt of zwaait het, dan krijgen staven een stijver profiel en worden ze daarna weer zo licht mogelijk gemaakt. Kan in 3D een minuut of langer duren. Uit: Spantwerk vraagt het eerst."),
        // scatter
        ["Real strength / assumed minimum (mean)"] = ("Sheet is usually stronger than the guaranteed minimum; 1.05 is careful. A tensile test of your own sheet gives the real value.", "Plaat is meestal sterker dan het gegarandeerde minimum; 1,05 is voorzichtig. Een trekproef op je eigen plaat geeft de echte waarde."),
        ["Strength scatter per sheet (CoV)"] = ("Standard deviation divided by the mean. 0.07 means that two out of three sheets lie within 7 % of the mean.", "Standaardafwijking gedeeld door het gemiddelde. 0,07 betekent dat twee van de drie platen binnen 7 % van het gemiddelde liggen."),
        ["Stiffness scatter (CoV)"] = ("The same for the Young's modulus; this hardly varies.", "Hetzelfde voor de elasticiteitsmodulus; die varieert nauwelijks."),
        ["Sheet thickness tolerance [mm]"] = ("How much the sheet may deviate from its nominal thickness. Measure your own sheet and make this smaller.", "Hoeveel de plaat van de nominale dikte mag afwijken. Meet je eigen plaat en maak dit kleiner."),
        ["Crooked strips: imperfection factor up to"] = ("1 = perfectly folded. 1.6 = up to 60 % more imperfection than the standard assumes; crooked strips buckle earlier.", "1 = perfect gezet. 1,6 = tot 60 % meer afwijking dan de norm aanneemt; kromme strips knikken eerder."),
        ["Joint: force off-centre up to [mm]"] = ("Largest error of the holes from the centre line. Careful drilling makes this smaller.", "Grootste fout van de gaten ten opzichte van de hartlijn. Zorgvuldig boren maakt dit kleiner."),
        ["Joint: bolt group at least this strong (0-1)"] = ("0.8 = the weakest joint carries 80 % of the calculated strength.", "0,8 = de zwakste verbinding draagt 80 % van de berekende sterkte."),
        ["Node position error [mm] (standard deviation)"] = ("How far the built nodes lie from the drawing. Two out of three nodes lie within this distance.", "Hoe ver de gebouwde knopen van de tekening af liggen. Twee van de drie knopen liggen binnen deze afstand."),
        ["Number of copies"] = ("More copies give a steadier result and take longer. 400 is enough for the 5 % lower bound.", "Meer exemplaren geven een rustiger resultaat en duren langer. 400 is genoeg voor de 5 %-ondergrens."),
        // sheets
        ["Cutting loss between strips [mm]"] = ("Width lost per cut: about 0 with a shear, 1 to 3 mm with a saw or laser.", "Breedte die per snede verloren gaat: ongeveer 0 bij een schaar, 1 tot 3 mm bij een zaag of laser."),
        ["Longest strip the shear can cut [mm]"] = ("Longer members are made of two strips with a bolted splice.", "Langere staven worden van twee strips gemaakt met een geboute verlenging."),
        ["Cut the gusset plates from the sheets too"] = ("On: the gusset plates take room on the sheets as well.", "Aan: de knoopplaten nemen ook ruimte in op de platen."),
        // standard sections, trusses
        ["Distance between the trusses [m] (one value, or per bay separated by ;)"] = ("0.25 puts the two trusses 250 mm apart. For different bays: 4; 5; 4.", "0,25 zet de twee spanten 250 mm uit elkaar. Voor verschillende vakken: 4; 5; 4."),
        ["Title of the model"] = ("Shown on the drawings and in the report.", "Staat op de tekeningen en in het rapport."),
    };
}
