# Rekenmodel van Spantwerk

Dit document beschrijft het volledige rekenmodel van Spantwerk. Per onderdeel staan het theoretische kader, de formules, de normartikelen waarop het steunt, hoe Spantwerk het uitvoert (met de bronbestanden in `src/VakwerkFBD.Core`) en de grenzen van het model.

Het is geschreven als achtergrond voor het verslag van het KUBO-project en als naslag bij de code. Waar de code een keuze maakt die geen normregel is, staat dat erbij.

Inhoud

1. Uitgangspunten, eenheden en materialen
2. Statica: het vakwerkmodel
3. Handcontrole met de snedemethode (Ritter)
4. Belastingen, veiligheid en combinaties
5. Staaftoets: trek, druk en knik
6. Boutverbindingen aan de staafeinden
7. Knoopplaten
8. De knoopbout (gestapelde verbinding)
9. Verlengen van lange staven (geboute verlenging)
10. Vervorming: doorbuiging, verbindingsstijfheid en boutslip
11. Raamwerkanalyse: normaalkracht met buiging
12. Stabiliteit van het hele spant
13. Numerieke oplossing van het stabiliteitsprobleem
14. Eigenfrequenties
15. Torsie door een excentrische last
16. Robuustheid: Monte Carlo-simulatie
17. Testdagvoorspelling
18. Materiaalkeuze (Ashby)
19. Optimalisatie en ontwerpgenerator
20. Samenvatting van de grenzen van het model
21. Bronnen

---

## 1. Uitgangspunten, eenheden en materialen

### Eenheden en tekens

| Grootheid | Eenheid |
|---|---|
| Krachten | kN (trek positief, druk negatief) |
| Lengtes in het model | m |
| Doorsnedematen en spanningen | mm en N/mm² |
| Massa en testlast | kg; omgerekend met g = 9,81 m/s² |

Een staaf met |N| ≤ 10⁻⁹ kN (een nulstaaf) wordt getoetst als drukstaaf. Dat is de veilige kant: dan geldt de slankheidsgrens voor druk.

### Materialen (`Sterkte/Materialen.cs`)

| Materiaal | fy | fu | E | ρ | Knikkromme |
|---|---|---|---|---|---|
| Staal DC01 (project) | 200 | 270 | 210 000 | 7850 | c (α = 0,49; λ̄0 = 0,2) |
| Aluminium 1050A-H14 (project) | 85 | 105 | 69 000 | 2705 | α = 0,34; λ̄0 = 0,1 |
| S235 / S355 koudgevormd | 235 / 355 | 360 / 470 | 210 000 | 7850 | c |
| S235 / S355 warmgewalst | 235 / 355 | 360 / 470 | 210 000 | 7850 | a (α = 0,21) |
| Aluminium 6082-T6 / 6063-T6 | 250 / 160 | 290 / 215 | 70 000 | 2700 | α = 0,20; λ̄0 = 0,1 |

Spanningen in N/mm², ρ in kg/m³.

- **DC01** (EN 10130) heeft geen gegarandeerde vloeigrens, alleen Re ≤ 280 en Rm 270–410. Spantwerk rekent voorzichtig met fy = 200.
- **1050A-H14** heeft Rp0,2 ≥ 85 en Rm 105–145. Dit zachte aluminium maakt knik en stuik maatgevend.
- **Plaatdiktes uit het projectboekje:** DC01 1 en 1,5 mm; 1050A 1, 1,5 en 2 mm.

### Partiële factoren

- γM0 = γM1 = 1,0 (doorsnede en stabiliteit, EN 1993-1-1 6.1).
- γM2 = 1,25 (netto doorsnede en verbindingen, EN 1993-1-8 tabel 2.1).

Voor aluminium geeft EN 1999-1-1 γM1 = 1,1. Spantwerk gebruikt voor beide metalen dezelfde factoren en legt de veiligheid in de belastingfactor (paragraaf 4).

---

## 2. Statica: het vakwerkmodel

Bestanden: `Solver/TrussSolver.cs` en `Model/Truss.cs`.

### Aannamen

Het klassieke vakwerkmodel:

- staven zijn recht en scharnierend verbonden in de knopen;
- belastingen grijpen alleen in de knopen aan (het eigen gewicht wordt verdeeld over de knopen, paragraaf 4);
- elke staaf draagt alleen een normaalkracht N.

### Statische bepaaldheid

Voor k knopen, m staven en r opleggingsreacties:

```
2D:  graad = m + r − 2k        3D:  graad = m + r − 3k
graad < 0  : mechanisme (beweegt)
graad = 0  : statisch bepaald (als de staven goed geplaatst zijn)
graad > 0  : statisch onbepaald, 'graad' overtallige staven of reacties
```

`Truss.GetDeterminacy` geeft dit getal en een tekst. Een telling van 0 is noodzakelijk maar niet voldoende: ook een bepaald aantal staven kan een mechanisme vormen. Daarom vangt de oplosser een singuliere matrix af met een duidelijke melding.

### Knopenmethode (statisch bepaald)

In elke vrije knoop geldt evenwicht: ΣFx = 0 en ΣFy = 0 (en ΣFz = 0 in 3D). Met de eenheidsvector e van de knoop naar het andere staafeinde:

```
Σ_staven N · e  +  F_knoop  +  R_oplegging = 0
```

Alle knopen samen geven een stelsel A x = b. In x staan de staafkrachten en de reacties, in b de belastingen. Spantwerk lost dit op met LU-ontbinding (`Solver/LinearAlgebra.cs`).

### Stijfheidsmethode (onbepaald, en voor verplaatsingen)

Bij een onbepaald vakwerk hangen de krachten af van de stijfheden. Per staaf met lengte L, stijfheid EA en richtingsvector c:

```
k_staaf = (EA / L) · [  c cᵀ   −c cᵀ ]
                     [ −c cᵀ    c cᵀ ]
K u = F       (alleen de vrije vrijheidsgraden)
N = (EA / L) · cᵀ (u_B − u_A)
```

- **Statisch bepaald:** de knopenmethode.
- **Onbepaald:** de stijfheidsmethode.
- **Verplaatsingen:** komen altijd uit de stijfheidsmethode, met de echte EA van elk profiel (`DesignCheck.EA`).

Een staaf zonder profiel krijgt EA = 210 000 kN (1000 mm² staal). De uitkomst is dan alleen indicatief.

### Grenzen

- Geen buiging in de staven, behalve in de raamwerkanalyse (paragraaf 11).
- Excentriciteiten in de knopen zitten in de staaftoets (paragraaf 5), niet in de krachtsverdeling.

---

## 3. Handcontrole met de snedemethode (Ritter)

Bestand: `Design/Ritter.cs`.

Een snede door drie staven verdeelt het vakwerk in twee delen. Het Ritterpunt is het snijpunt van de werklijnen van twee van de drie gesneden staven. Momentenevenwicht van het kleinste deel om dat punt geeft de kracht in de derde staaf direct:

```
N = − M_ext / arm
```

- M_ext is het moment van de belastingen en reacties op het deel.
- De arm is de loodrechte afstand van de staaf tot het Ritterpunt.
- Zijn de twee andere staven evenwijdig, dan bestaat er geen Ritterpunt. Spantwerk gebruikt dan krachtevenwicht loodrecht op die staven.
- Een snede door twee staven is gelijk aan de knopenmethode: N_m = cross(e_o, F) / cross(e_m, e_o).

Spantwerk zoekt voor elke staaf de snede met de grootste arm. Het toont N uit de snede naast N uit de rekenkern, als onafhankelijke controle van de oplosser. Sommige K-vakwerken en onderverdeelde vakwerken hebben geen geschikte snede; die staven krijgen geen controle.

---

## 4. Belastingen, veiligheid en combinaties

Bestanden: `Design/DesignCheck.cs` (`AnalysisSettings`) en `Design/LoadCases.cs`.

### Projecttoets (boekje)

```
Gebruikslast      = testlast × dynamische factor + eigen gewicht
Rekenwaarde       = gebruikslast × veiligheidsfactor (SF = 1,5)
Toets             : |N_Ed| ≤ N_Rd    (unity check  UC = |N_Ed| / N_Rd ≤ 1)
```

