using System.Diagnostics;
using Esti.Infrastructure;

namespace Esti.WinUI;

/// <summary>
/// With ARTO Launcher installed, projects are created and chosen there, and ARTO works on the one it is given.
/// COBIT, and ARTO without the launcher, choose projects themselves as before.
/// </summary>
public sealed partial class ProjectWindow
{
    internal static string? Launcher { get; } = IsBuilder ? null : SuiteApps.Find(SuiteApp.Launcher, AppContext.BaseDirectory);

    private static bool Launched => !IsBuilder;

    internal static void StartLauncher()
    {
        if (Launcher is null) throw new InvalidOperationException("ARTO Launcher is required to select a project.");
        using var started = Process.Start(new ProcessStartInfo(Launcher) { WorkingDirectory = Path.GetDirectoryName(Launcher)! });
    }

    /// <summary>In place of the company's dashboard and project list: the open project, or the way to choose one.</summary>
    private void ShowLaunched()
    {
        if (project is not null && projectPath is not null)
        {
            ShowDashboard();
            return;
        }
        var page = Show("home", "No project open", showProjectTabs: false);
        page.Children.Add(Label("Projects are created and opened in ARTO Launcher."));
        page.Children.Add(Action("Open ARTO Launcher", () =>
        {
            StartLauncher();
            return Task.CompletedTask;
        }, true));
    }
}
