using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;

namespace VakwerkFBD.App;

/// <summary>Automatic updates from GitHub Releases (<see cref="AppInfo.GitHubRepo"/>). At start-up the installed program asks
/// GitHub for the latest release; when it is newer it offers to update: the setup is downloaded to %TEMP%, checked (size and,
/// when GitHub gives one, SHA-256), started with "--silent --wait-pid &lt;this process&gt; --start" and this program closes.
/// The setup waits until it has closed, installs over it and starts the new version. Nothing runs without the user's yes.</summary>
public static class Updater
{
    public sealed record Release(Version Version, string Tag, string Url, long Size, string? Sha256, string Notes);

    static readonly HttpClient Http = MaakClient();

    static HttpClient MaakClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd($"Spantwerk/{AppInfo.Versie}");
        h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return h;
    }

    public static bool Enabled => AppInfo.GitHubRepo.Count(ch => ch == '/') == 1;
    public static Version Current => Parse(AppInfo.Versie) ?? new Version(0, 0);

    static string L(string en, string nl) => Lang.Dutch ? nl : en;

    /// <summary>"v4.2.1", "4.2.1" or "Spantwerk 4.2.1" -> 4.2.1.</summary>
    public static Version? Parse(string tag)
    {
        var s = new string(tag.SkipWhile(ch => !char.IsDigit(ch)).TakeWhile(ch => char.IsDigit(ch) || ch == '.').ToArray()).Trim('.');
        if (!s.Contains('.')) s += ".0";
        return Version.TryParse(s, out var v) ? v : null;
    }

    /// <summary>This process is the installed Spantwerk (not a copy in Downloads or a build folder).</summary>
    static bool RunsInstalled()
    {
        var ex = Installer.Installed();
        var self = Environment.ProcessPath;
        return ex is not null && self is not null &&
               string.Equals(Path.GetFullPath(ex.Folder).TrimEnd('\\'), Path.GetDirectoryName(self)?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The latest release with a Spantwerk_Setup_*.exe attached, or null when there is none.</summary>
    public static async Task<Release?> LatestAsync()
    {
        string repo = AppInfo.GitHubRepo;
        var json = await Http.GetStringAsync($"https://api.github.com/repos/{repo}/releases/latest");
        return ParseRelease(json, repo);
    }

    /// <summary>Reads the GitHub API answer; only accepts a download from this repository's own release files.</summary>
    public static Release? ParseRelease(string json, string repo)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        if (Parse(tag) is not Version v) return null;
        string notes = root.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "";
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        string prefix = $"https://github.com/{repo}/releases/download/";
        foreach (var a in assets.EnumerateArray())
        {
            string name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            string url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
            if (!name.StartsWith("Spantwerk_Setup", StringComparison.OrdinalIgnoreCase) || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
            if (!url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            long size = a.TryGetProperty("size", out var z) && z.TryGetInt64(out var zz) ? zz : 0;
            string? sha = a.TryGetProperty("digest", out var d) && d.GetString() is string ds && ds.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                ? ds[7..].ToLowerInvariant() : null;
            return new Release(v, tag, url, size, sha, notes);
        }
        return null;
    }

    /// <summary>Checks for a newer version. <paramref name="manual"/>: the user pressed "Check for updates" (always answers);
    /// otherwise it is the quiet start-up check (only in the installed program, only when switched on, skipped versions stay quiet).
    /// <paramref name="maySave"/> asks to save unsaved work first (false = do not close); <paramref name="close"/> then closes without asking again.</summary>
    public static async Task CheckAsync(Window owner, bool manual, Func<bool> maySave, Action close, Action<string>? status = null)
    {
        if (!Enabled)
        {
            if (manual) Dlg.Show(owner, L("No update address is set in this version.", "In deze versie is geen update-adres ingesteld."),
                                 AppInfo.Naam, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!manual && (!AppSettings.Current.CheckUpdates || !RunsInstalled())) return;
        Release? r;
        try { r = await LatestAsync(); }
        catch (Exception)
        {
            if (manual) Dlg.Show(owner, L("Could not reach GitHub. Check the internet connection and try again.",
                                          "GitHub is niet bereikbaar. Controleer de internetverbinding en probeer het opnieuw."),
                                 AppInfo.Naam, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (r is null || r.Version <= Current)
        {
            if (manual) Dlg.Show(owner, L($"You have the newest version ({AppInfo.Versie}).", $"Je hebt de nieuwste versie ({AppInfo.Versie})."),
                                 AppInfo.Naam, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!manual && AppSettings.Current.SkipVersion == r.Tag) return;

        string? setup = null;
        var w = new UpdateWindow(owner, AppInfo.Versie, r.Version.ToString(), r.Notes) { MaySave = maySave };
        w.Download = async p =>
        {
            try { setup = await DownloadAsync(r, p); return true; }
            catch (Exception ex)
            {
                w.Fout(L($"The update could not be downloaded: {ex.Message}", $"De update kon niet worden gedownload: {ex.Message}"));
                return false;
            }
        };
        w.ShowDialog();
        if (w.Result == UpdateWindow.Choice.Skip) { AppSettings.Current.SkipVersion = r.Tag; AppSettings.Current.Save(); return; }
        if (w.Result != UpdateWindow.Choice.Install || setup is null) return;
        status?.Invoke(L("Installing the update ...", "Update installeren ..."));
        Process.Start(new ProcessStartInfo(setup, $"--silent --wait-pid {Environment.ProcessId} --start") { UseShellExecute = false });
        close();
    }

    static string MB(long b) => (b / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>Downloads and checks the setup (size and SHA-256); returns its path, throws on any problem.</summary>
    static async Task<string> DownloadAsync(Release r, IProgress<(double frac, string text)> p)
    {
        string map = Path.Combine(Path.GetTempPath(), "Spantwerk_update");
        string setup = Path.Combine(map, $"Spantwerk_Setup_{r.Version}.exe");
        try
        {
            Directory.CreateDirectory(map);
            p.Report((0, L($"Downloading Spantwerk {r.Version} ...", $"Spantwerk {r.Version} downloaden ...")));
            using (var resp = await Http.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                long totaal = resp.Content.Headers.ContentLength ?? r.Size;
                await using var bron = await resp.Content.ReadAsStreamAsync();
                await using var doel = new FileStream(setup, FileMode.Create, FileAccess.Write);
                var buf = new byte[1 << 16];
                long klaar = 0; int n, laatste = -1;
                while ((n = await bron.ReadAsync(buf)) > 0)
                {
                    await doel.WriteAsync(buf.AsMemory(0, n));
                    klaar += n;
                    int pct = totaal > 0 ? (int)(100 * klaar / totaal) : 0;
                    if (pct != laatste)
                    {
                        laatste = pct;
                        p.Report((totaal > 0 ? (double)klaar / totaal : 0,
                                  L($"Downloading ... {pct} %  ({MB(klaar)} of {MB(totaal)} MB)", $"Downloaden ... {pct} %  ({MB(klaar)} van {MB(totaal)} MB)")));
                    }
                }
            }
            p.Report((1, L("Checking the download ...", "Download controleren ...")));
            var info = new FileInfo(setup);
            if (r.Size > 0 && info.Length != r.Size) throw new IOException(L("the download is incomplete", "de download is niet compleet"));
            if (r.Sha256 is string want)
            {
                await using var f = File.OpenRead(setup);
                string got = Convert.ToHexString(await SHA256.HashDataAsync(f)).ToLowerInvariant();
                if (got != want) throw new IOException(L("the download does not match the release (SHA-256)", "de download klopt niet met de release (SHA-256)"));
            }
            p.Report((1, L("Ready: Spantwerk closes and installs the update ...", "Klaar: Spantwerk sluit en installeert de update ...")));
            return setup;
        }
        catch (Exception)
        {
            try { File.Delete(setup); } catch (Exception) { }
            throw;
        }
    }
}