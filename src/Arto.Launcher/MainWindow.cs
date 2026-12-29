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
    private IDesk? desk;
    private StackPanel actions = null!;
    private IReadOnlyList<DeskProject> projects = [];
    private readonly bool isClient;
    private bool started;
    private bool dialog;
    private bool onPage;

    private bool CanEdit => desk is not null && desk.Role != UserRole.Viewer;

    /// <param name="client">A client PC connects to a server; otherwise the company is on this PC.</param>
    public MainWindow(bool client)
    {
        isClient = client;
        Title = client ? "ARTO Launcher" : "ARTO Launcher Server";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "arto.ico"));
        AppWindow.TitleBar.PreferredTheme = Microsoft.UI.Windowing.TitleBarTheme.Light;
        AppWindow.Resize(new(1180, 760));
        Build();
        Content = root;
        // The launcher holds the mark that says a project is open here, so it stays until its apps are closed.
        AppWindow.Closing += (_, args) =>
        {
            var apps = running.Values.Any(open => !open.Process.HasExited);
            if (!apps && server is null) return;
            args.Cancel = true;
            if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter window) window.Minimize();
            status.Text = apps ? "ARTO Launcher stays open while the apps it started are open."
                : "ARTO Launcher stays open while it is serving other PCs. To close it, choose Server, then Stop serving.";
        };
        root.Loaded += async (_, _) => await Start();
        // Another app may have changed a project while the launcher was in the background.
        Activated += (_, args) => { if (args.WindowActivationState != WindowActivationState.Deactivated && desk is not null && !dialog && !onPage) _ = Reload(Selected?.Key); };
    }

    private DeskProject? Selected => list.SelectedItem as DeskProject;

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
        catch (Exception error) when (CompanyDesk.Expected(error)) { status.Text = error.Message; }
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
        actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(Command("New project", () => _ = NewProject(), primary: true));
        if (!isClient)
        {
            actions.Children.Add(Command("Add existing…", () => _ = AddExisting()));
            actions.Children.Add(Command("Company…", () => _ = ChangeCompany()));
        }
        actions.Children.Add(Command("Users…", () => _ = ShowUsers()));
        actions.Children.Add(isClient ? Command("Disconnect", ShowConnect) : Command("Server…", ShowServer));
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
        search.TextChanged += (_, _) => Filter(Selected?.Key);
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
        if (started) return;
        started = true;
        try
        {
            if (isClient)
            {
                ShowConnect();
                return;
            }
            var local = NewLocalDesk();
            if (local.Accounts.Required)
            {
                if (await SignIn(local.Accounts) is not { } who) { Close(); return; }
                local.SignedIn(who);
            }
            desk = local;
            StartIfServing();
            await Reload(null);
        }
        catch (Exception error) when (CompanyDesk.Expected(error)) { status.Text = error.Message; }
    }

    private static LocalDesk NewLocalDesk()
    {
        var arto = SuiteApps.Find(SuiteApp.Arto, AppContext.BaseDirectory);
        return new(arto is null ? null : Path.GetDirectoryName(arto));
    }

    private void Enable(bool on)
    {
        foreach (var button in actions.Children.OfType<Button>()) button.IsEnabled = on;
    }

    private async Task Reload(string? select)
    {
        if (desk is not { } from) return;
        try
        {
            var state = await from.Read();
            // Another server or company may have been chosen while this one was read.
            if (from != desk) return;
            company.Text = string.Join(" · ", new[]
            {
                state.Company, from is LocalDesk local ? local.Folder : ((RemoteDesk)from).Address,
                from is LocalDesk { OnNetwork: true } ? "network folder" : "", server is null ? "" : "serving",
                from.User.Length == 0 ? "" : $"signed in as {from.User} ({from.Role})"
            }.Where(part => part.Length > 0));
            projects = state.Projects;
            Filter(select);
        }
        catch (Exception error) when (CompanyDesk.Expected(error)) { status.Text = error.Message; }
    }

    private void Filter(string? select)
    {
        var wanted = search.Text.Trim();
        var shown = projects.Where(entry => wanted.Length == 0 || entry.Title.Contains(wanted, StringComparison.OrdinalIgnoreCase)
            || (entry.Project?.Details.Client.Contains(wanted, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        list.ItemsSource = shown;
        list.SelectedItem = shown.FirstOrDefault(entry => entry.Key == select) ?? shown.FirstOrDefault();
        ShowDetail();
    }

    private void ShowDetail()
    {
        if (desk is null) return;
        onPage = false;
        detail.Children.Clear();
        if (Selected is not { } entry)
        {
            detail.Children.Add(Text(projects.Count == 0 ? "No projects yet. Choose New project to start one." : "No project matches the search."));
            return;
        }
        detail.Children.Add(Text(entry.Title, heading: true));
        if (entry.Problem.Length > 0) detail.Children.Add(Text(entry.Problem));
        if (entry.Project is not { } project)
        {
            detail.Children.Add(Text(entry.File, caption: true));
            if (desk is LocalDesk broken)
                detail.Children.Add(Command("Remove from list", () => { broken.Company.Workspace.Remove(entry.File); _ = Reload(null); }, enabled: CanEdit));
            return;
        }

        var apps = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(0, 8, 0, 8) };
        foreach (var (app, label) in new[] { (SuiteApp.Arto, "ARTO"), (SuiteApp.Draft, "ARTO Draft"), (SuiteApp.Model, "ARTO Model") })
        {
            var installed = SuiteApps.Find(app, AppContext.BaseDirectory) is not null;
            var button = Command($"Open in {label}", () => _ = Launch(app, entry), primary: app == SuiteApp.Arto,
                enabled: installed && entry.File.Length > 0);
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
            ("Project folder", entry.File.Length == 0 ? "" : Path.GetDirectoryName(entry.File)!)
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
            using var opened = Process.Start(new ProcessStartInfo(Path.GetDirectoryName(entry.File)!) { UseShellExecute = true });
        }, enabled: entry.File.Length > 0));
        if (desk is LocalDesk) manage.Children.Add(Command("Remove from list", () => _ = Remove(entry), enabled: CanEdit));
        detail.Children.Add(manage);
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    private async Task Launch(SuiteApp app, DeskProject entry)
    {
        if (desk is not { } from) return;
        try
        {
            // A second copy of an app on the same project would fight the first over its changes.
            if (running.TryGetValue((app, entry.Key), out var open) && !open.Process.HasExited)
            {
                open.Process.Refresh();
                SetForegroundWindow(open.Process.MainWindowHandle);
                return;
            }
            var program = SuiteApps.Find(app, AppContext.BaseDirectory) ?? throw new InvalidOperationException("That app is not installed.");
            if (!File.Exists(entry.File))
                throw new InvalidOperationException($"This PC cannot reach the project at {entry.File}. Check the shared folder.");
            var use = ProjectUse.Take(Path.GetDirectoryName(entry.File)!, app,
                $"{(from.User.Length > 0 ? from.User : Environment.UserName)} on {Environment.MachineName}", out var holder);
            if (use is null && !await Confirm("Already open",
                $"{holder} has this project open in the same app. Changes made by one of you can overwrite the other's.",
                "Open anyway")) return;
            try
            {
                if (app == SuiteApp.Arto) await TakeRecords();
                var target = app == SuiteApp.Arto ? entry.File : await from.DrawingFolder(entry);
                var start = new ProcessStartInfo(program) { WorkingDirectory = Path.GetDirectoryName(program)! };
                // ARTO Model is built on Blender, which takes a bare path for a model to open; what follows "--" is its own.
                if (app == SuiteApp.Model) start.ArgumentList.Add("--");
                start.ArgumentList.Add(target);
                var begun = Process.Start(start) ?? throw new InvalidOperationException("The app did not start.");
                running[(app, entry.Key)] = (begun, use);
                begun.EnableRaisingEvents = true;
                begun.Exited += (_, _) => use?.Dispose();
            }
            catch
            {
                use?.Dispose();
                throw;
            }
            await Reload(entry.Key);
            status.Text = $"Opening {entry.Title}…";
        }
        catch (Exception error) when (CompanyDesk.Expected(error)) { status.Text = error.Message; }
    }

    private async Task<ContentDialogResult> Show(ContentDialog shown)
    {
        shown.XamlRoot = root.XamlRoot;
        dialog = true;
        try { return await shown.ShowAsync(); }
        finally { dialog = false; }
    }

    private async Task<CompanyUser?> SignIn(CompanyAccounts accounts)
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
        return await Show(ask) == ContentDialogResult.Primary ? found : null;
    }

    private async Task ChangeCompany()
    {
        if (desk is not LocalDesk local) return;
        try
        {
            if (await new FolderPicker(AppWindow.Id).PickSingleFolderAsync() is not { } picked) return;
            var create = !CompanyWorkspace.IsCompany(picked.Path);
            if (create)
            {
                if (local.Role != UserRole.Administrator)
                    throw new InvalidOperationException("Only an administrator can set up a new company.");
                if (await Show(new ContentDialog
                {
                    Title = "New company", Content = Text($"{picked.Path} holds no company. Set one up there?"),
                    PrimaryButtonText = "Set up", CloseButtonText = "Cancel"
                }) != ContentDialogResult.Primary) return;
            }
            var accounts = new CompanyAccounts(picked.Path);
            CompanyUser? who = null;
            // A protected company is signed in to before it replaces the open one.
            if (!create && accounts.Required && (who = await SignIn(accounts)) is null) return;
            StopServing();
            local.Use(picked.Path, create);
            local.SignedIn(who);
            StartIfServing();
            await Reload(null);
        }
        catch (Exception error) when (CompanyDesk.Expected(error)) { status.Text = error.Message; }
    }

    private async Task AddExisting()
    {
        if (desk is not LocalDesk local) return;
        try
        {
            if (!CanEdit) throw new InvalidOperationException("A viewer cannot add projects.");
            var picker = new FileOpenPicker(AppWindow.Id);
            // A project file, or the database of a folder of drawings that has none yet.
            picker.FileTypeFilter.Add(".esti");
            picker.FileTypeFilter.Add(ProjectSync.Extension);
            if (await picker.PickSingleFileAsync() is not { } picked) return;
            await Reload(local.Company.Add(picked.Path));
        }
        catch (Exception error) when (CompanyDesk.Expected(error)) { status.Text = error.Message; }
    }

    private async Task Remove(DeskProject entry)
    {
        if (desk is not LocalDesk local) return;
        if (await Show(new ContentDialog
        {
            Title = "Remove from list", Content = Text($"Take {entry.Title} off the company's list? Its files stay where they are."),
            PrimaryButtonText = "Remove", CloseButtonText = "Cancel"
        }) != ContentDialogResult.Primary) return;
        Try(() => { local.Company.Workspace.Remove(entry.File); _ = Reload(null); });
    }

    private static TextBox Field(Panel panel, string header, string value = "")
    {
        var box = new TextBox { Header = header, Text = value, IsSpellCheckEnabled = false, MaxLength = 200 };
        panel.Children.Add(box);
        return box;
    }

    private async Task Edit(DeskProject entry)
    {
        if (desk is not { } from) return;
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
        edit.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                await from.Save(entry, about with
                {
                    Name = name.Text, Location = location.Text, Client = client.Text,
                    Profile = about.Profile with { ClientAddress = address.Text, ClientContact = contact.Text }
                });
            }
            catch (Exception error) when (CompanyDesk.Expected(error))
            {
                said.Text = error.Message;
                args.Cancel = true;
            }
            deferral.Complete();
        };
        if (await Show(edit) == ContentDialogResult.Primary) await Reload(entry.Key);
    }

    /// <summary>Three steps: the project, the client, then units and where it is kept.</summary>
    private async Task NewProject()
    {
        if (desk is not { } from) return;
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
        var parent = new TextBox { Header = "Make the project folder in", Text = (from as LocalDesk)?.ProjectsFolder ?? "", IsSpellCheckEnabled = false };
        if (from is LocalDesk)
        {
            steps[2].Children.Add(parent);
            var browse = new Button { Content = "Browse…" };
            browse.Click += async (_, _) =>
            {
                if (await new FolderPicker(AppWindow.Id).PickSingleFolderAsync() is { } picked) parent.Text = picked.Path;
            };
            steps[2].Children.Add(browse);
        }
        steps[2].Children.Add(Text(from is LocalDesk
            ? "Client PCs open only the projects kept in the company's projects folder."
            : "The project is made in the server's projects folder.", caption: true));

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
                Show3();
                return;
            }
            var deferral = args.GetDeferral();
            try
            {
                if (from is LocalDesk && !Path.IsPathFullyQualified(parent.Text)) throw new ArgumentException("Give the folder as a full path.");
                made = await from.Create(new ProjectDetails(code.Text, name.Text, location.Text, client.Text)
                {
                    Profile = new ProjectProfile(ClientAddress: address.Text, ClientContact: contact.Text)
                    {
                        UnitSystem = system.SelectedIndex == 0 ? ProjectProfile.Metric : ProjectProfile.Imperial,
                        DrawingUnit = (string)unit.SelectedItem
                    }
                }, parent.Text);
            }
            catch (Exception error) when (CompanyDesk.Expected(error))
            {
                args.Cancel = true;
                said.Text = error.Message;
            }
            deferral.Complete();
        };
        Show3();
        if (await Show(wizard) == ContentDialogResult.Primary && made.Length > 0)
        {
            search.Text = "";
            await Reload(made);
            status.Text = "Project created.";
        }
    }
}
