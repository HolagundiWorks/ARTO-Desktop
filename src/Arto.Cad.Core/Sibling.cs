namespace Arto.Cad;

/// <summary>Finds another ARTO program: installed in the same folder, or built beside this one.</summary>
public static class Sibling
{
    public static string? Find(string baseDirectory, string program, string project)
    {
        if (program == "ArtoLauncher.exe" && Environment.GetEnvironmentVariable("ARTO_LAUNCHER") is { } launcher && File.Exists(launcher))
            return launcher;
        var here = Path.Combine(baseDirectory, program);
        if (File.Exists(here)) return here;
        var installed = Path.GetFullPath(Path.Combine(baseDirectory, "..", "..", project, "app", program));
        if (File.Exists(installed)) return installed;
        if (program == "ArtoLauncher.exe" && OperatingSystem.IsWindows())
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\HolagundiWorks.ArtoLauncher");
            if (key?.GetValue("InstallLocation") is string folder && File.Exists(Path.Combine(folder, program)))
                return Path.Combine(folder, program);
        }
        // .../bin/<this project>/<configuration>/ beside .../bin/<that project>/<configuration>/.
        var configuration = new DirectoryInfo(baseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (configuration.Parent?.Parent is not { } bin) return null;
        var there = Path.Combine(bin.FullName, project, configuration.Name, program);
        return File.Exists(there) ? there : null;
    }
}