- De dynamische factor is standaard 1,0 (statisch).
- **Eigen gewicht:** de massa van elke staaf gaat voor de helft naar elk van zijn twee knopen. De verbindingsmassa (bouten, knoopplaten) wordt gelijk over de knopen verdeeld.
- **Bezwijklastfactor** (zonder veiligheidsfactor), per staaf:
  ```
  λ_staaf = (N_Rd − sign(N_last) · N_eigen) / |N_last|
  ```
  - N_last is de kracht door de testlast, N_eigen die door het eigen gewicht.
  - N_Rd is de kleinste van staaf, bouten, verlenging en knoopplaat, in de richting waarin de last de staaf belast.
- **Bezwijklast** = testlast × min λ_staaf.
- **Toelaatbare last** = bezwijklast / SF.
- **Rendement** (de wedstrijdscore) = bezwijklast / eigen massa.

### Belastingcombinaties (EN 1990)

Voor kassen en andere echte ontwerpen kan een model belastinggevallen hebben: blijvend, sneeuw, wind, gewas, installaties en onderhoud. Gevallen van dezelfde soort zijn alternatieven; een combinatie neemt er hoogstens één per soort.

```
UGT (EN 1990 vgl. 6.10):  γG · G  +  γQ · Q_leidend  +  Σ γQ · ψ0,i · Q_i
    γG = 1,35 (ongunstig) of 1,0 (gunstig, bij wind als leidende last: zuiging, opwaarts)
    γQ = 1,5
    ψ0 : sneeuw 0,5 ; wind 0,6 ; gewas en installaties 0,7 ; onderhoud 0   (EN 1990 tabel A1.1)
BGT: karakteristieke combinatie (alle factoren 1) voor de doorbuiging
```

Verdeelde belastingen worden naar de knopen gebracht, de helft van elk staafdeel naar elk einde:

- **Sneeuw:** verticaal op de bovenrand, per meter horizontale projectie.
- **Wind:** loodrecht op de bovenrand, per meter staaflengte.
- **Gewas:** verticaal aan de onderrand.

Per staaf onthoudt Spantwerk de maatgevende combinatie (de omhullende). Een geval kan ook losse knooplasten hebben.

**Kassen.** EN 13031-1:2019 geeft, voor zover na te gaan, geen eigen partiële factoren meer, maar verwijst naar EN 1990 met de nationale bijlage en een factor K_FI per gevolgklasse. De voorinstelling "Kas, Nederland (CC1)" is γG = 1,2 en 0,9 en γQ = 1,35. De normtekst zelf is niet geraadpleegd; controleer de waarden in de nationale bijlage voor een echt gebouw. Een kortere herhalingstijd dan 50 jaar verlaagt de sneeuw (EN 1991-1-3 bijlage D, V = 0,8) en de wind (c_prob² uit EN 1991-1-4 vgl. 4.2, K = 0,2 en n = 0,5): bij 15 jaar 0,75 en 0,86.

**Rijdende last (invloedsomhullende).** Een rijdende puntlast Q [kN] (trolley, buisrailkar, iemand die het dak reinigt) op de onder- of bovenrand wordt om de beurt op elke randknoop gezet. Elke stand is een eigen geval van dezelfde soort, dus een alternatief: de omhullende over alle combinaties is dan per staaf de slechtste stand, de invloedsomhullende. Tussen de knopen staat de last niet; voor een scharnierend vakwerk geeft een last op een knoop de grootste staafkracht.

**Aardbeving (vervangende horizontale kracht).** Volgens de methode met laterale krachten (EN 1998-1 §4.3.3.2) duwt een aardbeving zijwaarts met F = (a/g) · W per knoop, met W het gewicht dat op die knoop hangt: de blijvende lasten, het eigen gewicht en ψ2 maal de veranderlijke lasten. Het is een buitengewone combinatie (EN 1990 vgl. 6.12b):

```
G  ±  AEd  +  Σ ψ2,i · Q_i        ψ2 : gewas 0,8 (opslag, categorie E) ; sneeuw en wind 0 ; onderhoud 0 ; overig 0,3
```

AEd werkt in +x en -x (in 3D ook ±y). a/g is de rekenwaarde van de horizontale versnelling (inclusief gedragsfactor); voor Nederland buiten Groningen is die praktisch nul, dus dit geval is bedoeld voor projecten in een aardbevingsgebied.

---

## 5. Staaftoets: trek, druk en knik

Bestand: `Sterkte/StaafToets.cs`. Normen: EN 1993-1-1 (staal), EN 1999-1-1 (aluminium) en EN 1993-1-3 (dunwandige koudgevormde profielen).

### 5.1 Trek

```
Vloeien bruto doorsnede     N_pl,Rd = A · fy / γM0                       (EN 1993-1-1 6.2.3(2)a)
Netto doorsnede (standaard) N_u,Rd  = 0,9 · A_net · fu / γM2              (EN 1993-1-1 6.2.3(2)b)
N_t,Rd = min(N_pl,Rd ; N_u,Rd)
```

**Excentrische aansluiting van plaatprofielen.** Een hoekprofiel dat met één been is vastgebout, draagt niet over de hele doorsnede. EN 1993-1-8 3.10.3 geeft:

```
1 bout:  N_u,Rd = 2,0 · (e2 − 0,5 d0) · t · fu / γM2
2 bouten: N_u,Rd = β2 · A_net · fu / γM2 ,  β2 = 0,4 … 0,7 (lineair tussen p1 = 2,5 d0 en 5 d0)
3+ bouten: β3 = 0,5 … 0,7
```

Voor U-profielen, strips en dubbele profielen (2L, 2U) neemt Spantwerk 0,9 · A_eff · fu / γM2:

- **U:** A_eff = A_lijf − d0·t + 0,5·A_flenzen (de flenzen tellen half mee, zoals bij de shear lag van een hoekprofiel);
- **strip:** (b − d0)·t;
- **2L/2U:** A − 2·d0·t.

Hier is d0 = d + gatspeling (standaard 0,5 mm, dus M5 in een gat van 5,5 mm).

### 5.2 Doorsnedeklasse en plooien (druk)

Dunne wanden kunnen plaatselijk plooien voordat de doorsnede vloeit. De klasse volgt uit de slankheid van elk wanddeel, c/t:

| Materiaal | Grenzen klasse 1 / 2 / 3 | Klasse 4 |
|---|---|---|
| Staal, koker (EN 1993-1-1 tabel 5.2) | c/t ≤ 33ε / 38ε / 42ε, ε = √(235/fy) | ρ volgens EN 1993-1-5 4.4: λ̄p = (c/t)/(28,4 ε √kσ), ρ = (λ̄p − 0,22)/λ̄p² |
| Aluminium (EN 1999-1-1 tabel 6.2) | β ≤ 11ε / 16ε / 22ε, ε = √(250/fy) | ρ = 32/(β/ε) − 220/(β/ε)² |
| Projectprofielen (gezet uit plaat) | vaste effectieve oppervlakte A_eff uit de profielbibliotheek | klasse 4 als A_eff < A |

Bij klasse 4 rekent de druktoets met A_eff in plaats van A. Ronde buizen in klasse 4 worden niet toegelaten, want dan is EN 1993-1-6 nodig.

### 5.3 Buigknik

Euler en de Europese knikkrommen (EN 1993-1-1 6.3.1):

```
L_cr  = β · L                      (β = 1 scharnierend, of uit de stabiliteitsanalyse, par. 12)
λ     = L_cr / i                   (i = traagheidsstraal om de zwakke as)
λ1    = π · √(E / fy)
λ̄     = (λ / λ1) · √(A_eff / A)
Φ     = 0,5 · [1 + α (λ̄ − λ̄0) + λ̄²]
χ     = 1 / (Φ + √(Φ² − λ̄²))  ≤ 1      (χ = 1 als λ̄ ≤ λ̄0)
N_b,Rd = χ · A_eff · fy / γM1
N_cr  = π² · E · I_min / L_cr²
```

De imperfectiefactor α hoort bij het materiaal (paragraaf 1). De knikkromme vat in één getal samen wat een echte staaf zwakker maakt dan de ideale Eulerstaaf: de initiële kromming, eigenspanningen en excentriciteit.

### 5.4 Wringknik en buig-wringknik (open plaatprofielen)

Een hoek- of U-profiel van dunne plaat kan ook torderen, of tegelijk buigen en torderen. EN 1993-1-3 6.2.3:

```
N_cr,T  = (1 / i0²) · (G · I_t + π² · E · I_w / L_cr²)
N_cr,TF = N_cr,y / (2β) · [1 + N_cr,T/N_cr,y − √((1 − N_cr,T/N_cr,y)² + 4 (y0/i0)² · N_cr,T/N_cr,y)]
β       = 1 − (y0 / i0)²,   i0² = (Iy + Iz)/A + y0²
```

