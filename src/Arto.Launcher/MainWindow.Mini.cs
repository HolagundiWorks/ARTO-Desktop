using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Launcher;

/// <summary>
/// The launcher as it is usually met: a small panel over the taskbar, opened from its icon by the clock and gone again
/// when something else is chosen. Users, the server and connecting to one have pages that take a full window.
/// </summary>
internal sealed partial class MainWindow
{
    private const int MiniWidth = 400, MiniHeight = 640;
    private Tray? tray;
    private bool full;
    private bool picking;
    private bool quitting;
    private long hidden;

    private IntPtr Handle => WinRT.Interop.WindowNative.GetWindowHandle(this);

    private void Settle()
    {
        SetFull(false);
        tray = new(Handle, Path.Combine(AppContext.BaseDirectory, "Assets", "arto.ico"), Title, Toggle,
            [("Show", Appear), ("New project…", () => { Appear(); _ = NewProject(); }), ("Quit", Quit)]);
        Closed += (_, _) => tray.Dispose();
        root.KeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.Escape && !full) Away();
        };
    }

    /// <summary>A dialog, a picker or a page is being worked in, so a click elsewhere must not put the panel away.</summary>
    private bool Held => dialog || picking || full || !started;

    private void Toggle()
    {
        // The click on the icon has itself just put the panel away, by taking the focus from it.
        if (AppWindow.IsVisible) Away();
        else if (Environment.TickCount64 - hidden > 400) Appear();
    }

    public void Appear()
    {
        if (!full) Place();
        AppWindow.Show();
        Activate();
        SetForegroundWindow(Handle);
        search.Focus(FocusState.Programmatic);
    }

    private void Away()
    {
        hidden = Environment.TickCount64;
        AppWindow.Hide();
    }

    private void Quit()
    {
        var apps = running.Values.Any(open => !open.Process.HasExited);
        if (apps || server is not null)
        {
            // The launcher holds the mark that says a project is open here, so it stays until its apps are closed.
            Appear();
            status.Text = apps ? "ARTO Launcher stays open while the apps it started are open."
                : "ARTO Launcher stays open while it is serving other PCs. To quit, choose Server, then Stop serving.";
            return;
        }
        quitting = true;
        Close();
    }

    private double Scale => GetDpiForWindow(Handle) / 96.0;

    // Bottom right of the working area, which is where the taskbar and its clock are.
    private void Place()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = (int)(MiniWidth * Scale);
        var height = Math.Min((int)(MiniHeight * Scale), area.Height - 16);
        AppWindow.MoveAndResize(new(area.X + area.Width - width - 8, area.Y + area.Height - height - 8, width, height));
    }

    private void SetFull(bool wanted)
    {
        var changed = full != wanted;
        full = wanted;
        if (AppWindow.Presenter is OverlappedPresenter window)
        {
            window.SetBorderAndTitleBar(true, wanted);
            window.IsResizable = window.IsMaximizable = window.IsMinimizable = wanted;
            window.IsAlwaysOnTop = !wanted;
        }
        AppWindow.IsShownInSwitchers = wanted;
        Arrange(wanted);
        if (!wanted) Place();
        else if (changed)
        {
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
            var (width, height) = (Math.Min((int)(1100 * Scale), area.Width), Math.Min((int)(720 * Scale), area.Height));
            AppWindow.MoveAndResize(new(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        }
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);
}
