using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;

namespace VakwerkFBD.App;

/// <summary>Setup and uninstall, built into Spantwerk.exe itself. A copy of the exe whose name contains "setup" (Spantwerk_Setup_4.2.0.exe)
/// or the argument --install opens the installer; --uninstall removes it (Windows Settings > Apps calls that). Per user, no administrator
/// rights: %LOCALAPPDATA%\Programs\Spantwerk, Start menu and desktop shortcut, .vwp file association and an entry in Installed apps.
/// --silent (or /S) installs or uninstalls without windows.</summary>
public static class Installer
{
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Spantwerk";
    /// <summary>The Inno Setup installer of version 4.1.0.</summary>
    const string OldInnoKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{3E8B2C41-9F6A-4D7B-8C15-2A4F6E9D7B30}_is1";
    public const string ExeName = "Spantwerk.exe";

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Spantwerk");
    static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Spantwerk.lnk");
    static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Spantwerk.lnk");
    static string SettingsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spantwerk");
    static string Self => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, ExeName);

    public record Options(string Folder, bool Desktop, bool Associate);
    public record Existing(string Folder, string Version, bool Desktop, bool Associate);
    public record OldInno(string Folder, string Version, string Uninstaller, bool Machine);

    static bool IsSetupName(string path)
    {
        var n = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        return n.Contains("setup") || n.Contains("install");
    }

    /// <summary>Handles setup / uninstall when the file name or the arguments ask for it. Returns false for a normal program start.</summary>
    public static bool Handle(string[] args, Application app)
    {
        bool silent = args.Any(a => a is "--silent" or "/S" or "/s" or "/quiet");
        if (args.Contains("--uninstall"))
        {
            var folder = Installed()?.Folder ?? Path.GetDirectoryName(Self)!;
            if (silent) Uninstall(folder, false);
            else app.Run(new UninstallWindow(folder));
            if (Installed() is null) DeleteSelfLater(folder);
            return true;
        }
        if (args.Contains("--install") || IsSetupName(Self))
        {
            if (silent)
            {
                // --wait-pid N: started by the updater of a running Spantwerk; wait until it has closed (at most a minute)
                int i = Array.IndexOf(args, "--wait-pid");
                if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int pid))
                    try { using var oud = Process.GetProcessById(pid); oud.WaitForExit(60_000); Thread.Sleep(500); }
                    catch (Exception) { /* already closed */ }
                var ex = Installed();
                try { Install(new Options(ex?.Folder ?? DefaultFolder, ex?.Desktop ?? true, ex?.Associate ?? true), null); }
                catch (Exception) { Environment.ExitCode = 1; }
                // --start: open the (new, or when the install failed the old) installed program again
                if (args.Contains("--start") && Installed() is Existing nu)
                    try { Process.Start(new ProcessStartInfo(Path.Combine(nu.Folder, ExeName)) { UseShellExecute = true }); }
                    catch (Exception) { }
                return true;
            }
            app.Run(new SetupWindow());
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ what is installed
    public static Existing? Installed()
    {
        using var k = Registry.CurrentUser.OpenSubKey(UninstallKey);
        if (k?.GetValue("InstallLocation") is not string folder || !File.Exists(Path.Combine(folder, ExeName))) return null;
        return new Existing(folder, k.GetValue("DisplayVersion") as string ?? "?", k.GetValue("Desktop") is not 0, k.GetValue("Associate") is not 0);
    }

    public static OldInno? FindOldInno()
    {
        foreach (var (hive, machine) in new[] { (RegistryHive.CurrentUser, false), (RegistryHive.LocalMachine, true) })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view);
                    using var k = root.OpenSubKey(OldInnoKey);
                    if (k?.GetValue("UninstallString") is string u)
                    {
                        string exe = u.Trim().Trim('"');
                        if (File.Exists(exe))
                            return new OldInno((k.GetValue("InstallLocation") as string ?? Path.GetDirectoryName(exe)!).TrimEnd('\\'), k.GetValue("DisplayVersion") as string ?? "4.1", exe, machine);
                    }
                }
                catch (Exception) { /* no access to this view */ }
            }
        return null;
    }

    /// <summary>Spantwerk windows that are open from the folders that will be replaced.</summary>
    public static List<Process> Running(params string?[] folders)
    {
        var uit = new List<Process>();
        foreach (var p in Process.GetProcessesByName("Spantwerk"))
        {
            if (p.Id == Environment.ProcessId) continue;
            try
            {
                var dir = Path.GetDirectoryName(p.MainModule?.FileName);
                if (folders.Any(f => f is not null && string.Equals(Path.GetFullPath(f).TrimEnd('\\'), dir?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
                    uit.Add(p);
            }
            catch (Exception) { /* other user / no access */ }
        }
        return uit;
    }

    /// <summary>A chosen folder always ends in its own "Spantwerk" folder, so uninstalling never touches other files.</summary>
    public static string OwnFolder(string chosen) =>
        string.Equals(Path.GetFileName(chosen.TrimEnd('\\')), "Spantwerk", StringComparison.OrdinalIgnoreCase) ? chosen : Path.Combine(chosen, "Spantwerk");

    // ------------------------------------------------------------------ install
    public static void Install(Options o, IProgress<(double frac, string what)>? p)
    {
        string folder = Path.GetFullPath(o.Folder);
        string exe = Path.Combine(folder, ExeName);
        if (FindOldInno() is OldInno old)
        {
            p?.Report((0.02, "Removing the older version ..."));
            try
            {
                var u = Process.Start(new ProcessStartInfo(old.Uninstaller, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART") { UseShellExecute = true });
                u?.WaitForExit(120_000);
                // Inno's uninstaller runs on from a copy in %TEMP%: wait until the old version has really gone
                var klok = Stopwatch.StartNew();
                while (FindOldInno() is not null && klok.Elapsed.TotalSeconds < 90) Thread.Sleep(300);
                Thread.Sleep(1000);
            }
            catch (Exception) { /* cancelled (administrator prompt): the old version stays, the new one is installed next to it */ }
        }
        p?.Report((0.05, "Copying Spantwerk.exe ..."));
        Directory.CreateDirectory(folder);
        if (!string.Equals(Path.GetFullPath(Self), exe, StringComparison.OrdinalIgnoreCase))
        {
            string tmp = exe + ".new";
            using (var bron = new FileStream(Self, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var doel = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            {
                var buf = new byte[1 << 20];
                long totaal = Math.Max(1, bron.Length), klaar = 0;
                int n;
                while ((n = bron.Read(buf, 0, buf.Length)) > 0)
                {
                    doel.Write(buf, 0, n);
                    klaar += n;
                    p?.Report((0.05 + 0.80 * klaar / totaal, "Copying Spantwerk.exe ..."));
                }
            }
            File.Move(tmp, exe, overwrite: true);
        }
        p?.Report((0.88, "Writing the read-me and licence ..."));
        foreach (var naam in new[] { "README.txt", "LICENSE.txt" })
            using (var s = typeof(Installer).Assembly.GetManifestResourceStream(naam))
                if (s is not null) using (var f = File.Create(Path.Combine(folder, naam))) s.CopyTo(f);

        p?.Report((0.92, "Creating shortcuts ..."));
        Directory.CreateDirectory(Path.GetDirectoryName(StartMenuLink)!);
        Shortcut(StartMenuLink, exe, folder);
        if (o.Desktop) Shortcut(DesktopLink, exe, folder);
        else if (File.Exists(DesktopLink)) File.Delete(DesktopLink);

        p?.Report((0.95, "Registering ..."));
        if (o.Associate) Associate(exe); else Unassociate(exe);
        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", AppInfo.Naam);
            k.SetValue("DisplayVersion", AppInfo.Versie);
            k.SetValue("Publisher", AppInfo.Naam);
            k.SetValue("Comments", AppInfo.Ondertitel);
            k.SetValue("DisplayIcon", exe + ",0");
            k.SetValue("InstallLocation", folder);
            k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            k.SetValue("UninstallString", $"\"{exe}\" --uninstall");
            k.SetValue("QuietUninstallString", $"\"{exe}\" --uninstall --silent");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
            k.SetValue("Desktop", o.Desktop ? 1 : 0, RegistryValueKind.DWord);
            k.SetValue("Associate", o.Associate ? 1 : 0, RegistryValueKind.DWord);
        }
        AppSettings.Current.Save();             // the language chosen in the setup is the language of the program
        p?.Report((1.0, "Done"));
    }

    static void Shortcut(string lnk, string exe, string folder)
    {
        var t = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell is not available.");
        dynamic sh = Activator.CreateInstance(t)!;
        try
        {
            dynamic l = sh.CreateShortcut(lnk);
            l.TargetPath = exe;
            l.WorkingDirectory = folder;
            l.Description = AppInfo.Ondertitel;
            l.IconLocation = exe + ",0";
            l.Save();
            Marshal.FinalReleaseComObject(l);
        }
        finally { Marshal.FinalReleaseComObject(sh); }
    }

    [DllImport("shell32.dll")] static extern void SHChangeNotify(int eventId, uint flags, IntPtr a, IntPtr b);

    static void Associate(string exe)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.vwp")) k.SetValue("", "Spantwerk.Project");
        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Spantwerk.Project"))
        {
            k.SetValue("", "Spantwerk project");
            using (var i = k.CreateSubKey("DefaultIcon")) i.SetValue("", exe + ",0");
            using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", $"\"{exe}\" \"%1\"");
        }
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Removes the association only when it points to this installation.</summary>
    static void Unassociate(string exe)
    {
        using (var c = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Spantwerk.Project\shell\open\command"))
            if (c?.GetValue("") is not string cmd || !cmd.Contains(exe, StringComparison.OrdinalIgnoreCase)) return;
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Spantwerk.Project", false);
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\.vwp"))
            if (k?.GetValue("") as string != "Spantwerk.Project") { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); return; }
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\.vwp", false);
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    // ------------------------------------------------------------------ uninstall
    /// <summary>Removes the shortcuts, registration and the program files (only Spantwerk's own files; the folder only when empty).
    /// The running exe is deleted a moment after this process ends.</summary>
    public static void Uninstall(string folder, bool removeSettings)
    {
        string exe = Path.Combine(folder, ExeName);
        foreach (var lnk in new[] { StartMenuLink, DesktopLink })
            try { if (File.Exists(lnk)) File.Delete(lnk); } catch (Exception) { }
        try { Unassociate(exe); } catch (Exception) { }
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch (Exception) { }
        foreach (var f in new[] { "README.txt", "LICENSE.txt", ExeName + ".new" })
            try { File.Delete(Path.Combine(folder, f)); } catch (Exception) { }
        if (removeSettings) try { Directory.Delete(SettingsFolder, true); } catch (Exception) { }
        if (!RunsFrom(folder))
        {
            try { File.Delete(exe); } catch (Exception) { }
            try { if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder); } catch (Exception) { }
        }
    }

    static bool RunsFrom(string folder) =>
        string.Equals(Path.GetFullPath(Self), Path.GetFullPath(Path.Combine(folder, ExeName)), StringComparison.OrdinalIgnoreCase);

    /// <summary>The exe cannot delete itself while it runs: call this just before the program ends. A hidden command waits until
    /// this process has closed, then removes the exe and the (then empty) folder; rmdir without /s never removes other files.</summary>
    public static void DeleteSelfLater(string folder)
    {
        if (!RunsFrom(folder)) return;
        string exe = Path.Combine(folder, ExeName);
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 4 > nul & del /f /q \"{exe}\" & rmdir \"{folder}\"")
        { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
    }

    public static string LicenseText()
    {
        using var s = typeof(Installer).Assembly.GetManifestResourceStream("LICENSE.txt");
        return s is null ? "" : new StreamReader(s).ReadToEnd();
    }
}

/// <summary>Shared look of the setup and uninstall windows: navy side panel with logo, steps and the EN | NL switch.</summary>
public abstract class InstallerWindow : Window
{
    protected bool Nl = AppSettings.Current.Language == "nl";
    protected string L(string en, string nl) => Nl ? nl : en;
    protected readonly StackPanel Inhoud = new();
    protected readonly StackPanel Knoppen = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    readonly StackPanel _stappen = new() { Margin = new Thickness(0, 26, 0, 0) };
    readonly Border _taal = new();
    readonly TextBlock _versie = new() { Foreground = Stijl.KopbalkTekst, Opacity = 0.7, FontSize = 12, Margin = new Thickness(0, 2, 0, 0) };

    protected InstallerWindow(double w, double h)
    {
        Width = w;
        Height = h;
        ResizeMode = ResizeMode.CanMinimize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        if (AppInfo.Icoon is ImageSource ic) Icon = ic;
        UseLayoutRounding = true;

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        var links = new DockPanel { Margin = new Thickness(24, 26, 20, 20) };
        var onder = new StackPanel();
        DockPanel.SetDock(onder, Dock.Bottom);
        onder.Children.Add(_taal);
        onder.Children.Add(new TextBlock { Text = $"{AppInfo.Naam} {AppInfo.Versie}", Foreground = Kleuren.B("#ffffff", 0.45), FontSize = 11, Margin = new Thickness(0, 10, 0, 0) });
        links.Children.Add(onder);
        var boven = new StackPanel();
        if (AppInfo.Icoon is ImageSource logo)
            boven.Children.Add(new Image { Source = logo, Width = 64, Height = 64, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) });
        boven.Children.Add(new TextBlock { Text = AppInfo.Naam, Foreground = Brushes.White, FontSize = 26, FontWeight = FontWeights.SemiBold });
        boven.Children.Add(_versie);
        boven.Children.Add(_stappen);
        links.Children.Add(boven);
        grid.Children.Add(new Border { Background = Stijl.Kopbalk, Child = links });

        var rechts = new DockPanel();
        var balk = new Border
        {
            Background = Stijl.Paneel, BorderBrush = Stijl.Rand, BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(20, 12, 20, 12), Child = Knoppen,
        };
        DockPanel.SetDock(balk, Dock.Bottom);
        rechts.Children.Add(balk);
        rechts.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new Thickness(30, 26, 30, 18), Child = Inhoud } });
        Grid.SetColumn(rechts, 1);
        grid.Children.Add(rechts);
        Content = grid;
    }

    /// <summary>Step list on the left; the active step in white with a blue dot.</summary>
    protected void Stappen(int actief, params string[] namen)
    {
        _stappen.Children.Clear();
        for (int i = 0; i < namen.Length; i++)
        {
            bool aan = i == actief, klaar = i < actief;
            var rij = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            rij.Children.Add(new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 10, 0),
                Background = aan ? Stijl.Accent : klaar ? Kleuren.B("#ffffff", 0.18) : Brushes.Transparent,
                BorderBrush = aan ? Stijl.Accent : Kleuren.B("#ffffff", 0.3), BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = klaar ? "" : (i + 1).ToString(), FontFamily = klaar ? Stijl.Iconen : FontFamily, FontSize = klaar ? 11 : 11.5,
                    Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            });
            rij.Children.Add(new TextBlock
            {
                Text = namen[i], VerticalAlignment = VerticalAlignment.Center, FontSize = 13.5,
                Foreground = aan ? Brushes.White : Kleuren.B("#ffffff", klaar ? 0.75 : 0.5), FontWeight = aan ? FontWeights.SemiBold : FontWeights.Normal,
            });
            _stappen.Children.Add(rij);
        }
        // language switch (rebuilds the page in the other language)
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (code, tekst) in new[] { (false, "EN"), (true, "NL") })
        {
            bool actiefTaal = Nl == code;
            var b = new Button
            {
                Content = new TextBlock { Text = tekst, FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = actiefTaal ? Brushes.White : Stijl.KopbalkTekst },
                Padding = new Thickness(12, 3, 12, 3), BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand,
                Background = actiefTaal ? Stijl.Accent : Brushes.Transparent, Template = Sjabloon(),
            };
            b.Click += (_, _) =>
            {
                if (actiefTaal) return;
                Nl = code;
                AppSettings.Current.Language = Nl ? "nl" : "en";
                Opnieuw();
            };
            sp.Children.Add(b);
        }
        _taal.Child = sp;
        _taal.CornerRadius = new CornerRadius(7);
        _taal.BorderThickness = new Thickness(1);
        _taal.Padding = new Thickness(2);
        _taal.BorderBrush = Kleuren.B("#ffffff", 0.3);
        _taal.Background = Kleuren.B("#ffffff", 0.06);
        _taal.HorizontalAlignment = HorizontalAlignment.Left;
        _taal.ToolTip = "Language / Taal";
        _versie.Text = L("Version ", "Versie ") + AppInfo.Versie;
    }

    /// <summary>Show the current page again (after a language switch).</summary>
    protected abstract void Opnieuw();

    static ControlTemplate Sjabloon()
    {
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        bd.AppendChild(cp);
        return new ControlTemplate(typeof(Button)) { VisualTree = bd };
    }

    protected void Titel(string t, Brush? kleur = null) =>
        Inhoud.Children.Add(new TextBlock { Text = t, FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = kleur ?? Kleuren.Tekst, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap });

    protected TextBlock Tekst(string t, double onder = 10)
    {
        var tb = new TextBlock { Text = t, Foreground = Stijl.TekstZacht, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, onder), LineHeight = 19 };
        Inhoud.Children.Add(tb);
        return tb;
    }

    protected void Melding(string glyph, string t, Brush voor, Brush achter)
    {
        var sp = new DockPanel();
        var ic = new TextBlock { Text = glyph, FontFamily = Stijl.Iconen, FontSize = 16, Foreground = voor, Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Top };
        sp.Children.Add(ic);
        sp.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = Kleuren.Tekst });
        Inhoud.Children.Add(new Border { Background = achter, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 2, 0, 12), Child = sp });
    }

    protected CheckBox Vink(string t, bool aan, string? sub = null)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = t, Foreground = Kleuren.Tekst });
        if (sub is not null) sp.Children.Add(new TextBlock { Text = sub, Foreground = Stijl.TekstZacht, FontSize = 11.5, TextWrapping = TextWrapping.Wrap });
        var cb = new CheckBox { Content = sp, IsChecked = aan, Margin = new Thickness(0, 0, 0, 9), VerticalContentAlignment = VerticalAlignment.Top };
        Inhoud.Children.Add(cb);
        return cb;
    }

    protected void Knop(string t, Action a, bool accent = false, Brush? kleur = null)
    {
        var b = Stijl.Tekstknop(t, a, accent, 104);
        b.Margin = new Thickness(8, 0, 0, 0);
        if (kleur is not null) { b.Background = kleur; b.BorderBrush = kleur; }
        Knoppen.Children.Add(b);
    }

    protected void Leeg()
    {
        Inhoud.Children.Clear();
        Knoppen.Children.Clear();
    }
}