- y0 is de afstand van het zwaartepunt tot het dwarskrachtcentrum.
- I_t = Σ b t³ / 3 is de wringconstante.
- I_w is de welvingsconstante; die is 0 voor een hoekprofiel.
- G = E / (2(1 + ν)), met ν = 0,3 voor staal en 0,33 voor aluminium.

Met N_cr = min(N_cr,T ; N_cr,TF) volgt λ̄_T = √(A_eff fy / N_cr) en χ_T uit de knikkromme met α ≥ 0,34 (EN 1993-1-3 6.2.3(5)). Spantwerk neemt de kleinste van buigknik en wringknik.

### 5.5 Hoekprofielen met twee bouten (EN 1993-1-1 bijlage BB.1.2)

Een hoekprofiel dat aan elk einde met minstens twee bouten is vastgezet, is half ingeklemd. De excentrische aansluiting zit dan al in een effectieve slankheid:

```
λ̄_eff = 0,35 + 0,7 · λ̄
```

### 5.6 Excentrische aansluiting bij druk

Elk ander open plaatprofiel (hoek met 1 bout, U, strip, koker van plaat) krijgt de kracht buiten zijn zwaartepunt: de kracht loopt door het boutvlak, niet door het zwaartepunt. Dat geeft een buigend moment M = N · e, dat door het tweede-orde-effect wordt vergroot. Spantwerk zoekt de grootste N die voldoet aan de interactie (bisectie, `DrukMetExcentriciteit`):

```
N / N_b,Rd  +  N · e / (W · fy · (1 − N / N_cr))  ≤ 1
```

| Profiel | Excentriciteit e | W |
|---|---|---|
| Hoek | afstand zwaartepunt tot hart plaat (a/4 + t/2 + tp/2) | I / afstand naar de verste vezel |
| U | idem vanaf de lijfzijde | idem |
| Strip | t/2 + tp/2 | I_min / (t/2) |
| Koker | b/2 + tp/2 | min(Iy, Iz) / (b/2) |

Dit is de interactie van EN 1993-1-1 6.3.3 in vereenvoudigde vorm (C_m = 1), aan de veilige kant.

### 5.7 Knoopmarge (onvolkomen knopen)

**Projectkeuze, geen normregel.** `AnalysisSettings.JointEccentricityMm` staat standaard op 1 mm. Elke drukstaaf wordt getoetst alsof de kracht nog 1 mm extra naast de as aangrijpt: gaten die niet precies op de hartlijn zitten, of bouten die niet strak zitten. Dit gebruikt dezelfde interactieformule als 5.6, met e = 1 mm en W = I_min / c, waarbij c de halve breedte van de zwakke as is.

Reden: de Monte Carlo-simulatie (paragraaf 16) laat zien dat kleine plaatprofielen hierdoor veel kniksterkte verliezen. Met 1 mm marge komt de 5 %-ondergrens op de vereiste last uit:

| Ontwerp | Marge 0 mm | Marge 1 mm |
|---|---|---|
| Mammoet | P5 = 49 kg | P5 = 80 kg |
| Octatube | P5 = 58 kg | P5 = 85 kg |

### 5.8 Slankheidsgrenzen

```
λ ≤ 180 (druk)      λ ≤ 250 (trek)
```

Dit zijn gebruikelijke ontwerpgrenzen (ze staan in oudere normen en in de projectregels), geen eis van de Eurocode. Ze voorkomen staven die bij montage of trillingen slap zijn.

---

## 6. Boutverbindingen aan de staafeinden

Bestand: `Design/Connections.cs`. Normen: EN 1993-1-8 tabel 3.4 en EN 1993-1-3 tabel 8.4.

De standaardbout is M5 kwaliteit 10.9 (fub = 1000 N/mm²) in een gat van d0 = 5,5 mm, met eindafstand e1 = 10 mm. De optimalisator kiest per ontwerp 1 of 2 bouten per staafeinde.

### Afschuiving van de bout

```
F_v,Rd = α_v · fub · A_s / γM2      per snijvlak
α_v = 0,5 voor 10.9 (0,6 voor 4.6, 5.6 en 8.8)
A_s(M5) = 14,2 mm²     →  F_v,Rd = 0,5 · 1000 · 14,2 / 1,25 = 5,68 kN
```

Dubbele profielen (2L, 2U) hebben twee snijvlakken.

### Stuik (de bout drukt in de plaat)

Dunne plaat (t < 3 mm), EN 1993-1-3 tabel 8.4:

```
F_b,Rd = 2,5 · α_b · k_t · fu · d · t / γM2
α_b = min(1 ; e1 / (3d))
k_t = (0,8 t + 1,5) / 2,5     voor 0,75 ≤ t ≤ 1,25 mm,  anders 1,0
```

Dikkere plaat, EN 1993-1-8 tabel 3.4:

```
F_b,Rd = k1 · α_b · fu · d · t / γM2 ,  α_b = min(e1/(3 d0) ; fub/fu ; 1),  k1 = 2,5
```

Capaciteit van het staafeinde: n_bouten × min(afschuiving, stuik).

### Geldigheid en opmerkingen

Spantwerk toetst toch, maar meldt het wanneer de tabel buiten zijn bereik wordt gebruikt:

- **Boutmaat:** M5 is kleiner dan de M6–M16 van tabel 8.4.
- **Plaatdikte:** t < 0,75 mm.
- **Treksterkte:** fu > 550 N/mm².
- **Randafstand:** e2 < 1,5 d0.
- **Steek:** p1 < 3 d0.
- **Eindafstand:** e1 < 1,0 d0 (dunne plaat) of 1,2 d0 (EN 1993-1-8).

Bij M5 en 1 mm plaat is de stuik in het zachte aluminium bijna altijd maatgevend, niet de bout.

### Werkplaatsregels: past de bout en is de staaf lang genoeg?

Bestand: `Design/Manufacture.cs`. Dit zijn geen sterktetoetsen, maar maakbaarheidsregels. Ze staan in het toetsoverzicht als groep "Werkplaats" (Workshop) en per staaf in het eigenschappenpaneel; de optimalisator kiest alleen profielen die eraan voldoen.

- **Vlakke breedte voor de bout.** Het gat (d0 = d + speling) moet aan beide kanten een randafstand e2 ≥ 1,2 d0 hebben (EN 1993-1-8 tabel 3.3), en de ring moet passen:

  ```
  b_nodig = max( 2 · 1,2 · d0 ; ringdiameter )       (M5: d0 = 5,5 mm → 13,2 mm)
  b_vlak  = h − t (hoek, 2L) ;  h − 2t (U, 2U) ;  max(h, b) − 2t (koker) ;  h (strip)
  ```

  Een hoek 12x12x1 heeft 11 mm vlak en is te smal voor M5; 15x15x1,5 (13,5 mm) past. EN 1993-1-3 tabel 8.4 vraagt voor dunne plaat zelfs e2 ≥ 1,5 d0 (16,5 mm vlak bij M5); dat staat als opmerking bij de boutverbinding.
- **Staaflengte.** Aan beide einden moet de boutgroep passen (eindafstand e1, steek p1 = max(2,2 d0 ; 3 d)), plus vrije ruimte bij de knoop zodat de staven elkaar niet raken (8 + 2,5 mm per staaf in de knoop), en één steek ertussen:

  ```
  L_min = vrij_A + vrij_B + 2 · (e1 + (n − 1) · p1) + p1
  ```

---

## 7. Knoopplaten

Bestand: `Design/GussetCheck.cs`. Alleen in gebruik als knoopplaten aan staan; standaard worden de staven direct op elkaar gebout.

Een knoop met 3 of meer staven in het spantvlak krijgt een knoopplaat. De dikte is de dichtstbijzijnde plaat die in het boekje bestaat (DC01: 1 of 1,5 mm). Per staafeinde toetst Spantwerk:

