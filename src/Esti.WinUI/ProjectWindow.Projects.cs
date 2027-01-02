using System.Data.Common;
using System.Diagnostics;
using Esti.Domain;
using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace Esti.WinUI;

/// <summary>
/// ARTO's projects: each a folder with its project file and drawings, made here and opened here, in ARTO Sheets or in
/// ARTO Model. COBIT keeps its projects as single files, as before.
/// </summary>
public sealed partial class ProjectWindow
{
    /// <summary>Held while ARTO has a project open, so that someone else on a shared drive is told.</summary>
    private ProjectUse? projectUse;
    private string? usedFolder;
    private readonly Dictionary<(SuiteApp, string), Process> companions = [];

    private CompanyDesk Desk => new(company, workbook as SqliteProjectWorkbook
        ?? throw new InvalidOperationException("Projects cannot be made here."));

    private string Person => $"{signedInUser?.Name ?? remote?.User ?? Environment.UserName} on {Environment.MachineName}";

    private static string FolderOf(string file) => Path.GetDirectoryName(Path.GetFullPath(file))!;

    /// <summary>
    /// Marks the project as open in ARTO. Returns who else has it, or nothing. A warning, not a lock: the project opens
    /// either way.
    /// </summary>
    private string Claim(string file)
    {
        if (IsBuilder) return "";
        var folder = FolderOf(file);
        if (projectUse is not null && StringComparer.OrdinalIgnoreCase.Equals(folder, usedFolder)) return "";
        Release();
        try { projectUse = ProjectUse.Take(folder, SuiteApp.Arto, Person, out var holder); usedFolder = folder; return projectUse is null ? holder : ""; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A folder that cannot be written to holds a project that is only read.
            App.Log.Error("project in use", error);
            return "";
        }
    }

    /// <summary>Claims a project about to be opened, asking first when someone else has it.</summary>
    private async Task<bool> ClaimFor(string file)
    {
        var holder = Claim(file);
        if (holder.Length == 0 || await ConfirmAsync("Already open",
            $"{holder} has this project open in ARTO. Changes made by one of you can overwrite the other's.", "Open anyway")) return true;
        Reclaim();
        return false;
    }

    /// <summary>Puts the marker back on the project the window holds, after another was asked for and not opened.</summary>
    private void Reclaim()
    {
        if (projectPath is null || readOnly) Release();
        else Claim(projectPath);
    }

    private void Release()
    {
        projectUse?.Dispose();
        (projectUse, usedFolder) = (null, null);
    }

    /// <summary>Asks about unsaved work, the drawing's too, before the window is given to another project.</summary>
    private async Task<bool> CanLeaveProject()
    {
        return await CanLeave() && await CanLeaveDrawing();
    }

    /// <summary>The drawing's part of that, for a caller that has already asked about the page on screen.</summary>
    private async Task<bool> CanLeaveDrawing()
    {
        if (editor is null) return true;
        if (!await editor.ConfirmClose()) return false;
        CloseDraft();
        return true;
    }

    private void CloseDraft()
    {
        if (editor is null) return;
        editor.Close();
        Detach(editor);
        (editor, editorFolder) = (null, null);
        // The window is not left at an empty drawing.
        ShowMode(false);
    }

    /// <summary>Puts the drawing workspace away before another project takes the window.</summary>
    private void DropDraft()
    {
        if (editor is null) return;
        if (editor.Dirty)
            throw new InvalidOperationException("The drawing has changes that are not saved. Switch to Draft and save it first.");
        CloseDraft();
    }

    private void ForgetProject()
    {
        DropDraft();
        Release();
        project = null;
        projectPath = null;
        readOnly = false;
    }

    private async Task<bool> ConfirmAsync(string title, string message, string yes) => await ShowDialogAsync(new ContentDialog
    {
        Title = title, Content = Label(message), PrimaryButtonText = yes, CloseButtonText = "Cancel",
        DefaultButton = ContentDialogButton.Close
    }) == ContentDialogResult.Primary;

    /// <summary>Buttons under a project list for what is done to a chosen project besides opening it here.</summary>
    private Panel ProjectTools(Func<string?> chosen) => Actions(
        Action("Open in ARTO Sheets", () => chosen() is { } file ? OpenIn(SuiteApp.Sheets, file, null) : Task.CompletedTask),
        Action("Open in ARTO Model", () => chosen() is { } file ? OpenIn(SuiteApp.Model, file, null) : Task.CompletedTask),
        Action("Duplicate…", () => chosen() is { } file ? DuplicateListed(file) : Task.CompletedTask),
        Action("Folder", () =>
        {
            if (chosen() is { } file)
            {
                using var opened = Process.Start(new ProcessStartInfo(FolderOf(file)) { UseShellExecute = true });
            }
            return Task.CompletedTask;
        }));

