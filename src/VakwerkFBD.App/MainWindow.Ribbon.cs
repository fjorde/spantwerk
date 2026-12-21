using VakwerkFBD.Core.Design;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;

namespace VakwerkFBD.App;

/// <summary>Ribbon (Design / Analysis / Optimize / View / Report) and the drawing and editing tools.</summary>
public partial class MainWindow
{
    ToggleButton _knop3D = null!, _knopSym = null!, _knopAuto = null!, _knopDoorbuig = null!, _knopAnim = null!;
    static readonly string[] SnapKeuzes = { "Auto", "1 mm", "5 mm", "10 mm", "25 mm", "50 mm", "100 mm" };
    static readonly string[] KleurKeuzes = { "Utilisation", "Force", "Material", "Plain" };
    static readonly string[] AchtergrondKeuzes = { "Workshop", "Greenhouse", "Quay", "Sky", "Blueprint", "Grid", "Image" };
    static readonly string[] SchaalKeuzes = { "Auto", "1× (true)", "10×", "50×", "100×", "200×" };

    Border MaakLint()
    {
        ToggleButton Modus(EditMode m, string glyph, string tekst, string tip)
        {
            var b = Stijl.Schakel(glyph, tekst, tip, () => ZetModus(m));
            _modeKnoppen[m] = b;
            return b;
        }
        ToggleButton Aan(string glyph, string tekst, string tip, bool start, Action<bool> zet, bool groot = true)
        {
            ToggleButton? b = null;
            b = Stijl.Schakel(glyph, tekst, tip, () => zet(b!.IsChecked == true), groot);
            b.IsChecked = start;
            return b;
        }
        StackPanel Rij(params UIElement[] groepen)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var g in groepen) sp.Children.Add(g);
            return sp;
        }
        _knop3D = Stijl.Schakel(Stijl.IBeeld, "3D view", "Switch between the 2D drawing and the 3D view (F3)", () => Wissel3D(_knop3D.IsChecked == true));
        _knopSym = Aan(Stijl.ISym, "Symmetry", "Mirror axis (dashed line): every node and member you draw is mirrored; dragging moves both (M)",
                       AppSettings.Current.Symmetry, ZetSymmetrie);
        _knopAuto = Aan(Stijl.IKnoop, "Auto-\nconnect", "New nodes are connected to the nearest nodes automatically", AppSettings.Current.AutoConnect,
                        v => { _canvas.AutoConnect = v; AppSettings.Current.AutoConnect = v; AppSettings.Current.Save(); });
        _knopDoorbuig = Aan(Stijl.IDoorbuig, "Show\ndeflection", "Show the deformed shape (exaggerated) next to the original", false, ZetDoorbuiging);
        _knopAnim = Aan(Stijl.IPlay, "Animate", "Animate the deflection from unloaded to loaded", false, v => { if (v) StartAnimatie(); else StopAnimatie(); });

        var ontwerp = Rij(
            Stijl.Groep("File",
                Stijl.Knop(Stijl.IHome, "Start", "Start screen: new, templates, simulations, recent files", ToonWelkom),
                Stijl.Knop(Stijl.INieuw, "New", "New 2D truss (Ctrl+N)", () => Nieuw(2)),
                Stijl.Knop(Stijl.IOpenen, "Open", "Open a project (.vwp) (Ctrl+O)", Openen),
                Stijl.Knop(Stijl.IOpslaan, "Save", "Save (Ctrl+S)", () => Opslaan(false))),
            Stijl.Groep("Draw",
                Modus(EditMode.Select, Stijl.ISelect, "Select", "Click a node or member to see or change it; drag a node to move it (Esc)"),
                Modus(EditMode.Node, Stijl.IKnoop, "Node", "Click in the grid to place a node (snaps to grid, nodes and alignment guides)"),
                Modus(EditMode.Member, Stijl.IStaaf, "Member", "Click node after node to connect them; Shift = 15° steps; Esc stops"),
                Modus(EditMode.Support, Stijl.IOpleg, "Support", "Click a node to choose its support (pinned, roller)"),
                Modus(EditMode.Load, Stijl.ILast, "Load", "Click a node to enter the load (kN or kg)"),
                Modus(EditMode.Delete, Stijl.IWeg, "Delete", "Click a node or member to delete it")),
            Stijl.Groep("Drawing aids",
                Stijl.Knop(Stijl.IAuto, "Auto\nmembers", "Connect all nodes automatically (triangulation, skips the keep-clear space)  (A)", () => AutoStaven(false), accent: true),
                _knopSym, _knopAuto,
                Stijl.Stapel(
                    Stijl.Knop(Stijl.IAuto, "Minimal members", "Only the members needed for a stable, statically determinate truss", () => AutoStaven(true), groot: false),
                    Stijl.Knop(Stijl.ISym, "Mirror model", "Make the model symmetric about the axis (adds the missing mirror nodes and members)", SpiegelModel, groot: false),
                    Stijl.Knop(Stijl.IInstel, "Symmetry axis...", "Set the x position of the symmetry axis", DlgSymmetrieAs, groot: false)),
                Stijl.Keuze("Snap", SnapKeuzes, AppSettings.Current.Snap, ZetSnap, "Grid snap step", 86)),
            Stijl.Groep("Edit", Stijl.Stapel(
                Stijl.Knop(Stijl.IUndo, "Undo", "Undo (Ctrl+Z)", Ongedaan, groot: false),
                Stijl.Knop(Stijl.IRedo, "Redo", "Redo (Ctrl+Y)", Opnieuw, groot: false),
                Stijl.Knop(Stijl.INaam, "Tidy names", "Rename nodes logically (S = support, T = top, B = bottom), left to right", HernoemKnopen, groot: false)),
                Stijl.Stapel(
                Stijl.Knop(Stijl.IKnoop, "Add node...", "Add a node by coordinates", DlgKnoopToevoegen, groot: false),
                Stijl.Knop(Stijl.IStaaf, "Add member...", "Add a member between two nodes", DlgStaafToevoegen, groot: false),
                Stijl.Knop(Stijl.ILabel, "Title...", "Title of the model", DlgTitel, groot: false))),
            Stijl.Groep("Model",
                Stijl.Knop(Stijl.IGenerator, "Truss\ngenerator", "Warren, Pratt, Howe, K-truss, Fink, arch ...", DlgGenerator),
                Stijl.Knop(Stijl.I3D, "2D to 3D", "Turn the 2D truss into a 3D model: trusses side by side with purlins and bracing", DlgNaar3D)));

        var berekenen = Rij(
            Stijl.Groep("Analysis",
                Stijl.Knop(Stijl.IOplossen, "Solve", "Member forces, reactions, utilisation, failure load and deflection (F5)", Oplossen, accent: true),
                Stijl.Knop(Stijl.IStaaf, "Frame\nanalysis", "Members as beams: bending from self-weight and stiff joints (hinged, bolt groups or rigid); N + M check per member", DlgFrame),
                Stijl.Knop(Stijl.ILab, "Stability", "Buckling modes and αcr, buckling lengths from the model, second-order (P-Δ) check with imperfections", DlgStabiliteit),
                Stijl.Knop(Stijl.IEis, "Checks", "All checks of the design in one overview: members, member ends, splices, gusset plates, node bolts, deflection with bolt slip and stability", DlgToetsen),
                Stijl.Knop(Stijl.IRekenen, "Hand\ncalculation", "The member check written out step by step with the real numbers, and the statics check with the method of sections (Ritter)", DlgHandberekening),
                Stijl.Knop(Stijl.IInfo, "Model\ncheck", "Statically determinate? Loose nodes? (m + r - 2n)", Modelcontrole)),
            Stijl.Groep("Loads & safety",
                Stijl.Knop(Stijl.IInstel, "Settings", "Safety factor, dynamic factor, self-weight, deflection limit, bolts", DlgInstellingen),
                Stijl.Knop(Stijl.ILast, "Test load", "Put the project test load (kg) on the load point", DlgTestlast),
                Stijl.Knop(Stijl.ITabel, "Load\ncases", "Snow, wind, crop and other loads; EN 1990 combinations; every member checked for the governing one", DlgBelastinggevallen)),
            Stijl.Groep("Deflection", _knopDoorbuig, _knopAnim,
                Stijl.Knop(Stijl.ITabel, "By\nhand", "Deflection worked out by hand: superposition of the loads and the unit-load method (δ = Σ N·n·L / EA), with the share of every member", DlgDoorbuiging),
                Stijl.Keuze("Scale", SchaalKeuzes, "Auto", ZetSchaal, "How much the deformation is exaggerated", 92)),
            Stijl.Groep("Robustness",
                Stijl.Knop(Stijl.ILab, "Robustness\ncheck", "Build the design many times with realistic deviations (material, thickness, crooked strips, imperfect joints) and see the spread of the failure load and the weak spots", RobuustCheck),
                Stijl.Knop(Stijl.IProject, "Test\nday", "What the test will show: failure load as a range over built copies, deflection with bolt slip against the limit, governing check, αcr and the requirements", DlgTestdag),
                Stijl.Knop(Stijl.IPlay, "Natural\nfrequencies", "Lowest vibration modes with and without the test load (pin-jointed, lumped masses)", DlgEigenfrequenties)),
            Stijl.Groep("Requirements",
                Stijl.Knop(Stijl.IEis, "Check\nrequirements", "Check build space, free space, base plates, load point, strip length, load capacity and deflection", EisenToetsen),
                Stijl.Knop(Stijl.IStaaf, "Edit\ndimensions", "Dimensions of the test rig (mm)", DlgEisenAanpassen)));

        var optimaliseren = Rij(
            Stijl.Groep("Profiles",
                Stijl.Knop(Stijl.IAuto, "Optimize\n(lightest)", "For every member the lightest profile: steel and aluminium, strip / L / U / box / 2L / 2U (F6)", DlgOptimaliseer, accent: true),
                Stijl.Stapel(
                    Stijl.Knop(Stijl.IProfiel, "Same profile for all...", "Give every member one profile", () => DlgProfielToewijzen(null), groot: false),
                    Stijl.Knop(Stijl.ITabel, "Standard sections...", "Tubes and hollow sections (CHS / SHS / RHS) or the fixed sheet list", DlgMateriaal, groot: false),
                    Stijl.Knop(Stijl.IWeg, "Clear profiles", "Remove all chosen profiles", ProfielenWissen, groot: false))),
            Stijl.Groep("Design search",
                Stijl.Knop(Stijl.ILab, "Simulation\nlab", "Test the project trusses with different profiles, or search all layouts for the lightest design", () => OpenSimLab(_t.Eisen?.Project))),
            Stijl.Groep("Manufacturing",
                Stijl.Knop(Stijl.IPlaat, "Cutting\nplan", "Strips nested on the steel and aluminium sheet, cutting and folding list", ToonSnijplan),
                Stijl.Knop(Stijl.IInstel, "Sheets...", "Size and number of the available sheets", DlgPlaten)));

        var beeld = Rij(
            Stijl.Groep("View", _knop3D,
                Stijl.Knop(Stijl.IPassend, "Fit all", "Zoom so the whole model is visible (F)", AllesPassend)),
            Stijl.Groep("Colour",
                Stijl.Keuze("Colour members by", KleurKeuzes, _canvas.ColorBy.ToString(), ZetKleur, "Utilisation = heat map of how hard each member works", 120)),
            Stijl.Groep("Show",
                Aan(Stijl.ILabel, "Labels", "Node names and member labels", true, v => { _canvas.ToonLabels = v; _canvas.InvalidateVisual(); }),
                Aan(Stijl.INaam, "Member\nnames", "Member names (TC1, D3 ...)", true, v => { _canvas.ShowMemberNames = v; _canvas.InvalidateVisual(); }),
                Aan(Stijl.IOplossen, "Forces", "Member forces / utilisation and reactions", true, v => { _canvas.ToonKrachten = v; _canvas.InvalidateVisual(); }),
                Aan(Stijl.IEis, "Require-\nments", "Build space, keep-clear space, base plates and load point", true, v => { _canvas.ToonEisen = v; _canvas.InvalidateVisual(); }),
                Aan(Stijl.IProfiel, "Profiles", "Members in their profile size, with a cross-section symbol (2D) or real shape (3D)", true,
                    v => { _canvas.ShowProfiles = v; _view3d.ToonProfielen = v; _canvas.InvalidateVisual(); if (_toon3D) _view3d.Toon(_t, _r); }),
                Aan(Stijl.I3D, "Test rig\nin 3D", "Pallet, base plates, bolts and keep-clear volume in the 3D view", true,
                    v => { _view3d.ShowEnvironment = v; if (_toon3D) _view3d.Toon(_t, _r); }),
                Aan(Stijl.IKnoop, "Bolts &\ngussets", "3D: gusset plates, bolts, washers and nuts at every joint (bolt size and number from Loads & safety)", true,
                    v => { _view3d.ShowJoints = v; if (_toon3D) _view3d.Toon(_t, _r); })),
            Stijl.Groep("Background",
                Stijl.Keuze("Environment", AchtergrondKeuzes, _canvas.Backdrop.ToString(), ZetAchtergrond, "Scene behind the truss", 110),
                Stijl.Knop(Stijl.IFoto, "Image...", "Use your own picture (photo of the test rig, a greenhouse ...) as background", DlgAchtergrondAfbeelding)));

        var rapport = Rij(
            Stijl.Groep("Report",
                Stijl.Knop(Stijl.IRapport, "Calculation\nreport", "Web page with drawing, forces, profiles, utilisation, failure load and requirements (print as PDF)", Rekenverslag, accent: true),
                Stijl.Knop(Stijl.ITabel, "Bill of\nmaterials", "Per profile: count, total length and mass (CSV for Excel)", Stuklijst),
                Stijl.Knop(Stijl.IPlaat, "Cutting\nlist", "Strips to cut and fold (CSV)", Snijlijst),
                Stijl.Knop(Stijl.ITabel, "Cost", "Cost estimate: material, cutting, folding, drilling, bolts and assembly, with your own prices", Kosten),
                Stijl.Knop(Stijl.ITabel, "Assembly\nguide", "Parts, bolts, assembly order, node cards and the measuring plan of the test (web page, print as PDF)", Montagehandleiding),
                Stijl.Knop(Stijl.IPlaat, "Workshop\ndrawings", "A3 drawing per piece: flat strip with folds, holes and notches, to scale (web page, print as PDF at 100 %)", Werktekeningen)),
            Stijl.Groep("Export",
                Stijl.Knop(Stijl.IExport, "Solid-\nWorks", "STEP file with the profiles as solids and a macro with the centre lines", OpslaanSolidWorks),
                Stijl.Knop("", "Build in\nSolidWorks", "Bolted model in SolidWorks (angles, M5 bolts, mates) with checks, parts list and workshop drawings",
                    () => new SolidWorksBuildWindow(this, _t, string.IsNullOrWhiteSpace(_t.Title) ? "Spant" : _t.Title).Show())),
            Stijl.Groep("Help",
                Stijl.Knop(Stijl.IInfo, "How it\nworks", "Short guide", () => ToonUitleg(true)),
                Stijl.Knop(Stijl.ILabel, "Shortcuts", "Keyboard shortcuts", Sneltoetsen),
                Stijl.Knop(Stijl.IUndo, "Updates", "Look for a newer version of Spantwerk", () => ZoekUpdate(true)),
                Stijl.Knop(Stijl.IInfo, "About", $"About {AppInfo.Naam}", Over)));

        var leren = Rij(
            Stijl.Groep("Theory",
                Stijl.Knop(Stijl.IInfo, "How it is\ncalculated", "The theory in chapters, each with an example from your own design", DlgLesstof, accent: true),
                Stijl.Knop(Stijl.IRekenen, "Hand\ncalculation", "The member check written out step by step with the real numbers, and the statics check with the method of sections (Ritter)", DlgHandberekening)),
            Stijl.Groep("Practice",
                Stijl.Knop(Stijl.IRekenen, "Practice", "Exercises for the test: reactions, member forces, tension or compression, stress and buckling, with hints and worked solutions", DlgOefenen),
                Stijl.Knop(Stijl.IRapport, "Practice\ntest", "Ten questions of every kind, one answer each and no hints; at the end the score, a grade and the worked solutions", DlgOefentoets)),
            Stijl.Groep("Guide",
                Stijl.Knop(Stijl.IPlay, "Tour", "A guided tour through Spantwerk in ten steps", Rondleiding),
                Stijl.Knop(Stijl.IInfo, "Questions", "Frequently asked questions, with a search box", DlgFaq),
                Stijl.Knop(Stijl.IInfo, "How it\nworks", "Short guide", () => ToonUitleg(true))));

        var instellingen = Rij(
            Stijl.Groep("Language",
                Stijl.Keuze("Interface language", Lang.Names, Lang.Dutch ? "Nederlands" : "English", ZetTaal, "English / Nederlands", 130)),
            Stijl.Groep("Start-up",
                Aan(Stijl.IHome, "Show start screen", "Show the start screen when the program starts", AppSettings.Current.ShowWelcome,
                    v => { AppSettings.Current.ShowWelcome = v; AppSettings.Current.Save(); }),
                Aan(Stijl.IInfo, "Show guide", "Show the 'How it works' guide when the program starts", AppSettings.Current.ShowHowItWorks,
                    v => { AppSettings.Current.ShowHowItWorks = v; AppSettings.Current.Save(); }),
                Aan(Stijl.IUndo, "Check for updates", "Look for a newer version on GitHub when the program starts", AppSettings.Current.CheckUpdates,
                    v => { AppSettings.Current.CheckUpdates = v; AppSettings.Current.Save(); })),
            Stijl.Groep("Defaults",
                Stijl.Knop(Stijl.IInstel, "Loads &\nsafety...", "Safety factor, dynamic factor, self-weight, deflection limit, bolts", DlgInstellingen),
                Stijl.Knop(Stijl.IPlaat, "Sheets\n...", "Size and number of the available sheets", DlgPlaten)),
            Stijl.Groep("Program",
                Stijl.Knop(Stijl.IUndo, "Reset\nsettings", "Back to the default settings (language, start screen, background, colours)", HerstelInstellingen),
                Stijl.Knop(Stijl.IOpenen, "Settings\nfolder", "Open the folder with settings.json", () =>
                {
                    var map = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spantwerk");
                    System.IO.Directory.CreateDirectory(map);
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(map) { UseShellExecute = true });
                })));

        var tabs = new TabControl { Background = Stijl.Paneel, BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Stijl.Rand, Padding = new Thickness(2, 4, 2, 0) };
        _lint = tabs;
        foreach (var (kop, inhoud) in new (string, UIElement)[] { ("Design", ontwerp), ("Analysis", berekenen), ("Optimize", optimaliseren), ("View", beeld), ("Report", rapport), ("Learn", leren), ("Settings", instellingen) })
            tabs.Items.Add(new TabItem
            {
                Header = new TextBlock { Text = kop, FontSize = 13, Margin = new Thickness(8, 1, 8, 1) },
                Content = new ScrollViewer { Content = inhoud, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled },
            });
        return new Border { Child = tabs, Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 2, 4, 2) };
    }

    void RobuustCheck()
    {
        if (_t.Members.Count == 0 || _t.Members.Any(m => DesignCheck.ProfileOf(_t, m) is null))
        {
            Dlg.Show(this, "Every member needs a profile first (Optimize, F6).", "Robustness check", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_t.Loads.Count == 0) { Dlg.Show(this, "Put a load on the truss first (Load, or Analysis > Test load).", "Robustness check", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        new RobustnessWindow(this, _t, _mat, _as, _os.Sheets).Show();
    }

    // ------------------------------------------------------------------ program settings
    void ZetTaal(string naam) => WisselTaal(naam == "Nederlands" ? "nl" : "en");

    /// <summary>Switch EN / NL: the program restarts at once in the other language and reopens the current model
    /// (including unsaved changes, undo is not kept).</summary>
    void WisselTaal(string code)
    {
        if (code == AppSettings.Current.Language) return;
        AppSettings.Current.Language = code;
        AppSettings.Current.Save();
        Herstart(houdModel: true);
    }

    void Herstart(bool houdModel = false)
    {
        var args = new List<string>();
        if (houdModel && (_t.NodeCount > 0 || _pad is not null))
        {
            var tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"spantwerk_restore_{Environment.ProcessId}.vwp");
            VakwerkFBD.Core.IO.VwpFile.Save(tmp, _t);
            args.Add("--restore");
            args.Add(tmp);
            args.Add(_pad ?? "");
            args.Add(_gewijzigd ? "1" : "0");
            args.Add(_welkom?.Visibility == Visibility.Visible ? "welcome" : "editor");
        }
        else if (!MagWeggooien()) return;
        _gewijzigd = false;
        if (Environment.ProcessPath is string exe)
        {
            var psi = new System.Diagnostics.ProcessStartInfo(exe);
            foreach (var a in args) psi.ArgumentList.Add(a);
            System.Diagnostics.Process.Start(psi);
        }
        Application.Current.Shutdown();
    }

    /// <summary>After a language switch: the model that was open, with its file name and 'changed' flag.</summary>
    public void Herstel(string tmp, string pad, bool gewijzigd, bool welkom)
    {
        try
        {
            var t = VakwerkFBD.Core.IO.VwpFile.Load(tmp);
            ZetModel(t, string.IsNullOrEmpty(pad) ? null : pad, Lang.T("Language changed"));
            _gewijzigd = gewijzigd;
            if (t.Members.Count > 0 && t.Loads.Count > 0) Oplossen(stil: true);
            Vernieuw();
            _startMetWelkom = welkom;
            _uitlegGetoond = true;
        }
        catch (Exception) { /* nothing to restore */ }
        try { System.IO.File.Delete(tmp); } catch (Exception) { }
    }

    void HerstelInstellingen()
    {
        if (Dlg.Show(this, Lang.T("Reset all settings to their defaults? The program restarts."), AppInfo.Naam, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var recent = AppSettings.Current.RecentFiles.ToList();
        var nieuw = new AppSettings { RecentFiles = recent };
        nieuw.Save();
        Herstart();
    }

    // ------------------------------------------------------------------ view settings
    void ZetKleur(string s)
    {
        if (!Enum.TryParse<ColorMode>(s, out var m)) return;
        _canvas.ColorBy = _view3d.ColorBy = m;
        AppSettings.Current.ColorMode = s;
        AppSettings.Current.Save();
        _canvas.InvalidateVisual();
        if (_toon3D) _view3d.Toon(_t, _r);
        if (m == ColorMode.Utilisation && _r is null && _t.Members.Count > 0) Oplossen(stil: true);
    }

    void ZetAchtergrond(string s)
    {
        if (!Enum.TryParse<Backdrop>(s, out var b)) return;
        if (b == Backdrop.Image && _canvas.BackdropImage is null) { DlgAchtergrondAfbeelding(); return; }
        _canvas.Backdrop = _view3d.Backdrop = b;
        AppSettings.Current.Backdrop = s;
        AppSettings.Current.Save();
        _canvas.InvalidateVisual();
        if (_toon3D) _view3d.Toon(_t, _r);
    }

    void LaadAchtergrondAfbeelding()
    {
        var s = AppSettings.Current;
        if (s.BackdropImage is null || !System.IO.File.Exists(s.BackdropImage)) return;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(s.BackdropImage);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            _canvas.BackdropImage = bmp;
            var r = s.BackdropImageRect;
            if (r.Length == 4) _canvas.BackdropRect = new Rect(r[0], r[1], Math.Max(r[2], 0.01), Math.Max(r[3], 0.01));
        }
        catch (Exception) { _canvas.BackdropImage = null; }
    }

    void DlgAchtergrondAfbeelding()
    {
        var dlg = new OpenFileDialog { Title = "Background image", Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dlg.ShowDialog(this) != true) return;
        var r = AppSettings.Current.BackdropImageRect;
        var v = InvoerVenster.Vraag(this, "Place the background image", new[]
        {
            new Veld("x", "Left edge x [mm]", InvoerVenster.Tekst(r[0] * 1000)), new Veld("y", "Bottom edge y [mm]", InvoerVenster.Tekst(r[1] * 1000)),
            new Veld("w", "Width [mm]", InvoerVenster.Tekst(r[2] * 1000)), new Veld("h", "Height [mm]", InvoerVenster.Tekst(r[3] * 1000)),
        }, "The image is stretched over this rectangle in model coordinates, so you can line it up with a photo of the test rig.");
        if (v is null) return;
        try
        {
            AppSettings.Current.BackdropImageRect = new[] { InvoerVenster.Getal(v["x"]) / 1000, InvoerVenster.Getal(v["y"]) / 1000, InvoerVenster.Getal(v["w"]) / 1000, InvoerVenster.Getal(v["h"]) / 1000 };
        }
        catch (FormatException) { return; }
        AppSettings.Current.BackdropImage = dlg.FileName;
        AppSettings.Current.Save();
        LaadAchtergrondAfbeelding();
        if (_canvas.BackdropImage is null) { Dlg.Show(this, "This image could not be read.", "Background", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        _canvas.Backdrop = Backdrop.Image;
        AppSettings.Current.Backdrop = "Image";
        AppSettings.Current.Save();
        _canvas.InvalidateVisual();
    }

    void ZetSnap(string s)
    {
        _canvas.SnapStep = s == "Auto" ? null : double.Parse(s.Split(' ')[0]) / 1000.0;
        AppSettings.Current.Snap = s;
        AppSettings.Current.Save();
    }

    // ------------------------------------------------------------------ drawing aids
    void ZetSymmetrie(bool aan)
    {
        _canvas.Symmetry = aan;
        if (_knopSym is not null) _knopSym.IsChecked = aan;
        AppSettings.Current.Symmetry = aan;
        AppSettings.Current.Save();
        _canvas.InvalidateVisual();
        _status.Text = aan ? $"Symmetry on: axis at x = {_canvas.Axis * 1000:0} mm. Everything you draw is mirrored." : "Symmetry off";
    }

    /// <summary>Symmetry axis: a choice of useful positions (each with its x), or your own x. The axis can also be dragged on the drawing.</summary>
    void DlgSymmetrieAs()
    {
        string L(string en, string nl) => Lang.Dutch ? nl : en;
        string Mm(double x) => $"{x * 1000:0} mm";
        var keuzes = new List<(string tekst, double? x)>();
        if (_t.Eisen is Requirements e)
            keuzes.Add((L($"Centre of the build space (x = {Mm((e.Bouwruimte.X0 + e.Bouwruimte.X1) / 2)})", $"Midden van de bouwruimte (x = {Mm((e.Bouwruimte.X0 + e.Bouwruimte.X1) / 2)})"), null));
        if (_t.NodeCount > 0)
        {
            var b = _t.BBox();
            double xm = Math.Round((b.x0 + b.x1) / 2, 4);
            keuzes.Add((L($"Centre of the model (x = {Mm(xm)})", $"Midden van het model (x = {Mm(xm)})"), xm));
        }
        if (_t.SupportsByNode.Count >= 2)
        {
            var xs = _t.SupportsByNode.Keys.Select(n => _t.P(n).X).ToList();
            double xo = Math.Round((xs.Min() + xs.Max()) / 2, 4);
            keuzes.Add((L($"Midway between the outer supports (x = {Mm(xo)})", $"Midden tussen de buitenste opleggingen (x = {Mm(xo)})"), xo));
        }
        if (_canvas.SelectedNode is string sn && _t.HasNode(sn))
            keuzes.Add((L($"Through the selected node {sn} (x = {Mm(_t.P(sn).X)})", $"Door de geselecteerde knoop {sn} (x = {Mm(_t.P(sn).X)})"), _t.P(sn).X));
        if (_t.Eisen is null) keuzes.Insert(0, (L("Automatic (centre of the model)", "Automatisch (midden van het model)"), null));
        string eigen = L("Own position (x below)", "Eigen positie (x hieronder)");
        keuzes.Add((eigen, double.NaN));
        // the current axis: the matching choice, otherwise the own position
        string startX = InvoerVenster.Tekst(Math.Round(_canvas.Axis * 1000, 1));
        int huidig = keuzes.FindIndex(k => (k.x is null && _canvas.SymmetryX is null) || (k.x is double kx && !double.IsNaN(kx) && _canvas.SymmetryX is double sx && Math.Abs(kx - sx) < 1e-6));
        if (huidig < 0) huidig = keuzes.Count - 1;
        var r = InvoerVenster.Vraag(this, L("Symmetry axis", "Symmetrieas"), new[]
        {
            new Veld("k", L("Axis position", "Positie van de as"), keuzes[huidig].tekst, keuzes.Select(k => k.tekst).ToArray()),
            new Veld("x", L("Own position x [mm]", "Eigen positie x [mm]"), startX),
        }, L("Everything you draw is mirrored about this vertical axis; dragging a node moves its mirror node too. " +
             "Tip: with symmetry on you can also drag the dashed axis on the drawing (it snaps to the grid and to nodes).",
             "Alles wat je tekent wordt gespiegeld in deze verticale as; een knoop slepen verplaatst ook zijn spiegelknoop. " +
             "Tip: met symmetrie aan kun je de gestippelde as ook op de tekening slepen (hij springt naar het raster en naar knopen)."));
        if (r is null) return;
        var keuze = keuzes.FirstOrDefault(k => k.tekst == r["k"]);
        if (keuze.tekst is null) return;
        if ((keuze.x is double v && double.IsNaN(v)) || r["x"].Trim() != startX)      // own position chosen, or a new x typed in
        {
            try { _canvas.SymmetryX = InvoerVenster.Getal(r["x"]) / 1000; }
            catch (FormatException)
            {
                Dlg.Show(this, L("Enter the x position in mm, for example 600.", "Vul de x-positie in mm in, bijvoorbeeld 600."), L("Symmetry axis", "Symmetrieas"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        else _canvas.SymmetryX = keuze.x;
        ZetSymmetrie(true);
    }

    /// <summary>Last frame analysis (for the calculation report); cleared when the model changes.</summary>
    internal VakwerkFBD.Core.Design.FrameDesignResult? _frame;
    VakwerkFBD.Core.Solver.JointType _frameJoints = VakwerkFBD.Core.Solver.JointType.SemiRigid;

    void DlgFrame()
    {
        if (_t.Members.Count == 0) { _status.Text = Lang.T("Draw a truss first (at least 2 nodes and 1 member)"); return; }
        if (_t.Members.Any(m => DesignCheck.ProfileOf(_t, m) is null))
        {
            Dlg.Show(this, Lang.T("Every member needs a profile first (Optimize, F6)."), Lang.T("Frame analysis (bending)"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var w = new FrameWindow(this, _t, _mat, _as, _os.Sheets, _frameJoints, r =>
        {
            _frame = r;
            _frameJoints = r.Joints;
            _design = r.Truss;
            _r = r.Frame.AsTruss(_t);
            Vernieuw(Lang.T("Frame analysis") + $" ({r.Joints})  ·  " + Lang.T("highest utilisation") + $" N + M {r.MaxUtil * 100:0} %  ·  " +
                     Lang.T("largest moment") + $" {r.MaxMomentKNm * 1000:0.00} Nm");
        });
        w.Closed += (_, _) => { if (w.Tag is VakwerkFBD.Core.Design.FrameDesignResult r) _frame = r; };
        w.Show();
    }

    /// <summary>Joint type of the last stability analysis (for the report); null = not run yet.</summary>
    VakwerkFBD.Core.Solver.JointType? _stabJoints;

    void DlgStabiliteit()
    {
        if (_t.Members.Count == 0) { _status.Text = Lang.T("Draw a truss first (at least 2 nodes and 1 member)"); return; }
        if (_t.Members.Any(m => DesignCheck.ProfileOf(_t, m) is null))
        {
            Dlg.Show(this, Lang.T("Every member needs a profile first (Optimize, F6)."), Lang.T("Stability: buckling and second order"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        StabilityWindow? w = null;
        w = new StabilityWindow(this, _t, _mat, _as, _stabJoints ?? _frameJoints, r =>
        {
            _as.BetaPerMember = r is null ? null : new Dictionary<Member, double>(r.Betas);
            Oplossen(stil: true);
            _status.Text = r is null
                ? Lang.T("Member checks with β = 1 again")
                : Lang.T("Solved with the buckling lengths from the stability analysis") + $" ({r.Betas.Count} " + Lang.T("members") + ")";
        });
        w.Closed += (_, _) => { if (w.Result is StabilityResult r) _stabJoints = r.Joints; };
        w.Show();
    }

    void DlgHandberekening()
    {
        if (_t.Members.Count == 0) { _status.Text = Lang.T("Draw a truss first (at least 2 nodes and 1 member)"); return; }
        if (_r is null) { Oplossen(); if (_r is null) return; }
        new HandCalcWindow(this, _t.Clone(), _r, _design, _as, _labels, _canvas.SelectedMember).Show();
    }

    void DlgTestdag()
    {
        if (_t.Members.Count == 0) { _status.Text = Lang.T("Draw a truss first (at least 2 nodes and 1 member)"); return; }
        new TestDayWindow(this, _t, _mat, _as, _os.Sheets, rec =>
        {
            Snapshot();
            TestRecord.Store(_t, rec);
            _gewijzigd = true;
            _status.Text = Lang.T(rec is null ? "Test result removed" : "Test result saved in the design (save the project to keep it)");
        }).Show();
    }

    void DlgEigenfrequenties()
    {
        if (_t.Members.Count == 0) { _status.Text = Lang.T("Draw a truss first (at least 2 nodes and 1 member)"); return; }
        new ModalWindow(this, _t, _mat, _as).Show();
    }

    void DlgToetsen()
    {
        if (_t.Members.Count == 0) { _status.Text = Lang.T("Draw a truss first (at least 2 nodes and 1 member)"); return; }
        new CheckWindow(this, _t, _mat, _as, _os.Sheets).Show();
    }

    void DlgBelastinggevallen()
    {
        var w = new LoadCasesWindow(this, _t, _mat, _as, _os.Sheets,
            set =>
            {
                Snapshot();
                LoadSet.Store(_t, set);
                NaWijziging(set is { HasCases: true } ? $"{set.Cases.Count} load case(s) saved; Solve and Optimize check every combination" : "Load cases saved");
            },
            (d, naam) =>
            {
                _design = d;
                _r = d.Result;
                Vernieuw(Lang.T("Showing combination") + ": " + naam + $"  ·  " + Lang.T("highest utilisation") + $" {d.MaxUtil * 100:0} %");
            });
        w.Show();
    }

    void SpiegelModel()
    {
        if (_t.Dim != 2 || _t.NodeCount == 0) { _status.Text = "Mirroring works on a 2D model"; return; }
        Snapshot();
        double ax = _canvas.Axis;
        int nk = 0, ns = 0;
        foreach (var kv in _t.Nodes.ToList())
        {
            if (Math.Abs(kv.Value.X - ax) < 1e-6 || _canvas.NodeAtWorld(2 * ax - kv.Value.X, kv.Value.Y) is not null) continue;
            var naam = _t.NewNodeName();
            _t.AddNode(naam, 2 * ax - kv.Value.X, kv.Value.Y);
            nk++;
        }
        foreach (var kv in _t.SupportsByNode.ToList())
            if (_canvas.MirrorOf(kv.Key) is string m && !_t.SupportsByNode.ContainsKey(m)) _t.AddSupport(m, kv.Value);
        foreach (var m in _t.Members.ToList())
            if (_canvas.MirrorOf(m.A) is string a && _canvas.MirrorOf(m.B) is string b && _t.FindMember(a, b) is null && _t.AddMember(a, b))
            {
                if (_t.Profiles.TryGetValue(m, out var p)) _t.Profiles[_t.FindMember(a, b)!.Value] = p;
                ns++;
            }
        NaWijziging($"Mirrored about x = {ax * 1000:0} mm: {nk} node(s) and {ns} member(s) added");
    }

    void AutoStaven(bool minimaal)
    {
        if (_t.NodeCount < 2) { _status.Text = "Place at least two nodes first (Node), then press Auto members"; return; }
        Snapshot();
        var o = AutoMembers.Apply(_t, minimaal);
        if (o.Added == 0) { _undo.RemoveAt(_undo.Count - 1); _status.Text = o.Stable ? "Nothing to add: the truss is already connected and stable" : o.Text; return; }
        NaWijziging((minimaal ? "Minimal members: " : "Auto members: ") + o.Text);
        if (o.Stable && _t.Loads.Count > 0) Oplossen(stil: true);
    }

    void HernoemKnopen()
    {
        if (_t.NodeCount == 0) return;
        Snapshot();
        _t.RenameNodes(Naming.LogicalNodeNames(_t));
        _canvas.ClearSelection();
        NaWijziging("Nodes renamed: S = support, T = top chord, B = bottom chord, N = other (left to right)");
    }

    // ------------------------------------------------------------------ edit dialogs
    void DlgOplegging(string knoop)
    {
        var types = Supports.Table(_t.Dim).Keys.Select(Tr.Support).ToList();
        types.Insert(0, "(none)");
        _t.SupportsByNode.TryGetValue(knoop, out var huidig);
        var r = InvoerVenster.Vraag(this, $"Support {knoop}", new[] { new Veld("type", "Type", huidig is null ? types[1] : Tr.Support(huidig), types.ToArray()) },
            _t.Dim == 2 ? "Pinned: Rx and Ry; roller (slides horizontally): only Ry; roller (slides vertically): only Rx."
                        : "Pinned: Rx, Ry, Rz; roller (z fixed only): only Rz; roller along an axis: free along that axis.");
        if (r is null) return;
        Snapshot();
        string key = Tr.SupportKey(r["type"]);
        var doel = new List<string> { knoop };
        if (_canvas.Symmetry && _canvas.MirrorOf(knoop) is string m && m != knoop) doel.Add(m);
        foreach (var n in doel)
            if (r["type"] == "(none)") _t.SupportsByNode.Remove(n); else _t.AddSupport(n, key);
        NaWijziging(r["type"] == "(none)" ? $"Support {knoop} removed" : $"Support {string.Join(" and ", doel)}: {r["type"]}");
    }

    void DlgBelasting(string knoop)
    {
        _t.Loads.TryGetValue(knoop, out var f);
        var velden = new List<Veld>
        {
            new("fx", "Fx [kN] (+ = to the right)", InvoerVenster.Tekst(f.X)),
            new("fy", _t.Dim == 2 ? "Fy [kN] (- = down)" : "Fy [kN]", InvoerVenster.Tekst(f.Y)),
        };
        if (_t.Dim == 3) velden.Add(new Veld("fz", "Fz [kN] (- = down)", InvoerVenster.Tekst(f.Z)));
        velden.Add(new Veld("kg", "or: mass [kg] downward (overrides, empty = not used)", ""));
        var r = InvoerVenster.Vraag(this, $"Load on {knoop}", velden, "70 kg = 70 × 9.81 / 1000 = 0.687 kN. All 0 = remove the load.");
        if (r is null) return;
        try
        {
            double fx = InvoerVenster.Getal(r["fx"]), fy = InvoerVenster.Getal(r["fy"]);
            double fz = _t.Dim == 3 ? InvoerVenster.Getal(r["fz"]) : 0.0;
            if (!string.IsNullOrWhiteSpace(r["kg"]))
            {
                double F = -InvoerVenster.Getal(r["kg"]) * 9.81 / 1000.0;
                fx = 0;
                if (_t.Dim == 2) { fy = F; fz = 0; } else { fy = 0; fz = F; }
            }
            Snapshot();
            _t.AddLoad(knoop, fx, fy, fz);
            NaWijziging($"Load on {knoop}: ({fx:0.###}; {fy:0.###}; {fz:0.###}) kN");
        }
        catch (FormatException)
        {
            Dlg.Show(this, "Enter numbers.", "Load", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    void DlgTestlast()
    {
        if (_t.NodeCount == 0) return;
        double kg = _t.Eisen?.Massa ?? 70;
        string? doel = null;
        if (_t.Eisen is Requirements e)
        {
            var lp = e.Lastpunt;
            doel = _t.Nodes.Where(kv => Math.Abs((_t.Dim == 3 ? kv.Value.X : kv.Value.X) - lp.X) <= lp.Dx + 1e-6)
                           .OrderBy(kv => Math.Abs(kv.Value.X - lp.X)).ThenBy(kv => _t.Dim == 3 ? kv.Value.Z : kv.Value.Y).Select(kv => kv.Key).FirstOrDefault();
        }
        doel ??= _canvas.SelectedNode;
        var r = InvoerVenster.Vraag(this, "Test load", new[]
        {
            new Veld("kg", "Mass [kg]", InvoerVenster.Tekst(kg)),
            new Veld("n", "Node", doel ?? _t.NodeNames[0], _t.NodeNames.ToArray()),
            new Veld("w", "Remove other loads", "yes", Veld.JaNee),
        }, "Puts the test mass as a downward point load on one node. Self-weight, safety and dynamic factors are set under Settings.");
        if (r is null) return;
        try
        {
            double F = -InvoerVenster.Getal(r["kg"]) * 9.81 / 1000.0;
            Snapshot();
            if (r["w"] == "yes") _t.Loads.Clear();
            if (_t.Dim == 2) _t.AddLoad(r["n"], 0, F); else _t.AddLoad(r["n"], 0, 0, F);
            NaWijziging($"Test load {r["kg"]} kg on {r["n"]}");
            Oplossen(stil: true);
        }
        catch (FormatException) { }
    }

    void DlgKnoopBewerken(string knoop)
    {
        if (!_t.HasNode(knoop)) return;
        var p = _t.P(knoop);
        var velden = new List<Veld> { new("x", "x [mm]", Mm(p.X)), new("y", "y [mm]", Mm(p.Y)) };
        if (_t.Dim == 3) velden.Add(new Veld("z", "z [mm] (height)", Mm(p.Z)));
        var r = InvoerVenster.Vraag(this, $"Node {knoop}", velden);
        if (r is null) return;
        try
        {
            var q = new Vec3(InvoerVenster.Getal(r["x"]) / 1000, InvoerVenster.Getal(r["y"]) / 1000, _t.Dim == 3 ? InvoerVenster.Getal(r["z"]) / 1000 : 0.0);
            Snapshot();
            _t.MoveNode(knoop, q);
            NaWijziging($"Node {knoop} moved");
        }
        catch (FormatException)
        {
            Dlg.Show(this, "Enter numbers.", "Node", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    void DlgKnoopToevoegen()
    {
        var velden = new List<Veld> { new("naam", "Name", _t.NewNodeName()), new("x", "x [mm]", "0"), new("y", "y [mm]", "0") };
        if (_t.Dim == 3) velden.Add(new Veld("z", "z [mm] (height)", "0"));
        var r = InvoerVenster.Vraag(this, "Add node", velden);
        if (r is null) return;
        try
        {
            string naam = r["naam"].Trim();
            if (naam.Length == 0 || _t.HasNode(naam)) throw new FormatException("name");
            double x = InvoerVenster.Getal(r["x"]) / 1000, y = InvoerVenster.Getal(r["y"]) / 1000;
            double z = _t.Dim == 3 ? InvoerVenster.Getal(r["z"]) / 1000 : 0.0;
            Snapshot();
            _t.AddNode(naam, x, y, z);
            NaWijziging($"Node {naam} added");
        }
        catch (FormatException)
        {
            Dlg.Show(this, "Enter a new (unique) name and numbers.", "Add node", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    void DlgStaafToevoegen()
    {
        if (_t.NodeCount < 2) { _status.Text = "At least two nodes first"; return; }
        var namen = _t.NodeNames.ToArray();
        var r = InvoerVenster.Vraag(this, "Add member", new[] { new Veld("a", "From node", namen[0], namen), new Veld("b", "To node", namen[1], namen) });
        if (r is null) return;
        Snapshot();
        if (_t.AddMember(r["a"], r["b"])) NaWijziging($"Member {r["a"]}-{r["b"]} added");
        else { _undo.RemoveAt(_undo.Count - 1); _status.Text = "That member already exists or has zero length"; }
    }

    void VerwijderSelectie()
    {
        if (_canvas.HasMultiSelection)
        {
            var ns = _canvas.SelectedNodes.Where(_t.HasNode).ToList();
            var ms = _canvas.SelectedMembers.Where(m => _t.FindMember(m.A, m.B) is not null).ToList();
            if (ns.Count + ms.Count == 0) { _canvas.ClearSelection(); return; }
            Snapshot();
            if (_canvas.Symmetry)
            {
                foreach (var x in ns.ToList()) if (_canvas.MirrorOf(x) is string mi && !ns.Contains(mi)) ns.Add(mi);
                foreach (var m in ms.ToList())
                    if (_canvas.MirrorOf(m.A) is string a && _canvas.MirrorOf(m.B) is string b && _t.FindMember(a, b) is Member mm && !ms.Contains(mm)) ms.Add(mm);
            }
            int voor = _t.Members.Count();
            foreach (var m in ms) if (_t.FindMember(m.A, m.B) is Member f) _t.RemoveMember(f);
            foreach (var x in ns) if (_t.HasNode(x)) _t.RemoveNode(x);
            _canvas.ClearSelection();
            NaWijziging($"{ns.Count} nodes and {voor - _t.Members.Count()} members deleted");
            return;
        }
        if (_canvas.SelectedNode is string n && _t.HasNode(n))
        {
            Snapshot();
            var mir = _canvas.Symmetry ? _canvas.MirrorOf(n) : null;
            _t.RemoveNode(n);
            if (mir is not null && mir != n) _t.RemoveNode(mir);
            _canvas.ClearSelection();
            NaWijziging($"Node {n} deleted");
        }
        else if (_canvas.SelectedMember is Member m)
        {
            Snapshot();
            if (_canvas.Symmetry && _canvas.MirrorOf(m.A) is string a && _canvas.MirrorOf(m.B) is string b && _t.FindMember(a, b) is Member mm && mm != m) _t.RemoveMember(mm);
            _t.RemoveMember(m);
            _canvas.ClearSelection();
            NaWijziging($"Member {m} deleted");
        }
    }

    void DlgTitel()
    {
        var r = InvoerVenster.Vraag(this, "Title", new[] { new Veld("t", "Title of the model", _t.Title) });
        if (r is null) return;
        Snapshot();
        _t.Title = r["t"];
        NaWijziging("Title changed");
    }

    void DlgGenerator() => DlgGenerator(null);

    void DlgGenerator(string? type)
    {
        bool project = _t.Eisen is not null;
        var r = InvoerVenster.Vraag(this, "Truss generator", new[]
        {
            new Veld("type", "Truss type", type ?? "Pratt", Generators.Types),
            new Veld("span", "Span [mm]", project ? "1000" : "1200"), new Veld("h", "Height [mm]", "200"),
            new Veld("v", "Number of panels", "4"), new Veld("kg", "Total load [kg] (spread over the loaded nodes)", "70"),
            new Veld("x0", "Start at x [mm]", project ? "100" : "0"), new Veld("y0", "Bottom chord at y [mm]", project ? "960" : "0"),
            new Veld("eis", "Keep the project requirements of the current model", project ? "yes" : "no", Veld.JaNee),
        }, "Generates a parametric truss. Warren, Modified Warren, Pratt, Howe and K-truss load the top chord; Fink loads the rafters; the arch takes one central load.");
        if (r is null || !MagWeggooien()) return;
        try
        {
            double span = InvoerVenster.Getal(r["span"]) / 1000, h = InvoerVenster.Getal(r["h"]) / 1000, kg = InvoerVenster.Getal(r["kg"]);
            int v = (int)InvoerVenster.Getal(r["v"]);
            if (v < 1 || span <= 0 || h <= 0) throw new FormatException();
            var t = Generators.Make(r["type"], span, h, v, 1.0);
            double n = Math.Max(1, t.Loads.Count);
            foreach (var k in t.Loads.Keys.ToList()) t.AddLoad(k, 0, -kg * 9.81 / 1000 / n);
            double x0 = InvoerVenster.Getal(r["x0"]) / 1000, y0 = InvoerVenster.Getal(r["y0"]) / 1000;
            foreach (var kv in t.Nodes.ToList()) t.MoveNode(kv.Key, kv.Value + new Vec3(x0, y0, 0));
            if (r["eis"] == "yes" && _t.Eisen is not null) t.Eisen = _t.Eisen.Clone();
            ZetModel(t, null, $"{r["type"]} generated");
            _gewijzigd = true;
            VerbergWelkom();
            Oplossen(stil: true);
        }
        catch (FormatException)
        {
            Dlg.Show(this, "Enter valid numbers (panels at least 1).", "Truss generator", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    void Sneltoetsen()
    {
        if (Lang.Dutch)
        {
            MessageBox.Show(this,
                "F5  oplossen                    F6  profielen optimaliseren\n" +
                "F3  2D / 3D                     F  alles in beeld\n" +
                "A  autostaven                   M  symmetrie aan / uit\n" +
                "Ctrl+N  nieuw    Ctrl+O  openen    Ctrl+S  opslaan\n" +
                "Ctrl+Z  ongedaan    Ctrl+Y  opnieuw\n" +
                "Del  selectie verwijderen       Esc  stoppen / selecteren\n" +
                "Shift tijdens het tekenen van een staaf: stappen van 15°\n\n" +
                "Muis: wieltje = zoomen rond de muis, rechter- of middelste knop slepen = schuiven.\n" +
                "3D: links slepen = draaien, rechts = zoomen, midden = schuiven.",
                "Sneltoetsen", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        MessageBox.Show(this,
            "F5  solve                      F6  optimize profiles\n" +
            "F3  2D / 3D                     F  fit all\n" +
            "A  auto members                 M  symmetry on / off\n" +
            "Ctrl+N  new     Ctrl+O  open     Ctrl+S  save\n" +
            "Ctrl+Z  undo    Ctrl+Y  redo\n" +
            "Del  delete selection           Esc  stop / select\n" +
            "Shift while drawing a member: 15° steps\n\n" +
            "Mouse: wheel = zoom around the mouse, right or middle button drag = pan.\n" +
            "3D: left drag = rotate, right = zoom, middle = pan.",
            "Keyboard shortcuts", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    void Over()
    {
        if (Lang.Dutch)
        {
            MessageBox.Show(this,
                $"{AppInfo.Naam} {AppInfo.Versie}\n{Lang.T(AppInfo.Ondertitel)}\n\n" +
                "Berekening: knopenmethode en stijfheidsmethode met de echte EA van elk profiel, eigen gewicht, veiligheids- en dynamische factor.\n" +
                "Staaftoets (EN 1993-1-1 / -1-3, EN 1999-1-1): vloeien, netto doorsnede, knik, wringknik en buig-wringknik, " +
                "plooien en excentriciteit in de knoop; bouten op afschuiving en stuik.\n" +
                "Optimalisatie: lichtste profiel per staaf over staal en aluminium en de vormen strip, L, U, koker, 2L, 2U, binnen de beschikbare platen.\n" +
                "Bestanden: .vwp (uitwisselbaar met VakwerkFBD), STEP voor SolidWorks, rekenverslag, stuklijst en snijlijst.",
                $"Over {AppInfo.Naam}", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        MessageBox.Show(this,
            $"{AppInfo.Naam} {AppInfo.Versie}\n{AppInfo.Ondertitel}\n\n" +
            "Analysis: method of joints and stiffness method with the real EA of every profile, self-weight, safety and dynamic factors.\n" +
            "Member check (EN 1993-1-1 / -1-3, EN 1999-1-1): yielding, net section, flexural, torsional and flexural-torsional buckling, " +
            "local plate buckling and joint eccentricity; bolts in shear and bearing.\n" +
            "Optimizer: lightest profile per member over steel and aluminium and the shapes strip, L, U, box, 2L, 2U, within the available sheets.\n" +
            "Files: .vwp (compatible with VakwerkFBD), STEP for SolidWorks, calculation report, bill of materials and cutting list.",
            $"About {AppInfo.Naam}", MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