| Toets | Formule | Norm |
|---|---|---|
| Stuik van de bouten in de plaat | als paragraaf 6, met de eindafstand van de plaat | EN 1993-1-3 tabel 8.4 / EN 1993-1-8 tabel 3.4 |
| Uitscheuren (trek) | fy · A_nv / (√3 · γM0), A_nv = 2t (e1 + (n−1) p1 − (n − 0,5) d0) | EN 1993-1-8 3.10.2 (één boutrij, A_nt = 0) |
| Whitmore-breedte | b = 2 (n−1) p1 tan 30°, hoogstens de plaatstrook; vloeien b · t · fy / γM0 | Whitmore (1952) |
| Netto Whitmore (trek) | 0,9 (b − d0) t fu / γM2 | EN 1993-1-1 6.2.3 |
| Eén bout (trek) | F ≤ 2 t fy / γM0 · min(a − 2d0/3 ; c − d0/3) | EN 1993-1-8 tabel 3.9 |
| Knik van de plaatstrook (druk) | staaf met breedte b, lengte knoop tot eerste bout, K = 0,65 | Thornton, AISC Design Guide 29 |

Niet meegenomen: het plaatdeel tussen twee staven, de wisselwerking met gaten van andere staven, en het kantelen van bouten.

---

## 8. De knoopbout (gestapelde verbinding)

Bestand: `Design/NodeBoltCheck.cs`.

Zonder knoopplaten (2D) klemt in elke knoop één bout alle staven die daar samenkomen. De staven liggen in lagen op elkaar, met vulringen in de tussenruimten.

- **Kracht op de bout:** elke staaf duwt of trekt met N · e (e = eenheidsvector naar het andere staafeinde).
- **Dwarskracht per snijvlak:** de vectorsom van de staafkrachten aan één kant van het vlak. Waar de knooplast en de oplegreactie de stapel binnenkomen is niet bekend. Spantwerk probeert daarom beide uitersten (alles onderaan, alles bovenaan) en neemt het ongunstigste.
- **Weerstand per snijvlak:** α_v · fub · A_s / γM2.
- **Vulringen dikker dan d/3:** de weerstand wordt verlaagd met β_p = 9d / (8d + 3 t_p) ≤ 1 (EN 1993-1-8 3.6.1(12)).
- **Stuik:** van elke staaf op de bout, als paragraaf 6 met één bout. De optimalisator neemt deze eis mee (paragraaf 19).

Niet meegenomen: buiging van de bout over een hoge stapel. Daarom is een lage stapel beter.

### 8.1 Opleggingen en ankerbouten

Bestand: `Design/SupportCheck.cs`. De projectboekjes zetten de constructie met M10-bouten op een voetplaat. Per oplegknoop:

- **Reactie:** de vectorsom van de oplegkrachten onder de rekenlast (testlast × veiligheidsfactor).
- **Opwaartse kracht:** omhoog is y in 2D en z in 3D. Een reactie naar beneden betekent dat de voet omhoog getrokken wordt; de ankers krijgen trek F_t,Ed = opwaarts / n.
- **Afschuiving:** het horizontale deel, F_v,Ed = horizontaal / n.
- **Weerstand per anker** (EN 1993-1-8 tabel 3.4): F_t,Rd = 0,9 · f_ub · A_s / γM2 en F_v,Rd = α_v · f_ub · A_s / γM2. Voor M10 8.8 is dat 33,4 en 22,3 kN.
- **Combinatie:** F_v,Ed / F_v,Rd + F_t,Ed / (1,4 F_t,Rd) ≤ 1.

Maat, klasse en aantal ankers per oplegging staan in Lasten & veiligheid (standaard 1 × M10 8.8; het boekje noemt geen klasse). Bij Mammoet trekt de kraan de achterste voet omhoog: die moet vastgebout zijn. Niet getoetst: de voetplaat en de ondergrond (die geeft het project), en de stuik van de voetstaaf op het anker.

---

## 9. Verlengen van lange staven (geboute verlenging)

Bestand: `Design/Splice.cs`.

Een staaf die langer is dan één strook van de plaat, wordt uit delen gemaakt. Het boekje staat alleen stroken van maximaal plaatlengte toe; bij KUBO is dat 500 mm.

- De delen zijn zo lang mogelijk.
- Het korte deel komt aan het einde, zodat de verlenging bij een knoop zit. Daar buigt een drukstaaf het minst.
- Elke verlenging is een vlakke verlengplaat over de naad, met dezelfde bouten aan weerszijden. Er wordt niet gelast; in de code heet dit een "splice".

```
Capaciteit = min( bouten: n · min(afschuiving, stuik) ;
                  verlengplaat vloeien: b · t · fy ;
                  verlengplaat netto: 0,9 (b − d0) t fu / γM2 )
```

Voor KUBO geldt de projectregel dat een staaf uit één strook bestaat (in het boekje "geen lassen"). Is een staaf langer dan één strook, dan meldt Spantwerk dat er een knoop moet bijkomen.

---

## 10. Vervorming: doorbuiging, verbindingsstijfheid en boutslip

### 10.1 Elastische doorbuiging

De verplaatsingen komen uit de stijfheidsmethode (paragraaf 2) onder de gebruikslast, zonder veiligheidsfactor. De projectregel is: doorbuiging van het lastpunt ≤ 80 mm (KUBO).

**Uitsplitsing** (`Design/DeflectionBreakdown.cs`) als handcontrole, op twee manieren:

1. **Superpositie:** de doorbuiging per belasting apart. De som is de totale doorbuiging.
2. **Eenheidslastmethode (virtuele arbeid):** een eenheidskracht in de knoop, in de richting van de verplaatsing, geeft staafkrachten n. Dan geldt
   ```
   δ = Σ N · n · L / (E · A)
   ```
   Elke term laat zien hoeveel een staaf bijdraagt. Verstijf eerst de staven met het grootste aandeel.

### 10.2 Stijfheid van de boutverbindingen (`Design/JointStiffness.cs`)

EN 1993-1-8 tabel 6.11, componenten 11 en 12:

```
Bout op afschuiving:  k11 = 16 · n_b · d² · fub / d_M16            per snijvlak  [N/mm], d_M16 = 16 mm
Stuik:                k12 = 24 · n_b · k_b · k_t · d · fu
                      k_b = min(0,25 e1/d + 0,5 ; 0,25 p1/d + 0,375) ≤ 1,25
                      k_t = 1,5 t / d_M16 ≤ 2,5
Per einde in serie:   1/k_einde = 1/k11 + 1/k12,staaf + 1/k12,plaat
Staaf met twee eindveren:  L / EA_eff = L / EA + 2 / k_einde
```

Tabel 6.11 is opgesteld voor warmgewalste profielen. Voor plaat van 1–2 mm met M5 is het een schatting, maar wel van de goede orde: een paar procent tot tientallen procenten extra doorbuiging bij korte staven. Deze verbindingsstijfheid staat standaard uit. De sterktetoetsen gebruiken haar nooit.

### 10.3 Boutslip (`Design/BoltSlip.cs`)

Een bout in een gat met speling (d0 = d + 0,5 mm) kan eerst schuiven voordat hij gaat dragen. Per belaste staaf schuiven beide eindgaten in de richting van de kracht:

```
opgelegde verlenging  e = 2 · f · speling
f = 0,5: bout in het midden van het gat (verwacht);  f = 1: ongunstigst;  f = 0: geen slip
```

**Methode.** De slip is een opgelegde rek, net als een temperatuurrek:

- De equivalente knoopkrachten ±(EA/L) · e gaan naar de belasting, en de stijfheidsmethode lost opnieuw op.
- De echte staafkracht is (EA/L) · (ΔL − e).

Elke staaf heeft een toestand:

| Toestand | Opgelegde verlenging |
|---|---|
| Open geschoven | +e |
| Dicht geschoven | −e |
| Slap: \|ΔL\| < e | de bouten zweven in hun gaten en de staaf draagt niets |

**Iteratie (active set).** Per stap verandert alleen de staaf die zijn toestand het sterkst schendt. De beste stap wordt bewaard, met hoogstens 50 + 10 × het aantal staven stappen.

- **Statisch bepaald vakwerk:** slip verandert de krachten nauwelijks, maar geeft wel veel extra doorbuiging. Bij een grens van 80 mm telt dat.
- **Onbepaald vakwerk:** slip herverdeelt ook de krachten.
- **Vervangende stijfheid:** wordt een slappe staaf een mechanisme, dan krijgt hij een kleine vervangende stijfheid (10⁻⁶ EA, zo nodig ×10 tot 10⁻² EA). Spantwerk meldt dat.

---

## 11. Raamwerkanalyse: normaalkracht met buiging

Bestanden: `Solver/FrameSolver.cs` en `Design/FrameCheck.cs`.

In werkelijkheid zijn de knopen niet ideaal scharnierend, en het eigen gewicht grijpt aan langs de staaf. De raamwerkanalyse modelleert elke staaf als balk (EA, EIy, EIz, GJ). De verbindingen in de knopen hebben drie mogelijke vormen:

