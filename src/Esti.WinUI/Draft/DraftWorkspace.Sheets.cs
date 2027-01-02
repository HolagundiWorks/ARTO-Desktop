namespace Arto.Cad;

internal sealed partial class DraftWorkspace
{
    // ARTO starts Sheets, so the project is marked as open there too.
    private void OpenSheets()
    {
        openSheets();
        Refresh();
    }
}
