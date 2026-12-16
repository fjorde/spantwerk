Spantwerk 4.2.3 - design, analyse and optimize trusses
=====================================================

INSTALL
  Double-click Spantwerk_Setup_4.2.3.exe and click Install. No administrator rights are needed:
  Spantwerk is installed for your own account (%LOCALAPPDATA%\Programs\Spantwerk), with a shortcut in
  the Start menu and, if you want, on the desktop. .NET is built in, nothing else needs to be installed.
  Windows 10 or 11, 64-bit.
  If Windows SmartScreen warns "unknown publisher": click "More info" > "Run anyway".
  A newer setup updates an installed version; your settings and projects are kept.

UNINSTALL
  Windows Settings > Apps > Installed apps > Spantwerk > Uninstall.

LANGUAGE / TAAL
  Switch between English and Nederlands with the EN | NL button at the top right
  (or on the start screen, or Settings > Language). The setup also has an EN | NL switch.

WHAT IT DOES
  - Draw a 2D or 3D truss yourself (symmetry line, auto members, snapping), or start
    from the KUBO / Octatube / Mammoet templates with the requirements of the
    SEM1 project booklet.
  - Solve: member forces, reactions, deflection, utilisation heat map with legend.
  - Optimize (F6): lightest profile per member in steel or aluminium
    (strip, L, U, box, 2L, 2U), within the sheets of the booklet
    (steel DC01 1 or 1.5 mm, aluminium 1050A 1, 1.5 or 2 mm, 1000 x 500 mm).
  - Simulation lab: generate hundreds of 2D or 3D designs for a project, optimize
    each and rank them by own mass, with live progress; torsion slider for an
    off-centre load; choice of single legs or tower legs (KUBO).
  - Cutting plan, bill of materials, calculation report (print as PDF) and a
    STEP export for SolidWorks.

MANUFACTURING RULES (designs must be buildable)
  - Sheets as in the booklet (1 steel + 1 aluminium, 1000 x 500 mm, optional third sheet);
    all strips and splice plates must fit on them.
  - Strips at most 50 cm (booklet step 17): longer members are made of parts with a bolted
    splice plate.
  - Joints: the members are bolted directly onto each other, without gusset plates
    (gusset plates can be switched on under Settings > Loads & safety > Joints).
  - Bolt face at least 2 x 1.2 x hole diameter (10.8 mm for M4); members long enough for
    the bolts at both ends; at most 4 different profiles (adjustable).

KUBO
  - Must use steel AND aluminium: each metal at least 30 % of the member length
    (Simulation lab > Steel / alu (KUBO): 20 %, 30 %, 40 %, half/half or 2 members).
  - Every member is one strip of at most 50 cm, without splices: the legs are braced towers
    (3 or more panels) on both base plates.
  - Roof truss at least 100 mm deep, no member shorter than 100 mm.
  - The generator tries every design with and without corner braces (tower top to roof truss):
    they make it about a third stiffer sideways, but cost 100-170 g.
  - Build it in 3D (two planes + bracing); 2D is for comparing only, a single plane falls over.
  - KUBO in 3D fits on the two booklet sheets (1 steel + 1 aluminium): lightest found about 4.1 kg,
    predicted failure load about 115 kg. With a third aluminium sheet it can be lighter (about 3.6 kg).
  - The optimizer uses profiles in 1 mm steps (a 12 x 12 x 1 angle takes an M4 bolt) and picks 1 or 2 bolts
    per member end, whichever gives the lighter design; the design remembers its bolt count.

OWN PROJECTS AND REQUIREMENTS (Simulation lab)
  - Edit requirements...: change every dimension of KUBO / Octatube / Mammoet (build space,
    free space, base plates, load point, test load, rules); Reset to booklet goes back.
  - New project...: your own project with supports (base plates), obstacles to keep clear
    (rectangles and circles) and forces (kg down and sideways), with a live preview.
    Saved in %APPDATA%\Spantwerk\projects.
  - The generator builds regular trusses for it: braced towers on the supports and a truss
    over the obstacles; forces on a chord, hanging under it (V-hanger), standing on it
    (inverted V) or between the chords (K-panel); a tower post may lean out to a force.
  - Open design...: load your own .vwp design into the lab.

ROBUSTNESS
  - Analysis > Robustness check (or 'Check robustness' in the Simulation lab): the design is built
    400 times with realistic deviations; shows the 5 % lower bound of the failure load and the weak spots.
  - The Simulation lab can rank by robust score (5 % lower bound / own weight).

GOOD TO KNOW
  - Material properties are assumed minimum values: check them with a tensile test.
  - Joint mass (bolts, gusset plates) is an estimate; enter your own values under
    Settings > Loads & safety.
  - Settings are stored in %APPDATA%\Spantwerk\settings.json.
