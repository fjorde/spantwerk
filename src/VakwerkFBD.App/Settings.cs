using System.IO;
using System.Text.Json;

namespace VakwerkFBD.App;

/// <summary>User preferences, stored in %APPDATA%\Spantwerk\settings.json.</summary>
public class AppSettings
{
    /// <summary>"en" or "nl".</summary>
    public string Language { get; set; } = "en";
    public bool ShowWelcome { get; set; } = true;
    public bool ShowHowItWorks { get; set; } = true;
    /// <summary>Look for a newer version on GitHub when the program starts.</summary>
    public bool CheckUpdates { get; set; } = true;
    /// <summary>A version the user chose to skip ("Skip this version").</summary>
    public string SkipVersion { get; set; } = "";
    public List<string> RecentFiles { get; set; } = new();
    public string Backdrop { get; set; } = "Workshop";
    public string? BackdropImage { get; set; }
    public double[] BackdropImageRect { get; set; } = { 0, -0.1, 1.2, 1.3 };
    public string ColorMode { get; set; } = "Utilisation";
    public bool AutoConnect { get; set; }
    public bool Symmetry { get; set; }
    public string Snap { get; set; } = "Auto";
    /// <summary>Prices for the cost estimate (Report > Cost).</summary>
    public VakwerkFBD.Core.Design.CostSettings Costs { get; set; } = new();

    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spantwerk");
    static string File => Path.Combine(Folder, "settings.json");

    public static AppSettings Current { get; private set; } = Load();

    static AppSettings Load()
    {
        try
        {
            if (System.IO.File.Exists(File))
                return JsonSerializer.Deserialize<AppSettings>(System.IO.File.ReadAllText(File)) ?? new AppSettings();
        }
        catch (Exception) { /* damaged settings: start fresh */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            System.IO.File.WriteAllText(File, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { /* no write access: settings are not remembered */ }
    }

    public void AddRecent(string path)
    {
        RecentFiles.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        RecentFiles.Insert(0, path);
        if (RecentFiles.Count > 10) RecentFiles.RemoveRange(10, RecentFiles.Count - 10);
        Save();
    }
}
