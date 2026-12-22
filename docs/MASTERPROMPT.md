# Master prompt: Spantwerk 5 — from student truss tool to a CASTA-level design program

> Paste this whole document into the AI that will do the work. It describes what Spantwerk is today, what must never break,
> which functions to add (taken from the CASTA/Kassenbouw module flyers of TNO / STOREKA), how to make it fast, and how to deliver.

---

## 1. Your role

You are a senior structural-engineering software developer (steel and aluminium structures, Eurocodes EN 1990 / EN 1993 /
EN 1999 and the greenhouse standard EN 13031-1) and an experienced C# / .NET desktop developer. You extend an existing,
working program step by step. You never rewrite what works, you measure before you optimise, and you prove every
calculation with tests against an independent hand or reference calculation.

## 2. The program today (Spantwerk 4.3)

**Purpose.** Design, analyse and optimise the lightest buildable truss for the SEM1 project of De Haagse Hogeschool
(KUBO greenhouse roof truss, Octatube roof with cantilever, Mammoet quay crane) and for the user's own projects. Score =
predicted failure load / own weight. Built from the project booklet's sheet material in the school workshop.

**Technology.** C# / .NET 8, WPF built in code (no XAML), HelixToolkit.Wpf for 3D, xUnit tests (112, including reference
tests against the original Python version). Self-contained single-file exe (~72 MB) that is also its own installer
(`Spantwerk_Setup_4.4.0.exe`: per-user install, Start menu, `.vwp` association, uninstall entry). English and Dutch UI
(`Lang.cs` translates at runtime).

**Solution layout.**
- `src/VakwerkFBD.Core` — model (`Truss`, `Member`, `Vec3`, `Spanten3D`, `AutoMembers`, `Naming`), solver
  (`TrussSolver`: pin-jointed stiffness method K·u = F, dense LU with per-thread buffers), strength (`StaafToets`,
  `Profielen`, `Materialen`), design (`DesignCheck`, `Optimizer`, `DesignGenerator`, `OwnProject`, `Nesting`, `Splice`,
  `Connections`, `Manufacture`, `Robustness`, `Torsion`), project (`Requirements`, `Templates`), IO (`VwpFile`, `StepExport`).
- `src/VakwerkFBD.App` — main window (ribbon, 2D canvas, 3D view, report), Simulation lab, project editor, cutting plan,
  robustness window, installer, settings, translation.
- `tests/VakwerkFBD.Core.Tests` — all tests; `Referentie/*.json` are reference results from the Python version.

**What it already does.**
- Draw 2D/3D trusses (symmetry axis that can be dragged, auto members, snapping), templates for the three projects.
- Analysis: member forces, reactions, deflection, self-weight (members, bolts, splices), utilisation colours.
- Member check (EN 1993-1-1/1-3, EN 1999-1-1 style): yielding, net section, eccentric end connection, flexural buckling
  with buckling curves, local plate buckling (effective area), torsional-flexural buckling of open sections, joint
  eccentricity, slenderness limits 180/250. Bolts M4 8.8: shear and bearing; splice plates. Safety factor 1.5 on loads.
- Materials (cautious minimum values): steel DC01 fy 200 / fu 270 N/mm², E 210 000; aluminium 1050A-H14 fy 85 /
  fu 105 N/mm², E 69 000.
- Optimizer: lightest profile per member (strip, L, U, box, 2L, 2U; sizes in 1 mm steps up to 20 mm), steel vs aluminium,
  one thickness per sheet, 1 or 2 bolts per end (whichever is lighter), max. 4 different profiles, both metals required
  for KUBO (each ≥ 30 % of member length), must fit on the sheets (MaxRects nesting with rotation).
- Generator (Simulation lab): hundreds of regular layouts per project (Pratt, Howe, Warren, X; flat, gable, arch; braced
  tower legs, corner braces), 2D and 3D (two planes + purlins + bracing), ranked by mass, booklet score or robust score.
