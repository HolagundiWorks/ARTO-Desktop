using Microsoft.UI.Xaml;

namespace Arto.Launcher;

public sealed partial class App : Application
{
    private MainWindow? window;
    private Mutex? only;
    private EventWaitHandle? show;
    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // One program serves and connects. The setup marks a client PC with a file beside it.
        var client = Environment.GetCommandLineArgs().Contains("--client")
            || File.Exists(Path.Combine(AppContext.BaseDirectory, "client.mode"));
        // One launcher to a signed-in user: starting it again brings up the one that is running.
        only = new Mutex(true, @"Local\HolagundiWorks.ArtoLauncher", out var first);
        show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HolagundiWorks.ArtoLauncher.Show");
        if (!first)
        {
            show.Set();
            Exit();
            return;
        }
        window = new MainWindow(client);
        var queue = window.DispatcherQueue;
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => queue.TryEnqueue(window.Appear), null, Timeout.Infinite, executeOnlyOnce: false);
        window.Appear();
    }
}
