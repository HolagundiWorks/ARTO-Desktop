using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Esti.WinUI;

/// <summary>
/// The two modes of an open project. Estimation has the project's pages, one of which shows the drawing with its measuring
/// tools only. Drafting has the drawing to itself, with everything that edits it. Both show the one open drawing.
/// </summary>
public sealed partial class ProjectWindow
{
    private Arto.Cad.DraftWorkspace? editor;
    private string? editorFolder;

    private bool CanMeasure => !IsBuilder && HasWorkbook && !readOnly && projectPath is not null;
    private bool IsDrafting => DrawingHost.Visibility == Visibility.Visible;

    private async void ChooseMode(object sender, RoutedEventArgs args)
    {
        if (ReferenceEquals(sender, DraftingMode) != IsDrafting) await Run(SwitchWorkspace);
        // The mode in use stays marked when it was pressed again, or could not be left.
        MarkMode();
    }

    private void MarkMode() => (EstimationMode.IsChecked, DraftingMode.IsChecked) = (!IsDrafting, IsDrafting);

    private async void ReturnToProject() => await Run(SwitchWorkspace);

    private async void OpenDrawingBoq() => await Run(async () =>
    {
        await SwitchWorkspace();
        if (!IsDrafting && activeSection != "draft-boq") ShowDraftBoq();
    });

    private async void EditProjectDetails() => await Run(async () =>
    {
        await SwitchWorkspace();
        if (!IsDrafting) ShowDetails(project!.Details, true);
    });

    /// <summary>The company's logo as the project carries it.</summary>
    private byte[]? CompanyLogo() => project?.Details.Profile.CompanyDirectoryDetails?.LogoData is { Length: > 0 } data
        ? Convert.FromBase64String(data) : null;

    private async Task SwitchWorkspace()
    {
        if (!CanMeasure) return;
        if (!IsDrafting)
        {
            if (hasPendingEdit?.Invoke() == true)
            {
                ReportStatus("Save or cancel the current edit before switching to Drafting.");
                return;
            }
            var opened = OpenDrawing();
            Detach(opened);
            DrawingHost.Children.Add(opened.View);
            opened.Measure(false);
            ShowMode(true);
            opened.FocusCommand();
            return;
        }
        if (editor is null || !await editor.SaveForSwitch()) return;
        ShowMode(false);
        KeepInStep(true);
        if (activeSection == "draft-boq") ShowDraftBoq();
        else if (activeSection == "measure") ShowMeasure();
        else EstimationMode.Focus(FocusState.Programmatic);
    }

    private void MoveStatus(object sender, SizeChangedEventArgs args) => PlaceStatus();

    private void FitPlace(object sender, SizeChangedEventArgs args) => FitPlace();

    /// <summary>A narrow window keeps room for the settings: the number goes first, then the company is its icon alone.</summary>
    private void FitPlace()
    {
        var width = ShellRoot.ActualWidth;
        ProjectNumber.Visibility = ProjectNumber.Text.Length > 0 && width >= 1200 ? Visibility.Visible : Visibility.Collapsed;
        CompanyName.Visibility = width >= 900 ? Visibility.Visible : Visibility.Collapsed;
        CompanyName.MaxWidth = width >= 1200 ? 200 : 120;
        ProjectTitle.MaxWidth = width >= 1200 ? 280 : width >= 900 ? 160 : width >= 760 ? 90 : 160;
        PlaceStatus();
    }

    // What the mode shows of its own at the foot starts after the place.
    private void PlaceStatus()
    {
        StatusBand.Padding = new(PlaceBand.ActualWidth + 24, 1, 8, 1);
        if (IsDrafting) editor?.ClearOf(PlaceBand);
    }

    /// <summary>Shows one mode's controls and puts the other's away.</summary>
    private void ShowMode(bool drafting)
    {
        // The drawing's own status line stands beside the company and project.
        if (drafting) editor!.ClearOf(PlaceBand);
        MenuHost.Visibility = ShellMenu.Visibility = StatusBand.Visibility = drafting ? Visibility.Collapsed : Visibility.Visible;
        DrawingHost.Visibility = drafting ? Visibility.Visible : Visibility.Collapsed;
        // Another company is opened from Estimation, where the pages that ask about unsaved work are.
        CompanyButton.IsEnabled = !drafting;
        foreach (var shortcut in ShellRoot.KeyboardAccelerators) shortcut.IsEnabled = !drafting;
        MarkMode();
    }

    /// <summary>The project's drawing, opened the first time either mode needs it.</summary>
    private Arto.Cad.DraftWorkspace OpenDrawing()
    {
        var folder = ProjectFolders.DrawingFolder(project!);
        if (folder is null)
        {
            folder = ProjectFolders.Ensure(workbook, projectPath!);
            project = workbook.Open(projectPath!);
        }
        if (editorFolder is not null && !StringComparer.OrdinalIgnoreCase.Equals(folder, editorFolder))
            throw new InvalidOperationException("Close this project and open it again to use the changed drawing folder.");
        if (!Directory.Exists(folder) || !File.Exists(SyncLink?.File))
            throw new IOException("The linked drawing folder is unavailable.");
        if (editor is null)
        {
            editor = new Arto.Cad.DraftWorkspace(this, folder, ReturnToProject, OpenDrawingBoq,
                async () => await Run(() => OpenIn(SuiteApp.Sheets, projectPath!, folder)), EditProjectDetails, CompanyLogo);
            editorFolder = folder;
        }
        return editor;
    }

    private static void Detach(Arto.Cad.DraftWorkspace workspace) => (workspace.View.Parent as Panel)?.Children.Remove(workspace.View);

    /// <summary>The drawing in Estimation: to look at and measure, not to edit.</summary>
    private void ShowMeasure()
    {
        var opened = OpenDrawing();
        Show("measure", "Measure");
        Detach(opened);
        var holder = new Grid();
        holder.Children.Add(opened.View);
        Workspace.Content = holder;
        opened.Measure(true);
    }

    // What was measured is kept as the page is left. A drawing that cannot be saved stays open, and closing asks about it.
    private async Task SaveMeasured()
    {
        if (editor is null || IsDrafting) return;
        if (await editor.SaveForSwitch()) KeepInStep(false);
        else if (editor.Dirty) ReportStatus("The drawing could not be saved. Open Measure to see why.");
    }
}