| Verbinding | Gedrag |
|---|---|
| Scharnier | geeft dezelfde normaalkrachten als het vakwerkmodel |
| Halfstijf | rotatieveer k_φ = k_b · Σr², met k_b = 16 d² fub / d_M16 per bout; één bout is een scharnier |
| Stijf | volledig vast |

Toets per staaf (EN 1993-1-1 6.2.1(7) en 6.3.3, vereenvoudigd; dezelfde vorm in EN 1999-1-1):

```
N·SF / N_Rd  +  k · My·SF / My,Rd  +  k · Mz·SF / Mz,Rd  ≤ 1
N_Rd  = draagvermogen inclusief knik (paragraaf 5)
M_Rd  = χ_LT · W_el · fy / γM1   (elastisch, voor elke klasse; χ_LT alleen om de sterke as)
k     = 1 / (1 − N·SF / N_cr)  bij druk  (C_m = 1, veilige kant)
```

De boutgroep krijgt het eindmoment als extra kracht op de buitenste bout: M · r / Σr².

**Kip (χ_LT).** Een open profiel dat om zijn sterke as buigt, kan tussen de knopen zijwaarts wegdraaien. Het kritieke moment is M_cr = π/L · √(E·I_z · G·I_t), zonder de welvingsstijfheid, dus aan de veilige kant. Staal: EN 1993-1-1 6.3.2.2 met kromme d (α = 0,76), geen reductie tot λ = 0,4. Aluminium: EN 1999-1-1 6.3.2.2 met α = 0,2 en λ0 = 0,4. Gesloten profielen: χ_LT = 1. Voor een hoekprofiel is dit een benadering, omdat de hoofdassen gedraaid liggen.

**Lastgevallen in het raamwerk.** Je kunt de testlast, één combinatie of de slechtste van alle combinaties laten rekenen. Sneeuw, wind en gewas werken dan als lijnlast langs de randstaven en buigen de rand tussen de knopen; in het vakwerkmodel zitten ze op de knopen. Het venster Stabiliteit heeft dezelfde keuze, met de lasten op de knopen.

---

## 12. Stabiliteit van het hele spant

Bestanden: `Design/StabilityCheck.cs` en `Solver/StabilitySolver.cs`. Normen: EN 1993-1-1 5.2, 5.3 en 6.3, en EN 1999-1-1 5.2, 5.3 en 6.3.

De staaftoets van paragraaf 5 kijkt naar elke staaf apart, met een aangenomen kniklengte. Een slank spant kan echter ook als geheel uitknikken: de bovenrand zijdelings, of het hele spant scheef (sway). De stabiliteitsanalyse rekent dat uit.

### 12.1 Lineaire knikanalyse

Het raamwerkmodel wordt fijner gemaakt: elke staaf wordt verdeeld in deelelementen (4 bij kleine modellen, minstens 2), zodat een staaf ook tussen zijn knopen kan uitbuigen. Per deelelement komt naast de elastische stijfheid K de geometrische stijfheid K_G(N). Dat is de consistente matrix met kubische vormfuncties: een drukkracht maakt een balk slapper.

```
Knikprobleem:   K φ = λ · (−K_G) φ
λ  = belastingfactor: de rekenbelasting × λ laat het spant uitknikken
φ  = knikvorm
```

**Lokale en globale knikvormen.** Een knikvorm heet globaal als de knopen van het model bewegen. Dat kan zijdelings zijn, een rand die uitknikt, of het hele spant. Een vorm heet lokaal als alleen staven tussen hun knopen uitbuigen. Lokale vormen dekt de χ-toets van paragraaf 5 al af.

**Kniklengte uit het model.** Per gedrukte staaf geldt N_cr = λ · N_Ed van de laagste knikvorm waarin die staaf meedoet. Daaruit volgt een kniklengtefactor:

```
β = π · √(E · I_min / N_cr) / L
```

In 2D telt de knik uit het vlak, met β = 1, gewoon mee.

**Classificatie** (EN 1993-1-1 5.2.1) met αcr = λ van de laagste globale vorm:

| αcr | Betekenis |
|---|---|
| ≤ 1 | Het spant knikt onder de rekenlast. Ontwerp afgekeurd: extra verbanden of stijvere staven nodig. |
| 1–3 | Zeer gevoelig voor zijdelings uitwijken. De tweede orde is maatgevend; liever verbanden toevoegen. |
| 3–10 | Tweede-orde-effecten tellen mee. De vergroting is 1/(1 − 1/αcr) (5.2.2). |
| ≥ 10 | Tweede-orde-effecten zijn klein (5.2.1(3)). |

### 12.2 Tweede-orde-analyse met imperfectie

EN 1993-1-1 5.2.2(7)b en 5.3.2: een berekening in de vervormde stand, met een beginimperfectie in de vorm van de laagste globale knikvorm. De amplitude is de scheefstand φ0 · h = h/200.

```
(K + K_G(N)) u = F − K_G(N) u0
```

Dit wordt herhaald totdat de normaalkrachten N niet meer veranderen. De staven worden daarna getoetst op N + M (paragraaf 11) met β = 1. De globale imperfectie zit dan in de momenten; de knik van de staaf zelf zit in χ.

Als er geen globale vorm is, is er ook geen scheefstand. De staven worden dan alleen met χ getoetst.

### 12.3 Waar Spantwerk het gebruikt

- **Toetsvenster (CheckReport), groep "Stability":**
  - een rij "whole truss" met αcr;
  - per staaf de tweede-orde-utilisatie;
  - dit gebeurt tot 200 staven.
- **Monte Carlo (paragraaf 16):** elke gebouwde kopie wordt begrensd op de globale knik, λ_cr · E-factor van de kopie.
- **Ontwerpgenerator:** ontwerpen met αcr,globaal ≤ 1 worden afgekeurd. De lijst in het Simulatielab toont αcr per ontwerp.
- **Optimaliseren (F6):** na het kiezen van de lichtste profielen wordt het hele spant op stabiliteit getoetst (tot 200 staven). Voldoet het niet, dan biedt Spantwerk aan om met `Optimizer.Stabilize` de staven in de knikvorm stijver te maken.
- **Rekenverslag:** het hoofdstuk "Check overview" bevat de stabiliteit als de stabiliteitsanalyse gedraaid is.

Voor deze snelle controles rekent Spantwerk met één element per staaf (`AlphaCrGlobal`, nsub = 1). Dat geeft de globale vormen binnen enkele procenten, bijvoorbeeld Octatube 2D: 2,79 tegen 2,63.

### Bevindingen

Alleen op sterkte per staaf geoptimaliseerd kunnen lichte ontwerpen een lage αcr hebben:

| Ontwerp | αcr |
|---|---|
| KUBO 3D | 1,45 |
| Octatube 3D | 0,21 |

`Optimizer.Stabilize` verstijft zulke ontwerpen met halfstijve knopen. Het Simulatielab gebruikt het voor de beste ontwerpen, en F6 biedt het aan als de stabiliteitstoets niet voldoet.

---

## 13. Numerieke oplossing van het stabiliteitsprobleem

Bestanden: `Solver/StabilitySolver.cs` en `Solver/SpdFactor.cs`.

Het knikprobleem K φ = λ (−K_G) φ wordt een gewoon symmetrisch eigenwaardeprobleem met de Cholesky-ontbinding K = L Lᵀ:

```
C y = μ y ,   C = L⁻¹ (−K_G) L⁻ᵀ ,   μ = 1/λ ,   φ = L⁻ᵀ y
```

De grootste positieve μ hoort bij de laagste knikbelasting. Trekstaven geven negatieve μ.

**Klein model (tot 300 onbekenden): volledige ontbinding.** C wordt helemaal opgebouwd. Alle eigenwaarden komen uit Householder-tridiagonalisatie en de impliciete QL-methode (tred2/tql2 uit EISPACK/JAMA). De rekentijd groeit met n³.

**Groot model: deelruimte-iteratie (subspace iteration) met Rayleigh-Ritz.** Alleen de laagste 12 knikvormen zijn nodig, dus C hoeft niet te worden opgebouwd.

