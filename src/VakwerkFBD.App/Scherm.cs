using System.Windows;

namespace VakwerkFBD.App;

/// <summary>Fits a window to the screen. The windows have a preferred size in device-independent units; on a small screen or with
/// display scaling (1920 × 1080 at 125 % = 1536 × 816 usable) that is larger than the work area, the title bar ends up above the screen
/// and the window can no longer be moved, maximized or resized. This shrinks the size and the minimum size to the work area, keeps the
/// window on the screen, and (optionally) maximizes it when the preferred size does not fit.</summary>
public static class Scherm
{
    public static void Pas(Window w, bool maximaliseerAlsTeGroot = false)
    {
        var wa = SystemParameters.WorkArea;
        bool teGroot = w.Width > wa.Width || w.Height > wa.Height;
        w.MinWidth = Math.Min(w.MinWidth, Math.Floor(wa.Width * 0.9));
        w.MinHeight = Math.Min(w.MinHeight, Math.Floor(wa.Height * 0.9));
        // too large: the restored ('restore down') size is a bit smaller than the screen, centred on it
        double f = teGroot && maximaliseerAlsTeGroot ? 0.88 : 0.96;
        if (!double.IsNaN(w.Width) && w.Width > wa.Width * f) w.Width = Math.Floor(wa.Width * f);
        if (!double.IsNaN(w.Height) && w.Height > wa.Height * f) w.Height = Math.Floor(wa.Height * f);
        if (w.ResizeMode == ResizeMode.NoResize && teGroot) w.ResizeMode = ResizeMode.CanResize;
        if (teGroot && w.Owner is null)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = wa.Left + (wa.Width - w.Width) / 2;
            w.Top = wa.Top + (wa.Height - w.Height) / 2;
        }
        if (teGroot && maximaliseerAlsTeGroot) w.WindowState = WindowState.Maximized;
        // never with the title bar above or beside the screen (at start and after 'restore down')
        void OpScherm()
        {
            var a = SystemParameters.WorkArea;
            if (w.WindowState != WindowState.Normal) return;
            double bw = double.IsNaN(w.Width) ? w.ActualWidth : w.Width, bh = double.IsNaN(w.Height) ? w.ActualHeight : w.Height;
            if (bw > a.Width) w.Width = bw = a.Width;
            if (bh > a.Height) w.Height = bh = a.Height;
            if (w.Left + bw > a.Right) w.Left = a.Right - bw;
            if (w.Top + bh > a.Bottom) w.Top = a.Bottom - bh;
            if (w.Top < a.Top) w.Top = a.Top;
            if (w.Left < a.Left) w.Left = a.Left;
        }
        w.SourceInitialized += (_, _) => OpScherm();
        w.StateChanged += (_, _) => w.Dispatcher.BeginInvoke(OpScherm, System.Windows.Threading.DispatcherPriority.Background);
    }
}
