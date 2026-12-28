using Microsoft.UI.Xaml;

namespace Arto.Launcher;

public sealed partial class App : Application
{
    private Window? window;
    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // One program serves and connects. The setup marks a client PC with a file beside it.
        var client = Environment.GetCommandLineArgs().Contains("--client")
            || File.Exists(Path.Combine(AppContext.BaseDirectory, "client.mode"));
        window = new MainWindow(client);
        window.Activate();
    }
}