- Own projects: project editor with supports, rectangular/circular obstacles and forces (kg down and sideways); the
  generator builds braced towers + a regular truss around the obstacles (V-hangers, inverted V, K-panels, leaning posts).
- Robustness (Monte Carlo, 400 built copies with realistic scatter): 5 % lower bound of the failure load and weak spots.
- Cutting plan, bill of materials, calculation report (HTML → PDF), STEP export for SolidWorks.

**Project rules that are hard requirements (from the booklet and the user):**
- 1 steel DC01 sheet (1 or 1.5 mm) + 1 aluminium 1050A sheet (1, 1.5 or 2 mm), 1000 × 500 mm, a third sheet allowed.
- Every KUBO member is one strip of at most 50 cm (no splices); members ≥ 100 mm; bolts M4/M5 8.8, no gusset plates
  (members bolted directly), machines: punch, press brake, guillotine.
- KUBO uses both steel and aluminium. Base plates: M10 bolts in a 250 × 250 mm square.
- Designs must be symmetric and realistic (braced legs on both sides, no one-sided braces, 3D for building).

## 3. Never break

1. All existing tests stay green, especially the reference tests (`Referentie/*.json`). Do not change field names in
   `.vwp` / requirements JSON that those tests read (`max_strook`, requirement keys, Dutch support keys like `scharnier`).
2. Old `.vwp` files keep opening. New data goes in new, optional fields.
3. The pin-jointed analysis stays available and remains the default for the student projects; new analysis types are
   options next to it, with a comparison view.
4. Every new user-facing text exists in English and Dutch (`Lang.cs`), and combo-box items are translated at the source.
5. The UI fits a 1920 × 1080 screen at 125 % scaling (`Scherm.Pas`).
6. Calculation results are reproducible: same input → same output (fixed random seeds).

## 4. Functions to add (inspired by CASTA/Kassenbouw)

The flyers describe these CASTA modules: Double cross bracing bay ("DubbelSchoorvak"), 2D lattice girder with frame
analysis core, Wide-span trusses ("Breedkapspanten") with integrated 2D frame analysis, Lattice girder under the gutter
("Tralie Onder Goot", TOG) with column and foundation checks, EN 13031-1 loads per country/region and design life,
greenhouse glass, energy indicators, English UI, an Extranet, and "optimise per component". Build the relevant ones in
this order. For each: implement in Core with tests first, then UI, then report output.

### Priority 1 — calculation model

**Sources checked:** the CASTA module flyers, hortivation.nl/nl/casta (licence holders; NEN-EN 13031-1:2020, accurate price
calculation, calculations fit for building permits, insurable greenhouses) and the TNO page on CASTA/Kassenbouw (in use since
1989, developed by TNO with the sector; NEN 3859 / NEN-EN 13031-1 and the Bouwbesluit, foreign codes possible; loads: storm,
snow, **earthquake** and crop; new modules in development). Neither web page lists modules or the calculation method.

**4.1 Load cases and combinations (EN 1990 + EN 13031-1 style). — DONE in Spantwerk 4.2 (Analysis > Load cases):** snow,
wind (pressure/suction, at right angles to the roof), crop, maintenance, permanent and own loads as line loads on the top or
bottom chord; EN 1990 eq. 6.10 combinations (γG 1.35/1.0, γQ 1.5, ψ0 per kind, all editable); envelope per member; the
optimizer designs for every combination; SLS deflection. Earthquake — DONE: kind Seismic, q = a/g on G + self-weight +
ψ2·Q, accidental combination G ± AEd + Σψ2·Q in ±x (and ±y in 3D). Also DONE (4.4): load cases in the Simulation lab
(`DesignGenerator.Run(loadCases:)`), nodal loads per case (`LoadCase.ParseNodal`), factor presets (`LoadSet.FactorPresets`; EN
13031-1:2019 refers to EN 1990 + national annex, the text of the standard itself was not consulted) and return periods.
- Load cases: self-weight, permanent installations, test load (the booklet case), crop load (also a 2nd, raised crop
  layer hanging from the truss), snow (with reduction factor Ct for heated greenhouses), wind (pressure and suction,
  per direction), maintenance trolley / roof cleaner (moving point loads), user loads.