    /// <summary>Opens a project of the list here, asking first when someone else has it open.</summary>
    private async Task OpenListed(string file, System.Action then)
    {
        if (!await CanLeaveProject()) return;
        if (!await ClaimFor(file)) return;
        try { Open(file, false); }
        finally { Reclaim(); }
        then();
    }

    /// <summary>Starts ARTO Sheets or ARTO Model on the project's drawing folder.</summary>
    private async Task OpenIn(SuiteApp app, string file, string? folder)
    {
        var name = app == SuiteApp.Model ? "ARTO Model" : "ARTO Sheets";
        // A second copy of an app on the same project would fight the first over its changes.
        var key = (app, Path.GetFullPath(file));
        if (companions.TryGetValue(key, out var open) && !open.HasExited)
        {
            ReportStatus($"{name} already has this project open.", Alert.Error);
            return;
        }
        var program = SuiteApps.Find(app, AppContext.BaseDirectory)
            ?? throw new InvalidOperationException($"{name} is not installed on this PC.");
        folder ??= Desk.DrawingFolder(file);
        var use = ProjectUse.Take(FolderOf(file), app, Person, out var holder);
        if (use is null && !await ConfirmAsync("Already open",
            $"{holder} has this project open in {name}. Changes made by one of you can overwrite the other's.", "Open anyway")) return;
        try
        {
            var start = new ProcessStartInfo(program) { WorkingDirectory = Path.GetDirectoryName(program)! };
            // ARTO Model is built on Blender, which takes a bare path for a model to open; what follows "--" is its own.
            start.ArgumentList.Add(app == SuiteApp.Model ? "--" : "--project");
            start.ArgumentList.Add(folder);
            var begun = Process.Start(start) ?? throw new InvalidOperationException($"{name} did not start.");
            companions[key] = begun;
            begun.EnableRaisingEvents = true;
            begun.Exited += (_, _) => use?.Dispose();
        }
        catch
        {
            use?.Dispose();
            throw;
        }
        ReportStatus($"Opening {name}…", Alert.Information);
    }

    private void OpenOffice()
    {
        var office = SuiteApps.Find(SuiteApp.Office, AppContext.BaseDirectory)
            ?? throw new InvalidOperationException("ARTO Office is not installed on this PC.");
        using var opened = Process.Start(new ProcessStartInfo(office) { WorkingDirectory = Path.GetDirectoryName(office)! });
    }

    /// <summary>On the dashboard: how many filings are due, to those who may open ARTO Office.</summary>
    private void FilingsDue(StackPanel page)
    {
        if (IsBuilder || LocalRole < UserRole.Manager || !File.Exists(Path.Combine(company.Folder, "Office", "office.db"))) return;
        try
        {
            var due = new OfficeStore(company.Folder).Attention(DateOnly.FromDateTime(DateTime.Today))
                .Count(notice => notice.Kind == OfficeStore.Filings.Name);
            if (due == 0) return;
            var section = WorkspaceSection("Filings due");
            section.Children.Add(Label($"{Counted.Of(due, "filing")} due or overdue."));
            section.Children.Add(Actions(Action("Open ARTO Office", () => { OpenOffice(); return Task.CompletedTask; })));
            page.Children.Add(section);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DbException)
        {
            App.Log.Error("filings", error);
        }
    }

    private async Task DuplicateListed(string file)
    {
        RequireRole(UserRole.Estimator, "copy projects");
        var source = workbook.OpenReadOnly(file).Project;
        if (await AskName(source.Details.Name) is not { } name) return;
        Desk.Duplicate(file, name);
        ShowProjects();
        ReportStatus("Project copied.");
    }

    private async Task<string?> AskName(string original)
    {
        var panel = new StackPanel { Spacing = WorkspaceSpacing.Related, MinWidth = 320 };
        var name = AddText(panel, "Project name", original + " copy");
        return await ShowDialogAsync(new ContentDialog
        {
            Title = "Duplicate project", Content = panel, PrimaryButtonText = "Duplicate", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        }) == ContentDialogResult.Primary && name.Text.Trim().Length > 0 ? name.Text.Trim() : null;
    }

