namespace Arto.Cad;

internal sealed partial class DraftWorkspace
{
    private void OpenSheets()
    {
        var launcher = Sibling.Find(AppContext.BaseDirectory, "ArtoLauncher.exe", "Arto.Launcher");
        if (launcher is null) session.Say("ARTO Launcher was not found.");
        else using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(launcher)
            { WorkingDirectory = Path.GetDirectoryName(launcher)! })) { }
        Refresh();
    }
}