1. **Hernummeren** met Reverse Cuthill-McKee. Dat brengt de niet-nullen dicht bij de diagonaal: de envelop is nog 5–13 % van de volle matrix.
2. **Envelop-Cholesky** van K. Alleen binnen de envelop wordt gerekend; de rijen van elke kolom lopen parallel over alle kernen, met SIMD-vectoren (`System.Numerics.Vector<double>`).
3. **Deelruimte** Y van p = max(3 × 12, 12 + 16) = 36 kolommen, startend van willekeurige vectoren die orthonormaal zijn gemaakt (Gram-Schmidt, twee keer).
4. **Per iteratie:**
   - W = C Y via twee blok-driehoeksoplossingen en een product met de ijle K_G (CSR);
   - H = Yᵀ W klein en symmetrisch, met alle eigenwaarden;
   - Ritz-vectoren X = Y S;
   - de volgende Y is de orthonormale basis van C X.
5. **Convergentie:** het residu ‖C x − θ x‖ ≤ 10⁻⁸ · max|θ| voor alle gewenste paren. Zijn er te weinig positieve paren gevonden, dan wordt de deelruimte twee keer zo groot. Negatieve waarden van trekstaven kunnen de ruimte namelijk vullen.
6. **Teken van de knikvorm:** de grootste component is positief. Zo hangt de imperfectie niet af van de run.

**Tweede orde.** Dezelfde hernummering. Per iteratie wordt K + K_G(N) opnieuw ontbonden. Is die matrix niet positief definiet, dan knikt het spant onder deze last, en Spantwerk meldt dat.

**Controle en snelheid.** De deelruimte-iteratie geeft dezelfde knikbelastingen als de volle ontbinding, met een relatief verschil ≤ 4 · 10⁻¹¹, en dezelfde N_cr per staaf.

| Model | Onbekenden | Volle ontbinding | Deelruimte | Hele stabiliteitstoets oud / nieuw |
|---|---|---|---|---|
| KUBO 2D | 585 | 2,4 s | 0,46 s | 2,7 s / 0,6 s |
| KUBO 3D | 1866 | circa 118 s | 1,2 s | 125 s / 1,6 s |
| Octatube 3D | 912 | 8,1 s | 2,8 s | 6,8 s / 0,45 s |
| Mammoet 3D | 804 | 4,8 s | 2,5 s | 5,3 s / 0,4 s |

---

## 14. Eigenfrequenties

Bestand: `Design/Modal.cs`.

Vrije trilling van het scharnierende vakwerk met geconcentreerde massa's:

- de helft van de staafmassa in elke knoop;
- de verbindingsmassa gelijk verdeeld;
- desgewenst de testlast (last / g) in het lastpunt.

```
K φ = ω² M φ ,  M diagonaal
A = M^(-1/2) K M^(-1/2) ,  eigenwaarden met de cyclische Jacobi-methode
f = ω / 2π
```

Een 2D-model trilt alleen in zijn vlak; zijdelingse vormen vragen het 3D-model. Een lage eigenfrequentie met de last eraan betekent dat een slingerende last een dynamische factor > 1 kan geven.

---

## 15. Torsie door een excentrische last

Bestand: `Design/Torsion.cs`.

Een statische last hangt in het model precies midden tussen de twee spantvlakken. In werkelijkheid kan hij verschoven hangen (het verwarmingselement, de karabiner, een slingerende last). Dat geeft een torsiemoment M_t = F · e, dat de verbanden tussen de vlakken moeten dragen. In een scharnierend 3D-vakwerk is dat exact te modelleren door de last ongelijk over de vlakken te verdelen:

```
F_dichtbij = F/2 + F·e/s ,   F_ver = F/2 − F·e/s      (s = afstand tussen de vlakken)
```

Boven e = s/2 komt het verre vlak los. De generator kan ontwerpen voor een gekozen e.

### 15.1 Scheve last in de toets en F6

Bestand: `Design/SkewLoad.cs`. In de test ligt de buis of de karabiner nooit precies op zijn plek en trekt het touw nooit precies recht omlaag. Naast de rechte last toetst Spantwerk daarom elke staaf, knoopbout en ankerbout ook met de last in een scheve stand, steeds in beide richtingen:

- **Verschoven over e** langs het vakwerk: het aandeel van twee lastknopen naast elkaar verandert met F·e/s. In 3D ook tussen de twee vlakken. De last kan niet buiten de twee knopen hangen, dus de verschuiving stopt als alles op één knoop rust. Bij één lastknoop (het zadel van KUBO in 2D, de karabiner) heeft een verschuiving geen effect.
- **Scheef getrokken over φ:** een horizontale kracht F·tan φ, in x en in 3D ook in y.

De standen worden niet bij elkaar opgeteld; de slechtste telt. F6 kiest profielen die elke stand dragen. De app begint met e = 10 mm en φ = 2° (Belasting en veiligheid; 0 = uit). Dat zijn projectkeuzes, geen regel uit de Eurocode. De berekende bezwijklast (zonder spreiding), de doorbuiging, de lastcombinaties en de stabiliteitsanalyse gaan nog uit van de rechte last.

Een voorbeeld: een KUBO in 3D, geoptimaliseerd voor alleen de rechte last, had bij 2° een staaf op 123 % terwijl die recht 65 % was. Opnieuw geoptimaliseerd met de scheve last werd dat 97 %, zonder extra gewicht.

De Monte Carlo (paragraaf 16) en de testdagvoorspelling geven elke gebouwde kopie een eigen, willekeurige scheefstand binnen deze waarden. Bij een KUBO in 3D die alleen op de rechte last was ontworpen, daalde P5 daardoor van 101 naar 64 kg, onder de eis van 70 kg. Ontworpen op de scheve last was P5 100 kg.

---

## 16. Robuustheid: Monte Carlo-simulatie

Bestand: `Design/Robustness.cs`.

### Idee

De rekenwaarde gaat uit van exacte maten en minimale sterktes. Een door studenten gebouwd spant wijkt daarvan af. De simulatie "bouwt" het ontwerp 400 keer, met willekeurige maar realistische afwijkingen, en berekent voor elke kopie de bezwijklast. Zo ontstaat een verdeling in plaats van één getal.

### Aangenomen spreiding (standaard)

| Grootheid | Spreiding |
|---|---|
| Sterkte (per plaat) | gemiddeld 1,05 × minimum, variatiecoëfficiënt 7 % |
| Elasticiteitsmodulus | variatiecoëfficiënt 3 % |
| Plaatdikte | ±0,08 mm = 2σ (EN 10131 / EN 485) |
| Kromming gezette stroken | imperfectiefactor α × [1 ; 1,6] |
| Knoopexcentriciteit | [0 ; 2] mm per staaf |
| Kwaliteit boutgroep | capaciteit × [0,8 ; 1] per verbinding |
| Knooppositie | σ = 1,5 mm |
| Plek en richting van de last | [−1 ; 1] × de ingestelde verschuiving en hoek (paragraaf 15.1), elk effect apart geloot en tegelijk aangebracht; in de app 10 mm en 2° |

### Per kopie

1. **Zwakste schakel:** staven, bouten aan de staafeinden, verlengingen, knoopplaten en (zonder knoopplaten, in 2D) de knoopbout. Voor de knoopbout geldt λ = (q − u_eigen) / u_last, aan de veilige kant.
2. **Bezwijkvolgorde:** een bezweken staaf gaat eruit (zonder reststerkte) en het vakwerk wordt opnieuw opgelost, totdat het een mechanisme is. Bij een statisch bepaald vakwerk is de instortlast gelijk aan de eerste bezwijklast. Een bezweken knoopbout beëindigt de reeks.
3. **Globale knik:** de bezwijklast wordt begrensd op λ_cr = αcr,globaal · γ · (E van de kopie / E nominaal). Staven die tussen knopen uitknikken zitten al in de staaftoets, dus alleen een globale vorm telt.

### Uitkomsten

- **P5:** 19 van de 20 gebouwde kopieën dragen minstens deze last. Dat is de waarde waar je op kunt rekenen.
- **P50** van de eerste bezwijklast en van de instortlast.
- **Kans op bezwijken** onder de testlast.
- **Zwakke plekken:** welke staaf het vaakst als eerste bezwijkt, en hoe.
- **Meest voorkomende bezwijkvolgorden.**
- **Robuuste score** = P5 / eigen massa.

Dit is een methode op niveau III in de zin van EN 1990 bijlage C (probabilistisch). De aangenomen spreidingen zijn schattingen; een trekproef van het eigen plaatmateriaal maakt ze beter.

---

## 17. Testdagvoorspelling

Bestand: `Design/TestDay.cs`.

Alles wat op de testdag telt, op één plek, zonder veiligheidsfactor (wat de proef zal laten zien):

