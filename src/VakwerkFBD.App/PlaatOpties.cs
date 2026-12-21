using System.Globalization;
using System.Windows;
using VakwerkFBD.Core.Design;

namespace VakwerkFBD.App;

/// <summary>Sheet options of the project booklet, shared by the main window and the simulation lab.</summary>
public static class PlaatOpties
{
    public static readonly string[] StaalKeuzes = { "1 or 1.5 mm (choose the best)", "1 mm", "1.5 mm" };
    public static readonly string[] AluKeuzes = { "1, 1.5 or 2 mm (choose the best)", "1 mm", "1.5 mm", "2 mm" };

    public static string StaalTekst(OptimizerSettings o) => o.SteelThicknesses.Length == 1 ? $"{G(o.SteelThicknesses[0])} mm" : StaalKeuzes[0];
    public static string AluTekst(OptimizerSettings o) => o.AluThicknesses.Length == 1 ? $"{G(o.AluThicknesses[0])} mm" : AluKeuzes[0];

    public static void ZetStaal(OptimizerSettings o, string keuze) =>
        o.SteelThicknesses = keuze == StaalKeuzes[0] ? (double[])SheetPresets.SteelThicknesses.Clone() : new[] { Dikte(keuze) };

    public static void ZetAlu(OptimizerSettings o, string keuze) =>
        o.AluThicknesses = keuze == AluKeuzes[0] ? (double[])SheetPresets.AluThicknesses.Clone() : new[] { Dikte(keuze) };

    static double Dikte(string s) => double.Parse(s.Split(' ')[0], CultureInfo.InvariantCulture);
    static string G(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>One line: sheets, thicknesses and what one sheet weighs.</summary>
    public static string Samenvatting(OptimizerSettings o)
    {
        var s = o.Sheets;
        string Dk(double[] t) => string.Join(" / ", t.Select(G));
        string perPlaat = Lang.T("kg per sheet");
        return $"{Lang.T("Steel")} DC01: {s.SteelSheets} × {G(s.SteelLength)} × {G(s.SteelWidth)} mm, {Dk(o.SteelThicknesses)} mm " +
               $"({SheetPresets.SheetMass(s, false, o.SteelThicknesses.Max()).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)} {perPlaat})  ·  " +
               $"{Lang.T("Aluminium")} 1050A: {s.AluSheets} × {G(s.AluLength)} × {G(s.AluWidth)} mm, {Dk(o.AluThicknesses)} mm " +
               $"({SheetPresets.SheetMass(s, true, o.AluThicknesses.Max()).ToString("0.00", System.Globalization.CultureInfo.CurrentCulture)} {perPlaat})" +
               (s.IncludeGussets ? "  ·  " + Lang.T("gusset plates (if used) cut from the sheets") : "");
    }

    /// <summary>Full sheet dialog: booklet preset, sizes, number of sheets, thicknesses, cutting rules.</summary>
    public static bool Dialoog(Window owner, OptimizerSettings o)
    {
        var s = o.Sheets;
        var r = InvoerVenster.Vraag(owner, "Sheets (project booklet)", new[]
        {
            new Veld("preset", "Sheets", s.Preset, SheetPresets.Names),
            new Veld("st", "Steel DC01 thickness", StaalTekst(o), StaalKeuzes),
            new Veld("at", "Aluminium 1050A thickness", AluTekst(o), AluKeuzes),
            new Veld("sl", "Custom: steel sheet length [mm]", G(s.SteelLength)), new Veld("sw", "Custom: steel sheet width [mm]", G(s.SteelWidth)),
            new Veld("sn", "Custom: number of steel sheets", s.SteelSheets.ToString(CultureInfo.InvariantCulture)),
            new Veld("al", "Custom: aluminium sheet length [mm]", G(s.AluLength)), new Veld("aw", "Custom: aluminium sheet width [mm]", G(s.AluWidth)),
            new Veld("an", "Custom: number of aluminium sheets", s.AluSheets.ToString(CultureInfo.InvariantCulture)),
            new Veld("fit", "The design must fit on these sheets", o.RespectSheets ? "yes" : "no", Veld.JaNee),
            new Veld("g", "Cut the gusset plates from the sheets too", s.IncludeGussets ? "yes" : "no", Veld.JaNee),
            new Veld("k", "Cutting loss between strips [mm]", G(s.Kerf)),
            new Veld("ms", "Longest strip the shear can cut [mm]", G(s.MaxStrip)),
        }, "Project booklet SEM1: per group one sheet of steel and one of aluminium (possibly a third), 1000 × 500 mm ± 10 mm. " +
           "Steel DC01 comes in 1 or 1.5 mm, aluminium 1050A-H14 in 1, 1.5 or 2 mm; each sheet has one thickness, so 'choose the best' tries every " +
           "combination and keeps the lightest design that fits. The sizes below are only used with 'Custom sizes'.");
        if (r is null) return false;
        try
        {
            ZetStaal(o, r["st"]);
            ZetAlu(o, r["at"]);
            if (r["preset"] == SheetPresets.Custom)
            {
                s.SteelLength = InvoerVenster.Getal(r["sl"]); s.SteelWidth = InvoerVenster.Getal(r["sw"]); s.SteelSheets = Math.Max(0, (int)InvoerVenster.Getal(r["sn"]));
                s.AluLength = InvoerVenster.Getal(r["al"]); s.AluWidth = InvoerVenster.Getal(r["aw"]); s.AluSheets = Math.Max(0, (int)InvoerVenster.Getal(r["an"]));
            }
            SheetPresets.Apply(s, r["preset"]);
            o.RespectSheets = r["fit"] == "yes";
            s.IncludeGussets = r["g"] == "yes";
            s.Kerf = InvoerVenster.Getal(r["k"]);
            s.MaxStrip = InvoerVenster.Getal(r["ms"]);
            return true;
        }
        catch (FormatException)
        {
            Dlg.Show(owner, "Enter valid numbers.", "Sheets", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }
}
