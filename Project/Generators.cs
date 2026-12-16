using VakwerkFBD.Core.Model;

namespace VakwerkFBD.Core.Project;

/// <summary>Parametric truss generators (m, kN). Node names: B = bottom chord, T = top chord, S = support.</summary>
public static class Generators
{
    public static readonly string[] Types = { "Warren", "Modified Warren", "Pratt", "Howe", "K-truss", "Fink", "Arch (parabolic)" };

    public static Truss Make(string type, double span, double height, int panels, double loadPerNode) => type switch
    {
        "Warren" => Rename(Templates.Warren(span, height, panels, loadPerNode)),
        "Modified Warren" => ModifiedWarren(span, height, panels, loadPerNode),
        "Pratt" => Rename(Templates.Pratt(span, height, panels, loadPerNode)),
        "Howe" => Rename(Templates.Howe(span, height, panels, loadPerNode)),
        "K-truss" => KTruss(span, height, Math.Max(2, panels), loadPerNode),
        "Fink" => Fink(span, height, loadPerNode),
        "Arch (parabolic)" => Arch(span, height, Math.Max(2, panels), loadPerNode),
        _ => throw new ArgumentException($"Unknown truss type: {type}"),
    };

    /// <summary>Old template names (O = onder, B = boven) to B = bottom, T = top.</summary>
    static Truss Rename(Truss t)
    {
        var map = new Dictionary<string, string>();
        foreach (var n in t.NodeNames)
            map[n] = n.StartsWith("O") ? "B" + n[1..] : n.StartsWith("B") ? "T" + n[1..] : n;
        t.RenameNodes(map);
        return t;
    }

    static void Pin(Truss t, string left, string right)
    {
        t.AddSupport(left, "scharnier");
        t.AddSupport(right, "rol-horizontaal");
    }

    public static Truss ModifiedWarren(double span, double h, int v, double q)
    {
        var t = new Truss(2) { Title = $"Modified Warren truss {span:0.##} m" };
        v = Math.Max(2, v);
        double dx = span / v;
        for (int i = 0; i <= v; i++) { t.AddNode($"B{i + 1}", i * dx, 0); t.AddNode($"T{i + 1}", i * dx, h); }
        for (int i = 0; i < v; i++) { t.AddMember($"B{i + 1}", $"B{i + 2}"); t.AddMember($"T{i + 1}", $"T{i + 2}"); }
        for (int i = 0; i <= v; i++) t.AddMember($"B{i + 1}", $"T{i + 1}");
        for (int i = 0; i < v; i++)
            if (i % 2 == 0) t.AddMember($"B{i + 1}", $"T{i + 2}"); else t.AddMember($"T{i + 1}", $"B{i + 2}");
        Pin(t, "B1", $"B{v + 1}");
        for (int i = 1; i < v; i++) t.AddLoad($"T{i + 1}", 0, -q);
        return t;
    }

    public static Truss KTruss(double span, double h, int v, double q)
    {
        var t = new Truss(2) { Title = $"K-truss {span:0.##} m" };
        double dx = span / v;
        for (int i = 0; i <= v; i++)
        {
            t.AddNode($"B{i + 1}", i * dx, 0);
            t.AddNode($"T{i + 1}", i * dx, h);
            if (i > 0 && i < v) t.AddNode($"M{i + 1}", i * dx, h / 2);
        }
        for (int i = 0; i < v; i++) { t.AddMember($"B{i + 1}", $"B{i + 2}"); t.AddMember($"T{i + 1}", $"T{i + 2}"); }
        t.AddMember("B1", "T1");
        t.AddMember($"B{v + 1}", $"T{v + 1}");
        double mid = v / 2.0;
        for (int i = 1; i < v; i++)
        {
            t.AddMember($"B{i + 1}", $"M{i + 1}");
            t.AddMember($"M{i + 1}", $"T{i + 1}");
            // the K: both diagonals point to the panel point nearer the supports
            string nb = i <= mid ? $"{i}" : $"{i + 2}";
            t.AddMember($"M{i + 1}", $"B{nb}");
            t.AddMember($"M{i + 1}", $"T{nb}");
        }
        if (v % 2 == 0)
        {
            // centre panel point: tie the middle vertical to both sides
            int c = v / 2 + 1;
            t.AddMember($"M{c}", $"B{c + 1}");
        }
        Pin(t, "B1", $"B{v + 1}");
        for (int i = 1; i < v; i++) t.AddLoad($"T{i + 1}", 0, -q);
        AutoMembers.Apply(t, minimal: true);          // closes the centre panel when the number of panels is odd
        return t;
    }

    public static Truss Fink(double span, double h, double q)
    {
        var t = new Truss(2) { Title = $"Fink roof truss {span:0.##} m" };
        t.AddNode("S1", 0, 0);
        t.AddNode("B1", span / 3, 0);
        t.AddNode("B2", 2 * span / 3, 0);
        t.AddNode("S2", span, 0);
        t.AddNode("T1", span / 4, h / 2);
        t.AddNode("T2", span / 2, h);
        t.AddNode("T3", 3 * span / 4, h / 2);
        foreach (var (a, b) in new[] { ("S1", "B1"), ("B1", "B2"), ("B2", "S2"), ("S1", "T1"), ("T1", "T2"), ("T2", "T3"), ("T3", "S2"),
                                       ("T1", "B1"), ("B1", "T2"), ("T2", "B2"), ("B2", "T3") })
            t.AddMember(a, b);
        Pin(t, "S1", "S2");
        foreach (var n in new[] { "T1", "T2", "T3" }) t.AddLoad(n, 0, -q);
        return t;
    }

    /// <summary>Polygonal arch-shaped truss (top chord on a parabola), a light option for a central point load.</summary>
    public static Truss Arch(double span, double h, int v, double q)
    {
        var t = new Truss(2) { Title = $"Arch truss {span:0.##} m" };
        double dx = span / v;
        for (int i = 0; i <= v; i++)
        {
            double x = i * dx, s = x / span;
            t.AddNode($"B{i + 1}", x, 0);
            if (i > 0 && i < v) t.AddNode($"T{i + 1}", x, 4 * h * s * (1 - s));
        }
        string Top(int i) => i == 0 || i == v ? $"B{i + 1}" : $"T{i + 1}";
        for (int i = 0; i < v; i++) { t.AddMember($"B{i + 1}", $"B{i + 2}"); t.AddMember(Top(i), Top(i + 1)); }
        for (int i = 1; i < v; i++) t.AddMember($"B{i + 1}", $"T{i + 1}");
        double mid = v / 2.0;
        for (int i = 1; i < v - 1; i++)
            if (i < mid) t.AddMember($"T{i + 1}", $"B{i + 2}"); else t.AddMember($"B{i + 1}", $"T{i + 2}");
        Pin(t, "B1", $"B{v + 1}");
        t.AddLoad($"B{v / 2 + 1}", 0, -q);
        AutoMembers.Apply(t, minimal: true);
        return t;
    }
}
