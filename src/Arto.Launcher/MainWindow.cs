using System.Diagnostics;
using System.Runtime.InteropServices;
using Esti.Domain;
using Esti.Infrastructure;
using Microsoft.UI;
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
    private readonly StackPanel detail = new() { Spacing = 8 };
    private Grid header = null!;
    private Grid body = null!;
    private Grid left = null!;
    private ScrollViewer scroll = null!;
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
        Build();
        Content = root;
        Settle();
        // Closing only puts it away; Quit, from the icon by the clock, ends it.
        AppWindow.Closing += (_, args) =>
        {
            if (quitting) return;
            args.Cancel = true;
            Away();
        };
        root.Loaded += async (_, _) => await Start();
        // Another app may have changed a project while the launcher was in the background.
        Activated += (_, args) =>
        {
            if (args.WindowActivationState == WindowActivationState.Deactivated)
            {
                if (!Held) Away();
            }
            else if (desk is not null && !dialog && !onPage) _ = Reload(Selected?.Key);
        };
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

        header = new Grid { Padding = new(16, 10, 16, 10), ColumnSpacing = 8, BorderBrush = (Brush)Resource("EstiBorder"), BorderThickness = new(0, 0, 0, 1) };
        header.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var title = new StackPanel();
        title.Children.Add(Text("ARTO", heading: true));
        company.FontSize = 12;
        company.Foreground = (Brush)Resource("EstiTextSecondary");
        title.Children.Add(company);
        header.Children.Add(title);
        actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(Command("New", () => _ = NewProject(), primary: true));
        var more = new MenuFlyout();
        void Item(string text, Action act)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += (_, _) => Try(act);
            more.Items.Add(item);
        }
        if (!isClient)
        {
            Item("Add existing project…", () => _ = AddExisting());
            Item("Company…", () => _ = ChangeCompany());
        }
        if (SuiteApps.Find(SuiteApp.Office, AppContext.BaseDirectory) is not null)
            Item("ARTO Office", OpenOffice);
        Item("Users…", () => _ = ShowUsers());
        if (isClient) Item("Disconnect", ShowConnect);
        else Item("Server…", ShowServer);
        more.Items.Add(new MenuFlyoutSeparator());
        more.Items.Add(new MenuFlyoutItem { Text = "Holagundi Works · office@hcworks.in", IsEnabled = false });
        more.Items.Add(new MenuFlyoutItem { Text = "Made in Hosapete, IN", IsEnabled = false });
        Item("Quit", Quit);
        // The menu is a window of its own, so opening it takes the focus from the panel.
        more.Opening += (_, _) => picking = true;
        more.Closed += (_, _) => picking = false;
        var menu = new Button { Content = "…", Flyout = more, MinHeight = 28 };
        AutomationProperties.SetName(menu, "More");
        actions.Children.Add(menu);
        Grid.SetColumn(actions, 1);
        header.Children.Add(actions);
        root.Children.Add(header);

        body = new Grid();
        body.ColumnDefinitions.Add(new() { Width = new(340) });
        body.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new() { Height = GridLength.Auto });
        left = new Grid { BorderBrush = (Brush)Resource("EstiBorder"), Background = (Brush)Resource("EstiLayer") };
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
        scroll = new ScrollViewer { Content = detail };
        body.Children.Add(scroll);
        Grid.SetRow(body, 1);
        root.Children.Add(body);
        Grid.SetRow(status, 2);
        root.Children.Add(status);
    }

    // Full: the list beside what is being worked on. Mini: the list, and under it what opens the chosen project.
    private void Arrange(bool wide)
    {
        // A title bar given back after being taken away is drawn over the top of the window, so room is left for it.
        header.Padding = wide ? new(16, 36, 16, 10) : new(16, 10, 16, 10);
        Grid.SetColumnSpan(left, wide ? 1 : 2);
        Grid.SetRowSpan(left, wide ? 2 : 1);
        left.BorderThickness = wide ? new(0, 0, 1, 0) : new(0, 0, 0, 1);
        Grid.SetColumn(scroll, wide ? 1 : 0);
        Grid.SetColumnSpan(scroll, wide ? 1 : 2);
        Grid.SetRow(scroll, wide ? 0 : 1);
        Grid.SetRowSpan(scroll, wide ? 2 : 1);
        scroll.MaxHeight = wide ? double.PositiveInfinity : 260;
        detail.Padding = wide ? new(24, 16, 24, 16) : new(16, 8, 16, 8);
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
            Remind();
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
        if (full) SetFull(false);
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

        // Each app's button carries the colour of its logo.
        var apps = new Grid { ColumnSpacing = 8 };
        foreach (var (app, label, colour) in new[]
        {
            (SuiteApp.Arto, "ARTO", ColorHelper.FromArgb(255, 0x15, 0x80, 0x3D)),
            (SuiteApp.Draft, "Draft", ColorHelper.FromArgb(255, 0x1D, 0x4E, 0xD8)),
            (SuiteApp.Sheets, "Sheets", ColorHelper.FromArgb(255, 0x1D, 0x4E, 0xD8)),
            (SuiteApp.Model, "Model", ColorHelper.FromArgb(255, 0xC2, 0x41, 0x0C))
        })
        {
            var installed = SuiteApps.Find(app, AppContext.BaseDirectory) is not null;
            var button = Command(label, () => _ = Launch(app, entry), enabled: installed && entry.File.Length > 0);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.MinHeight = 36;
            var fill = new SolidColorBrush(colour);
            var ink = new SolidColorBrush(Colors.White);
            foreach (var state in new[] { "", "PointerOver", "Pressed" })
            {
                button.Resources["ButtonBackground" + state] = fill;
                button.Resources["ButtonForeground" + state] = ink;
            }
            AutomationProperties.SetName(button, $"Open in ARTO {(app == SuiteApp.Arto ? "" : label)}".Trim());
            ToolTipService.SetToolTip(button, installed ? $"Open in {(app == SuiteApp.Arto ? "ARTO" : "ARTO " + label)}" : "Not installed on this PC.");
            Grid.SetColumn(button, apps.ColumnDefinitions.Count);
            apps.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            apps.Children.Add(button);
        }
        detail.Children.Add(apps);

        var about = project.Details;
        var said = Text(string.Join(" · ", new[] { about.Number, about.Client, about.Location }.Where(part => part.Length > 0)), caption: true);
        detail.Children.Add(said);
        if (entry.File.Length > 0) ToolTipService.SetToolTip(said, Path.GetDirectoryName(entry.File)!);

        var manage = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        manage.Children.Add(Command("Edit…", () => _ = Edit(entry), enabled: CanEdit));
        manage.Children.Add(Command("Duplicate…", () => _ = Duplicate(entry), enabled: CanEdit && entry.File.Length > 0));
        manage.Children.Add(Command("Folder", () =>
        {
            using var opened = Process.Start(new ProcessStartInfo(Path.GetDirectoryName(entry.File)!) { UseShellExecute = true });
        }, enabled: entry.File.Length > 0));
        if (desk is LocalDesk) manage.Children.Add(Command("Remove", () => _ = Remove(entry), enabled: CanEdit));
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
                start.ArgumentList.Add(app == SuiteApp.Model ? "--" : "--project");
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
            if (!full) Away();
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

    private async Task<T> Picking<T>(Task<T> pick)
    {
        picking = true;
        try { return await pick; }
        finally { picking = false; }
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
            if (await Picking(new FolderPicker(AppWindow.Id).PickSingleFolderAsync().AsTask()) is not { } picked) return;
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
            Remind();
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
            if (await Picking(picker.PickSingleFileAsync().AsTask()) is not { } picked) return;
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

    private async Task Duplicate(DeskProject entry)
    {
        if (desk is not { } from || !CanEdit || entry.Project is not { } project) return;
        var panel = new StackPanel { Spacing = 8 };
        var name = Field(panel, "Project name", project.Details.Name + " copy");
        var message = Text("");
        panel.Children.Add(message);
        var dialog = new ContentDialog
        {
            Title = "Duplicate project", Content = panel, PrimaryButtonText = "Duplicate",
            CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary
        };
        string? key = null;
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try { key = await from.Duplicate(entry, name.Text.Trim()); }
            catch (Exception error) when (CompanyDesk.Expected(error))
            {
                message.Text = error.Message;
                args.Cancel = true;
            }
            finally { deferral.Complete(); }
        };
        if (await Show(dialog) == ContentDialogResult.Primary && key is not null) await Reload(key);
    }

    private async Task Edit(DeskProject entry)
    {
        if (desk is not { } from) return;
        var about = entry.Project!.Details;
        var panel = new StackPanel { Spacing = 8, Width = 330 };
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
        var panel = new StackPanel { Spacing = 8, Width = 330, MinHeight = 300 };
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
