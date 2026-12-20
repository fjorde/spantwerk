using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VakwerkFBD.Core.IO;
using VakwerkFBD.Core.Model;

namespace VakwerkFBD.App;

/// <summary>Build in SolidWorks: runs tools\SolidWorksBuild (a separate process, so the app never loads the SolidWorks interop)
/// on the current truss, shows its log live and afterwards the checks and the drawings.</summary>
public class SolidWorksBuildWindow : Window
{
    readonly Truss _t;
    readonly string _naam;
    readonly TextBox _map = new() { MinWidth = 420, Margin = new Thickness(0, 0, 6, 0), VerticalContentAlignment = VerticalAlignment.Center };
    readonly ComboBox _tekeningen = new() { Width = 260 };
    readonly TextBox _log = new()
    {
        IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 11.5, TextWrapping = TextWrapping.NoWrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
    };
    readonly TextBlock _kop = new() { FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap };
    readonly StackPanel _checks = new();
    readonly ListBox _drawings = new() { MinHeight = 120 };
    readonly Button _start, _stop;
    Process? _proc;
    readonly List<string> _paden = new();

    public SolidWorksBuildWindow(Window owner, Truss t, string naam)
    {
        Owner = owner;
        _t = t;
        _naam = naam;
        Title = $"{Lang.T("Build in SolidWorks")} - {naam}";
        Width = 1100;
        Height = 760;
        Scherm.Pas(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Stijl.Venster;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 12.5;

        var top = new StackPanel { Margin = new Thickness(10, 10, 10, 6) };
        top.Children.Add(Stijl.Zacht("Builds the bolted model in SolidWorks: sheet metal angles driven by a design table, one M5 10.9 bolt per joint with nut and washers, " +
                                     "all mates, then checks it. Optionally the workshop drawings (assembly with balloons and parts list, one drawing per piece, also as PDF). " +
                                     "It uses the SolidWorks that is open, or starts it: save your own work in SolidWorks first. A full build with drawings takes about 15-20 minutes."));
        var rij = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        rij.Children.Add(new TextBlock { Text = "Output folder", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        _map.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Spantwerk SolidWorks", Veilig(naam));
        rij.Children.Add(_map);
        rij.Children.Add(Stijl.Tekstknop("Browse...", Bladeren));
        rij.Children.Add(new TextBlock { Text = "Drawings", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 6, 0) });
        foreach (var s in new[] { "All drawings (assembly + every piece)", "Assembly drawing only", "No drawings (model only)" }) _tekeningen.Items.Add(Lang.T(s));
        _tekeningen.SelectedIndex = 0;
        rij.Children.Add(_tekeningen);
        top.Children.Add(rij);
        var knoppen = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        _start = Stijl.Tekstknop("Build", Start, accent: true, breedte: 110);
        _stop = Stijl.Tekstknop("Stop", Stoppen, breedte: 90);
        _stop.IsEnabled = false;
        knoppen.Children.Add(_start);
        knoppen.Children.Add(new Border { Width = 6 });
        knoppen.Children.Add(_stop);
        knoppen.Children.Add(new Border { Width = 6 });
        knoppen.Children.Add(Stijl.Tekstknop("Open folder", () => OpenPad(_map.Text, map: true), breedte: 110));
        top.Children.Add(knoppen);

        var rechts = new DockPanel { Margin = new Thickness(10, 0, 0, 0) };
        var kopRechts = new StackPanel();
        kopRechts.Children.Add(_kop);
        kopRechts.Children.Add(_checks);
        kopRechts.Children.Add(new TextBlock { Text = "Drawings (double-click to open the PDF)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4) });
        DockPanel.SetDock(kopRechts, Dock.Top);
        rechts.Children.Add(kopRechts);
        _drawings.MouseDoubleClick += (_, _) => { if (_drawings.SelectedIndex >= 0) OpenTekening(_paden[_drawings.SelectedIndex]); };
        rechts.Children.Add(_drawings);

        var midden = new Grid { Margin = new Thickness(10, 0, 10, 10) };
        midden.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        midden.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        midden.Children.Add(_log);
        Grid.SetColumn(rechts, 1);
        midden.Children.Add(rechts);

        var dp = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        dp.Children.Add(top);
        dp.Children.Add(midden);
        Content = dp;

        var exe = ZoekBouwer();
        if (exe is null) Zet(false, "The SolidWorks builder (SolidWorksBuild.exe) is not installed next to Spantwerk.");
        else if (Type.GetTypeFromProgID("SldWorks.Application") is null) Zet(false, "SolidWorks is not installed on this PC.");
        else { _kop.Text = "Ready to build"; _kop.Foreground = Stijl.TekstZacht; }
        _start.IsEnabled = exe is not null && Type.GetTypeFromProgID("SldWorks.Application") is not null;
        Closing += (_, e) =>
        {
            if (_proc is { HasExited: false } &&
                Dlg.Show(this, "The build is still running. Stop it?", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) e.Cancel = true;
            else Stoppen();
        };
    }

    /// <summary>SolidWorksBuild.exe: in the SolidWorksBuild folder next to Spantwerk.exe (installed), or in the source tree (development).</summary>
    static string? ZoekBouwer()
    {
        var basis = AppContext.BaseDirectory;
        var naast = Path.Combine(basis, "SolidWorksBuild", "SolidWorksBuild.exe");
        if (File.Exists(naast)) return naast;
        for (var d = new DirectoryInfo(basis); d is not null; d = d.Parent)
        {
            var bron = Path.Combine(d.FullName, "tools", "SolidWorksBuild", "bin", "Release", "net8.0-windows", "SolidWorksBuild.exe");
            if (File.Exists(bron)) return bron;
        }
        return null;
    }

    static string Veilig(string s)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return string.IsNullOrWhiteSpace(s) ? "Spant" : s.Trim();
    }

    void Bladeren()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Output folder for the SolidWorks files" };
        if (dlg.ShowDialog(this) == true) _map.Text = dlg.FolderName;
    }

    void Start()
    {
        var exe = ZoekBouwer();
        if (exe is null) return;
        string map = _map.Text.Trim();
        try
        {
            Directory.CreateDirectory(map);
            if (Directory.EnumerateFiles(map, "*.SLD*").Any() &&
                Dlg.Show(this, $"{map}\n\nalready holds SolidWorks files; they will be overwritten. Go on?", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        }
        catch (Exception ex) { Dlg.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); return; }

        // the builder reads a .vwp: write the current model (also unsaved changes) to a temporary file
        string vwp = Path.Combine(Path.GetTempPath(), "Spantwerk-sw-" + Environment.ProcessId, Veilig(_naam) + ".vwp");
        Directory.CreateDirectory(Path.GetDirectoryName(vwp)!);
        VwpFile.Save(vwp, _t);

        string modus = _tekeningen.SelectedIndex switch { 0 => "drw", 1 => "asmdrw", _ => "" };
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        psi.ArgumentList.Add(vwp);
        psi.ArgumentList.Add(map);
        if (modus != "") psi.ArgumentList.Add(modus);

        _log.Clear(); _checks.Children.Clear(); _drawings.Items.Clear(); _paden.Clear();
        _kop.Text = "Building ..."; _kop.Foreground = Stijl.Accent;
        _start.IsEnabled = false; _stop.IsEnabled = true;
        try
        {
            _proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _proc.OutputDataReceived += (_, e) => { if (e.Data is not null) Dispatcher.BeginInvoke(() => Regel(e.Data)); };
            _proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) Dispatcher.BeginInvoke(() => Regel(e.Data)); };
            _proc.Exited += (_, _) => Dispatcher.BeginInvoke(Klaar);
            _proc.Start();
            _proc.BeginOutputReadLine();
            _proc.BeginErrorReadLine();
        }
        catch (Exception ex)
        {
            _start.IsEnabled = true; _stop.IsEnabled = false;
            Zet(false, "The builder could not be started: " + ex.Message);
        }
    }

    void Regel(string s)
    {
        _log.AppendText(s + Environment.NewLine);
        _log.ScrollToEnd();
        if (s.StartsWith("drawing: "))
        {
            var p = s["drawing: ".Length..].Trim();
            _paden.Add(p);
            _drawings.Items.Add(Path.GetFileNameWithoutExtension(p));
        }
        else if (s.StartsWith("problem: ")) Check(false, s["problem: ".Length..]);
        else if (s.StartsWith("warning: ")) Check(null, s["warning: ".Length..]);
        else if (s.StartsWith("components ")) Check(s.Contains("not fully defined 0,") && s.Contains("mates with error/warning 0 "), s);
        else if (s.StartsWith("position check:"))
        {
            var mt = System.Text.RegularExpressions.Regex.Match(s, @"max ([0-9]+[.,][0-9]+) mm");
            bool ok = mt.Success && double.TryParse(mt.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                                                     System.Globalization.CultureInfo.InvariantCulture, out double mm) && mm < 0.01;
            Check(ok, s);
        }
        else if (s.Contains("Parts list: ") && s.Contains("quantities")) Check(true, s[(s.IndexOf("Parts list: ") )..]);
        else if (s.Contains("Balloons: ")) Check(s.Contains("other text 0") || s.Contains("without a number 0"), s[s.IndexOf("Balloons: ")..]);
        else if (s.Contains("design table drives")) Check(true, s.Trim().Substring(s.Trim().IndexOf(' ') + 1));
    }

    void Check(bool? goed, string tekst)
    {
        var rij = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
        var teken = new TextBlock
        {
            Text = goed switch { true => "✔", false => "✖", null => "!" }, Width = 18, FontWeight = FontWeights.Bold,
            Foreground = goed switch { true => Stijl.Goed, false => Stijl.Fout, null => Stijl.Let },
        };
        rij.Children.Add(teken);
        rij.Children.Add(new TextBlock { Text = tekst, TextWrapping = TextWrapping.Wrap });
        _checks.Children.Add(rij);
    }

    void Klaar()
    {
        int code = _proc?.ExitCode ?? -1;
        _start.IsEnabled = true; _stop.IsEnabled = false;
        if (_gestopt) Zet(false, "Stopped. SolidWorks may still have the unfinished model open.");
        else switch (code)
        {
            case 0: Zet(true, Lang.T("Model built and checked.") + (_paden.Count > 0 ? $" {Lang.T("Drawings")}: {_paden.Count}." : "")); break;
            case 2: Zet(false, "This truss cannot be built as a bolted model (see the problems)."); break;
            case 3: Zet(false, "The model was built but did not pass all checks (see above)."); break;
            case 4: Zet(false, "Nothing was built: see the problem above."); break;
            default: Zet(false, $"The builder stopped with an error (code {code}); see the log."); break;
        }
        _proc?.Dispose();
        _proc = null;
    }

    bool _gestopt;
    void Stoppen()
    {
        if (_proc is not { HasExited: false }) return;
        _gestopt = true;
        try { _proc.Kill(entireProcessTree: true); } catch { }
    }

    void Zet(bool goed, string tekst)
    {
        _kop.Text = (goed ? "✔  " : "✖  ") + Lang.T(tekst);
        _kop.Foreground = goed ? Stijl.Goed : Stijl.Fout;
    }

    void OpenTekening(string pad)
    {
        var pdf = Path.ChangeExtension(pad, ".pdf");
        OpenPad(File.Exists(pdf) ? pdf : pad, map: false);
    }

    void OpenPad(string pad, bool map)
    {
        try
        {
            if (map ? !Directory.Exists(pad) : !File.Exists(pad)) { Dlg.Show(this, $"{pad}\n\ndoes not exist (yet).", Title, MessageBoxButton.OK, MessageBoxImage.Information); return; }
            Process.Start(new ProcessStartInfo(pad) { UseShellExecute = true });
        }
        catch (Exception ex) { Dlg.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
    }
}
