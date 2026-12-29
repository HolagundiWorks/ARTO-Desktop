using System.Net;
using System.Text.Json;
using Esti.Infrastructure;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace Arto.Launcher;

/// <summary>The server PC serves its company to the office; a client PC connects to it.</summary>
internal sealed partial class MainWindow
{
    private OfficeServer? server;

    private bool Serve(LocalDesk local, LauncherServer settings)
    {
        StopServing();
        server = new OfficeServer(local.Company.Workspace, local.Workbook, IPAddress.Any, settings.Port);
        return true;
    }

    private void StopServing()
    {
        server?.Dispose();
        server = null;
    }

    /// <summary>Serving goes on by itself the next time the launcher opens this company.</summary>
    private void StartIfServing() => Try(() =>
    {
        if (desk is LocalDesk local && LauncherServer.Read(local.Folder) is { On: true } settings && local.Accounts.Required)
            Serve(local, settings);
    });

    private void ShowServer() => Try(() =>
    {
        if (desk is not LocalDesk local) return;
        if (local.Role != UserRole.Administrator) { status.Text = "Only an administrator can run the server."; return; }
        var settings = LauncherServer.Read(local.Folder);
        Page("Server");
        detail.Children.Add(Text(server is null ? "Not serving. Other PCs cannot connect."
            : "Serving. Other PCs can connect while ARTO Launcher is open on this PC."));
        if (!local.Accounts.Required)
        {
            detail.Children.Add(Text("Add an administrator under Users first. Other PCs sign in with a company user."));
            return;
        }
        if (server is not null)
        {
            Section("Give these to each client PC");
            foreach (var (label, value) in new[]
            {
                ("Address", string.Join(" or ", OfficeCertificate.LocalAddresses().Prepend(Environment.MachineName))),
                ("Port", server.Port.ToString()), ("Fingerprint", server.Fingerprint), ("Shared projects folder", settings.Share)
            })
            {
                detail.Children.Add(Text(label, caption: true));
                var said = Text(value);
                said.IsTextSelectionEnabled = true;
                detail.Children.Add(said);
            }
            Act2("Stop serving", () =>
            {
                StopServing();
                (settings with { On = false }).Write(local.Folder);
                ShowServer();
            });
        }
        else
        {
            Section("Shared projects folder");
            detail.Children.Add(Text($"In Windows, share {local.ProjectsFolder} with the people who work on projects (right-click the "
                + "folder, Properties, Sharing), with permission to change files. Share only this folder: the company folder holds the "
                + "user accounts. Then enter the network path other PCs will use.", caption: true));
            var share = Box("Network path, such as \\\\OFFICE-PC\\Projects", settings.Share);
            var port = Box("Port", settings.Port.ToString());
            Act2("Start serving", () =>
            {
                var path = share.Text.Trim();
                if (!path.StartsWith(@"\\", StringComparison.Ordinal)) throw new ArgumentException("Enter a network path that starts with \\\\.");
                if (!LauncherServer.Reaches(path, local.ProjectsFolder))
                    throw new ArgumentException("That path does not lead to the projects folder.");
                if (!int.TryParse(port.Text, out var number)) throw new ArgumentException("Enter a port from 1 to 65535.");
                var chosen = new LauncherServer(true, number, path);
                chosen.Write(local.Folder);
                Serve(local, chosen);
                ShowServer();
                status.Text = "Serving. If Windows Firewall asks, allow ARTO Launcher on private networks.";
            });
        }

        Section("Company data");
        detail.Children.Add(Text("A backup holds the company's records and project files. Drawings are not in it: back up the projects folder too.", caption: true));
        Act2("Back up company…", () => _ = BackUp(local));
        var recent = new OfficeLog(local.Folder).Latest(30);
        if (recent.Count > 0)
        {
            Section("Recent activity");
            foreach (var item in recent)
                detail.Children.Add(Text($"{item.When:dd MMM HH:mm}  {item.User}  {item.Action}  {item.Project}".TrimEnd(), caption: true));
        }
    });