- **Bezwijklast** van het ontwerp zoals getekend.
- **Monte Carlo:** P5 en P50 van de eerste bezwijklast, P50 van de instortlast, de kans op bezwijken onder de testlast, en de maatgevende zwakke plek.
- **Doorbuiging bij de testlast**, op drie manieren, tegen de grens van 80 mm:
  - elastisch;
  - met de bouten in het midden van hun gaten;
  - ongunstigst, met alle slip opgenomen.
- **De toetsen met veiligheidsfactor:** de maatgevende rij en of alles voldoet.
- **αcr van het hele spant**, met een melding onder 3 en onder 1.
- **De eisen uit het boekje**, met P5 en de doorbuiging met slip ingevuld.

### 17.1 Eigen trekproef en testresultaat

Bestand: `Design/TestRecord.cs`, opgeslagen in het .vwp-bestand onder `testdag`.

- **Trekproef:** per proefstuk dikte t, breedte b, F_max en eventueel F_y. Dan is f_u = F_max / (t·b) en f_y = F_y / (t·b).
- **Sterkte in de Monte Carlo:** de verhouding tot de aangenomen waarde (f_y als elk proefstuk F_y heeft, anders f_u) vervangt per metaal het gemiddelde van de sterkte. Met twee of meer proefstukken vervangt de gemeten spreiding ook de aangenomen spreiding, met een ondergrens van 3 %.
- **Vergelijking na de test:**
  - de bezwijklast ligt binnen de bandbreedte als hij tussen 0,95·P5 en 1,25·max(P50, P50 instorten) ligt;
  - de plek van bezwijken wordt vergeleken met de vaakste zwakke plek;
  - de gemeten doorzakking ligt binnen de verwachting als hij tussen 0,8 × elastisch en 1,2 × de grootste berekende waarde (alle slip, of met verbindingsstijfheid) ligt.

### 17.2 Montagehandleiding en meetplan

Bestand: `Design/AssemblyGuide.cs`.

- **Volgorde:** eerst de lange staven verlengen. Daarna per spantvlak de onderrand, de wandstaven van links naar rechts en de bovenrand. Rand en wand worden gevonden zoals bij de namen (in 3D per vlak als 2D-spant). In 3D komen daarna de dwarsstaven en het verband.
- **Knoopkaarten:** in het geboute model (2D, hoeken en strips, zonder knoopplaten) de lagen op de bout van onder naar boven, met de vulringen, uit `BoltedAssembly`.
- **Controlematen:** overspanning, totale maten en de diagonalen van de buitenste vakken, met een tolerantie van ± 1 mm.
- **Laststappen:** 0, 25, 50, 75 en 100 % van de eislast. De elastische doorzakking groeit lineair met de last. De slip (half of geheel) komt er vanaf de eerste stap in zijn geheel bij, omdat de bouten al bij een kleine last gaan dragen.

### 17.3 Werktekeningen zonder SolidWorks

Bestand: `Design/WorkshopDrawings.cs`.

- **Strook:** de uitslag zoals SolidWorks hem maakt, met binnenstraal r = t en K-factor 0,5. Elk vlak is de buitenmaat min (r + t) per bocht ernaast. Elke bocht telt π/2 · (r + K·t) mee. Hoek 12×12×1: 2 × (12 − 2) + π/2 · 1,5 = 22,4 mm. De zetlijn ligt midden in de bocht. De strookbreedte van het profiel voor knipplan en massa blijft 2 × (a − t) (0,4 mm smaller).
- **Gaten:** midden op het boutvlak (been van de hoek, lijf van de U, breedste vlak van de koker). In het geboute model één gat per knoop met het overstek erachter, en de uitsparing van het staande been. Anders de boutgroep per staafeinde op eindafstand en steek.
- **Verlengingen:** lange staven in delen met de gaten van de verlenging, en de verlengplaten als eigen stukken.
- **Gelijke stukken** (zelfde profiel, maten, gaten en uitsparingen op 0,1 mm) krijgen één blad met hun aantal.
- **Schaal:** 1:1 als de strook op het blad past, anders 1:2, 1:5 of 1:10, met een schaalbalk van 100 mm om na het afdrukken te controleren.

---

## 18. Materiaalkeuze (Ashby)

Bestand: `Design/MaterialIndex.cs`.

Welk metaal is lichter voor een staaf? Materiaalindices (Ashby, *Materials Selection in Mechanical Design*):

| Taak | Ontwerp op | Massa per meter | Index (lager is lichter) |
|---|---|---|---|
| Trekstaaf | sterkte, A = N / fy | ρ · N / fy | ρ / fy |
| Drukstaaf | Euler-knik met dezelfde vorm (I = c · A²) | ρ · L · √(N / (π² c E)) | ρ / √E |
| Stijfheid | doorbuiging, A = N L / (E δ) | ρ · N L / (E δ) | ρ / E |

Met de projectmaterialen:

- **Op trek:** ρ/fy is 7850/200 = 39 voor DC01 en 2705/85 = 32 voor 1050A. Op papier is aluminium iets lichter, maar het verschil is klein. Het zachte aluminium bezwijkt bovendien eerder op stuik bij de bout (paragraaf 6), dus in de praktijk wint staal vaak bij trekstaven.
- **Op knik:** ρ/√E is voor aluminium 2705/√69000 = 10,3 tegen 7850/√210000 = 17,1 voor staal. Aluminium is voor drukstaven dus duidelijk lichter.

De optimalisator beslist met echte profielen; de index verklaart in het verslag waarom.

---

## 19. Optimalisatie en ontwerpgenerator

Bestanden: `Design/Optimizer.cs` en `Design/DesignGenerator.cs`.

**Optimalisator.** Kiest per staaf het lichtste profiel uit de toegestane vormen (strip, hoek, U, koker, 2L, 2U), binnen de plaatdiktes die besteld kunnen worden. Een hele plaat heeft één dikte, dus elke diktecombinatie wordt geprobeerd. De optimalisator:

- herhaalt dit, omdat de krachten in een onbepaald vakwerk van de profielen afhangen;
- probeert eerst 1 bout per staafeinde;
- houdt het ontwerp op de beschikbare platen (eventueel staven naar het andere metaal);
- dwingt de projecteisen af (bij KUBO beide metalen, met minimumaandelen).

**Direct gebout (geen knoopplaten).** Dan kunnen alleen hoeken en strips plat op elkaar gebout worden (`BoltedAssembly`). Een 2L, 2U, U of koker kan in de knoop niet aan de andere staven vast. De optimalisator kiest in dat geval alleen uit hoek en strip (`Optimizer.ForJoints`) en zet dat in het logboek. Met knoopplaten blijven alle vormen toegestaan.

In het geboute 2D-model hangt elk staafeinde aan de ene bout van zijn knoop (paragraaf 8). Daarom moet elke staaf ook de stuik op één bout halen: |N_Ed| ≤ F_b,Rd met één bout, dezelfde toets als de knoopbouten in Toetsen. Zonder deze eis gaf F6 ontwerpen die in Toetsen op stuik van de knoopbout afkeurden (tot 1,9 keer te zwaar belast), en de oude 2L-ontwerpen leken alleen sterk omdat de knoopbouten bij 2L niet getoetst konden worden.

Gevolgen:

- Octatube, alleen hoeken: P5 in de Monte-Carlo van 52 naar 93 kg.
- Mammoet: de staven bij de voet dragen meer dan één M5-bout in stuik kan hebben in plaat van 1 tot 2 mm. Er is dan geen geldig ontwerp met alleen knoopbouten. De optimalisator meldt welke staven het zijn en raadt knoopplaten, een grotere bout of een andere vorm aan.

**Met knoopplaten.** De optimalisator toetst bij elke kandidaat ook de knoopplaat aan beide staafeinden, net als `DesignCheck`: stuik, Whitmore-vloeien, netto doorsnede, uitscheuren en knik van de vrije plaatstrook (paragraaf 7). Een breder profiel geeft een bredere plaatstrook. Eerder koos F6 profielen waarbij de plaat in Toetsen afkeurde: Mammoet met knoopplaten kwam tot 1,9 keer te zwaar belaste platen, en de generator vond geen enkel geldig ontwerp. Nu vindt de generator 34 geldige Mammoet-ontwerpen; het eerste haalt na de stabiliteitsstap alle toetsen, met P5 85 kg. Faalt een staaf alleen op de plaat, dan zegt F6 dat: dikkere plaat, meer bouten of een andere vorm.

