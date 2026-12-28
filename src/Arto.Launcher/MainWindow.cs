using System.Diagnostics;
using System.Runtime.InteropServices;
using Esti.Domain;
using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;

namespace Arto.Launcher;

/// <summary>The company's projects, a wizard for a new one, and the apps that open the chosen project.</summary>
internal sealed partial class MainWindow : Window
{
    private readonly Grid root = new();
    private readonly ListView list = new();
    private readonly TextBox search = new() { PlaceholderText = "Search projects" };
    private readonly StackPanel detail = new() { Spacing = 8, Padding = new(24, 16, 24, 16) };
    private readonly TextBlock company = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new(16, 4, 16, 6) };
    private readonly Dictionary<(SuiteApp, string), (Process Process, ProjectUse? Use)> running = [];
    private Company data = null!;
    private IReadOnlyList<Entry> projects = [];
    private CompanyUser? user;
    private bool dialog;
    private bool managingUsers;

    private bool CanEdit => user is null || user.Role != UserRole.Viewer;

    public MainWindow()
    {
        Title = "ARTO Launcher";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "arto.ico"));
        AppWindow.TitleBar.PreferredTheme = Microsoft.UI.Windowing.TitleBarTheme.Light;
        AppWindow.Resize(new(1180, 760));
        Build();
        Content = root;
        // The launcher holds the mark that says a project is open here, so it stays until its apps are closed.
        AppWindow.Closing += (_, args) =>
        {
            if (!running.Values.Any(open => !open.Process.HasExited)) return;
            args.Cancel = true;
            if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter window) window.Minimize();
            status.Text = "ARTO Launcher stays open while the apps it started are open.";
        };
        root.Loaded += async (_, _) => await Start();
        // Another app may have changed a project while the launcher was in the background.
        Activated += (_, args) => { if (args.WindowActivationState != WindowActivationState.Deactivated && data is not null && !dialog && !managingUsers) Reload(Selected?.File); };
    }

    private Entry? Selected => list.SelectedItem as Entry;

    private static object Resource(string key) => Application.Current.Resources[key];

    private static TextBlock Text(string text, bool caption = false, bool heading = false) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontFamily = (FontFamily)Resource("EstiFont"),
        FontSize = heading ? 20 : caption ? 12 : 13,
        FontWeight = heading ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
        Foreground = (Brush)Resource(caption ? "EstiTextSecondary" : "EstiText")
    };

    private Button Command(string text, Action act, bool primary = false, bool enabled = true)
    {
        var button = new Button { Content = text, IsEnabled = enabled, MinHeight = 28 };
        if (primary) button.Style = (Style)Resource("AccentButtonStyle");
        button.Click += (_, _) => Try(act);
        return button;
    }

    private void Try(Action act)
    {
        try { act(); }
        catch (Exception error) when (Company.Expected(error)) { status.Text = error.Message; }
    }

    private void Build()
    {
        root.Background = (Brush)Resource("EstiBackground");
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });

        var header = new Grid { Padding = new(16, 10, 16, 10), ColumnSpacing = 8, BorderBrush = (Brush)Resource("EstiBorder"), BorderThickness = new(0, 0, 0, 1) };
        header.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var title = new StackPanel();
        title.Children.Add(Text("ARTO", heading: true));
        company.FontSize = 12;
        company.Foreground = (Brush)Resource("EstiTextSecondary");
        title.Children.Add(company);
        header.Children.Add(title);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(Command("New project", () => _ = NewProject(), primary: true));
        actions.Children.Add(Command("Add existing…", () => _ = AddExisting()));
        actions.Children.Add(Command("Company…", () => _ = ChangeCompany()));
        actions.Children.Add(Command("Users…", ShowUsers));
        Grid.SetColumn(actions, 1);
        header.Children.Add(actions);
        root.Children.Add(header);

        var body = new Grid();
        body.ColumnDefinitions.Add(new() { Width = new(340) });
        body.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var left = new Grid { BorderBrush = (Brush)Resource("EstiBorder"), BorderThickness = new(0, 0, 1, 0), Background = (Brush)Resource("EstiLayer") };
        left.RowDefinitions.Add(new() { Height = GridLength.Auto });
        left.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        search.Margin = new(8);
        search.TextChanged += (_, _) => Filter(Selected?.File);
        AutomationProperties.SetName(list, "Projects");
        list.SelectionChanged += (_, _) => ShowDetail();
        Grid.SetRow(list, 1);
        left.Children.Add(search);
        left.Children.Add(list);
        body.Children.Add(left);
        var scroll = new ScrollViewer { Content = detail };
        Grid.SetColumn(scroll, 1);
        body.Children.Add(scroll);
        Grid.SetRow(body, 1);
        root.Children.Add(body);
        Grid.SetRow(status, 2);
        root.Children.Add(status);
    }

    private async Task Start()
    {
        if (data is not null) return;
        try
        {
            var arto = SuiteApps.Find(SuiteApp.Arto, AppContext.BaseDirectory);
            data = new Company(arto is null ? null : Path.GetDirectoryName(arto));
            if (data.Accounts.Required && !await SignIn(data.Accounts)) { Close(); return; }
            Reload(null);
        }
        catch (Exception error) when (Company.Expected(error)) { status.Text = error.Message; }
    }

    private void Reload(string? select)
    {
        Try(() =>
        {
            var name = data.Name;
            company.Text = string.Join(" · ", new[]
            {
                name, data.Folder, data.OnNetwork ? "network folder" : "",
                user is null ? "" : $"signed in as {user.Name} ({user.Role})"
            }.Where(part => part.Length > 0));
            projects = data.Projects();
            Filter(select);
        });
    }

    private void Filter(string? select)
    {
        var wanted = search.Text.Trim();
        var shown = projects.Where(entry => wanted.Length == 0 || entry.Title.Contains(wanted, StringComparison.OrdinalIgnoreCase)
            || (entry.Project?.Details.Client.Contains(wanted, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        list.ItemsSource = shown;
        list.SelectedItem = shown.FirstOrDefault(entry => entry.File == select) ?? shown.FirstOrDefault();
        ShowDetail();
    }

    private void ShowDetail()
    {
        managingUsers = false;
        detail.Children.Clear();
        if (Selected is not { } entry)
        {
            detail.Children.Add(Text(projects.Count == 0 ? "No projects yet. Choose New project to start one." : "No project matches the search."));
            return;
        }
        detail.Children.Add(Text(entry.Title, heading: true));
        if (entry.Project is not { } project)
        {
            detail.Children.Add(Text(entry.Problem));
            detail.Children.Add(Text(entry.File, caption: true));
            detail.Children.Add(Command("Remove from list", () => { data.Remove(entry.File); Reload(null); }, enabled: CanEdit));
            return;
        }

        var apps = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(0, 8, 0, 8) };
        foreach (var (app, label) in new[] { (SuiteApp.Arto, "ARTO"), (SuiteApp.Draft, "ARTO Draft"), (SuiteApp.Sheets, "ARTO Sheets") })
        {
            var installed = SuiteApps.Find(app, AppContext.BaseDirectory) is not null;
            var button = Command($"Open in {label}", () => _ = Launch(app, entry), primary: app == SuiteApp.Arto, enabled: installed);
            if (!installed) ToolTipService.SetToolTip(button, $"{label} is not installed.");
            apps.Children.Add(button);
        }
        detail.Children.Add(apps);

        var about = project.Details;
        var rows = new Grid { ColumnSpacing = 24, RowSpacing = 6, MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
        rows.ColumnDefinitions.Add(new() { Width = new(140) });
        rows.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        foreach (var (label, value) in new[]
        {
            ("Project code", about.Number), ("Location", about.Location), ("Client", about.Client),
            ("Client address", about.Profile.ClientAddress), ("Client contact", about.Profile.ClientContact),
            ("Units", about.Profile.UnitSystem.Length == 0 ? "Not chosen" : $"{about.Profile.UnitSystem}, drawings in {about.Profile.DrawingUnit}"),
            ("Drawing folder", ProjectFolders.DrawingFolder(project) ?? "Made when a drawing app first opens the project"),
            ("Project file", entry.File)
        })
        {
            rows.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var key = Text(label, caption: true);
            var said = Text(value.Length == 0 ? "–" : value);
            said.MaxWidth = 520;
            said.IsTextSelectionEnabled = true;
            Grid.SetRow(key, rows.RowDefinitions.Count - 1);
            Grid.SetRow(said, rows.RowDefinitions.Count - 1);
            Grid.SetColumn(said, 1);
            rows.Children.Add(key);
            rows.Children.Add(said);
        }
        detail.Children.Add(rows);

        var manage = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(0, 12, 0, 0) };
        manage.Children.Add(Command("Edit details…", () => _ = Edit(entry), enabled: CanEdit));
        manage.Children.Add(Command("Open folder", () =>
        {
            var folder = Path.GetDirectoryName(entry.File)!;
            using var opened = Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }));
        manage.Children.Add(Command("Remove from list", () => _ = Remove(entry), enabled: CanEdit));
        detail.Children.Add(manage);
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    private async Task Launch(SuiteApp app, Entry entry)
    {
        try
        {
            // A second copy of an app on the same project would fight the first over its changes.
            if (running.TryGetValue((app, entry.File), out var open) && !open.Process.HasExited)
            {
                open.Process.Refresh();
                SetForegroundWindow(open.Process.MainWindowHandle);
                return;
            }
            var program = SuiteApps.Find(app, AppContext.BaseDirectory) ?? throw new InvalidOperationException("That app is not installed.");
            var use = ProjectUse.Take(Path.GetDirectoryName(entry.File)!, app,
                $"{user?.Name ?? Environment.UserName} on {Environment.MachineName}", out var holder);
            if (use is null && !await Confirm("Already open",
                $"{holder} has this project open in the same app. Changes made by one of you can overwrite the other's.",
                "Open anyway")) return;
            try
            {
                var target = entry.File;
                if (app != SuiteApp.Arto)
                {
                    var linked = entry.Project is { } known && ProjectFolders.DrawingFolder(known) is { } there && Directory.Exists(there);
                    if (!linked && !CanEdit) throw new InvalidOperationException("This project has no drawing folder yet, and a viewer cannot make one.");
                    target = data.DrawingFolder(entry.File);
                }
                var start = new ProcessStartInfo(program) { WorkingDirectory = Path.GetDirectoryName(program)! };
                start.ArgumentList.Add(target);
                var started = Process.Start(start) ?? throw new InvalidOperationException("The app did not start.");
                running[(app, entry.File)] = (started, use);
                started.EnableRaisingEvents = true;
                started.Exited += (_, _) => use?.Dispose();
            }
            catch
            {
                use?.Dispose();
                throw;
            }
            Reload(entry.File);
            status.Text = $"Opening {entry.Title}…";
        }
        catch (Exception error) when (Company.Expected(error)) { status.Text = error.Message; }
    }

    private async Task<ContentDialogResult> Show(ContentDialog shown)
    {
        shown.XamlRoot = root.XamlRoot;
        dialog = true;
        try { return await shown.ShowAsync(); }
        finally { dialog = false; }
    }

    private async Task<bool> SignIn(CompanyAccounts accounts)
    {
        var name = new TextBox { Header = "User name" };
        var password = new PasswordBox { Header = "Password" };
        var said = Text("");
        var panel = new StackPanel { Spacing = 8, MinWidth = 320 };
        foreach (var child in new UIElement[] { name, password, said }) panel.Children.Add(child);
        var failed = 0;
        CompanyUser? found = null;
        var ask = new ContentDialog
        {
            Title = "Sign in", Content = panel, PrimaryButtonText = "Sign in", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        };
        ask.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            // Repeated guesses are slowed down, as in ARTO.
            if (failed >= 5) await Task.Delay(TimeSpan.FromSeconds(10));
            var (typedName, typed) = (name.Text, password.Password);
            found = await Task.Run(() => accounts.SignIn(typedName, typed));
            if (found is null)
            {
                failed++;
                said.Text = "The user name or password is not correct.";
                password.Password = "";
                args.Cancel = true;
            }
            deferral.Complete();
        };
        if (await Show(ask) != ContentDialogResult.Primary || found is null) return false;
        user = found;
        return true;
    }

    private async Task ChangeCompany()
    {
        try
        {
            if (await new FolderPicker(AppWindow.Id).PickSingleFolderAsync() is not { } picked) return;
            var create = !CompanyWorkspace.IsCompany(picked.Path);
            if (create)
            {
                if (user is not null && user.Role != UserRole.Administrator)
                    throw new InvalidOperationException("Only an administrator can set up a new company.");
                if (await Show(new ContentDialog
                {
                    Title = "New company", Content = Text($"{picked.Path} holds no company. Set one up there?"),
                    PrimaryButtonText = "Set up", CloseButtonText = "Cancel"
                }) != ContentDialogResult.Primary) return;
            }
            var accounts = new CompanyAccounts(picked.Path);
            var before = user;
            user = null;
            // A protected company is signed in to before it replaces the open one.
            if (!create && accounts.Required && !await SignIn(accounts)) { user = before; return; }
            data.Use(picked.Path, create);
            Reload(null);
        }
        catch (Exception error) when (Company.Expected(error)) { status.Text = error.Message; }
    }

    private async Task AddExisting()
    {
        try
        {
            if (!CanEdit) throw new InvalidOperationException("A viewer cannot add projects.");
            var picker = new FileOpenPicker(AppWindow.Id);
            // A project file, or the database of a folder of drawings that has none yet.
            picker.FileTypeFilter.Add(".esti");
            picker.FileTypeFilter.Add(ProjectSync.Extension);
            if (await picker.PickSingleFileAsync() is not { } picked) return;
            Reload(data.Add(picked.Path));
        }
        catch (Exception error) when (Company.Expected(error)) { status.Text = error.Message; }
    }

    private async Task Remove(Entry entry)
    {
        if (await Show(new ContentDialog
        {
            Title = "Remove from list", Content = Text($"Take {entry.Title} off the company's list? Its files stay where they are."),
            PrimaryButtonText = "Remove", CloseButtonText = "Cancel"
        }) != ContentDialogResult.Primary) return;
        Try(() => { data.Remove(entry.File); Reload(null); });
    }

    private static TextBox Field(Panel panel, string header, string value = "")
    {
        var box = new TextBox { Header = header, Text = value, IsSpellCheckEnabled = false, MaxLength = 200 };
        panel.Children.Add(box);
        return box;
    }

    private async Task Edit(Entry entry)
    {
        // ARTO holds the project's version while it has it open, so a change from here would make its next save fail.
        if (running.TryGetValue((SuiteApp.Arto, entry.File), out var open) && !open.Process.HasExited)
        {
            status.Text = "Close this project in ARTO before editing its details here.";
            return;
        }
        var about = entry.Project!.Details;
        var panel = new StackPanel { Spacing = 8, Width = 420 };
        var name = Field(panel, "Project name", about.Name);
        var location = Field(panel, "Site location", about.Location);
        var client = Field(panel, "Client name", about.Client);
        var address = Field(panel, "Client address", about.Profile.ClientAddress);
        var contact = Field(panel, "Client contact", about.Profile.ClientContact);
        var said = Text("");
        panel.Children.Add(said);
        var edit = new ContentDialog
        {
            Title = "Edit details", Content = new ScrollViewer { Content = panel }, PrimaryButtonText = "Save",
            CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary
        };
        edit.PrimaryButtonClick += (_, args) =>
        {
            try
            {
                data.Save(entry.File, about with
                {
                    Name = name.Text, Location = location.Text, Client = client.Text,
                    Profile = about.Profile with { ClientAddress = address.Text, ClientContact = contact.Text }
                });
            }
            catch (Exception error) when (Company.Expected(error))
            {
                said.Text = error.Message;
                args.Cancel = true;
            }
        };
        if (await Show(edit) == ContentDialogResult.Primary) Reload(entry.File);
    }

    /// <summary>Three steps: the project, the client, then units and where it is kept.</summary>
    private async Task NewProject()
    {
        if (data is null) return;
        if (!CanEdit) { status.Text = "A viewer cannot create projects."; return; }
        var steps = new[] { new StackPanel { Spacing = 8 }, new StackPanel { Spacing = 8 }, new StackPanel { Spacing = 8 } };
        var name = Field(steps[0], "Project name");
        var code = Field(steps[0], "Project code (leave empty for the next number)");
        var location = Field(steps[0], "Site location");
        var client = Field(steps[1], "Client name");
        var address = Field(steps[1], "Client address");
        var contact = Field(steps[1], "Client contact");
        var system = new ComboBox { Header = "Units (cannot be changed later)", ItemsSource = new[] { "Metric", "Imperial" }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var unit = new ComboBox { Header = "Drawing unit", ItemsSource = new[] { "mm", "cm", "m" }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        system.SelectionChanged += (_, _) =>
        {
            unit.ItemsSource = system.SelectedIndex == 0 ? new[] { "mm", "cm", "m" } : new[] { "ft", "in" };
            unit.SelectedIndex = 0;
        };
        steps[2].Children.Add(system);
        steps[2].Children.Add(unit);
        var parent = Field(steps[2], "Make the project folder in", data.ProjectsFolder);
        var browse = new Button { Content = "Browse…" };
        browse.Click += async (_, _) =>
        {
            if (await new FolderPicker(AppWindow.Id).PickSingleFolderAsync() is { } picked) parent.Text = picked.Path;
        };
        steps[2].Children.Add(browse);
        steps[2].Children.Add(Text("Others on the network see the project when it is kept in the company's projects folder "
            + "and that company folder is on a shared drive.", caption: true));

        var titles = new[] { "Project", "Client", "Units and folder" };
        var heading = Text("");
        var said = Text("");
        var holder = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch };
        var panel = new StackPanel { Spacing = 8, Width = 440, MinHeight = 300 };
        foreach (var child in new UIElement[] { heading, holder, said }) panel.Children.Add(child);
        var step = 0;
        var made = "";
        var wizard = new ContentDialog
        {
            Title = "New project", Content = panel, PrimaryButtonText = "Next", SecondaryButtonText = "Back",
            CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary
        };
        void Show3()
        {
            heading.Text = $"Step {step + 1} of 3 · {titles[step]}";
            holder.Content = steps[step];
            wizard.PrimaryButtonText = step == 2 ? "Create" : "Next";
            wizard.IsSecondaryButtonEnabled = step > 0;
            said.Text = "";
        }
        wizard.SecondaryButtonClick += (_, args) => { args.Cancel = true; step = Math.Max(0, step - 1); Show3(); };
        wizard.PrimaryButtonClick += (_, args) =>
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
                Show3();
                return;
            }
            try
            {
                if (!Path.IsPathFullyQualified(parent.Text)) throw new ArgumentException("Give the folder as a full path.");
                made = data.Create(new ProjectDetails(code.Text, name.Text, location.Text, client.Text)
                {
                    Profile = new ProjectProfile(ClientAddress: address.Text, ClientContact: contact.Text)
                    {
                        UnitSystem = system.SelectedIndex == 0 ? ProjectProfile.Metric : ProjectProfile.Imperial,
                        DrawingUnit = (string)unit.SelectedItem
                    }
                }, parent.Text);
            }
            catch (Exception error) when (Company.Expected(error))
            {
                args.Cancel = true;
                said.Text = error.Message;
            }
        };
        Show3();
        if (await Show(wizard) == ContentDialogResult.Primary && made.Length > 0)
        {
            search.Text = "";
            Reload(made);
            status.Text = "Project created.";
        }
    }
}
