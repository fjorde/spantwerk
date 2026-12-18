namespace VakwerkFBD.Core.Model;

/// <summary>Readable names for members and nodes.
/// Members get a role prefix and a number in reading order (left to right):
/// TC = top chord, BC = bottom chord, V = vertical, D = diagonal, LG = support leg,
/// and in 3D also C = chord, P = purlin (between truss planes), X = cross bracing.</summary>
public static class Naming
{
    public static readonly IReadOnlyDictionary<string, string> RoleNames = new Dictionary<string, string>
    {
        ["TC"] = "top chord", ["BC"] = "bottom chord", ["V"] = "vertical", ["D"] = "diagonal", ["LG"] = "support leg",
        ["C"] = "chord", ["P"] = "purlin", ["X"] = "bracing", ["H"] = "tube holder",
    };

    /// <summary>Orders labels like "D2" before "D10": letters, then the number, then the rest.</summary>
    public static readonly IComparer<string> Natural = Comparer<string>.Create((a, b) =>
    {
        static (string, long, string) K(string s)
        {
            int i = 0;
            while (i < s.Length && !char.IsDigit(s[i])) i++;
            int j = i;
            while (j < s.Length && char.IsDigit(s[j])) j++;
            long n = j > i && j - i < 18 ? long.Parse(s[i..j]) : -1;
            return (s[..i], n, s[j..]);
        }
        var (pa, na, ra) = K(a ?? "");
        var (pb, nb, rb) = K(b ?? "");
        int c = string.CompareOrdinal(pa, pb);
        if (c != 0) return c;
        c = na.CompareTo(nb);
        return c != 0 ? c : string.CompareOrdinal(ra, rb);
    });

    const double Tol = 1e-6;

    /// <summary>A node just under a round load shape (the saddle the KUBO heating element rests on), found by position so it
    /// survives renaming.</summary>
    public static bool UnderTube(Truss t, string n)
    {
        if (t.Eisen is not { Cirkels.Count: > 0 } e) return false;
        var p = t.P(n);
        double x = p.X, y = t.Dim == 3 ? p.Z : p.Y;
        return e.Cirkels.Any(c => y < c.Y && Math.Abs(x - c.X) < 0.01 && Math.Sqrt((x - c.X) * (x - c.X) + (y - c.Y) * (y - c.Y)) < c.D / 2 + 0.015);
    }

    /// <summary>Role code of every member (see <see cref="RoleNames"/>).</summary>
    public static Dictionary<Member, string> Roles(Truss t)
    {
        var uit = new Dictionary<Member, string>();
        var houder = t.NodeNames.Where(n => UnderTube(t, n)).ToHashSet();
        if (t.Dim == 2)
        {
            var (boven, onder) = Spanten3D.BovenOnder(t);
            var top = new HashSet<string>(boven);
            var bot = new HashSet<string>(onder);
            foreach (var m in t.Members)
            {
                var a = t.P(m.A);
                var b = t.P(m.B);
                bool vert = Math.Abs(a.X - b.X) < Tol;
                bool hor = Math.Abs(a.Y - b.Y) < Tol;
                bool sup = t.SupportsByNode.ContainsKey(m.A) ^ t.SupportsByNode.ContainsKey(m.B);
                string r;
                if (houder.Contains(m.A) || houder.Contains(m.B)) r = "H";
                else if (!vert && top.Contains(m.A) && top.Contains(m.B) && !(bot.Contains(m.A) && bot.Contains(m.B))) r = "TC";
                else if (!vert && bot.Contains(m.A) && bot.Contains(m.B)) r = "BC";
                else if (sup && !hor) r = "LG";
                else if (vert) r = "V";
                else r = "D";
                uit[m] = r;
            }
            return uit;
        }
        foreach (var m in t.Members)
        {
            var a = t.P(m.A);
            var b = t.P(m.B);
            double dx = Math.Abs(a.X - b.X), dy = Math.Abs(a.Y - b.Y), dz = Math.Abs(a.Z - b.Z);
            bool sup = t.SupportsByNode.ContainsKey(m.A) ^ t.SupportsByNode.ContainsKey(m.B);
            string r;
            if ((houder.Contains(m.A) || houder.Contains(m.B)) && dy < Tol) r = "H";
            else if (dy > Tol && dx < Tol && dz < Tol) r = "P";
            else if (dy > Tol) r = "X";
            else if (sup && dz > Tol) r = "LG";
            else if (dx < Tol) r = "V";
            else if (dz < Tol) r = "C";
            else r = "D";
            uit[m] = r;
        }
        return uit;
    }

    /// <summary>Label per member, e.g. "TC1", "D4", numbered per role in reading order.</summary>
    public static Dictionary<Member, string> MemberLabels(Truss t)
    {
        var rollen = Roles(t);
        var uit = new Dictionary<Member, string>();
        foreach (var g in rollen.GroupBy(kv => kv.Value))
        {
            int i = 1;
            // 2D: reading order (x, then height); 3D: truss plane (y) first
            var orde = t.Dim == 2
                ? g.OrderBy(kv => Math.Round(Mid(t, kv.Key).X, 6)).ThenBy(kv => Mid(t, kv.Key).Y)
                : g.OrderBy(kv => Math.Round(Mid(t, kv.Key).Y, 6)).ThenBy(kv => Math.Round(Mid(t, kv.Key).X, 6)).ThenBy(kv => Mid(t, kv.Key).Z);
            foreach (var kv in orde) uit[kv.Key] = g.Key + i++;
        }
        return uit;
    }

    static Vec3 Mid(Truss t, Member m) => (t.P(m.A) + t.P(m.B)) * 0.5;

    /// <summary>Proposed logical node names (old -> new): S = support, T = top chord, B = bottom chord, N = other,
    /// numbered left to right. In 3D: S and N, ordered by truss plane (y), then x, then height.</summary>
    public static Dictionary<string, string> LogicalNodeNames(Truss t)
    {
        var map = new Dictionary<string, string>();
        var tel = new Dictionary<string, int>();
        string Next(string p) { tel[p] = tel.TryGetValue(p, out var i) ? i + 1 : 1; return p + tel[p]; }
        if (t.Dim == 2)
        {
            var (boven, onder) = Spanten3D.BovenOnder(t);
            var top = new HashSet<string>(boven);
            var bot = new HashSet<string>(onder);
            var verbonden = new HashSet<string>(t.Members.SelectMany(m => new[] { m.A, m.B }));
            foreach (var kv in t.Nodes.OrderBy(kv => Math.Round(kv.Value.X, 6)).ThenBy(kv => kv.Value.Y))
            {
                string n = kv.Key, p;
                if (t.SupportsByNode.ContainsKey(n)) p = "S";
                else if (!verbonden.Contains(n)) p = "N";
                else if (top.Contains(n) && !bot.Contains(n)) p = "T";
                else if (bot.Contains(n) && !top.Contains(n)) p = "B";
                else p = "N";
                map[n] = Next(p);
            }
        }
        else
        {
            foreach (var kv in t.Nodes.OrderBy(kv => Math.Round(kv.Value.Y, 6)).ThenBy(kv => Math.Round(kv.Value.X, 6)).ThenBy(kv => kv.Value.Z))
                map[kv.Key] = Next(t.SupportsByNode.ContainsKey(kv.Key) ? "S" : "N");
        }
        return map;
    }
}