**Kostenraming.** Rapport > Kosten telt de massa per metaal (staal DC01, aluminium 1050A), de sneden, zettingen, gaten en uitsparingen uit de werktekeningen en de bouten uit de montagehandleiding, en vermenigvuldigt ze met prijzen die je zelf invult (standaard: staal € 3/kg, aluminium € 8/kg, snede € 0,30, zetting € 0,40, gat € 0,15, uitsparing € 0,30, boutset € 0,25, montage € 0,20 per bout). Het is een ruwe raming om ontwerpen te vergelijken, geen offerte. F6 kiest de profielen op massa, of als je dat instelt op kosten (materiaal, snede, zettingen en gaten per staaf). Let op: vlakke strips hoeven niet gezet te worden, dus op kosten kiest F6 vaak dikke strips. Bij een KUBO in 2D ging het van € 98,10 en 2,66 kg naar € 96,59 en 4,67 kg: nauwelijks goedkoper en veel zwaarder. In het simulatielab kun je de gevonden ontwerpen ook op kosten rangschikken ("Goedkoopste"): elk ontwerp is dan nog steeds op massa geoptimaliseerd, alleen de volgorde volgt de kosten.

**Dubbel schoorvak.** De generator biedt bij KUBO op de bouten vanaf de normale zoektocht ook wanden met kruisverbanden: elk wandvak krijgt beide diagonalen (een X) en een koppelbalk sluit elk kruis af. De stijlen knikken dan over één vak en de wand is stijver op afschuiving, maar het ontwerp is zwaarder (KUBO: lichtste ongeveer 2,25 kg tegen 1,73 kg met de zigzagwand). Het kan alleen waar beide wanden minstens 100 mm breed zijn. Bij losse torens (zonder bouten) zijn kruisvakken er ook, met bij twee vakken de koppelbalk op 40, 50 of 60 % van de hoogte.

**Staafgroepen.** In F6 kun je kiezen wie hetzelfde profiel krijgt: elke staaf een eigen (standaard), spiegelbeelden (gespiegeld om het midden van het vakwerk), elke rol (bovenrand, onderrand, diagonalen, stijlen, poten) of alle staven. Een groep krijgt het lichtste profiel dat elke staaf van de groep draagt, en heeft één metaal: gaat een staaf naar het andere metaal, dan gaat zijn groep mee. Minder verschillende profielen maakt de werkplaats eenvoudiger, maar het ontwerp zwaarder.

**Eén onderdeel optimaliseren.** F6 kan alleen de gekozen staven of één rol aanpakken. De andere staven houden hun profiel en dus ook hun plaatdikte. F6 meldt welke daarvan nog niet sterk genoeg zijn.

**Stabiliteitsstap.** F6 toetst daarna het hele spant, met actieve lastgevallen voor elke sterktecombinatie (de testlast is er één van). Ook Toetsen en het rekenverslag tonen dan de slechtste combinatie. Tussendoor rekent F6 alleen de combinaties door die falen of boven 85 % komen; aan het eind weer allemaal. Is er in het eigen metaal geen stijf genoeg profiel, dan mag een staaf het andere metaal krijgen, zolang de platen en de metaaleis kloppen. Voldoet het niet, dan krijgen de zwakke staven een stijver profiel (een staafgroep blijft bij elkaar). Daarna zoekt F6 per verstijfde groep het lichtste profiel waarmee de toets nog slaagt, met hoogstens 12 stabiliteitsberekeningen. Bij een KUBO in 3D scheelde dat tot 117 g. Een stijver profiel wordt alleen gekozen als het ook alle sterktetoetsen haalt (staaf, staafeinde, knoopplaat, knoopbout). Maken de wijzigingen het ontwerp slechter, doordat de krachten naar andere staven verschuiven, dan blijft het ontwerp zoals het was.

**Generator.** Maakt veel indelingen van de geometrie (patronen, aantallen vakken, torens), optimaliseert ze allemaal parallel en rangschikt ze op massa. Een ontwerp is geldig als:

- de sterkte voldoet;
- de doorbuiging voldoet;
- αcr,globaal > 1.

**Octatube: de linkerpoten.** De twee linkerpoten staan op de uiteinden van de linker voetplaat (x = 0 en 140 mm), ook als de onderrand dichter bij de rand begint. Eerder stonden de voeten maar 30 mm uit elkaar. Zo'n smalle bok van 710 mm hoog houdt het dak zijwaarts bijna niet tegen. Effect op het eerste ontwerp van de generator (alleen hoeken):

| | αcr,globaal oud | αcr,globaal nieuw | P5 oud | P5 nieuw |
|---|---|---|---|---|
| 2D | 2,1 | 18,6 | 94 kg | 84 kg |
| 3D (2 vlakken, 250 mm) | 0,12 | 3,3 | 12 kg | 95 kg |

In 2D was het oude ontwerp sterk genoeg maar gevoelig voor zijdelings uitwijken. In 3D bezweek het als geheel, ver onder de testlast.

---

## 20. Samenvatting van de grenzen van het model

- **Scharnierend vakwerk.** Buiging zit alleen in de raamwerk- en stabiliteitsanalyse. De krachtsverdeling van de projecttoets is die van het scharnierende model.
- **Normen buiten hun bereik.** De tabellen voor bouten en stuik (EN 1993-1-3 tabel 8.4) zijn bedoeld voor M6 en groter en t ≥ 0,75 mm. Spantwerk gebruikt ze ook voor M5 en meldt dat.
- **DC01 en 1050A-H14** zijn geen constructiematerialen in de Eurocode. De sterktes zijn de minimumwaarden uit de productnormen; de knikkromme is aangenomen.
- **Knoopmarge van 1 mm** en de slankheidsgrenzen 180/250 zijn projectkeuzes.
- **Verbindingsstijfheid** (tabel 6.11) is een schatting voor dunne plaat.
- **Monte Carlo:** de spreidingen zijn aangenomen. Een trekproef en gemeten maten maken de voorspelling beter.
- **Wringing in de stabiliteit van het hele spant.** Welving en knikvormen waarin het spant zelf torderend uitknikt door welving zitten niet in de staafelementen. Wringknik, buig-wringknik en kip zitten per staaf in de toets.
- **Lokale knik van de plaatdelen** van projectprofielen zit in de vaste A_eff van de bibliotheek, niet in een berekening per wanddeel.
- **Niet gemodelleerd:**
  - de knoopplaat tussen twee staven;
  - het kantelen van bouten in dunne plaat;
  - buiging van de knoopbout;
  - vermoeiing;
  - wrijving in de verbindingen;
  - temperatuur.

---

## 21. Bronnen

- NEN-EN 1990: Grondslagen van het constructief ontwerp (combinaties, ψ-factoren, bijlage C betrouwbaarheid).
- NEN-EN 1993-1-1: Staalconstructies, algemeen (5.2 en 5.3 globale analyse en imperfecties, 6.2 doorsneden, 6.3 knik, bijlage BB).
- NEN-EN 1993-1-3: Koudgevormde dunwandige profielen (6.2.3 wringknik, tabel 8.4 boutverbindingen in dunne plaat).
- NEN-EN 1993-1-5: Plaatvormige constructiedelen (effectieve breedte).
- NEN-EN 1993-1-8: Verbindingen (tabel 3.4 bouten, 3.6.1(12) vulplaten, 3.10 gaten en excentrische aansluiting, tabel 3.9, tabel 6.11 stijfheid).
- NEN-EN 1999-1-1: Aluminiumconstructies (tabel 6.2 doorsnedeklasse, 6.3 knik).
- NEN-EN 10130 (DC01), NEN-EN 485 (aluminiumplaat), NEN-EN 10131 (maattoleranties koudgewalste plaat).
- Whitmore, R.E. (1952): *Experimental investigation of stresses in gusset plates*. University of Tennessee.
- Thornton, W.A. / AISC Design Guide 29: *Vertical Bracing Connections* (knik van knoopplaten, K = 0,65).
- Ashby, M.F.: *Materials Selection in Mechanical Design* (materiaalindices).
- Bathe, K.J.: *Finite Element Procedures* (deelruimte-iteratie, geometrische stijfheid).
- George, A. en Liu, J.W.: *Computer Solution of Large Sparse Positive Definite Systems* (Cuthill-McKee, envelopmethoden).
- Hibbeler, R.C.: *Structural Analysis* (knopenmethode, snedemethode, virtuele arbeid).
