using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Esti.WinUI;

/// <summary>COBIT's link to the contractor's phone, at the address the phone shows for a PC's browser.</summary>
public sealed partial class ProjectWindow
{
    private static readonly TimeSpan PhoneInterval = TimeSpan.FromMinutes(5);
    private DispatcherTimer? phoneWatch;
    private bool phoneBusy;

    private PhoneLink PhoneLink() => new(company, workbook, App.Log.Error);

    /// <summary>Asks each phone every half minute whether it has something to send, and syncs then or when it is due.</summary>
    private void WatchPhones()
    {
        if (!IsBuilder) return;
        phoneWatch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        phoneWatch.Tick += async (_, _) => await SyncPhones();
        phoneWatch.Start();
        Closed += (_, _) => phoneWatch.Stop();
    }

    private async Task SyncPhones()
    {
        if (busy || dialogOpen || phoneBusy || LocalRole < UserRole.Estimator) return;
        phoneBusy = true;
        try
        {
            var link = PhoneLink();
            foreach (var phone in link.List())
            {
                // Out of reach is the usual state of a phone, so nothing is said about it.
                if (!await link.Waiting(phone) && (phone.Synced is not { } at || DateTimeOffset.Now - at < PhoneInterval)) continue;
                var done = await link.Sync(phone, signedInUser?.Name ?? "", automatic: true);
                if (done.Changed) ReportStatus(Synced(phone, done));
            }
        }
        catch (InvalidOperationException error) { App.Log.Error("phone", error); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException
            or Microsoft.Data.Sqlite.SqliteException)
        {
            App.Log.Error("phone", error);
            ReportStatus($"The phone was not synced. {error.Message}", Alert.Error);
        }
        finally { phoneBusy = false; }
    }

    private static string Synced(Phone phone, PhoneSynced done)
    {
        static string Some(int count, string one) => $"{count} {one}{(count == 1 ? "" : "s")}";
        var parts = new List<string>();
        if (done.Projects > 0) parts.Add(Some(done.Projects, "new project"));
        if (done.Clients > 0) parts.Add(Some(done.Clients, "client"));
        if (done.Bills > 0) parts.Add(Some(done.Bills, "bill") + ", under Site records in the project");
        return $"Synced with {phone.Name}." + (parts.Count == 0 ? "" : $" Received {string.Join(", ", parts)}.");
    }

    private void ShowPhone()
    {
        var page = Show("phone", "Phone");
        var link = PhoneLink();
        var phones = link.List();
        if (phones.Count > 0)
        {
            var known = WorkspaceSection("Connected phones");
            var list = new ListView { ItemsSource = phones, MaxHeight = 200, SelectedIndex = 0 };
            AutomationProperties.SetName(list, "Connected phones");
            known.Children.Add(AsTable(list, Column<Phone>("Phone", 3, item => item.Name), Column<Phone>("Address", 2, item => item.Address),
                Column<Phone>("Last sync", 2, item => item.Synced?.ToLocalTime().ToString("dd-MM-yyyy HH:mm") ?? "Not yet")));
            Phone Selected() => list.SelectedItem as Phone ?? throw new ArgumentException("Select a phone.");
            known.Children.Add(Label("The phone syncs by itself while COBIT is open here and Use on PC is on there."));
            known.Children.Add(Actions(Action("Sync now", async () =>
            {
                RequireRole(UserRole.Estimator, "sync with a phone");
                await SyncPhone(Selected());
            }, true), Action("Disconnect", async () =>
            {
                RequireRole(UserRole.Estimator, "disconnect a phone");
                var phone = Selected();
                if (await ShowDialogAsync(new ContentDialog
                    {
                        Title = $"Disconnect {phone.Name}?", Content = Label("Nothing is deleted here or on the phone. To sync again, enter its code."),
                        PrimaryButtonText = "Disconnect", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close
                    }) != ContentDialogResult.Primary) return;
                PhoneLink().Remove(phone);
                ShowPhone();
            })));
            page.Children.Add(known);
        }
        var section = WorkspaceSection(phones.Count == 0 ? "Connect a phone" : "Connect another phone, or one with a new address");
        section.Children.Add(Label("On the phone, open More, Use on PC and start it. Enter the address it shows, the same as for a browser. "
            + "The code is needed only the first time."));
        var fields = FormFields(section);
        var address = AddText(fields, "Address", "");
        address.PlaceholderText = "https://192.168.1.10:8080";
        var code = AddText(fields, "Code", "");
        section.Children.Add(Actions(Action("Connect", async () =>
        {
            RequireRole(UserRole.Estimator, "connect a phone");
            var at = global::Esti.Infrastructure.PhoneLink.Address(address.Text);
            var link = PhoneLink();
            var phone = await link.Recognise(at);
            if (phone is null)
            {
                if (code.Text.Count(char.IsDigit) != 6) throw new ArgumentException("Enter the six-digit code on the phone.");
                var fingerprint = await global::Esti.Infrastructure.PhoneLink.ReadFingerprint(at);
                if (await ShowDialogAsync(new ContentDialog
                    {
                        Title = "Is this your phone?",
                        Content = Label("Compare this with the fingerprint on the phone, under Use on PC. Continue only if they are the same.\n\n" + fingerprint),
                        PrimaryButtonText = "They match", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close
                    }) != ContentDialogResult.Primary) return;
                phone = await link.Pair(at, fingerprint, code.Text);
            }
            await SyncPhone(phone);
        }, phones.Count == 0)));
        page.Children.Add(section);
        page.Children.Add(Label("Projects and clients go both ways, and your frozen agreements go to the phone with their rates. A bill sent from the phone "
            + "waits under Site records in its project. Estimates, rate lists, material lists and agreements made on the phone stay there."));
    }

    private async Task SyncPhone(Phone phone)
    {
        var done = await PhoneLink().Sync(phone, signedInUser?.Name ?? "");
        ShowPhone();
        ReportStatus(Synced(phone, done));
    }
}
