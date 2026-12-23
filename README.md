![Spantwerk](assets/banner.png)

# Spantwerk 4.4 - vakwerken ontwerpen, berekenen en bouwen

**Spantwerk** is de nieuwe C#-versie (.NET 8, WPF) van VakwerkFBD. Tekenen gaat via de grafische kaart (WPF / Direct3D),
rekenen in gecompileerde code. Projectbestanden (.vwp) zijn uitwisselbaar met de Python-versie VakwerkFBD 3.3.

## Wat het kan

| Onderdeel | Status |
|---|---|
| Rekenkern: knopenmethode en stijfheidsmethode (verplaatsingen, statisch onbepaald), 2D en 3D | getest tegen Python |
| **Materialen**: S235/S355 koudgevormd en warmgewalst, aluminium 6082-T6 en 6063-T6, projectplaat aluminium 1050A en staal DC01 | getest tegen Python |
| **Profielen**: 344 stuks - ronde buis (CHS), vierkante en rechthoekige koker (SHS/RHS, afgeronde hoeken EN 10219-2, ook de uitgebreide wanddiktes), plaatprofielen koker / U / hoek uit 1 / 1,5 / 2 mm | getest tegen Python |
| **Profielkeuze (F6)**: per staaf het lichtste profiel - trek (vloeien, netto doorsnede, excentrische aansluiting), druk (knik, doorsnedeklasse en plooien, buig-wringknik, excentriciteit in de knoop), slankheid; plus een uniform profiel. Direct gebout (zonder knoopplaten) alleen hoeken en strips, elk sterk genoeg op zijn ene knoopbout; met knoopplaten ook de plaat aan elk staafeinde. Loopt een staaf vast op de knoopbout, dan biedt F6 aan opnieuw te optimaliseren met knoopplaten. **Staafgroepen**: spiegelbeelden, elke rol of alle staven hetzelfde profiel. Je kunt ook één onderdeel optimaliseren terwijl de rest blijft staan, en kiezen op laagste gewicht of laagste kosten. De ontwerpgenerator biedt ook wanden met **kruisverbanden** (dubbel schoorvak) | getest tegen Python (20 gevallen) |
| **3D met echte profielen**: buis, koker, U en hoek op ware grootte; kleur naar kracht of materiaal | |
| Profieltabel met benutting (groen / oranje / rood) en wat maatgevend is; benutting ook in het eigenschappenpaneel | |
| Projectsjablonen KUBO / Octatube / Mammoet met eisen, eisencontrole, maten aanpassen | getest tegen Python |
| 2D naar 3D (spanten met gordingen en windverband) | getest tegen Python |
| Opslaan als SolidWorks: STEP met de profielen als volumes (buis met echte cilinders) + macro met hartlijnen | getest tegen Python |
| **Toetsoverzicht** in een eigen venster (Berekenen > Checks): staven, staafeinden, verlengingen, knoopplaten, knoopbouten, doorbuiging met boutspeling, stabiliteit en werkplaats (boutbreedte, staaflengte); tabel kopiëren naar Excel | |
| **Stabiliteit**: knikvormen en αcr, tweede orde met imperfectie; F6 maakt het hele spant zelf stabiel en daarna weer zo licht mogelijk; met lastgevallen telt de slechtste belastingcombinatie, ook in het toetsoverzicht en het rekenverslag | getest |
| **Uitleg per invoerveld** (vraagteken naast het veld), in het Nederlands en Engels | |
| **Testdag** (bezwijklast als bandbreedte over 200 gebouwde exemplaren, doorbuiging met boutspeling, eisen), **handberekening** per staaf met **Ritter-controle**, **eigenfrequenties**; testresultaat en eigen trekproeven invoeren en vergelijken met de voorspelling | |
| **Rekenverslag** (webpagina met tekening, reacties, krachten, profielen, toetsoverzicht, handberekening, Ritter, eigenfrequenties, stabiliteit, eisen; afdrukken als PDF) en **stuklijst** (CSV) | |
| **Lastgevallen** (Berekenen > Load cases): sneeuw, wind, gewas, onderhoud, blijvend, met knooplasten per geval en een voorinstelling voor kassen; ook voor de generator en in de raamwerkanalyse en stabiliteit; ook een **rijdende puntlast** over de onder- of bovenrand (slechtste stand) en **aardbeving** als vervangende horizontale kracht; combinaties volgens EN 1990 | getest |
| **Scheve last**: de testlast hangt een stukje naast zijn plek of trekt scheef (standaard 10 mm en 2°, instelbaar); een eigen groep in het toetsoverzicht en F6 houdt er rekening mee | getest |
| **Opleggingen en ankerbouten** in het toetsoverzicht: reacties, opwaartse kracht, afschuiving en trek in de ankers | getest |
| **Kostenraming** (Rapport > Kosten): materiaal, knippen, zetten, gaten, bouten en montage met je eigen prijzen | getest |
| **Montagehandleiding en meetplan** (Rapport > Assembly guide): onderdelen, bouten klaarleggen, montagevolgorde, knoopkaarten met de laagvolgorde op de bout, controlematen en laststappen met de verwachte doorzakking | |
| **Werktekeningen A3 zonder SolidWorks** (Rapport > Workshop drawings): per soort stuk de vlakke strook met zetlijnen, gaten en uitsparingen, bemaat en op schaal, met stukkenlijst en titelblok | |
| **Bouwen in SolidWorks** (Rapport > Build in SolidWorks): gebout model met hoeken, bouten en mates, controles, stuklijst en werkplaatstekeningen; alleen op een pc met SolidWorks | |
| **Leren**, een eigen onderdeel (tabblad Leren en een blok op het startscherm): lesstof "Zo wordt er gerekend" in hoofdstukken met voorbeelden uit je eigen ontwerp, de handberekening, **oefenen** (oplegreacties, staafkrachten, trek of druk, spanning, knik; met hints en uitwerking), een **oefentoets** van tien vragen zonder hints met cijfer en nakijken, een **rondleiding** in tien stappen en **veelgestelde vragen** met zoekvak | getest (oefenopgaven tegen de rekenkern) |
| Lint met tabbladen Vakwerk / Berekenen / Beeld / Rapport, eigenschappenpaneel, ongedaan maken | |
| Installer zonder beheerdersrechten, met automatische updates via GitHub Releases | |