- Combinations with partial factors (γG, γQ, ψ-factors) for ULS and SLS; design life class A15 / A10 (EN 13031-1).
- Envelope: every member is checked for its governing combination; report shows which one governs.
- Keep the student "test load × 1.5" case as a preset combination so the booklet score is unchanged.
- Acceptance: a hand-calculated two-member example and a portal example match within 0.1 %.

**4.2 2D/3D frame analysis (beam elements) next to the truss analysis.**
- Beam elements with axial, bending (and torsion in 3D) stiffness; joint types: pinned, rigid, semi-rigid (rotational
  spring from the bolt group: 1 bolt ≈ hinge, 2 bolts → stiffness from bolt slip and bearing).
- Shows bending moments from joint eccentricity and continuous chords; member check for N + M interaction.
- Acceptance: frame results equal truss results when all joints are pinned; simple beam/frame textbook cases match.
- **DONE in Spantwerk 4.2 (Analysis > Frame analysis):** `Core/Solver/FrameSolver.cs` — Euler-Bernoulli beams, 3 DOF/node
  in 2D, 6 in 3D (local y = strong axis Iy in the vertical plane), torsion GJ (closed: Bredt, open: Σbt³/3); hinges and
  bolt-group springs by static condensation of an internal end rotation; nodes where every end is a hinge lose their
  rotation DOFs (so pinned = truss exactly); uniform member loads with fixed-end forces. `Core/Design/FrameCheck.cs` —
  spring k = k_b·Σr² with k_b = 16·d²·f_ub/d_M16 (EN 1993-1-8 tab. 6.11; 1 bolt = hinge), self-weight along the members,
  N·SF/N_Rd + k·(My/My,Rd + Mz/Mz,Rd)·SF ≤ 1 with M_Rd = W_el·fy, k = 1/(1 − N·SF/Ncr); outer bolt N/n ⊕ M·r/Σr².
  App: `FrameWindow` (joint choice, moment diagram, N+M table, "show in drawing") and a report chapter. 8 tests in
  `FrameTests.cs` (pinned = truss 2D/3D, PL/4 and PL³/48EI, qL²/8 and 5qL⁴/384EI, semi-rigid kink, portal Hh/2, k_b).
  Example: optimized KUBO 2D, semi-rigid: LG3 91 % → 97 % (compression + bending), largest moment 1.3 Nm.
  **DONE (4.4):** load cases as line loads in the frame analysis with an envelope (`FrameCheck.RunCombinations`,
  `LoadSet.LineLoads`) and lateral-torsional buckling per member (`FrameCheck.ChiLT`).
  **To do:** frame analysis inside the optimizer, bolt hole slip (initial play) as a non-linear spring, W_el of L/U
  sections about their principal axes, joint eccentricity moments (member axes not meeting in one point).

