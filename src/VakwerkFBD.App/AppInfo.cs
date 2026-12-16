using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VakwerkFBD.App;

/// <summary>Naam en versie van het programma: hier aanpassen (en in tools/maak_logo.py en installer/Spantwerk.iss).</summary>
public static class AppInfo
{
    public const string Naam = "Spantwerk";
    public const string Versie = "4.2.3";
    public const string Ondertitel = "Design, analyse and optimize trusses";
    /// <summary>GitHub repository ("owner/name") whose Releases hold the setups; empty = no update check.
    /// A release: tag "v" + the version above (v4.2.3), with Spantwerk_Setup_4.2.3.exe attached. Steps: docs/RELEASE.md.</summary>
    public const string GitHubRepo = "fjorde/spantwerk";

    public static ImageSource? Icoon
    {
        get
        {
            try { return new BitmapImage(new Uri("pack://application:,,,/Spantwerk;component/Assets/logo.png", UriKind.Absolute)); }
            catch (Exception) { return null; }
        }
    }
}