## Overgezet uit de Python-versie

Alles uit VakwerkFBD 3.3 zit nu in Spantwerk (zelfde .vwp-bestanden): testdagvoorspelling, robuustheid en simulatielab op alle kernen, knipplan en staal/alu-verdeling, lastgevallen (EN 1990), eigen gewicht, eigenfrequenties, raamwerkanalyse (N + M), handberekening per staaf, Ritter-controle, logische namen, rekenverslag (afdrukken als PDF), werktekeningen via Build in SolidWorks en als A3 zonder SolidWorks, assemblagehandleiding en meetplan, testresultaat en eigen trekproef, lesstof, oefenen, de oefentoets en de rondleiding.

## Installeren

Download `Spantwerk_Setup_*.exe` van de [laatste release](https://github.com/fjorde/spantwerk/releases/latest) en dubbelklik (Windows 10 of 11, 64-bit).
De release kan achterlopen op de code in `main`; de nieuwste code bouw je zelf, zie hieronder.

## Zelf bouwen

1. Dubbelklik `bouwen.bat`. Ontbreekt de .NET 8 SDK, dan biedt hij aan die te installeren (winget).
2. Hij draait de tests (de C#-uitkomsten tegen die van de Python-versie), maakt het losse programma
   `publish\Spantwerk_4.4.0\Spantwerk.exe` en de installer `publish\Spantwerk_Setup_4.4.0.exe`.
3. Of open `VakwerkFBD.sln` in Visual Studio 2022 en start **VakwerkFBD.App**.

## Bediening

| Actie | Hoe |
|---|---|
| Project starten | tabblad Vakwerk > KUBO / Octatube / Mammoet |
| Tekenen | Knoop, Staaf (keten, Esc stopt), Oplegging, Belasting (kN of kg), Verwijderen; slepen met Selecteren |
| Oplossen | F5 (automatisch de juiste methode), Shift+F5 stijfheidsmethode |
| Profielen kiezen | F6 of Berekenen > Profielen kiezen: materiaal en profielsoort kiezen |
| 2D / 3D | F3; Beeld > Profielen in 3D, Kleur naar materiaal |
| Toetsen | Berekenen > Checks (alle toetsen per groep), Berekenen > Stabiliteit |
| Instellingen | Berekenen > Instellingen: veiligheidsfactor, boutmaat en boutklasse (8.8 / 10.9), knoopmarge, knoopplaten |
| Rapport | Rapport > Rekenverslag (opent in de browser; Ctrl+P = PDF), Stuklijst, SolidWorks, Build in SolidWorks |
| Zoomen / schuiven | wieltje / rechter- of middelste muisknop |
| Ongedaan / opnieuw | Ctrl+Z / Ctrl+Y |

## Mappen

```
VakwerkFBD.sln
assets/                     logo, pictogram (.ico), installer-afbeeldingen  (python tools/maak_logo.py)
installer/                  README en licentie van de installer (de installer zelf zit in Spantwerk.exe: src/VakwerkFBD.App/Installer.cs)
src/VakwerkFBD.Core/        rekenkern: Model, Solver, IO (vwp, STEP), Project (eisen, sjablonen), Sterkte (materialen, profielen, toets)
src/VakwerkFBD.App/         Windows-programma (WPF): MainWindow (+ .Fase2), TrussCanvas2D, View3D, Stijl, InvoerVenster
docs/REKENMODEL.md          het volledige rekenmodel: theorie, formules, normartikelen en grenzen
docs/RELEASE.md             een nieuwe versie uitbrengen
tests/VakwerkFBD.Core.Tests/  xUnit-tests + Referentie/ (uitkomsten van de Python-versie)
tools/maak_referentie.py    referenties opnieuw maken met de Python-versie
```

De naam staat op een plek: `src/VakwerkFBD.App/AppInfo.cs` (en `tools/maak_logo.py`, `installer/Spantwerk.iss`).
