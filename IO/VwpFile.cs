using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using VakwerkFBD.Core.Model;
using VakwerkFBD.Core.Project;

namespace VakwerkFBD.Core.IO;

/// <summary>Lezen en schrijven van .vwp-projecten (JSON), uitwisselbaar met de Python-versie van VakwerkFBD.
/// Onbekende velden (lastgevallen, testresultaat ...) blijven bewaard.</summary>
public static class VwpFile
{
    public const string AppName = "VakwerkFBD";
    public const string Version = "4.0.0-csharp";

    static readonly string[] Known = { "app", "versie", "dim", "titel", "eenheid", "knopen", "staven", "opleggingen", "belastingen", "profielen", "projecteisen" };

    public static Truss Load(string path) => FromJson(File.ReadAllText(path));

    public static void Save(string path, Truss t) => File.WriteAllText(path, ToJson(t));

    static double Num(JsonNode? n) => n is null ? 0.0 : n.GetValueKind() == JsonValueKind.String
        ? double.Parse(n.GetValue<string>(), CultureInfo.InvariantCulture) : n.GetValue<double>();

    static Vec3 V3(JsonArray? a)
    {
        if (a is null) return Vec3.Zero;
        return new Vec3(a.Count > 0 ? Num(a[0]) : 0, a.Count > 1 ? Num(a[1]) : 0, a.Count > 2 ? Num(a[2]) : 0);
    }

    public static Truss FromJson(string json)
    {
        var root = JsonNode.Parse(json)?.AsObject() ?? throw new InvalidDataException("Not a valid project file.");
        var t = new Truss(root["dim"] is JsonNode d ? (int)Num(d) : 2)
        {
            Title = root["titel"]?.GetValue<string>() ?? "Vakwerk",
            ForceUnit = root["eenheid"]?.GetValue<string>() ?? "kN",
        };
        if (root["knopen"] is JsonObject kn)
            foreach (var kv in kn)
            {
                var p = V3(kv.Value as JsonArray);
                t.AddNode(kv.Key, p.X, p.Y, p.Z);
            }
        if (root["staven"] is JsonArray st)
            foreach (var m in st.OfType<JsonArray>())
            {
                string a = m[0]!.GetValue<string>(), b = m[1]!.GetValue<string>();
                if (t.HasNode(a) && t.HasNode(b) && t.FindMember(a, b) is null) t.Members.Add(new Member(a, b));
            }
        if (root["opleggingen"] is JsonObject op)
            foreach (var kv in op)
                if (t.HasNode(kv.Key) && kv.Value is not null) t.SupportsByNode[kv.Key] = kv.Value.GetValue<string>();
        if (root["belastingen"] is JsonObject bl)
            foreach (var kv in bl)
                if (t.HasNode(kv.Key)) t.Loads[kv.Key] = V3(kv.Value as JsonArray);
        if (root["profielen"] is JsonObject pr)
            foreach (var kv in pr)
            {
                var parts = kv.Key.Split('|', 2);
                if (parts.Length == 2 && kv.Value is not null) t.Profiles[new Member(parts[0], parts[1])] = kv.Value.GetValue<string>();
            }
        if (root["projecteisen"] is JsonObject pe)
            t.Eisen = pe.Deserialize<Requirements>();
        var extra = new JsonObject();
        foreach (var kv in root)
            if (!Known.Contains(kv.Key)) extra[kv.Key] = kv.Value?.DeepClone();
        t.Extra = extra.Count > 0 ? extra : null;
        return t;
    }

    static JsonArray Arr(Vec3 p) => new(JsonValue.Create(p.X), JsonValue.Create(p.Y), JsonValue.Create(p.Z));

    public static string ToJson(Truss t)
    {
        var o = new JsonObject
        {
            ["app"] = AppName, ["versie"] = Version, ["dim"] = t.Dim, ["titel"] = t.Title, ["eenheid"] = t.ForceUnit,
        };
        var kn = new JsonObject();
        foreach (var kv in t.Nodes) kn[kv.Key] = Arr(kv.Value);
        o["knopen"] = kn;
        var st = new JsonArray();
        foreach (var m in t.Members) st.Add(new JsonArray(JsonValue.Create(m.A), JsonValue.Create(m.B)));
        o["staven"] = st;
        var op = new JsonObject();
        foreach (var kv in t.SupportsByNode) op[kv.Key] = kv.Value;
        o["opleggingen"] = op;
        var bl = new JsonObject();
        foreach (var kv in t.Loads) bl[kv.Key] = Arr(kv.Value);
        o["belastingen"] = bl;
        var pr = new JsonObject();
        foreach (var kv in t.Profiles) pr[$"{kv.Key.A}|{kv.Key.B}"] = kv.Value;
        o["profielen"] = pr;
        if (t.Extra is not null)
            foreach (var kv in t.Extra) o[kv.Key] = kv.Value?.DeepClone();
        if (t.Eisen is not null) o["projecteisen"] = JsonSerializer.SerializeToNode(t.Eisen);
        return o.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}
