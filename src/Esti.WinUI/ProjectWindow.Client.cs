using System.Text.Json;
using Esti.Domain;
using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Esti.WinUI;

/// <summary>
/// A client PC's projects are the server's: it connects, then creates, edits and opens them. The files are not copied;
/// they are reached through the server's shared folder.
/// </summary>
public sealed partial class ProjectWindow
{
    private sealed record Known(string Host = "", int Port = OfficeServer.DefaultPort, string Fingerprint = "", string User = "");

    /// <summary>The suite setup marks a client PC with a file beside ARTO.</summary>
    internal static bool IsClient { get; } = !IsBuilder && (Environment.GetCommandLineArgs().Contains("--client")
        || File.Exists(Path.Combine(AppContext.BaseDirectory, "client.mode")));

    private RemoteDesk? remote;

    // The name the file had when the launcher wrote it, so a client PC stays connected to the same server.
    private static string KnownFile => Path.Combine(DataFolder(), "launcher-client.json");

    private static void Remember(Known known)
    {
        Directory.CreateDirectory(DataFolder());
        File.WriteAllText(KnownFile, JsonSerializer.Serialize(known));
    }

    private async Task ShowServerDesk()
    {
        if (remote is not { } server)
        {
            ShowServerSignIn();
            return;
        }
        var state = await server.Read();
        if (server != remote) return;
        var page = Show("projects", "Projects", showProjectTabs: false);
        page.Children.Add(Label($"{state.Company} · {server.Address} · signed in as {server.User} ({server.Role})"));
        var edits = server.Role >= UserRole.Estimator;
        var bar = new List<Button>();
        if (edits) bar.Add(Action("New project", NewProjectFolder, true));
        bar.Add(Action("Refresh", ShowServerDesk));
        bar.Add(Action("Users…", ShowServerUsers));
        bar.Add(Action("Disconnect", () => { remote = null; ShowServerSignIn(); return Task.CompletedTask; }));
        page.Children.Add(Actions([.. bar]));
        if (state.Projects.Length == 0)
        {
            page.Children.Add(EmptyState("folder", "The server has no projects yet."));
            return;
        }
        var list = new ListView { ItemsSource = state.Projects, MaxHeight = 420, SelectedIndex = 0 };
        AutomationProperties.SetName(list, "Projects on the server");
        page.Children.Add(AsTable(list, Column<DeskProject>("Project", 3, entry => entry.Title),
            Column<DeskProject>("Client", 2, entry => entry.Project?.Details.Client ?? ""),
            Column<DeskProject>("Note", 3, entry => entry.Problem)));
        DeskProject Chosen()
        {
            var entry = list.SelectedItem as DeskProject ?? throw new ArgumentException("Select a project.");
            return entry.File.Length > 0 && entry.Project is not null ? entry
                : throw new InvalidOperationException(entry.Problem.Length > 0 ? entry.Problem : "This PC cannot reach that project.");
        }
        var tools = new List<Button>
        {
            Action("Open project", () => OpenFromServer(Chosen()), true),
            Action("Open in ARTO Sheets", async () => { var entry = Chosen(); await OpenIn(SuiteApp.Sheets, entry.File, await server.DrawingFolder(entry)); }),
            Action("Open in ARTO Model", async () => { var entry = Chosen(); await OpenIn(SuiteApp.Model, entry.File, await server.DrawingFolder(entry)); })
        };
        if (edits)
        {
            tools.Add(Action("Edit details…", async () => await EditOnServer(server, Chosen())));
            tools.Add(Action("Duplicate…", async () =>
            {
                var entry = Chosen();
                if (await AskName(entry.Project!.Details.Name) is not { } name) return;
                await server.Duplicate(entry, name);
                await ShowServerDesk();
                ReportStatus("Project copied.");
            }));
        }
        page.Children.Add(Actions([.. tools]));
    }

    private async Task OpenFromServer(DeskProject entry)
    {
        if (remote is not { } server) return;
        if (!File.Exists(entry.File))
            throw new InvalidOperationException($"This PC cannot reach the project at {entry.File}. Check the shared folder.");
        if (!await CanLeaveProject()) return;
        // The server's company records are used here, so estimates on this PC read the same.
        await server.TakeRecords(company.Folder, () => ConfirmAsync("Use the server's company records",
            "This PC has company records of its own. Replace them with the server's? What is here now is copied to "
            + $"{OfficeRecords.KeptFolder} in the company folder first. Projects are not changed.", "Use the server's"));
        LoadCompany(company.Folder);
        var reads = server.Role == UserRole.Viewer;
        if (!reads && !await ClaimFor(entry.File)) return;
        try { Open(entry.File, reads); }
        finally { Reclaim(); }
    }

    private async Task EditOnServer(RemoteDesk server, DeskProject entry)
    {
        var about = entry.Project!.Details;
        var panel = new StackPanel { Spacing = WorkspaceSpacing.Related, Width = 330 };
        var name = AddText(panel, "Project name", about.Name);
        var location = AddText(panel, "Site location", about.Location);
        var client = new PartyChoice(panel, "Client", about.Client);
        client.List(office.Read().Clients.Select(item => item.Name));
        panel.Children.Add(WherePartiesAre());
        if (await ShowDialogAsync(new ContentDialog
            {
                Title = "Edit details", Content = new ScrollViewer { Content = panel }, PrimaryButtonText = "Save",
                CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary
            }) != ContentDialogResult.Primary) return;
        var changed = about with { Name = name.Text, Location = location.Text, Client = client.Name };
        // The details of the client before go with them.
        if (client.Name != about.Client)
            changed = changed with { Profile = about.Profile with { ClientAddress = "", ClientContact = "", ClientDirectoryDetails = null } };
        await server.Save(entry, office.WithParties(changed));
        await ShowServerDesk();
        ReportStatus("Saved.");
    }