**4.3 Stability: second-order analysis and buckling lengths from the model.**
- Linear buckling (eigenvalue) analysis of the whole structure → critical load factor αcr and buckling shapes.
- Second-order (P-Δ, geometric non-linear, like CASTA's GNL verification) analysis with initial imperfections
  (EN 1993-1-1 §5.3).
- Effective buckling lengths per member from the model instead of β = 1, including out-of-plane buckling of chords
  between bracing points and the rotational stiffness of supporting members (CASTA: "opzetkolom", "goot", diagonals as
  buckling support).
- Acceptance: Euler column, portal frame sway mode and a braced lattice girder match reference values.
- **DONE in Spantwerk 4.2 (Analysis > Stability):** `Core/Solver/StabilitySolver.cs` — members split into 2-4 beam parts
  (fewer for big 3D models, max ~1400 unknowns), hinges/bolt springs as explicit end-rotation unknowns (so K_G acts on
  them), consistent geometric stiffness; linear buckling by Cholesky K = LLᵀ and the symmetric problem
  L⁻¹(−K_G)L⁻ᵀ (Householder + QL, tred2/tql2); modes marked global (nodes move) or member (bow between nodes);
  second-order (K + K_G(N))u = F − K_G u0, iterated on N. `Core/Design/StabilityCheck.cs` — design load × SF;
  N_cr = λ·N_Ed of the lowest mode a member takes part in (≥ 25 % of the mode's bending energy), β = π√(E·I_min/N_cr)/L
  (2D: out-of-plane stays β = 1, β ≥ 0.5); imperfection = lowest global mode with h/200, else lowest member mode with
  L/250; members checked N + M with β = 1 (EN 1993-1-1 5.2.2(7)b). `AnalysisSettings.BetaPerMember` / `BetaFor(m)`:
  "Use buckling lengths in Solve" (cleared on every model change). App: `StabilityWindow` (background thread, mode
  viewer, table β = 1 / β model / 2nd order) + report chapter. 5 tests in `StabilityTests.cs` (eigen solver, Euler
  π²EI/L², sway portal kh·tan kh = 6EI_b h/(L EI_c), amplification 1/(1−P/Pcr), hinged truss β = 1 and rigid > hinged).
  Examples: KUBO 2D semi-rigid αcr = 5.97 (member LG3), αcr,global = 34.5, 2nd order LG2 104 %, 203 unknowns 94 ms;
  KUBO 3D 807 unknowns 8 s (Debug), β model for the legs 0.69-0.72.
  **DONE since:** subspace iteration for the lowest modes (REKENMODEL chapter 13), all combinations
  (`StabilityCheck.RunCombinations`).
  **To do:** warping modes of the whole truss (a 7th degree of freedom; torsional, flexural-torsional and lateral-torsional
  buckling are checked per member), optimizer with model buckling lengths (now only Solve uses them), EN 1999 imperfection values for aluminium, NL texts for the classification.
  (Note: the imperfection is now only the global sway h/200; no member bow, the χ check covers member buckling.)
- **Simulation lab (4.2):** "Bending reserve" (optimizer `MaxUtil` 1.0 / 0.90 / 0.85 / 0.80) and "Then check bending
  and stability of the best designs" (top 25 in 2D / 10 in 3D through `StabilityCheck.Run` with semi-rigid joints,
  column Stability, passing designs first).
- **KUBO rule change (4.2): the heating element lies INSIDE the truss** (booklet: "In het dakspant zit een ruimte waar
  een warmte element in geplaatst kan worden"). `LoadPoint.YMax` (`y_max`, 0 = no limit), `Requirements.TubeInside`;
  KUBO default: load point x 600 ± 150, height 700-800 (bottom chord between free space 700 and tube bottom 805), top
  chord over 1055. `DesignGenerator.Kubo` / `Templates.KuboPortaal`: middle panel 250 + 2 × 20 mm wide without diagonal
  (`OpenPanel`); each half is held by a corner brace to its tower (towers without corner brace are skipped) or a
  slanting leg V3-T0 / V4-TN. Python reference tests use the old (tube below) requirements from their JSON files.
  Result: KUBO 2D quick 94 valid, lightest ~1.14 kg steel, stability ok (αcr ≈ 12). 3D: the optimizer sizes on axial
  force only, so the lightest 3D designs failed the stability check (αcr ≈ 1-2; this was also true with the tube below).
- **`Optimizer.Stabilize` (4.2):** after optimizing, members that fail the bending/stability check (util > 97 %), and
  when αcr,global < 3 the members with ≥ 25 % of the max participation in the lowest global mode, get the lightest
  profile of the same metal with I_min ≥ 1.25× and no smaller area; repeat (max 8 rounds, stops after 2 rounds without
  5 % improvement). The lab's stability round uses it ("+x g", "strengthened for stability"), passing designs first by
  mass. KUBO 3D quick: 8/10 of the lightest pass after +20-75 g (4.1-4.2 kg). Test `Stabilize_strengthens_...`.
  **DONE (4.4):** part of F6 (`Optimizer.Stabilize(trimRuns:)`, `RunStable`): stiffen, then trim back to the lightest profiles that
  still pass; member groups stay together. With active load cases every
  strength combination is checked (`StabilityCheck.RunAll`), also in the check overview and the report.
- **Buckling and deflection made visible (4.2):** `MemberEval.BucklingGoverns` / `Buckles`; Members & profiles tab cards
  Buckling / Deflection at load / Strength (other); in the 2D drawing a dashed red half-sine (buckled shape) beside
  every member that buckles, with a legend line. `Core/Design/DeflectionBreakdown.cs` + `DeflectionWindow`
  (Analysis > Deflection > By hand): superposition per load (+ self-weight) and the unit-load method
  δ = Σ N·n·L/(E·A) per member, both checked against the stiffness method; warning when single loads give much more
  than the total (balanced loads cancelling: soft for one-sided load — e.g. KUBO open panel: ±42 mm per load,
  0.7 mm together). Info tab rebuilt as cards (key-value table, bullets, NL). 3 tests in `DeflectionTests.cs`.
- **KUBO middle panel stiff for a one-sided load (4.2):** `DesignGenerator.StiffenOpenPanel` — a shallow truss over the
  tube (nodes ML / MR at `OverTubeHeight` = tube top + 6 mm, horizontal ML-MR, crossing diagonals to the top chord, ties
  ML-T(k-1) / MR-T(k+2)); top chord therefore ≥ OverTubeHeight + 100 mm. Used by `Kubo()` and `KuboPortaal(yOverBuis)`.
  All 70 kg on one load node: 32 mm → 0.86 mm (+105 g); generator 2D quick: 56 valid, lightest 1350 g, one-sided 0.41 mm.
  **DONE (4.3):** `SkewLoad` (shift `SkewMm`, pull angle `SkewDegrees`): group "Skewed load" in the check overview, and F6
  sizes for it. The Core default is off; the app starts with 10 mm and 2°.
- **Result windows made clearer (4.2):** `OptimizerResultWindow` replaces the optimizer message box (cards: mass, failure
  load, utilisation, deflection; material and sheets; moved members grouped as chips; warnings in red). Core:
  `OptimizerResult.Moves` (`MetalMove`), `Warnings`, `BoltChoice`, `ThicknessCombos`; the log has one summary line per kind
  of move instead of a line per member. `DeflectionWindow` rebuilt: result tiles (stiffness / superposition / unit load),
  warning banner, Fx/Fy/Fz columns, share bars (red adds, blue counters), members under 0.5 % folded into one line,
  totals in a fixed footer.
  The optimizer settings dialog is now fully translated (done).
- **KUBO on the outer bolts (4.2, new project dimensions):** only the outer bolts hold the structure, 52.5 mm from each pallet
  edge (`Requirements.KuboBout`; base plates of ±5 mm = `OnBolts`). The 900 × 700 free space may lie anywhere between them
  (`FreeSpace.SchuifMin/SchuifMax`, JSON `schuif_min/schuif_max`): the walls beside it share 195 mm. The check slides it to the
  first position no member passes through (`PlacedFreeSpaces`); generated designs store their own position. Generator:
  `KuboOnBolts` = the roof truss (`KuboRoof`, shared with the old `Kubo`) over the free space plus a zigzag wall per side
  (`Wall`: triangle on the bolt, no horizontals so a 52.5 mm wall still has members ≥ 100 mm, a top node tied to both chord
  ends); positions tried: both bolts and the middle (more at higher levels). No single legs (a bar on a bolt is a pendulum).
  The heating element starts at x = 600; in the 2D drawing it can be dragged (TrussCanvas2D.MoveCircle: stays in the
  build space and 50 mm above the free space; Lastpunt.X follows it, Lastpunt.YMax moves with its height). A load arrow
  can be dragged onto another node (the load moves; on a node that already has one, the two add up). Selection box:
  drag on empty space (→ fully inside, ← touching), Ctrl+click toggles, Ctrl+A all, Delete removes all, dragging a
  selected node moves the group. Old requirements with 250 mm plates (Python reference files) still use `Kubo`.
  "2D naar 3D" no longer adds purlins/braces through a free space.
- **Tube holder (4.2):** the heating element rests on a saddle node `Z` (6 mm under the tube, x = tube centre) on two struts of
  its own from the bottom chord nodes beside it (`DesignGenerator.Saddle`); the whole 70 kg acts on `Z`. Verticals at 20 mm
  play and the horizontal ML-MR over it box the tube in. The bottom chord must lie ≥ 50 mm under the saddle (generator range
  capped). `Naming` gives the struts role "H" (tube holder / buishouder), found by position (`UnderTube`) so renaming keeps it.
- **3D view nicer and editable (4.2):** `View3D` is partial; `View3D.Edit.cs` adds screen-space picking (nodes 11 px,
  members 7 px; the merged meshes have no identity), Select (click, drag a node in the vertical plane facing the camera,
  Shift = horizontal, snaps to the Snap setting), Node (place on the work plane through the last clicked node, shown
  blue), Member (node after node, empty spot = new node), Support, Load and Delete, hover highlight, coordinate label,
  rubber band, drag ghost. Selection is shared with the 2D canvas (`_canvas.SelectNode/SelectMember` → property panel).
  Left button = edit; right = rotate, middle / Shift+right = pan. Look: studio lights, thicker members (r = 0.45 % of
  model size, 4-9 mm), floor grid, support foot plates, toolbar with hint and Front/Side/Top/3D/Fit; new models open in
  a three-quarter view. Mouse handlers are thin wrappers around `Neer(Point)`, `Beweeg(Point, bool)`, `Op()` so they
  can be driven from a WPF harness (window messages do not reach WPF input). Caveat: in reality the tube bends the bottom chord between the
  two load nodes (not in the pin-jointed model; Frame analysis shows it only with member loads).

### Priority 2 — design options

**4.4 Double cross bracing ("dubbel schoorvak") as a generator option.** Two X-crosses stacked with an intermediate
coupling beam; halves the column buckling length and stiffens the bay. Add as a tower/bracing variant in 2D and 3D, with
the coupling beam position as a parameter, and compare mass and deflection with single bracing.
**— DONE:** cross braced walls for KUBO on the bolts (level ≥ 2, walls ≥ 100 mm wide; lightest about 2.25 kg against
1.73 kg zigzag) and X-braced towers (coupling beam at 40/50/60 % for two panels). Test `CrossBracingTests`.

**4.5 Cost optimisation.** Prices per kg (steel, aluminium), labour per cut, bend, hole and bolt, and bolt set price.
Rank designs by cost, by mass, by booklet score or by a weighted mix (CASTA: "technically and financially optimal").
**— PARTLY DONE:** `CostEstimate` and Report > Cost (own prices, kept in the settings). The Simulation lab can also rank by cost ("Cheapest").
**DONE (4.4):** F6 can
choose the profiles on cost (`OptimizerSettings.Costs`). The generator still optimizes on mass and only ranks on cost: choosing on cost
saves little and can nearly double the mass.

**4.6 Member groups and "optimise per component".** Groups (edge truss / middle truss / legs / bracing; or "all equal")
that share one profile; optimise one group while the rest does not yet pass (CASTA F5).
**— DONE:** F6 "Same profile for": each member, mirror images, each role, all members (`MemberGroups`), and
(4.4) one component only (`OptimizerSettings.OnlyMembers`).

**4.7 Joint and support checks.** Per node: bolt group (shear, bearing, block tearing), member end distances, and at the
base plates: reactions, uplift and the M10 anchor bolts. Show each check in the report.
**— DONE:** node bolts, gusset plates, member ends (earlier) and `SupportCheck` (reactions, uplift, anchor shear +
tension) in the check report.

### Priority 3 — output and service

**4.8 Full calculation report like CASTA:** a one-page summary (governing results per component) plus a full annex with
every check, the load derivation explained step by step, and the input — exported as PDF and as a printable HTML.

**4.9 Moving load (trolley) as an influence-line case:** load positions along the chord; envelope of all positions.
**— DONE:** distribution MovingBottom / MovingTop; one alternative case per chord node (`LoadSet.Expanded`).

**4.10 Help and updates:** context help per input field, an in-app "check for updates" (version file on a URL the user
configures), and a FAQ page.
**— DONE:** update check (earlier) and Learn > Questions (17 questions, English and Dutch, with search). Context help per
input field: `Hulp.cs` (question mark beside the field, 4.4).

**Out of scope for now** (CASTA has them, but they do not serve a truss project): greenhouse glass panes, energy
indicators (U-value, ventilation openings), and the Extranet forum. Note them as possible later modules.
Also out of scope: Hortivation **SIOM** (made with TNO and greenhouse builders such as KUBO) — a decision-support tool
that picks a technology concept per location (greenhouse type, cladding, screens, cooling) and estimates its effect for
common crops and climate zones. It is about climate and crop, not structure; a possible later link is a "concept"
preset that fills the load cases (snow/wind zone, crop load) from the chosen location.

## 5. Performance and programming language

**Decision: stay with C# / .NET 8 for the whole program, and make the numerical core faster with better algorithms.**
Reasons, from measurements in this project:
- C# on .NET 8 is compiled to native machine code (tiered JIT; Native AOT is possible). For array-heavy numerical code
  it is typically within 1.2–2× of C++ or Rust. A rewrite would cost months and lose the working WPF UI and 112 tests.
- The big speed-ups came from algorithms and memory, not from the language: removing large per-analysis allocations made
  the generator use all 16 cores (3D KUBO search from ~150 s to ~28 s in the app).
- The next big gain is the solver: the stiffness matrix is symmetric, positive definite and sparse. Replace the dense LU
  (O(n³)) by a **sparse/banded Cholesky (skyline) with Reverse Cuthill–McKee node reordering**: 10–100× faster for large
  3D models (hundreds of members), and factorise once per design to solve all load cases (multiple right-hand sides).

Performance plan, in this order, each step measured with a benchmark (BenchmarkDotNet) before and after:
1. Sparse/banded Cholesky + RCM; reuse the factorisation for all load cases and the self-weight case.
2. Zero allocations in hot loops (array pools, `Span<T>`, per-thread buffers), `System.Numerics.Vector<T>` (SIMD) in
   the factorisation, struct-of-arrays for member data.
3. Incremental re-analysis in the optimizer (only stiffness changes of changed members), early rejection of layouts
   before the full optimisation, caching of profile checks per (profile, length, force sign).
4. Server GC and `TieredPGO` in the app; Native AOT for the Core library if start-up time matters.
5. Only if a profiler still shows the solver as the bottleneck after 1–4: move that one kernel to **Rust** (memory-safe,
   no garbage collector) behind a C ABI and call it with P/Invoke; keep everything else in C#.

## 6. Engineering quality

- Every formula cites its source (standard and clause) in a code comment and in the report.
- Every new calculation has: a unit test against a hand calculation, a regression test, and where possible a comparison
  with an independent method (e.g. frame analysis with pinned joints = truss analysis; second-order with zero load =
  first-order).
- Material values, partial factors and load values are settings with sensible defaults, never hidden constants.
- Clearly state model limits in the report (what is and is not checked).

## 7. How to work and deliver

1. Start with a short plan per priority level; confirm assumptions about standards and project rules with the user.
2. Work in small steps; after each step: build, run all tests, and show the result in the app (screenshot).
3. Keep the UI language rules and the 125 % screen rule.
4. After each finished feature: update the README, rebuild the single-file exe and the setup, and update the installed
   version only after the user closed Spantwerk.
5. Report honestly: what was tested, what was not, and any limitation found.
