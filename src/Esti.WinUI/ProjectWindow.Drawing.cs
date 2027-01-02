using Esti.Infrastructure;
using Microsoft.UI.Xaml;

namespace Esti.WinUI;

public sealed partial class ProjectWindow
{
    private Arto.Cad.DraftWorkspace? editor;
    private string? editorFolder;

    private async void ToggleDrawing(object sender, RoutedEventArgs args) => await Run(SwitchWorkspace);
    private async void ReturnToProject() => await Run(SwitchWorkspace);
    private async void OpenDrawingBoq(object sender, RoutedEventArgs args) => await Run(async () =>
    {
        await SwitchWorkspace();
        if (DrawingHost.Visibility == Visibility.Collapsed && activeSection != "draft-boq") ShowDraftBoq();
    });

    private async Task SwitchWorkspace()
    {
        if (project is null || projectPath is null || readOnly || IsBuilder) return;
        var entering = DrawingHost.Visibility != Visibility.Visible;
        if (entering)
        {
            if (hasPendingEdit?.Invoke() == true)
            {
                ReportStatus("Save or cancel the current edit before opening Draft.");
                return;
            }
            var folder = ProjectFolders.DrawingFolder(project);
            if (folder is null)
            {
                folder = ProjectFolders.Ensure(workbook, projectPath);
                project = workbook.Open(projectPath);
            }
            if (editorFolder is not null && !StringComparer.OrdinalIgnoreCase.Equals(folder, editorFolder))
                throw new InvalidOperationException("Close this project and open it again to use the changed drawing folder.");
            if (!Directory.Exists(folder) || !File.Exists(SyncLink?.File))
                throw new IOException("The linked drawing folder is unavailable.");
            if (editor is null)
            {
                editor = new Arto.Cad.DraftWorkspace(this, folder, ReturnToProject,
                    async () => await Run(() => OpenIn(SuiteApp.Sheets, projectPath!, folder)));
                editorFolder = folder;
                DrawingHost.Children.Add(editor.View);
            }
            DrawingProject.Text = project.Details.Name;
        }
        else if (editor is null || !await editor.SaveForSwitch()) return;

        var drafting = entering ? Visibility.Visible : Visibility.Collapsed;
        var estimating = entering ? Visibility.Collapsed : Visibility.Visible;
        Sidebar.Visibility = ShellMenu.Visibility = StatusBand.Visibility = estimating;
        DrawingHost.Visibility = DrawingProject.Visibility = BackToBoq.Visibility = drafting;
        SwitchDrawing.Content = entering ? "Estimating" : "Draft";
        foreach (var shortcut in ShellRoot.KeyboardAccelerators) shortcut.IsEnabled = !entering;
        if (entering) editor!.FocusCommand();
        else
        {
            KeepInStep(true);
            if (activeSection == "draft-boq") ShowDraftBoq();
            SwitchDrawing.Focus(FocusState.Programmatic);
        }
    }
}
