using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Esti.WinUI;

/// <summary>
/// The two modes of an open project. Quantity surveying has the project's pages, one of which shows the drawing with its measuring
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

    /// <summary>Opens the page that declares what a drawing was asked to change: its details, its levels or its sizes and types.</summary>
    private async void EditProject(string section) => await Run(async () =>
    {
        await SwitchWorkspace();
        if (IsDrafting) return;
        if (section == "levels") ShowBuildingSetup(editing: true, selectedTab: 1);
        else if (section == "standards") ShowStandards();
        else ShowDetails(project!.Details, true);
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
                ReportStatus("Save or cancel the current edit before switching to Draft.", Alert.Error);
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

    private void FitPlace(object sender, SizeChangedEventArgs args) => FitPlace();

    /// <summary>A narrow window keeps room for the settings: the number goes first, then the company is its icon alone.</summary>
    private void FitPlace()
    {
        var width = ShellRoot.ActualWidth;
        ProjectNumber.Visibility = ProjectNumber.Text.Length > 0 && width >= 1200 ? Visibility.Visible : Visibility.Collapsed;
        CompanyName.Visibility = width >= 900 ? Visibility.Visible : Visibility.Collapsed;
        CompanyName.MaxWidth = width >= 1200 ? 200 : 120;
        CompanyButton.MinWidth = 0;
        ((Grid)CompanyButton.Content).ColumnSpacing = width >= 900 ? WorkspaceSpacing.Related : 0;
        ProjectTitle.MaxWidth = width >= 1200 ? 280 : width >= 900 ? 160 : width >= 760 ? 90 : 160;
        // Too narrow for one line, so the place stands under the rest.
        var two = width > 0 && width < 760;
        Grid.SetRow(PlaceBand, two ? 1 : 0);
        Grid.SetColumnSpan(PlaceBand, two ? 2 : 1);
        Grid.SetColumn(StatusBand, two ? 0 : 1);
        Grid.SetColumnSpan(StatusBand, two ? 2 : 1);
        editor?.CompactTools(width < 1100);
    }

    /// <summary>The drawing on screen, to draw or to measure, or null on a page without one.</summary>
    private Arto.Cad.DraftWorkspace? Drawn => IsDrafting || activeSection == "measure" ? editor : null;

    /// <summary>The bottom bar keeps its parts on every page. Without a drawing on screen the settings for it are inactive.</summary>
    private void FitBottomBar()
    {
        if (IsBuilder) return;
        var drawn = Drawn;
        var tools = editor?.Tools ?? (idleTools ??= Arto.Cad.DraftWorkspace.IdleTools());
        if (!ReferenceEquals(DrawingTools.Content, tools)) DrawingTools.Content = tools;
        DrawingTools.IsEnabled = drawn is not null;
        DrawingPlace.Child = drawn?.Place;
        DrawingPlace.Visibility = drawn is null ? Visibility.Collapsed : Visibility.Visible;
        StatusLine.Visibility = drawn is null ? Visibility.Visible : Visibility.Collapsed;
        FitPlace();
        RefreshMenus();
    }

    private Panel? idleTools;

    // The drawing to measure fills the window as it does in Drafting. Other pages have a frame.
    private void FitFrame(bool drawing)
    {
        CommandBand.Visibility = drawing ? Visibility.Collapsed : Visibility.Visible;
        // The drawing brings its own tabs, at the same place.
        TabBand.Visibility = HeadBand.Visibility = drawing ? Visibility.Collapsed : Visibility.Visible;
        Workspace.Margin = new(drawing ? 0 : 44, 0, 0, 0);
        PageFrame.Margin = drawing ? new(0) : new(4, 0, 4, 0);
        PageFrame.BorderThickness = new(drawing ? 0 : 1);
        FitBottomBar();
    }

    // Messages have no line of their own while a drawing is on screen, so they go to its command history.
    private void TellDrawing()
    {
        if (Status.Text.Length > 0) Drawn?.Tell(Status.Text, statusAlert is Alert.Error or Alert.Warning);
    }

    /// <summary>Shows one mode's controls and puts the other's away.</summary>
    private void ShowMode(bool drafting)
    {
        MenuHost.Visibility = drafting ? Visibility.Collapsed : Visibility.Visible;
        DrawingHost.Visibility = drafting ? Visibility.Visible : Visibility.Collapsed;
        // Another company is opened from Quantity surveying, where the pages that ask about unsaved work are.
        CompanyButton.IsEnabled = !drafting;
        foreach (var shortcut in ShellRoot.KeyboardAccelerators) shortcut.IsEnabled = !drafting;
        MarkMode();
        FitBottomBar();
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
                async () => await Run(() => OpenIn(SuiteApp.Sheets, projectPath!, folder)), EditProject, CompanyLogo);
            editorFolder = folder;
        }
        return editor;
    }

    private static void Detach(Arto.Cad.DraftWorkspace workspace) => (workspace.View.Parent as Panel)?.Children.Remove(workspace.View);

    /// <summary>The drawing in Quantity surveying: to look at and measure, not to edit.</summary>
    private void ShowMeasure()
    {
        var opened = OpenDrawing();
        Show("measure", "Measure");
        Detach(opened);
        var holder = new Grid();
        AutomationProperties.SetName(holder, "Measure the drawing");
        holder.Children.Add(opened.View);
        Workspace.Content = holder;
        opened.Measure(true);
        FitBottomBar();
    }

    // What was measured is kept as the page is left. A drawing that cannot be saved stays open, and closing asks about it.
    private async Task SaveMeasured()
    {
        if (editor is null || IsDrafting) return;
        if (await editor.SaveForSwitch()) KeepInStep(false);
        else if (editor.Dirty) ReportStatus("The drawing could not be saved. Open Measure to see why.", Alert.Error);
    }
}