    /// <summary>A client PC starts here. The password is asked each time and never kept.</summary>
    private void ShowServerSignIn()
    {
        var page = Show("projects", "Connect to the server", showProjectTabs: false);
        var known = File.Exists(KnownFile) ? JsonSerializer.Deserialize<Known>(File.ReadAllText(KnownFile)) ?? new() : new Known();
        var section = WorkspaceSection("Server");
        section.Children.Add(Label("The address, port and fingerprint are shown on the server PC under Administration, Network sharing."));
        var fields = FormFields(section);
        var host = AddText(fields, "Server address", known.Host);
        var port = AddText(fields, "Port", known.Port.ToString());
        var user = AddText(fields, "User name", known.User);
        var password = new PasswordBox { Header = "Password" };
        fields.Children.Add(password);
        section.Children.Add(Actions(Action("Connect", async () =>
        {
            if (!int.TryParse(port.Text, out var number)) throw new ArgumentException("Enter a port from 1 to 65535.");
            var address = host.Text.Trim();
            var print = address == known.Host && number == known.Port ? known.Fingerprint : "";
            if (print.Length == 0)
            {
                // A server is trusted once a person has compared its fingerprint; no password goes to it before.
                print = await OfficeClient.ReadFingerprint(address, number);
                if (!await ConfirmAsync("Is this your server?", $"Compare this with the fingerprint on the server PC:\n\n{print}", "It matches")) return;
                Remember(new(address, number, print, user.Text.Trim()));
            }
            var client = await OfficeClient.SignIn(address, number, print, user.Text, password.Password);
            Remember(new(address, number, print, client.User));
            remote = new RemoteDesk(client);
            UpdateAccountBar();
            await ShowServerDesk();
        }, true)));
        page.Children.Add(section);
    }

    /// <summary>The server's accounts from a client PC: an administrator manages them, others change their own password.</summary>
    private async Task ShowServerUsers()
    {
        if (remote is not { } server) return;
        var users = (await server.Read()).Users;
        var page = Show("users", "Server users", [new("Projects", () => _ = Run(ShowServerDesk))], showProjectTabs: false);
        static string Matching(PasswordBox first, PasswordBox second) => first.Password == second.Password
            ? first.Password : throw new ArgumentException("The two passwords differ.");
        async Task Change(DeskUserChange change, string done)
        {
            await server.ChangeUser(change);
            await ShowServerUsers();
            ReportStatus(done);
        }

        var own = WorkspaceSection($"Signed in as {server.User}, {server.Role}");
        var ownFields = FormFields(own);
        var mine = new PasswordBox { Header = "New password" };
        var mineAgain = new PasswordBox { Header = "New password again" };
        ownFields.Children.Add(mine);
        ownFields.Children.Add(mineAgain);
        own.Children.Add(Actions(Action("Change password", () =>
            Change(new(DeskUserChange.SetPassword, server.User, Matching(mine, mineAgain)), "Password changed."))));
        page.Children.Add(own);
        if (server.Role != UserRole.Administrator) return;

        var others = WorkspaceSection("Users");
        var list = new ListView { ItemsSource = users, MaxHeight = 260 };
        AutomationProperties.SetName(list, "Users");
        others.Children.Add(AsTable(list, Column<DeskUser>("User name", 3, item => item.Name), Column<DeskUser>("Role", 1, item => item.Role.ToString())));
        DeskUser Selected() => list.SelectedItem as DeskUser ?? throw new ArgumentException("Select a user.");
        var role = new ComboBox { Header = "Role for the selected user", ItemsSource = RoleNames, SelectedIndex = 1, MinWidth = 220 };
        var reset = new PasswordBox { Header = "New password for the selected user" };
        others.Children.Add(role);
        others.Children.Add(reset);
        others.Children.Add(Actions(
            Action("Change role", () => Change(new(DeskUserChange.SetRole, Selected().Name, Role: (UserRole)role.SelectedIndex), "Role changed.")),
            Action("Set password", () => Change(new(DeskUserChange.SetPassword, Selected().Name, reset.Password), "Password changed.")),
            Action("Remove user", async () =>
            {
                var user = Selected();
                if (!await ConfirmAsync("Remove user", $"{user.Name} will no longer be able to sign in.", "Remove")) return;
                await Change(new(DeskUserChange.Remove, user.Name), $"{user.Name} removed.");
            })));
        page.Children.Add(others);

        var add = WorkspaceSection("Add a user");
        var fields = FormFields(add);
        var name = AddText(fields, "User name", "");
        var password = new PasswordBox { Header = $"Password ({CompanyAccounts.MinimumPassword} characters or more)" };
        var again = new PasswordBox { Header = "Password again" };
        fields.Children.Add(password);
        fields.Children.Add(again);
        var newRole = new ComboBox { Header = "Role", ItemsSource = RoleNames, SelectedIndex = 1, MinWidth = 220 };
        add.Children.Add(newRole);
        add.Children.Add(Actions(Action("Add user", () =>
            Change(new(DeskUserChange.Add, name.Text.Trim(), Matching(password, again), (UserRole)newRole.SelectedIndex), "User added."), true)));
        page.Children.Add(add);
    }
}