/// <summary>The setup: welcome + options, progress, done.</summary>
public sealed class SetupWindow : InstallerWindow
{
    enum Pagina { Welkom, Bezig, Klaar, Fout }
    Pagina _pagina = Pagina.Welkom;
    readonly Installer.Existing? _bestaand = Installer.Installed();
    readonly Installer.OldInno? _oud = Installer.FindOldInno();
    string _map;
    bool _bureaublad, _koppeling, _starten = true;
    string _fout = "";
    readonly ProgressBar _bar = new() { Height = 8, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 8, 0, 8) };
    readonly TextBlock _status = new() { Foreground = Stijl.TekstZacht };

    public SetupWindow() : base(780, 572)
    {
        _map = _bestaand?.Folder ?? Installer.DefaultFolder;
        _bureaublad = _bestaand?.Desktop ?? true;
        _koppeling = _bestaand?.Associate ?? true;
        Opnieuw();
    }

    string[] StapNamen => new[] { L("Welcome", "Welkom"), L("Installing", "Installeren"), L("Done", "Klaar") };

    protected override void Opnieuw()
    {
        Title = L("Spantwerk Setup", "Spantwerk installeren");
        Leeg();
        switch (_pagina)
        {
            case Pagina.Welkom: Welkom(); break;
            case Pagina.Bezig: Bezig(); break;
            case Pagina.Klaar: Klaar(); break;
            default: Fout(); break;
        }
    }

    void Welkom()
    {
        Stappen(0, StapNamen);
        bool update = _bestaand is not null || _oud is not null;
        Titel(update ? L($"Update Spantwerk to {AppInfo.Versie}", $"Spantwerk bijwerken naar {AppInfo.Versie}")
                     : L($"Install Spantwerk {AppInfo.Versie}", $"Spantwerk {AppInfo.Versie} installeren"));
        Tekst(L("Design, calculate and optimize trusses for the SEM1 projects (KUBO, Octatube, Mammoet): member forces, the lightest steel and " +
                "aluminium profiles, cutting plans on the booklet sheets, a 3D view and a SolidWorks export.",
                "Vakwerken ontwerpen, berekenen en optimaliseren voor de SEM1-projecten (KUBO, Octatube, Mammoet): staafkrachten, de lichtste " +
                "staal- en aluminiumprofielen, snijplannen op de platen uit het boekje, een 3D-weergave en export naar SolidWorks."), 14);
        if (_bestaand is not null)
            Melding("", _bestaand.Version == AppInfo.Versie
                ? L($"Spantwerk {AppInfo.Versie} is already installed. Setup installs it again; your settings and projects are kept.",
                    $"Spantwerk {AppInfo.Versie} is al geïnstalleerd. Setup installeert het opnieuw; je instellingen en projecten blijven bewaard.")
                : L($"Spantwerk {_bestaand.Version} is installed. Setup updates it to {AppInfo.Versie}; your settings and projects are kept.",
                    $"Spantwerk {_bestaand.Version} is geïnstalleerd. Setup werkt het bij naar {AppInfo.Versie}; je instellingen en projecten blijven bewaard."),
                Stijl.Accent, Stijl.AccentZacht);
        if (_oud is not null)
            Melding("", L($"The older Spantwerk {_oud.Version} in {_oud.Folder} is removed first" + (_oud.Machine ? " (Windows may ask for permission)." : "."),
                                $"De oudere Spantwerk {_oud.Version} in {_oud.Folder} wordt eerst verwijderd" + (_oud.Machine ? " (Windows kan om toestemming vragen)." : ".")),
                    Stijl.Let, Stijl.LetZacht);

        Inhoud.Children.Add(Stijl.Sectie(L("Install to", "Installeren in")));
        var rij = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var kies = Stijl.Tekstknop(L("Change ...", "Wijzigen ..."), KiesMap, false, 90);
        DockPanel.SetDock(kies, Dock.Right);
        kies.IsEnabled = _bestaand is null;
        rij.Children.Add(kies);
        rij.Children.Add(new TextBox { Text = _map, IsReadOnly = true, Background = Stijl.PaneelZacht, Padding = new Thickness(6, 4, 6, 4), BorderBrush = Stijl.Rand, VerticalContentAlignment = VerticalAlignment.Center });
        Inhoud.Children.Add(rij);
        Tekst(_bestaand is null ? L("Only for your Windows account: no administrator rights needed. About 70 MB.", "Alleen voor je eigen Windows-account: geen beheerdersrechten nodig. Ongeveer 70 MB.")
                                : L("The installed version is replaced in its folder.", "De geïnstalleerde versie wordt in dezelfde map vervangen."), 6).FontSize = 11.5;

        Inhoud.Children.Add(Stijl.Sectie(L("Options", "Opties")));
        var bb = Vink(L("Shortcut on the desktop", "Snelkoppeling op het bureaublad"), _bureaublad, L("Spantwerk is always added to the Start menu.", "Spantwerk komt altijd in het Startmenu."));
        bb.Click += (_, _) => _bureaublad = bb.IsChecked == true;
        var kp = Vink(L("Open project files (.vwp) with Spantwerk", "Projectbestanden (.vwp) openen met Spantwerk"), _koppeling, L("Double-click a saved project to open it.", "Dubbelklik op een opgeslagen project om het te openen."));
        kp.Click += (_, _) => _koppeling = kp.IsChecked == true;

        var lic = new TextBlock { Foreground = Stijl.TekstZacht, FontSize = 11.5, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        lic.Inlines.Add(L("By installing you accept the ", "Door te installeren ga je akkoord met de "));
        var link = new Hyperlink(new Run(L("licence", "licentie"))) { Foreground = Stijl.Accent };
        link.Click += (_, _) => ToonLicentie();
        lic.Inlines.Add(link);
        lic.Inlines.Add(L(" (free for education; the calculations are an aid, check them).", " (vrij voor het onderwijs; de berekeningen zijn een hulpmiddel, controleer ze)."));
        Inhoud.Children.Add(lic);

        Knop(L("Cancel", "Annuleren"), Close);
        Knop(update ? L("Update", "Bijwerken") : L("Install", "Installeren"), Installeer, accent: true);
    }

    void KiesMap()
    {
        var d = new OpenFolderDialog { Title = L("Choose where to install Spantwerk", "Kies waar Spantwerk komt"), InitialDirectory = Path.GetDirectoryName(_map) };
        if (d.ShowDialog(this) != true) return;
        _map = Installer.OwnFolder(d.FolderName);
        Opnieuw();
    }

    void ToonLicentie()
    {
        var w = new Window
        {
            Title = L("Licence", "Licentie"), Owner = this, Width = 640, Height = 460, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.CanResize, Background = Stijl.Paneel, Icon = Icon,
            Content = new TextBox
            {
                Text = Installer.LicenseText(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
                Padding = new Thickness(18), FontSize = 12.5, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            },
        };
        w.ShowDialog();
    }

    async void Installeer()
    {
        // an open Spantwerk would lock the file: close it first (it asks to save unsaved work)
        var open = Installer.Running(_map, _oud?.Folder);
        if (open.Count > 0)
        {
            if (MessageBox.Show(this, L("Spantwerk is still open. Close it now? If there is unsaved work, Spantwerk asks to save it first.",
                                        "Spantwerk is nog open. Nu sluiten? Als er niet-opgeslagen werk is, vraagt Spantwerk eerst om het op te slaan."),
                                Title, MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;
            foreach (var p in open) try { p.CloseMainWindow(); } catch (Exception) { }
            await Task.Run(() => { foreach (var p in open) try { p.WaitForExit(30_000); } catch (Exception) { } });
            if (open.Any(p => { try { return !p.HasExited; } catch (Exception) { return false; } }))
            {
                MessageBox.Show(this, L("Spantwerk is still open. Close it and click Install again.", "Spantwerk is nog open. Sluit het en klik opnieuw op Installeren."),
                                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        _pagina = Pagina.Bezig;
        Opnieuw();
        var opties = new Installer.Options(_map, _bureaublad, _koppeling);
        var voortgang = new Progress<(double frac, string what)>(x =>
        {
            _bar.Value = x.frac;
            _status.Text = Nl ? Vertaal(x.what) : x.what;
        });
        try
        {
            await Task.Run(() => Installer.Install(opties, voortgang));
            await Task.Delay(250);
            _pagina = Pagina.Klaar;
        }
        catch (Exception ex)
        {
            _fout = ex is UnauthorizedAccessException
                ? L($"No permission to write in {_map}. Choose a folder in your own user folder.", $"Geen toestemming om te schrijven in {_map}. Kies een map in je eigen gebruikersmap.")
                : ex.Message;
            _pagina = Pagina.Fout;
        }
        Opnieuw();
    }

    static string Vertaal(string s) => s switch
    {
        "Removing the older version ..." => "Oudere versie verwijderen ...",
        "Copying Spantwerk.exe ..." => "Spantwerk.exe kopiëren ...",
        "Writing the read-me and licence ..." => "Leesmij en licentie schrijven ...",
        "Creating shortcuts ..." => "Snelkoppelingen maken ...",
        "Registering ..." => "Registreren ...",
        "Done" => "Klaar",
        _ => s,
    };

    void Bezig()
    {
        Stappen(1, StapNamen);
        Titel(L("Installing Spantwerk ...", "Spantwerk installeren ..."));
        Tekst(L("This takes a few seconds.", "Dit duurt een paar seconden."));
        Inhoud.Children.Add(_bar);
        Inhoud.Children.Add(_status);
        Knop(L("Cancel", "Annuleren"), () => { }, false);
        ((Button)Knoppen.Children[0]).IsEnabled = false;
    }

    void Klaar()
    {
        Stappen(3, StapNamen);
        var kop = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        kop.Children.Add(new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = Stijl.GoedZacht, Margin = new Thickness(0, 0, 12, 0),
            Child = new TextBlock { Text = "", FontFamily = Stijl.Iconen, FontSize = 20, Foreground = Stijl.Goed, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        kop.Children.Add(new TextBlock { Text = L("Spantwerk is installed", "Spantwerk is geïnstalleerd"), FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Kleuren.Tekst, VerticalAlignment = VerticalAlignment.Center });
        Inhoud.Children.Add(kop);
        Tekst(_bureaublad ? L("You can find Spantwerk in the Start menu and on the desktop.", "Je vindt Spantwerk in het Startmenu en op het bureaublad.")
                          : L("You can find Spantwerk in the Start menu.", "Je vindt Spantwerk in het Startmenu."), 6);
        Tekst(L("To uninstall: Windows Settings > Apps > Installed apps > Spantwerk.", "Verwijderen: Windows-instellingen > Apps > Geïnstalleerde apps > Spantwerk."), 16);
        Inhoud.Children.Add(Stijl.Sectie(L("Get started", "Aan de slag")));
        Tekst(L("• On the start screen, pick a project template (KUBO, Octatube or Mammoet) or build your own truss.\n" +
                "• The Simulation lab generates hundreds of designs and finds the lightest one that fits on the sheets.\n" +
                "• EN | NL at the top right switches the language.",
                "• Kies op het startscherm een projectsjabloon (KUBO, Octatube of Mammoet) of bouw je eigen vakwerk.\n" +
                "• Het simulatielab genereert honderden ontwerpen en vindt het lichtste dat uit de platen past.\n" +
                "• EN | NL rechtsboven wisselt de taal."), 12);
        var st = Vink(L("Start Spantwerk now", "Spantwerk nu starten"), _starten);
        st.Click += (_, _) => _starten = st.IsChecked == true;
        Knop(L("Finish", "Voltooien"), () =>
        {
            if (_starten)
                try { Process.Start(new ProcessStartInfo(Path.Combine(_map, Installer.ExeName)) { UseShellExecute = true, WorkingDirectory = _map }); }
                catch (Exception) { }
            Close();
        }, accent: true);
    }

    void Fout()
    {
        Stappen(1, StapNamen);
        Titel(L("Installation failed", "Installeren is mislukt"), Stijl.Fout);
        Melding("", _fout, Stijl.Fout, Stijl.FoutZacht);
        Tekst(L("Nothing has been removed. You can choose another folder and try again.", "Er is niets verwijderd. Je kunt een andere map kiezen en het opnieuw proberen."));
        Knop(L("Close", "Sluiten"), Close);
        Knop(L("Back", "Terug"), () => { _pagina = Pagina.Welkom; Opnieuw(); }, accent: true);
    }
}

/// <summary>Uninstall (Windows Settings > Apps > Spantwerk > Uninstall).</summary>
public sealed class UninstallWindow : InstallerWindow
{
    readonly string _map;
    bool _klaar, _instellingen;

    public UninstallWindow(string folder) : base(700, 420)
    {
        _map = folder;
        Opnieuw();
    }

    protected override void Opnieuw()
    {
        Title = L("Uninstall Spantwerk", "Spantwerk verwijderen");
        Leeg();
        string[] stappen = { L("Uninstall", "Verwijderen"), L("Done", "Klaar") };
        if (!_klaar)
        {
            Stappen(0, stappen);
            Titel(L("Uninstall Spantwerk?", "Spantwerk verwijderen?"));
            Tekst(L($"Spantwerk {AppInfo.Versie} is removed from {_map}, with its shortcuts and file association.",
                    $"Spantwerk {AppInfo.Versie} wordt verwijderd uit {_map}, met de snelkoppelingen en de bestandskoppeling."));
            Melding("", L("Your projects (.vwp files) are not deleted.", "Je projecten (.vwp-bestanden) worden niet verwijderd."), Stijl.Accent, Stijl.AccentZacht);
            var cb = Vink(L("Also remove my settings", "Ook mijn instellingen verwijderen"), _instellingen, L("Language, recent files and preferences (%APPDATA%\\Spantwerk).", "Taal, recente bestanden en voorkeuren (%APPDATA%\\Spantwerk)."));
            cb.Click += (_, _) => _instellingen = cb.IsChecked == true;
            Knop(L("Cancel", "Annuleren"), Close);
            Knop(L("Uninstall", "Verwijderen"), Verwijder, accent: true, kleur: Stijl.Fout);
        }
        else
        {
            Stappen(2, stappen);
            Titel(L("Spantwerk has been removed", "Spantwerk is verwijderd"));
            Tekst(L("Thank you for using Spantwerk.", "Bedankt voor het gebruiken van Spantwerk."));
            Knop(L("Close", "Sluiten"), Close, accent: true);
        }
    }

    void Verwijder()
    {
        var open = Installer.Running(_map);
        if (open.Count > 0)
        {
            MessageBox.Show(this, L("Spantwerk is still open. Close it first.", "Spantwerk is nog open. Sluit het eerst."), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Installer.Uninstall(_map, _instellingen);
        _klaar = true;
        Opnieuw();
    }
}