    /// <summary>
    /// Three steps: the project, who it is for and with, then units and where it is kept. Makes the project folder and its drawing
    /// database, on this PC or on the server a client PC is connected to.
    /// </summary>
    private async Task NewProjectFolder()
    {
        RequireRole(UserRole.Estimator, "create projects");
        var steps = new[] { new StackPanel { Spacing = 8 }, new StackPanel { Spacing = 8 }, new StackPanel { Spacing = 8 } };
        var name = AddText(steps[0], "Project name", "");
        var code = AddText(steps[0], "Project code (leave empty for the next number)", "");
        var location = AddText(steps[0], "Site location", "");
        var client = new PartyChoice(steps[1], "Client", "");
        var contractor = new PartyChoice(steps[1], "Contractor", "");
        var thirdParties = new ThirdPartyChoice(this, steps[1], null);
        steps[1].Children.Add(WherePartiesAre());
        void Lists()
        {
            var profile = office.Read();
            client.List(profile.Clients.Select(item => item.Name));
            contractor.List(profile.Contractors.Select(item => item.Name));
            thirdParties.List(profile);
        }
        Lists();
        var system = new ComboBox { Header = "Units (cannot be changed later)", ItemsSource = new[] { "Metric", "Imperial" }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var unit = new ComboBox { Header = "Drawing unit", ItemsSource = new[] { "mm", "cm", "m" }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        system.SelectionChanged += (_, _) =>
        {
            unit.ItemsSource = system.SelectedIndex == 0 ? new[] { "mm", "cm", "m" } : new[] { "ft", "in" };
            unit.SelectedIndex = 0;
        };
        steps[2].Children.Add(system);
        steps[2].Children.Add(unit);
        var parent = new TextBox { Header = "Make the project folder in", Text = company.ProjectsFolder, IsSpellCheckEnabled = false };
        if (remote is null)
        {
            steps[2].Children.Add(parent);
            var browse = new Button { Content = "Browse…" };
            browse.Click += async (_, _) =>
            {
                if (await new FolderPicker(AppWindow.Id).PickSingleFolderAsync() is { } picked) parent.Text = picked.Path;
            };
            steps[2].Children.Add(browse);
            steps[2].Children.Add(Label("Client PCs open only the projects kept in the company's projects folder."));
        }
        else steps[2].Children.Add(Label("The project is made in the server's projects folder."));

        var titles = new[] { "Project", "Client and third parties", "Units and folder" };
        var heading = Label("");
        var said = Label("");
        var holder = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch };
        var panel = new StackPanel { Spacing = 8, Width = 330, MinHeight = 300 };
        foreach (var child in new UIElement[] { heading, holder, said }) panel.Children.Add(child);
        var step = 0;
        var made = "";
        var wizard = new ContentDialog
        {
            Title = "New project", Content = panel, PrimaryButtonText = "Next", SecondaryButtonText = "Back",
            CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary
        };
        void Step()
        {
            heading.Text = $"Step {step + 1} of 3 · {titles[step]}";
            holder.Content = steps[step];
            wizard.PrimaryButtonText = step == 2 ? "Create" : "Next";
            wizard.IsSecondaryButtonEnabled = step > 0;
            said.Text = "";
        }
        wizard.SecondaryButtonClick += (_, args) => { args.Cancel = true; step = Math.Max(0, step - 1); Step(); };
        wizard.PrimaryButtonClick += async (_, args) =>
        {
            if (step == 0 && name.Text.Trim().Length == 0)
            {
                args.Cancel = true;
                said.Text = "Enter a project name.";
                return;
            }
            if (step < 2)
            {
                args.Cancel = true;
                step++;
                Step();
                return;
            }
            var deferral = args.GetDeferral();
            try
            {
                if (remote is null && !Path.IsPathFullyQualified(parent.Text)) throw new ArgumentException("Give the folder as a full path.");
                var details = office.WithParties(new ProjectDetails(code.Text, name.Text, location.Text, client.Name)
                {
                    Profile = new ProjectProfile
                    {
                        Contractor = contractor.Name, ThirdParties = thirdParties.Value,
                        UnitSystem = system.SelectedIndex == 0 ? ProjectProfile.Metric : ProjectProfile.Imperial,
                        DrawingUnit = (string)unit.SelectedItem
                    }
                });
                made = remote is null ? Desk.Create(details, parent.Text) : await remote.Create(details);
            }
            catch (Exception error) when (CompanyDesk.Expected(error))
            {
                args.Cancel = true;
                said.Text = error.Message;
            }
            finally { deferral.Complete(); }
        };
        Step();
        // The page under the dialog reads the lists again too, once it is closed.
        var page = partiesChanged;
        partiesChanged = Lists;
        try { if (await ShowDialogAsync(wizard) != ContentDialogResult.Primary || made.Length == 0) return; }
        finally { partiesChanged = page; }
        if (remote is null) await OpenListed(made, ShowDashboard);
        else await ShowServerDesk();
        ReportStatus("Project created.");
    }
}
