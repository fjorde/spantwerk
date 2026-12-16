using System.Text.Json.Nodes;
using VakwerkFBD.Core.Project;

namespace VakwerkFBD.Core.Model;

public readonly record struct Member(string A, string B)
{
    public bool Has(string n) => A == n || B == n;
    public string Other(string n) => A == n ? B : A;
    public override string ToString() => $"{A}-{B}";
}

public record Determinacy(int Members, int Reactions, int Nodes, int Equations, int Degree, string Text);

/// <summary>Vakwerkmodel: knopen (volgorde blijft bewaard), staven, opleggingen, belastingen [kN] en profielen.</summary>
public class Truss
{
    public const double Tol = 1e-9;

    public int Dim { get; set; }
    public string Title { get; set; } = "Vakwerk";
    public string ForceUnit { get; set; } = "kN";

    readonly List<string> _order = new();
    readonly Dictionary<string, Vec3> _nodes = new();

    public List<Member> Members { get; } = new();
    public Dictionary<string, string> SupportsByNode { get; } = new();
    public Dictionary<string, Vec3> Loads { get; } = new();
    public Dictionary<Member, string> Profiles { get; } = new();

    /// <summary>Projecteisen (KUBO / Octatube / Mammoet) of null.</summary>
    public Requirements? Eisen { get; set; }

    /// <summary>Velden uit het .vwp-bestand die deze versie (nog) niet kent, zoals lastgevallen of het testresultaat.
    /// Ze worden ongewijzigd weer opgeslagen, zodat de Python-versie niets kwijtraakt.</summary>
    public JsonObject? Extra { get; set; }

    public Truss(int dim = 2) { Dim = dim; }

    public IReadOnlyList<string> NodeNames => _order;
    public int NodeCount => _order.Count;
    public bool HasNode(string n) => _nodes.ContainsKey(n);
    public Vec3 P(string n) => _nodes[n];
    public IEnumerable<KeyValuePair<string, Vec3>> Nodes => _order.Select(n => new KeyValuePair<string, Vec3>(n, _nodes[n]));

    public void AddNode(string name, double x, double y, double z = 0.0)
    {
        if (!_nodes.ContainsKey(name)) _order.Add(name);
        _nodes[name] = new Vec3(x, y, z);
    }

    public void MoveNode(string name, Vec3 p)
    {
        if (_nodes.ContainsKey(name)) _nodes[name] = p;
    }

    public void RemoveNode(string name)
    {
        if (!_nodes.Remove(name)) return;
        _order.Remove(name);
        SupportsByNode.Remove(name);
        Loads.Remove(name);
        foreach (var m in Members.Where(m => m.Has(name)).ToList()) RemoveMember(m);
    }

    public string NewNodeName(string prefix = "N")
    {
        int i = 1;
        while (_nodes.ContainsKey(prefix + i)) i++;
        return prefix + i;
    }

    public double Length(string a, string b) => (P(b) - P(a)).Length;
    public double Length(Member m) => Length(m.A, m.B);
    public Vec3 Unit(string from, string to) => (P(to) - P(from)).Normalized();

    public bool AddMember(string a, string b)
    {
        if (a == b || !HasNode(a) || !HasNode(b)) return false;
        if (FindMember(a, b) is not null) return false;
        if (Length(a, b) < 1e-9) return false;
        Members.Add(new Member(a, b));
        return true;
    }

    public Member? FindMember(string a, string b)
    {
        foreach (var m in Members)
            if ((m.A == a && m.B == b) || (m.A == b && m.B == a)) return m;
        return null;
    }

    public void RemoveMember(Member m)
    {
        var f = FindMember(m.A, m.B);
        if (f is null) return;
        Members.Remove(f.Value);
        Profiles.Remove(f.Value);
    }

    public void AddSupport(string name, string type)
    {
        if (HasNode(name) && Supports.Table(Dim).ContainsKey(type)) SupportsByNode[name] = type;
    }

    public void AddLoad(string name, double fx = 0, double fy = 0, double fz = 0)
    {
        if (!HasNode(name)) return;
        if (Math.Abs(fx) < Tol && Math.Abs(fy) < Tol && Math.Abs(fz) < Tol) Loads.Remove(name);
        else Loads[name] = new Vec3(fx, fy, fz);
    }

    public int ReactionCount => SupportsByNode.Values.Sum(t => Supports.Directions(Dim, t).Length);

