using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Sterkte;

namespace VakwerkFBD.App;

/// <summary>Design: loads and safety, the optimizer, manual profiles, the members table, cutting plan, deflection view,
/// start screen, guide and simulation lab.</summary>
public partial class MainWindow
{
    static Brush BenutKleur(double u) => u > 1.0 ? Stijl.Fout : u > 0.85 ? Stijl.Let : Stijl.Goed;

    /// <summary>Bolt property class from the ultimate strength f_ub (800 = 8.8, 1000 = 10.9).</summary>
    static string BoutKlasse(double fub) => fub >= 1000 ? "10.9" : fub >= 800 ? "8.8" : $"f_ub {fub:0}";

    // ------------------------------------------------------------------ loads & safety
    void DlgInstellingen()
    {
        var c = _as.Connections;
        var r = InvoerVenster.Vraag(this, "Loads & safety", new[]
        {
            new Veld("sf", "Safety factor (forces × SF must be below the capacity)", InvoerVenster.Tekst(_as.SafetyFactor)),
            new Veld("dyn", "Dynamic load factor (1.0 = static)", InvoerVenster.Tekst(_as.DynamicFactor)),
            new Veld("eg", "Include self-weight (members and joints)", _as.IncludeSelfWeight ? "yes" : "no", Veld.JaNee),
            new Veld("beta", "Buckling length factor β (1.0 = pinned ends)", InvoerVenster.Tekst(_as.Beta)),
            new Veld("dz", "Deflection limit at the load [mm]", InvoerVenster.Tekst(_as.MaxDeflectionMm)),
            new Veld("ej", "Joint allowance e_j: force off the member axis [mm] (0 = off)", InvoerVenster.Tekst(_as.JointEccentricityMm)),
            new Veld("sm", "Load hangs beside its place [mm] (0 = off)", InvoerVenster.Tekst(_as.SkewMm)),
            new Veld("sg", "Load pulls off the vertical [°] (0 = off)", InvoerVenster.Tekst(_as.SkewDegrees)),
            new Veld("cc", "Check bolts (shear and bearing)", _as.CheckConnections ? "yes" : "no", Veld.JaNee),
            new Veld("bd", "Bolt size", $"M{c.BoltDiameter}", new[] { "M3", "M4", "M5", "M6", "M8" }),
            new Veld("bk", "Bolt class", BoutKlasse(c.BoltFub), new[] { "8.8", "10.9" }),
            new Veld("bn", "Bolts per member end", c.For(_t).BoltsPerEnd.ToString(CultureInfo.InvariantCulture)),
            new Veld("e1", "End distance e1 [mm]", InvoerVenster.Tekst(c.EndDistance)),
            new Veld("gp", "Joints", Lang.T(c.GussetPlates ? "With gusset plates" : "Bolted directly (no gusset plates)"), new[] { Lang.T("Bolted directly (no gusset plates)"), Lang.T("With gusset plates") }),
            new Veld("gm", "Count bolts and gusset plates in the mass", c.IncludeMass ? "yes" : "no", Veld.JaNee),
            new Veld("ga", "Gusset area per member end [mm²]", InvoerVenster.Tekst(c.GussetAreaPerEnd)),
            new Veld("ad", "Anchor bolt on the base plate", $"M{c.AnchorDiameter}", new[] { "M6", "M8", "M10", "M12" }),
            new Veld("ak", "Anchor bolt class", BoutKlasse(c.AnchorFub), new[] { "8.8", "10.9" }),
            new Veld("an", "Anchor bolts per support", c.AnchorsPerSupport.ToString(CultureInfo.InvariantCulture)),
        }, "These settings are used by Solve, the optimizer and the simulation lab. The predicted failure load is calculated without safety factor; " +
           "the working load = failure load / safety factor.");
        if (r is null) return;
        try
        {
            _as.SafetyFactor = Math.Max(1.0, InvoerVenster.Getal(r["sf"]));
            _as.DynamicFactor = Math.Max(1.0, InvoerVenster.Getal(r["dyn"]));
            _as.IncludeSelfWeight = r["eg"] == "yes";
            _as.Beta = Math.Max(0.3, InvoerVenster.Getal(r["beta"]));
            _as.MaxDeflectionMm = InvoerVenster.Getal(r["dz"]);
            _as.JointEccentricityMm = Math.Max(0, InvoerVenster.Getal(r["ej"]));
            _as.SkewMm = Math.Clamp(InvoerVenster.Getal(r["sm"]), 0, 500);
            _as.SkewDegrees = Math.Clamp(InvoerVenster.Getal(r["sg"]), 0, 45);
            _as.CheckConnections = r["cc"] == "yes";
            c.BoltDiameter = int.Parse(r["bd"][1..], CultureInfo.InvariantCulture);
            c.BoltFub = r["bk"] == "8.8" ? 800 : 1000;
            int bn = Math.Max(1, (int)InvoerVenster.Getal(r["bn"]));
            if (bn != c.For(_t).BoltsPerEnd) _t.SetBoltsPerEnd(null);      // your choice applies to this design too
            c.BoltsPerEnd = bn;
            c.EndDistance = InvoerVenster.Getal(r["e1"]);
            c.IncludeMass = r["gm"] == "yes";
            c.GussetPlates = r["gp"] == Lang.T("With gusset plates");
            c.GussetAreaPerEnd = InvoerVenster.Getal(r["ga"]);
            c.AnchorDiameter = int.Parse(r["ad"][1..], CultureInfo.InvariantCulture);
            c.AnchorFub = r["ak"] == "8.8" ? 800 : 1000;
            c.AnchorsPerSupport = Math.Max(1, (int)InvoerVenster.Getal(r["an"]));
        }
        catch (FormatException)
        {
            Dlg.Show(this, "Enter valid numbers.", "Loads & safety", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_r is not null) Oplossen(stil: true); else Vernieuw();
        _status.Text = $"Safety factor {_as.SafetyFactor:0.##}, dynamic × {_as.DynamicFactor:0.##}, self-weight {(_as.IncludeSelfWeight ? "on" : "off")}";
    }

    void DlgPlaten()
    {
        if (PlaatOpties.Dialoog(this, _os)) _status.Text = PlaatOpties.Samenvatting(_os);
    }

    // ------------------------------------------------------------------ optimizer
    static readonly string[] Vormen = { "strip", "hoek", "U", "koker", "2L", "2U" };
    /// <summary>Choices for the member groups, in the order of <see cref="MemberGroups"/>.</summary>
    static readonly string[] GroepNamen = { "each member its own", "mirror images", "each role (chords, diagonals, verticals, legs)", "all members" };

    async void DlgOptimaliseer()
    {
        if (_t.Members.Count == 0) { _status.Text = "Draw a truss first"; return; }
        if (_t.Loads.Count == 0) { Dlg.Show(this, "Put a load on the truss first (Load, or Analysis > Test load).", "Optimize", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var velden = new List<Veld>
        {
            new("st", "Steel (DC01 sheet)", _os.UseSteel ? "yes" : "no", Veld.JaNee),
            new("al", "Aluminium (1050A sheet)", _os.UseAluminium ? "yes" : "no", Veld.JaNee),
        };
        foreach (var v in Vormen) velden.Add(new Veld("v_" + v, Tr.ShapeLong(v), _os.Shapes.Contains(v) ? "yes" : "no", Veld.JaNee));
        velden.Add(new Veld("ts", "Steel DC01 sheet thickness", PlaatOpties.StaalTekst(_os), PlaatOpties.StaalKeuzes));
        velden.Add(new Veld("ta", "Aluminium 1050A sheet thickness", PlaatOpties.AluTekst(_os), PlaatOpties.AluKeuzes));
        velden.Add(new Veld("min", "Smallest profile size [mm]", InvoerVenster.Tekst(_os.MinSize)));
        velden.Add(new Veld("max", "Largest profile size [mm]", InvoerVenster.Tekst(_os.MaxSize)));
        velden.Add(new Veld("stap", "Size step [mm]", InvoerVenster.Tekst(_os.Step)));
        velden.Add(new Veld("umax", "Maximum utilisation (1.0 = 100 %)", InvoerVenster.Tekst(_os.MaxUtil)));
        velden.Add(new Veld("types", "Max. different profiles (0 = no limit)", _os.MaxProfileTypes.ToString(CultureInfo.InvariantCulture)));
        velden.Add(new Veld("pl", "Must fit on the sheets (all cut pieces)", _os.RespectSheets ? "yes" : "no", Veld.JaNee));
        // one component at a time: the other members keep their profile
        var rollen = Naming.Roles(_t);
        var gekozenStaven = _canvas.AllSelectedMembers().Where(m => _t.Members.Contains(m)).ToList();
        var bereik = new List<(string Naam, List<Member>? Staven)> { (Lang.T("all members"), null) };
        if (gekozenStaven.Count > 0) bereik.Add((string.Format(CultureInfo.CurrentCulture, Lang.T("only the {0} selected member(s)"), gekozenStaven.Count), gekozenStaven));
        foreach (var g in _t.Members.GroupBy(m => rollen.TryGetValue(m, out var rol) ? rol : "").Where(g => Naming.RoleNames.ContainsKey(g.Key)).OrderBy(g => g.Key))
            bereik.Add((Lang.T("only:") + $" {Lang.T(Naming.RoleNames[g.Key])} ({g.Count()})", g.ToList()));
        velden.Insert(0, new Veld("deel", "Optimize which members", bereik[0].Naam, bereik.Select(b => b.Naam).ToArray()));
        var opWat = new[] { Lang.T("lowest mass"), Lang.T("lowest cost") };
        velden.Add(new Veld("doel", "Choose the profiles on", opWat[_os.Costs is null ? 0 : 1], opWat));
        velden.Add(new Veld("stab", "Make the whole truss stable automatically", _stabielAuto ? "yes" : "no", Veld.JaNee));
        velden.Add(new Veld("grp", "Same profile for", Lang.T(GroepNamen[(int)_os.Groups]), GroepNamen.Select(Lang.T).ToArray()));
        var r = InvoerVenster.Vraag(this, "Optimize: lightest profile per member", velden,
            string.Format(CultureInfo.CurrentCulture, Lang.T("Every member gets the lightest profile that carries its force × safety factor {0:0.##} (yielding, net section, buckling, torsional buckling, local buckling, joint eccentricity, bolts). Steel and aluminium are compared per member, the analysis is repeated with the new stiffness and self-weight until nothing changes, and members move to the other metal if a sheet is full."), _as.SafetyFactor) +
            " " + Lang.T(_as.Connections.GussetPlates ? "With gusset plates the plate at each member end is checked too." : "Bolted directly (no gusset plates): only angles and strips, each strong enough on its one node bolt.") +
            "\n\n" + PlaatOpties.Samenvatting(_os));
        if (r is null) return;
        try
        {
            _os.UseSteel = r["st"] == "yes";
            _os.UseAluminium = r["al"] == "yes";
            _os.Shapes = new HashSet<string>(Vormen.Where(v => r["v_" + v] == "yes"));
            PlaatOpties.ZetStaal(_os, r["ts"]);
            PlaatOpties.ZetAlu(_os, r["ta"]);
            _os.MinSize = InvoerVenster.Getal(r["min"]);
            _os.MaxSize = InvoerVenster.Getal(r["max"]);
            _os.Step = Math.Max(1, InvoerVenster.Getal(r["stap"]));
            _os.MaxUtil = InvoerVenster.Getal(r["umax"]);
            _os.MaxProfileTypes = Math.Max(0, (int)InvoerVenster.Getal(r["types"]));
            _os.RespectSheets = r["pl"] == "yes";
            _os.Costs = r["doel"] == opWat[1] ? AppSettings.Current.Costs.Clone() : null;
            _stabielAuto = r["stab"] == "yes";
            _os.Groups = (MemberGroups)Math.Max(0, Array.FindIndex(GroepNamen, g => Lang.T(g) == r["grp"]));
        }
        catch (FormatException) { Dlg.Show(this, "Enter valid numbers.", "Optimize", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (!_os.UseSteel && !_os.UseAluminium || _os.Shapes.Count == 0)
        {
            Dlg.Show(this, "Allow at least one metal and one shape.", "Optimize", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var model = _t.Clone();
        var a = _as.Clone();
        var o = _os.Clone();
        o.OnlyMembers = bereik.FirstOrDefault(b => b.Naam == r["deel"]).Staven;
        var mat = _mat;
        Cursor = Cursors.Wait;
        _status.Text = "Optimizing ...";
        var voortgang = new Progress<string>(s => _status.Text = "Optimizing: " + s);
        OptimizerResult res;
        try
        {
            res = await Task.Run(() => Optimizer.Run(model, mat, a, o, default, voortgang));
        }
        catch (InvalidOperationException ex)
        {
            Cursor = null;
            Dlg.Show(this, ex.Message + "\n\nTip: use Auto members to make the truss stable.", "Optimize", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Cursor = null;
        // members that only fail on the one node bolt (direct bolting): offer to optimize again with gusset plates
        bool platenGezet = false;
        if (!res.Valid && !a.Connections.GussetPlates && res.Warnings.Any(w => w.Contains("node bolt")))
        {
            var vraag = Dlg.Show(this,
                Lang.T("Some members carry more than one node bolt can take in bearing, so this truss cannot be built with the members bolted directly onto each other.") + "\n\n" +
                Lang.T("Optimize again with gusset plates at the nodes? The joints setting (Loads & safety) is then set to 'With gusset plates'."),
                Lang.T("Optimize"), MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (vraag == MessageBoxResult.Yes)
            {
                var ag = a.Clone();
                ag.Connections.GussetPlates = true;
                Cursor = Cursors.Wait;
                _status.Text = Lang.T("Optimizing with gusset plates ...");
                try
                {
                    var rg = await Task.Run(() => Optimizer.Run(model, mat, ag, o, default, voortgang));
                    if (rg.Valid || rg.NoSolution.Count < res.NoSolution.Count)
                    {
                        res = rg;
                        a = ag;
                        _as.Connections.GussetPlates = true;
                        platenGezet = true;
                    }
                    else Dlg.Show(this, Lang.T("With gusset plates no better design was found either; the design without gusset plates is kept."), Lang.T("Optimize"), MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (InvalidOperationException) { }
                finally { Cursor = null; }
            }
        }
        _stabNaF6 = null;
        double massaVoor = res.Design?.TotalMass ?? 0;
        res = await Stabiliseer(res, mat, a, o);
        double extra = (res.Design?.TotalMass ?? 0) - massaVoor;
        Snapshot();
        _t.Profiles.Clear();
        foreach (var kv in res.Model.Profiles) _t.Profiles[kv.Key] = kv.Value;
        _gewijzigd = true;
        Oplossen(stil: true);
        _tabs.SelectedItem = _tabProfielen;
        if (_canvas.ColorBy == ColorMode.Plain) ZetKleur("Utilisation");
        var d = _design;
        _status.Text = d is null ? "Optimized" : $"Optimized: {Gram(d.TotalMass)}, failure load {d.FailureLoadKg:0} kg, efficiency {d.Efficiency:0}×";
        if (platenGezet) _status.Text += "  ·  " + Lang.T("Joints set to gusset plates: with the members bolted directly onto each other no valid design was found.");
        if (_stabMelding is not null) { _status.Text += "  ·  " + _stabMelding; _stabMelding = null; }
        // the window shows the design as it is now in the editor (same profiles; analysed with the current settings)
        if (d is not null) res.Design = d;
        new OptimizerResultWindow(this, res, _as, o, ToonSnijplan, _stabNaF6, _stabWijzigingen, extra).ShowDialog();
    }

    /// <summary>After Optimize: every member is strong enough on its own, but the truss as a whole can still sway (αcr) or fail in
    /// second order. Checks that and, if it fails, offers to make the members that take part in the buckling mode stiffer
    /// (Optimizer.Stabilize). Large models (more than CheckReport.StabilityMaxMembers members) are left to the Stability window.</summary>
    async Task<OptimizerResult> Stabiliseer(OptimizerResult res, Materiaal mat, AnalysisSettings a, OptimizerSettings o)
    {
        _stabWijzigingen = 0;
        if (res.Model.Members.Count > CheckReport.StabilityMaxMembers) return res;
        var joints = _stabJoints ?? _frameJoints;
        if (_stabielAuto) return await Verstijf(res, mat, a, o, joints);      // checks first, and changes nothing when it passes
        StabilityResult st;
        Cursor = Cursors.Wait;
        _status.Text = Lang.T("Optimized; checking the stability of the whole truss ...");
        try { st = await Task.Run(() => StabilityCheck.RunWorst(res.Model.Clone(), mat, a, joints)); }
        catch (InvalidOperationException) { return res; }
        finally { Cursor = null; }
        _stabNaF6 = st;
        if (st.Ok) return res;

        string waarom = st.AlphaCr <= 1.0
            ? string.Format(CultureInfo.CurrentCulture, Lang.T("the truss buckles as a whole before the design load is reached (αcr = {0:0.00}, it must be above 1)"), st.AlphaCr)
            : string.Format(CultureInfo.CurrentCulture, Lang.T("the second-order check with the sway imperfection reaches {0:0} % (αcr = {1:0.00})"), st.MaxUtil * 100, st.AlphaCr);
        var antwoord = Dlg.Show(this,
            Lang.T("Every member is strong enough on its own, but the stability check of the whole truss does not pass:") + " " + waarom + ".\n\n" +
            Lang.T("Make the members that take part in the buckling mode stiffer automatically? The design gets a little heavier. With No you keep the lightest design and can look at it in Analysis > Stability."),
            Lang.T("Stability after Optimize"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (antwoord != MessageBoxResult.Yes) { _status.Text = Lang.T("Optimized, but the stability check does not pass (see Analysis > Stability)"); return res; }
        return await Verstijf(res, mat, a, o, joints);
    }

    /// <summary>F6 setting: make the truss stable without asking first.</summary>
    bool _stabielAuto = true;

    /// <summary>Stiffer profiles until the stability check passes, then as light as that check allows (Optimizer.Stabilize).</summary>
    async Task<OptimizerResult> Verstijf(OptimizerResult res, Materiaal mat, AnalysisSettings a, OptimizerSettings o, VakwerkFBD.Core.Solver.JointType joints)
    {
        Cursor = Cursors.Wait;
        _status.Text = Lang.T(_stabielAuto ? "Optimized; checking the stability of the whole truss ..." : "Making the design stiffer ...");
        try
        {
            var (nieuw, st2, n) = await Task.Run(() => Optimizer.Stabilize(res, mat, a, o, joints, trimRuns: 12));
            (_stabNaF6, _stabWijzigingen) = (st2, n);
            if (n == 0 && st2.Ok) return nieuw;
            _stabMelding = st2.Ok
                ? string.Format(CultureInfo.CurrentCulture, Lang.T("Stiffened: {0} profile change(s), +{1:0} g; stability check passes (αcr = {2:0.00})"), n, ((nieuw.Design?.TotalMass ?? 0) - (res.Design?.TotalMass ?? 0)) * 1000, st2.AlphaCr)
                : string.Format(CultureInfo.CurrentCulture, Lang.T("Stiffened: {0} profile change(s), +{1:0} g; the stability check still does not pass (αcr = {2:0.00}): change the geometry or add bracing"), n, ((nieuw.Design?.TotalMass ?? 0) - (res.Design?.TotalMass ?? 0)) * 1000, st2.AlphaCr);
            return nieuw;
        }
        catch (InvalidOperationException ex) { Dlg.Show(this, ex.Message, Lang.T("Stability after Optimize"), MessageBoxButton.OK, MessageBoxImage.Warning); return res; }
        finally { Cursor = null; }
    }

    string? _stabMelding;

    /// <summary>Stability of the design that F6 gives (worst load combination; null = not checked) and the number of members made stiffer.</summary>
    StabilityResult? _stabNaF6;
    int _stabWijzigingen;

    void DlgProfielToewijzen(Member? alleen)
    {
        if (_t.Members.Count == 0) return;
        var r = InvoerVenster.Vraag(this, "Same profile for all members", new[]
        {
            new Veld("v", "Shape", Tr.ShapeLong("koker"), Vormen.Select(Tr.ShapeLong).ToArray()),
            new Veld("m", "Metal", "Steel (DC01)", new[] { "Steel (DC01)", "Aluminium (1050A)" }),
            new Veld("h", "h / width [mm]", "20"), new Veld("b", "flange b [mm] (U, box, 2U)", "20"), new Veld("t", "t [mm]", InvoerVenster.Tekst(_os.Thickness)),
        }, "Useful to compare one uniform profile with the optimized design. A single member is changed in the properties panel (click the member).");
        if (r is null) return;
        try
        {
            string v = Vormen[Array.IndexOf(Vormen.Select(Tr.ShapeLong).ToArray(), r["v"])];
            double h = InvoerVenster.Getal(r["h"]), b = InvoerVenster.Getal(r["b"]), t = InvoerVenster.Getal(r["t"]);
            if (h <= 2 * t || t <= 0) throw new FormatException();
            var p = Profielen.Maak(v, h, v is "hoek" or "2L" or "strip" ? h : b, t, r["m"].StartsWith("Alu") ? Optimizer.Aluminium : Optimizer.Steel);
            Snapshot();
            foreach (var m in alleen is Member x ? new[] { x } : _t.Members.ToArray()) _t.Profiles[m] = p.Naam;
            NaProfielWijziging($"Profile {Tr.Profile(p.Naam)} for {(alleen is null ? "all members" : "the member")}");
            if (_r is null) Oplossen(stil: true);
            _tabs.SelectedItem = _tabProfielen;
        }
        catch (FormatException) { Dlg.Show(this, "Enter valid sizes: h larger than 2 × t.", "Profile", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    // standard sections (fixed list, as in the earlier versions)
    static readonly string[] SoortenStaal = { "all (CHS, SHS, RHS)", "round tube only (CHS)", "square hollow only (SHS)", "rectangular hollow only (RHS)" };
    static readonly string[] SoortenPlaat = { "boxes only (closed)", "boxes, U and L (open sections too)" };

    void DlgMateriaal()
    {
        if (_t.Members.Count == 0) { _status.Text = "Draw a truss first"; return; }
        if (_r is null) { Oplossen(); if (_r is null) return; }
        var namen = Materialen.Alle.Select(Tr.Material).ToArray();
        var r = InvoerVenster.Vraag(this, "Standard sections", new[]
        {
            new Veld("mat", "Material", Tr.Material(_mat), namen),
            new Veld("fam", "Section types", _mat.Project ? SoortenPlaat[0] : SoortenStaal[0], SoortenStaal.Concat(SoortenPlaat).ToArray()),
            new Veld("ext", "Wall thicknesses", "standard series", new[] { "standard series", "extended (all EN 10219 wall thicknesses)" }),
        }, "Chooses per member the lightest section from the fixed list (like F6 in VakwerkFBD 3.3). For the project, Optimize (lightest) is better: " +
           "it uses any size, both metals and also strips, 2L and 2U.");
        if (r is null) return;
        var mat = Materialen.Alle.First(m => Tr.Material(m) == r["mat"]);
        string[] fams = r["fam"] switch
        {
            var s when s == SoortenStaal[1] => new[] { Profielen.FamCHS },
            var s when s == SoortenStaal[2] => new[] { Profielen.FamSHS },
            var s when s == SoortenStaal[3] => new[] { Profielen.FamRHS },
            var s when s == SoortenPlaat[1] => Profielen.FamiliesAlle,
            var s when s == SoortenPlaat[0] => Profielen.FamiliesGesloten,
            _ => Profielen.Families,
        };
        Snapshot();
        _t.Profiles.Clear();
        var forces = _r.Forces.ToDictionary(kv => kv.Key, kv => kv.Value * _as.SafetyFactor);
        var adv = MateriaalAdvies.Bereken(_t, forces, mat, fams, _as.Beta, 1.0, r["ext"].StartsWith("extended"));
        _mat = mat;
        _t.Extra ??= new JsonObject();
        _t.Extra["materiaal"] = _mat.Naam;
        _gewijzigd = true;
        Oplossen(stil: true);
        _tabs.SelectedItem = _tabProfielen;
        _status.Text = $"Standard sections chosen: {Tr.Material(_mat)}" + (adv.Ontbreekt.Count > 0 ? $"  -  {adv.Ontbreekt.Count} members without a suitable section!" : "");
    }

    /// <summary>Default material for standard sections (stored in the file by the earlier versions).</summary>
    void LeesMateriaal()
    {
        if (_t.Extra?["materiaal"] is JsonNode n && Materialen.TryGet(n.GetValue<string>(), out var m)) _mat = m;
        else _mat = Materialen.Get(Materialen.StaalProject);
    }

    void ProfielenWissen()
    {
        if (_t.Profiles.Count == 0) { _status.Text = "No profiles chosen"; return; }
        Snapshot();
        _t.Profiles.Clear();
        NaProfielWijziging("Profiles cleared");
    }

    void VernieuwProfielen()
    {
        _profielSamenvatting.Children.Clear();
        if (_t.Profiles.Count == 0)
        {
            _profielen.ItemsSource = null;
            _profielSamenvatting.Children.Add(Stijl.Kaart(Stijl.Zacht("No profiles yet. Press Optimize (F6): every member gets the lightest profile " +
                                                                     "(steel or aluminium; strip, L, U, box, 2L or 2U) that carries its force with the safety factor. " +
                                                                     "Or click a member and assign a profile yourself.")));
            return;
        }
        if (_design is null)
        {
            _profielen.ItemsSource = _t.Members.Select(m => new ProfielRij(_labels.TryGetValue(m, out var l) ? l : m.ToString(),
                _t.Profiles.TryGetValue(m, out var p) ? Tr.Profile(p) : "-", "", "", "", "", "solve first (F5)", "", Stijl.TekstZacht)).ToList();
            _profielSamenvatting.Children.Add(Stijl.Kaart(Stijl.Zacht("Profiles chosen; solve the model (F5) to see the utilisation.")));
            return;
        }
        var d = _design;
        string G(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
        _profielen.ItemsSource = d.Members.OrderBy(x => x.Label, StringComparer.Ordinal).Select(x => !x.HasProfile
            ? new ProfielRij(x.Label, "-", "", G(x.N, "+0.000;-0.000;0"), "-", "no profile", "", "", Stijl.Fout)
            : new ProfielRij(x.Label, Tr.ProfileShort(x.Profile!), Tr.MaterialShort(x.Material), G(x.N, "+0.000;-0.000;0"), G(x.L * 1000, "0"),
                             G(x.Util * 100, "0") + " %", x.Problem is string pr ? Lang.T("NOT BUILDABLE: ") + pr : Tr.Governing(x.Governing) + (x.SlenderOk ? "" : "  (too slender)"), G(x.Mass * 1000, "0.0"),
                             x.Ok ? BenutKleur(x.Util) : Stijl.Fout)).ToList();
        int teZwaar = d.Members.Count(x => !x.Ok);
        var kaarten = new UniformGrid { Columns = 3 };
        kaarten.Children.Add(Getalkaart("Structure mass", Gram(d.TotalMass), $"{d.Members.Count(m => m.Material is { IsAlu: false })} steel, {d.Members.Count(m => m.Material is { IsAlu: true })} alu members", Kleuren.Tekst));
        kaarten.Children.Add(Getalkaart("Highest utilisation", $"{d.MaxUtil * 100:0} %", teZwaar == 0 ? "all members OK" : $"{teZwaar} member(s) not OK", BenutKleur(d.MaxUtil)));
        kaarten.Children.Add(Getalkaart("Efficiency", double.IsInfinity(d.FailureLoadKg) ? "-" : $"{d.Efficiency:0}×", double.IsInfinity(d.FailureLoadKg) ? "" : $"fails at {d.FailureLoadKg:0} kg", Stijl.Accent));
        // buckling: members whose own check fails on buckling (or that are too slender)
        var knik = d.Members.Where(x => x.Buckles).OrderByDescending(x => x.Util).ToList();
        var drukKnik = d.Members.Where(x => x.HasProfile && x.BucklingGoverns).OrderByDescending(x => x.Util).FirstOrDefault();
        string Namen(IEnumerable<MemberEval> xs) => string.Join(", ", xs.Take(4).Select(x => x.Label)) + (xs.Count() > 4 ? " …" : "");
        kaarten.Children.Add(Getalkaart("Buckling", knik.Count == 0 ? Lang.T("none") : string.Format(CultureInfo.CurrentCulture, Lang.T(knik.Count == 1 ? "{0} buckles" : "{0} buckle"), knik.Count),
            knik.Count > 0 ? Namen(knik) : drukKnik is null ? Lang.T("no member in compression") : string.Format(CultureInfo.CurrentCulture, Lang.T("most loaded: {0} at {1:0} %"), drukKnik.Label, drukKnik.Util * 100),
            knik.Count > 0 ? Stijl.Fout : drukKnik is not null && drukKnik.Util > 0.85 ? Stijl.Let : Stijl.Goed));
        kaarten.Children.Add(Getalkaart("Deflection at load", $"{d.LoadPointDeflectionMm:0.00} mm",
            string.Format(CultureInfo.CurrentCulture, Lang.T("limit {0:0} mm: {1}"), _as.MaxDeflectionMm, Lang.T(d.DeflectionOk ? "OK" : "TOO MUCH")), d.DeflectionOk ? Stijl.Goed : Stijl.Fout));
        int sterkte = d.Members.Count(x => !x.Ok && !x.Buckles);
        kaarten.Children.Add(Getalkaart("Strength (other)", sterkte == 0 ? Lang.T("all OK") : string.Format(CultureInfo.CurrentCulture, Lang.T("{0} too weak"), sterkte),
            sterkte == 0 ? Lang.T("tension, bolts, splices") : Namen(d.Members.Where(x => !x.Ok && !x.Buckles).OrderByDescending(x => x.Util)), sterkte == 0 ? Stijl.Goed : Stijl.Fout));
        _profielSamenvatting.Children.Add(kaarten);
        var knopDoorbuiging = Stijl.Tekstknop(Lang.T("Deflection by hand (superposition / unit load)..."), DlgDoorbuiging, false, 330);
        knopDoorbuiging.HorizontalAlignment = HorizontalAlignment.Left;
        knopDoorbuiging.Margin = new Thickness(0, 0, 0, 6);
        _profielSamenvatting.Children.Add(knopDoorbuiging);
        _profielSamenvatting.Children.Add(Stijl.Zacht($"Green < 85 %, orange 85-100 %, red > 100 % (forces × SF {_as.SafetyFactor:0.##}). Click a row to select the member."));
    }

    // ------------------------------------------------------------------ cutting plan
    void ToonSnijplan()
    {
        if (!_t.Profiles.Values.Any(p => Profielen.Zoek(p)?.Project == true))
        {
            Dlg.Show(this, "There are no sheet profiles yet. Press Optimize (F6) or assign profiles first.", "Cutting plan", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var stukken = Nesting.Pieces(_t, _mat, _labels, _os.Sheets, _as.Connections);
        var n = Nesting.Nest(stukken, _os.Sheets);
        new NestingWindow(this, n, _os.Sheets, _t.Title).Show();
    }

    // ------------------------------------------------------------------ deflection view
    /// <summary>Deflection worked out by hand: superposition per load and the unit-load method per member.</summary>
    void DlgDoorbuiging()
    {
        if (_t.Members.Count == 0 || _t.Loads.Count == 0)
        {
            Dlg.Show(this, "Put a load on the model first.", "Deflection by hand", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        string? start = _design?.LoadPointNode ?? _t.Loads.Keys.FirstOrDefault();
        if (_canvas.SelectedNode is string sel && !_t.SupportsByNode.ContainsKey(sel)) start = sel;
        new DeflectionWindow(this, _t.Clone(), _mat, _as, _labels, start).Show();
    }

    void ZetDoorbuiging(bool aan)
    {
        if (aan && _r?.Displacements is null) Oplossen(stil: true);
        if (aan && _r?.Displacements is null) { _knopDoorbuig.IsChecked = false; return; }
        if (aan && _canvas.Mode != EditMode.Select) ZetModus(EditMode.Select);
        _canvas.ShowDeformed = _view3d.ShowDeformed = aan;
        if (_knopDoorbuig is not null) _knopDoorbuig.IsChecked = aan;
        if (!aan) StopAnimatie();
        _canvas.DeformPhase = _view3d.DeformPhase = 1.0;
        _canvas.InvalidateVisual();
        if (_toon3D) _view3d.Toon(_t, _r);
        if (aan && _design is not null) _status.Text = $"Deflection at the load: {_design.LoadPointDeflectionMm:0.00} mm (limit {_as.MaxDeflectionMm:0} mm), largest {_design.MaxDeflectionMm:0.00} mm at {_design.MaxDeflectionNode}";
    }

    void ZetSchaal(string s)
    {
        double f = s.StartsWith("Auto") ? 0 : double.Parse(s.Split('×')[0], CultureInfo.InvariantCulture);
        _canvas.DeformScale = _view3d.DeformScale = f;
        _canvas.InvalidateVisual();
        if (_toon3D) _view3d.Toon(_t, _r);
    }

    void StartAnimatie()
    {
        if (!_canvas.ShowDeformed) ZetDoorbuiging(true);
        if (!_canvas.ShowDeformed) { _knopAnim.IsChecked = false; return; }
        _animStart = DateTime.Now;
        _anim.Start();
        _knopAnim.IsChecked = true;
    }

    void StopAnimatie()
    {
        if (!_anim.IsEnabled) return;
        _anim.Stop();
        if (_knopAnim is not null) _knopAnim.IsChecked = false;
        _canvas.DeformPhase = _view3d.DeformPhase = 1.0;
        _canvas.InvalidateVisual();
        if (_toon3D) _view3d.Toon(_t, _r);
    }

    void AnimatieStap()
    {
        double t = (DateTime.Now - _animStart).TotalSeconds;
        double fase = (1 - Math.Cos(t * Math.PI / 1.2)) / 2;
        _canvas.DeformPhase = _view3d.DeformPhase = fase;
        if (_toon3D) _view3d.Toon(_t, _r);
        else _canvas.InvalidateVisual();
    }

    // ------------------------------------------------------------------ start screen, guide, simulation lab
    void ToonWelkom()
    {
        if (_welkom is null)
        {
            _welkom = new WelcomeScreen();
            _welkom.NewModel += d => { Nieuw(d); VerbergWelkom(); };
            _welkom.Template += n => { NieuwProject(n); VerbergWelkom(); };
            _welkom.Generator += t => DlgGenerator(t);
            _welkom.OpenFile += () => Openen();
            _welkom.OpenRecent += OpenFile;
            _welkom.SimulationLab += p => OpenSimLab(p);
            _welkom.Learn += k =>
            {
                switch (k)
                {
                    case "lesson": VerbergWelkom(); ToonTab(5); DlgLesstof(); break;
                    case "practice": DlgOefenen(); break;
                    case "test": DlgOefentoets(); break;
                    case "faq": DlgFaq(); break;
                    default: VerbergWelkom(); ToonTab(5); Rondleiding(); break;
                }
            };
            _welkom.Close += VerbergWelkom;
            _root.Children.Add(_welkom);
        }
        _welkom.Refresh();
        _welkom.Visibility = Visibility.Visible;
    }

    void VerbergWelkom()
    {
        if (_welkom is null || _welkom.Visibility != Visibility.Visible) return;
        _welkom.Visibility = Visibility.Collapsed;
        ToonUitlegAlsNodig();
    }

    bool _uitlegGetoond;

    void ToonUitlegAlsNodig()
    {
        if (_uitlegGetoond || !AppSettings.Current.ShowHowItWorks) return;
        _uitlegGetoond = true;
        Dispatcher.BeginInvoke(() => ToonUitleg(false), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    void ToonUitleg(bool gevraagd)
    {
        _uitlegGetoond = true;
        new HowItWorksDialog(this).ShowDialog();
    }

    void OpenSimLab(string? project)
    {
        var lab = new SimulationLab(this, project, _t.Members.Count > 0 ? _t.Clone() : null, _as, _os);
        lab.OpenInEditor += t =>
        {
            if (!MagWeggooien()) return;
            ZetModel(t, null, $"From the simulation lab: {t.Title}");
            _gewijzigd = true;
            VerbergWelkom();
            Oplossen(stil: true);
            _tabs.SelectedItem = _tabProfielen;
            Activate();
        };
        lab.Show();
    }
}
