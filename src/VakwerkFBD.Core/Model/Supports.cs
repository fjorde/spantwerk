namespace VakwerkFBD.Core.Model;

/// <summary>Oplegtypen: per type de richtingen waarin de oplegging een reactiekracht kan leveren
/// (zelfde namen als in de Python-versie, zodat .vwp-bestanden uitwisselbaar zijn).</summary>
public static class Supports
{
    public static readonly IReadOnlyDictionary<string, Vec3[]> Dirs2D = new Dictionary<string, Vec3[]>
    {
        ["scharnier"] = new[] { new Vec3(1, 0, 0), new Vec3(0, 1, 0) },
        ["rol-horizontaal"] = new[] { new Vec3(0, 1, 0) },
        ["rol-verticaal"] = new[] { new Vec3(1, 0, 0) },
    };

    public static readonly IReadOnlyDictionary<string, Vec3[]> Dirs3D = new Dictionary<string, Vec3[]>
    {
        ["kogel"] = new[] { new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1) },
        ["rol-vlak"] = new[] { new Vec3(0, 0, 1) },
        ["rol-lijn-X"] = new[] { new Vec3(0, 1, 0), new Vec3(0, 0, 1) },
        ["rol-lijn-Y"] = new[] { new Vec3(1, 0, 0), new Vec3(0, 0, 1) },
        ["rol-lijn-Z"] = new[] { new Vec3(1, 0, 0), new Vec3(0, 1, 0) },
    };

    public static IReadOnlyDictionary<string, Vec3[]> Table(int dim) => dim == 2 ? Dirs2D : Dirs3D;

    public static Vec3[] Directions(int dim, string type) =>
        Table(dim).TryGetValue(type, out var d) ? d : Array.Empty<Vec3>();

    /// <summary>Index van de as waar de richting het grootst is (0 = X, 1 = Y, 2 = Z).</summary>
    public static int MainAxis(Vec3 d)
    {
        double ax = Math.Abs(d.X), ay = Math.Abs(d.Y), az = Math.Abs(d.Z);
        if (ax >= ay && ax >= az) return 0;
        return ay >= az ? 1 : 2;
    }
}
