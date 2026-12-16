using System.Text.Json;
using System.Windows;
using VakwerkFBD.Core.Project;

namespace VakwerkFBD.App;

/// <summary>Your own project requirements: every dimension of the test rig, the test load and the rules (both metals, longest
/// member). Used by the editor (Requirements > Edit dimensions) and by the Simulation lab (Edit requirements).</summary>
public static class EisenDialoog
{
    /// <summary>Edits a copy of <paramref name="e"/>; returns the changed copy, or null when cancelled.</summary>
    public static Requirements? Bewerk(Window owner, Requirements e0)
    {
        var e = e0.Clone();
        var velden = new List<Veld>();
        var zetters = new Dictionary<string, Action<string>>();
        void Getal(string key, string label, double waarde, Action<double> zet)
        {
            velden.Add(new Veld(key, label, InvoerVenster.Tekst(waarde)));
            zetters[key] = s => zet(InvoerVenster.Getal(s));
        }
        void M(string key, string label, double waardeM, Action<double> zet) => Getal(key, label, Math.Round(waardeM * 1000, 1), v => zet(v / 1000.0));
        void JaNee(string key, string label, bool waarde, Action<bool> zet)
        {
            velden.Add(new Veld(key, label, waarde ? "yes" : "no", Veld.JaNee));
            zetters[key] = s => zet(s == "yes");
        }

        Getal("massa", "Test load [kg]", e.Massa, v => e.Massa = v);
        Getal("doorzak", "Max. deflection [mm]", e.DoorzakMax, v => e.DoorzakMax = v);
        M("pb", "Pallet width [mm]", e.Pallet.Breedte, v => e.Pallet.Breedte = v);
        M("pd", "Pallet depth [mm]", e.Pallet.Diepte, v => e.Pallet.Diepte = v);
        M("bx0", "Build space left [mm]", e.Bouwruimte.X0, v => e.Bouwruimte.X0 = v);
        M("bx1", "Build space right [mm]", e.Bouwruimte.X1, v => e.Bouwruimte.X1 = v);
        M("bh", "Maximum height [mm]", e.Bouwruimte.YMax, v => e.Bouwruimte.YMax = v);
        for (int i = 0; i < e.VrijeRuimtes.Count; i++)
        {
            var r = e.VrijeRuimtes[i];
            M($"v{i}x0", $"{r.Naam}: left [mm]", r.X0, v => r.X0 = v);
            M($"v{i}x1", $"{r.Naam}: right [mm]", r.X1, v => r.X1 = v);
            M($"v{i}y0", $"{r.Naam}: bottom [mm]", r.Y0, v => r.Y0 = v);
            M($"v{i}y1", $"{r.Naam}: top [mm]", r.Y1, v => r.Y1 = v);
        }
        for (int i = 0; i < e.Cirkels.Count; i++)
        {
            var c = e.Cirkels[i];
            M($"c{i}x", $"{c.Naam}: centre x [mm]", c.X, v => c.X = v);
            M($"c{i}y", $"{c.Naam}: centre height [mm]", c.Y, v => c.Y = v);
            M($"c{i}d", $"{c.Naam}: diameter [mm]", c.D, v => c.D = v);
        }
        for (int i = 0; i < e.Grondplaten.Count; i++)
        {
            var g = e.Grondplaten[i];
            M($"g{i}x0", $"{g.Naam}: from [mm]", g.X0, v => g.X0 = v);
            M($"g{i}x1", $"{g.Naam}: to [mm]", g.X1, v => g.X1 = v);
        }
        M("lx", "Load point: x [mm]", e.Lastpunt.X, v => e.Lastpunt.X = v);
        M("ldx", "Load point: tolerance x [mm]", e.Lastpunt.Dx, v => e.Lastpunt.Dx = v);
        M("ly", "Load point: minimum height [mm]", e.Lastpunt.YMin, v => e.Lastpunt.YMin = v);
        M("lyx", "Load point: maximum height [mm] (0 = none)", e.Lastpunt.YMax, v => e.Lastpunt.YMax = v);
        JaNee("beide", "Must use steel and aluminium", e.BothMetals, v => e.BothMetals = v);
        M("maxst", "Longest member, one strip [mm] (0 = no limit, longer members spliced)", e.MaxStaaf, v => e.MaxStaaf = Math.Max(0, v));

        var res = InvoerVenster.Vraag(owner, Lang.T("Project requirements") + $" {e.Project}", velden,
            Lang.T("Dimensions in mm, from the left edge and the top of the pallet.") + " " + string.Join(" ", e.Aannames.Select(Lang.T)));
        if (res is null) return null;
        try
        {
            foreach (var kv in res) zetters[kv.Key](kv.Value);
        }
        catch (FormatException)
        {
            Dlg.Show(owner, "Enter a number everywhere.", "Project requirements", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        if (e.Bouwruimte.X1 <= e.Bouwruimte.X0 || e.Bouwruimte.YMax <= 0 || e.Massa <= 0)
        {
            Dlg.Show(owner, "The build space must have a width and a height, and the test load must be more than 0 kg.", "Project requirements",
                     MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        return e;
    }

    /// <summary>True when these requirements differ from the booklet's for their project.</summary>
    public static bool Gewijzigd(Requirements e)
    {
        if (!Requirements.ProjectNames.Contains(e.Project)) return true;
        return JsonSerializer.Serialize(e) != JsonSerializer.Serialize(Requirements.Default(e.Project));
    }
}