    public Determinacy GetDeterminacy()
    {
        int m = Members.Count, r = ReactionCount, n = NodeCount, eq = Dim * n, s = m + r - eq;
        string txt = n == 0 ? "Empty model"
            : s < 0 ? $"MECHANISM (under-determined), {-s} unknown(s) short"
            : s == 0 ? "Statically determinate"
            : $"Statically INdeterminate, degree {s}";
        return new Determinacy(m, r, n, eq, s, txt);
    }

    public (double x0, double x1, double y0, double y1, double z0, double z1) BBox()
    {
        if (NodeCount == 0) return (0, 1, 0, 1, 0, 1);
        var ps = _order.Select(n => _nodes[n]).ToList();
        return (ps.Min(p => p.X), ps.Max(p => p.X), ps.Min(p => p.Y), ps.Max(p => p.Y), ps.Min(p => p.Z), ps.Max(p => p.Z));
    }

    public double ModelSize()
    {
        var b = BBox();
        return Math.Max(Math.Max(b.x1 - b.x0, b.y1 - b.y0), Math.Max(b.z1 - b.z0, 1.0));
    }

    /// <summary>Waarschuwingen zoals in de Python-versie (dubbele knopen, losse knopen, geen opleggingen ...).</summary>
    public List<string> Validate()
    {
        var w = new List<string>();
        foreach (var g in _order.GroupBy(n => (Math.Round(_nodes[n].X, 6), Math.Round(_nodes[n].Y, 6), Math.Round(_nodes[n].Z, 6)))
                                .Where(g => g.Count() > 1))
            w.Add($"Nodes {string.Join(", ", g)} are at the same position");
        var verbonden = new HashSet<string>(Members.SelectMany(m => new[] { m.A, m.B }));
        var los = _order.Where(n => !verbonden.Contains(n)).ToList();
        if (los.Count > 0) w.Add("Loose node(s) without a member: " + string.Join(", ", los.OrderBy(x => x)));
        if (SupportsByNode.Count == 0) w.Add("No supports defined");
        if (Loads.Count == 0) w.Add("No loads defined (all member forces will be 0)");
        return w;
    }

    /// <summary>Rename nodes (old name -> new name) everywhere: members, supports, loads, profiles. Order is kept.</summary>
    public void RenameNodes(IReadOnlyDictionary<string, string> map)
    {
        string R(string n) => map.TryGetValue(n, out var x) ? x : n;
        var nieuw = _order.Select(R).ToList();
        if (nieuw.Distinct().Count() != nieuw.Count) throw new ArgumentException("Renaming would create duplicate node names.");
        var pos = _order.ToDictionary(n => R(n), n => _nodes[n]);
        _order.Clear();
        _order.AddRange(nieuw);
        _nodes.Clear();
        foreach (var kv in pos) _nodes[kv.Key] = kv.Value;
        var ms = Members.Select(m => new Member(R(m.A), R(m.B))).ToList();
        var prof = Profiles.ToDictionary(kv => new Member(R(kv.Key.A), R(kv.Key.B)), kv => kv.Value);
        Members.Clear();
        Members.AddRange(ms);
        Profiles.Clear();
        foreach (var kv in prof) Profiles[kv.Key] = kv.Value;
        var sup = SupportsByNode.ToDictionary(kv => R(kv.Key), kv => kv.Value);
        SupportsByNode.Clear();
        foreach (var kv in sup) SupportsByNode[kv.Key] = kv.Value;
        var lds = Loads.ToDictionary(kv => R(kv.Key), kv => kv.Value);
        Loads.Clear();
        foreach (var kv in lds) Loads[kv.Key] = kv.Value;
    }

    public Truss Clone()
    {
        var t = new Truss(Dim) { Title = Title, ForceUnit = ForceUnit, Eisen = Eisen?.Clone(), Extra = (JsonObject?)Extra?.DeepClone() };
        foreach (var n in _order) t.AddNode(n, _nodes[n].X, _nodes[n].Y, _nodes[n].Z);
        t.Members.AddRange(Members);
        foreach (var kv in SupportsByNode) t.SupportsByNode[kv.Key] = kv.Value;
        foreach (var kv in Loads) t.Loads[kv.Key] = kv.Value;
        foreach (var kv in Profiles) t.Profiles[kv.Key] = kv.Value;
        return t;
    }
}