    private void Act2(string text, Action act) => detail.Children.Add(Command(text, act));

    private async Task BackUp(LocalDesk local)
    {
        try
        {
            var picker = new FileSavePicker(AppWindow.Id) { SuggestedFileName = $"Company backup {DateTime.Now:yyyy-MM-dd}" };
            picker.FileTypeChoices.Add("Zip", [".zip"]);
            if (await picker.PickSaveFileAsync() is not { } picked) return;
            var count = 0;
            status.Text = "Backing up…";
            await Task.Run(() => count = CompanyBackup.Create(local.Company.Workspace, picked.Path));
            status.Text = $"Backed up the company and {count} projects.";
        }
        catch (Exception error) when (CompanyDesk.Expected(error)) { status.Text = error.Message; }
    }

    private sealed record Known(string Host = "", int Port = OfficeServer.DefaultPort, string Fingerprint = "", string User = "");

    private static string KnownFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ESTI", "launcher-client.json");

    private static void Remember(Known known)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(KnownFile)!);
        File.WriteAllText(KnownFile, JsonSerializer.Serialize(known));
    }

    private async Task TakeRecords()
    {
        if (desk is not RemoteDesk remote) return;
        try
        {
            await remote.TakeRecords(NewLocalDesk().Folder, () => Confirm("Use the server's company records",
                "This PC has company records of its own. Replace them with the server's? What is here now is copied to "
                + $"{OfficeRecords.KeptFolder} in the company folder first. Projects are not changed.", "Use the server's"));
        }
        catch (Exception error) when (CompanyDesk.Expected(error)) { status.Text = error.Message; }
    }

    /// <summary>A client PC starts here. The password is asked each time and never kept.</summary>
    private void ShowConnect() => Try(() =>
    {
        desk = null;
        projects = [];
        list.ItemsSource = null;
        company.Text = "Not connected";
        onPage = true;
        SetFull(true);
        Enable(false);
        var known = File.Exists(KnownFile) ? JsonSerializer.Deserialize<Known>(File.ReadAllText(KnownFile)) ?? new() : new Known();
        detail.Children.Clear();
        detail.Children.Add(Text("Connect to the server", heading: true));
        detail.Children.Add(Text("The address, port and fingerprint are shown on the server PC under Server.", caption: true));
        var host = Box("Server address", known.Host);
        var port = Box("Port", known.Port.ToString());
        var user = Box("User name", known.User);
        var password = Password("Password");
        var connect = new Button { Content = "Connect", Style = (Microsoft.UI.Xaml.Style)Resource("AccentButtonStyle") };
        detail.Children.Add(connect);
        connect.Click += async (_, _) =>
        {
            connect.IsEnabled = false;
            try
            {
                if (!int.TryParse(port.Text, out var number)) throw new ArgumentException("Enter a port from 1 to 65535.");
                var address = host.Text.Trim();
                var print = address == known.Host && number == known.Port ? known.Fingerprint : "";
                if (print.Length == 0)
                {
                    // A server is trusted once a person has compared its fingerprint; no password goes to it before.
                    print = await OfficeClient.ReadFingerprint(address, number);
                    if (!await Confirm("Is this your server?",
                        $"Compare this with the fingerprint on the server PC:\n\n{print}", "It matches")) return;
                    Remember(new(address, number, print, user.Text.Trim()));
                }
                var client = await OfficeClient.SignIn(address, number, print, user.Text, password.Password);
                Remember(new(address, number, print, client.User));
                desk = new RemoteDesk(client);
                Enable(true);
                status.Text = "";
                await TakeRecords();
                await Reload(null);
            }
            catch (Exception error) when (CompanyDesk.Expected(error)) { status.Text = error.Message; }
            finally { connect.IsEnabled = true; }
        };
    });
}
