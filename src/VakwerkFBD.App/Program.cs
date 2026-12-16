using System.Windows;

namespace VakwerkFBD.App;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.DispatcherUnhandledException += (_, e) =>
        {
            MessageBox.Show(e.Exception.Message, Lang.T("Unexpected error"), MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        };
        if (Installer.Handle(args, app)) return;      // Spantwerk_Setup_*.exe, --install, --uninstall
        Lang.Install();
#if DEBUG
        // Debug builds only: show the update window with sample text, to look at its layout
        if (args.Length > 0 && args[0] == "--preview-update")
        {
            var uw = new UpdateWindow(null, "4.2.1", "4.2.2", "## English\n- Errors are marked in red in the drawing.\n- Click a red row to select what it is about.\n" +
                "## Nederlands\n- Fouten worden rood gemarkeerd in de tekening: staven door de vrije ruimte of de buis, staven die de toets niet halen, " +
                "opleggingen naast de bout, een last op de verkeerde plek, losse knopen.\n- Als oplossen mislukt (mechanisme) worden de knopen die nog kunnen bewegen rood gemarkeerd.\n" +
                "- Klik op een rode rij in het tabblad Eisen om de knopen en staven te selecteren.");
            uw.Download = async p => { for (int i = 0; i <= 40; i++) { p.Report((i / 100.0, $"Downloaden ... {i} %  ({i * 0.7:0.0} van 69,2 MB)")); await Task.Delay(30); } await Task.Delay(60000); return false; };
            app.Run(uw);
            return;
        }
#endif
        var w = new MainWindow();
        if (args.Length >= 5 && args[0] == "--restore" && System.IO.File.Exists(args[1]))
            w.Herstel(args[1], args[2], args[3] == "1", args[4] == "welcome");
        else if (args.Length > 0 && System.IO.File.Exists(args[0])) w.OpenFile(args[0]);
        app.Run(w);
    }
}
