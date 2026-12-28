using Microsoft.Win32;

namespace Esti.Infrastructure;

public enum SuiteApp { Launcher, Arto, Draft, Sheets }

/// <summary>Finds the other apps of the ARTO suite on this PC.</summary>
public static class SuiteApps
{
    private static (string Variable, string Folder, string Program, string Key) Of(SuiteApp app) => app switch
    {
        SuiteApp.Launcher => ("ARTO_LAUNCHER", "Arto.Launcher", "ArtoLauncher.exe", "HolagundiWorks.ArtoLauncher"),
        SuiteApp.Arto => ("ARTO_APP", "Arto", "Esti.WinUI.exe", "ESTI.WinUI.Beta"),
        SuiteApp.Draft => ("ARTO_DRAFT", "Arto.Cad", "ArtoDraft.exe", "HolagundiWorks.ArtoDraft"),
        _ => ("ARTO_SHEETS", "Arto.Sheets", "ArtoSheets.exe", "HolagundiWorks.ArtoSheets")
    };

    /// <summary>
    /// The app's program: named by its environment variable (for development), beside this app as the suite setup lays
    /// them out, or where its installer recorded it. Null when it is not on this PC.
    /// </summary>
    public static string? Find(SuiteApp app, string baseDirectory)
    {
        var (variable, folder, program, key) = Of(app);
        if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } named && File.Exists(named)) return named;
        var beside = Path.GetFullPath(Path.Combine(baseDirectory, "..", "..", folder, "app", program));
        if (File.Exists(beside)) return beside;
        if (!OperatingSystem.IsWindows()) return null;
        using var installed = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{key}");
        return installed?.GetValue("InstallLocation") is string location && File.Exists(Path.Combine(location, program))
            ? Path.Combine(location, program) : null;
    }
}
