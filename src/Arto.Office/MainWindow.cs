using System.Diagnostics;
using System.Globalization;
using ArBS.Core;
using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;

namespace Arto.Office;

/// <summary>The firm's office: its dashboard, filings, billable items, register, contracts, third parties and details, and the way to its billing.</summary>
internal sealed class MainWindow : Window
{
    private readonly Grid root = new();
    private readonly ListView nav = new();
    private readonly ListView list = new();
    private readonly TextBox search = new() { PlaceholderText = "Search", Width = 260 };
    private readonly TextBlock heading = new();
    private readonly Button add = new() { Content = "New", MinHeight = 24 };
    private readonly StackPanel form = new() { Spacing = 8, Padding = new(16, 8, 16, 12), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ContentControl statusIcon = new() { IsTabStop = false, VerticalAlignment = VerticalAlignment.Top };
    private readonly ScrollViewer editor;
    private readonly Grid records = new();
    private OfficeStore? store;
    private OfficeKind? kind;
    private bool started;

    private const string Home = "Dashboard";
    private const string Billing = "Billing";
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    private readonly StackPanel board = new() { Spacing = 8, Padding = new(12, 0, 12, 12) };
    private readonly ScrollViewer dashboard = new();

    public MainWindow()
    {
        Title = "ARTO Office";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "arto.ico"));
        AppWindow.TitleBar.PreferredTheme = Microsoft.UI.Windowing.TitleBarTheme.Light;
        AppWindow.Resize(new(1200, 780));
        editor = new ScrollViewer { Content = form, HorizontalContentAlignment = HorizontalAlignment.Left };
        // As wide as there is room for, up to a width that is easy to read across.
        editor.SizeChanged += (_, change) => form.Width = Math.Clamp(change.NewSize.Width, 320, 560);
        Build();
        Content = root;
        root.Loaded += async (_, _) => await Start();
    }

    private static object Resource(string key) => Application.Current.Resources[key];

    private static TextBlock Text(string text, bool caption = false, bool title = false) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontFamily = (FontFamily)Resource("EstiFont"),
        FontSize = Size(title ? "EstiTitleSize" : caption ? "EstiLabelSize" : "EstiBodySize"),
        FontWeight = title ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
        Foreground = (Brush)Resource(caption ? "EstiTextSecondary" : "EstiText")
    };

    private void Tell(string message, Alert alert)
    {
        statusIcon.Content = message.Length > 0 ? AlertView.Icon(alert) : null;
        status.Foreground = AlertView.Words(alert);
        status.Text = message;
        AutomationProperties.SetName(status, AlertView.Spoken(alert, message));
    }

    private Button Command(string text, Action act)
    {
        var button = new Button { Content = text, Height = 24, MinHeight = 24, Padding = new(8, 0, 8, 0) };
        button.Click += (_, _) => Try(act);
        return button;
    }

    private void Try(Action act)
    {
        try
        {
            Tell("", Alert.None);
            act();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or IOException
            or UnauthorizedAccessException or InvalidDataException or Microsoft.Data.Sqlite.SqliteException or System.ComponentModel.Win32Exception)
        {
            Tell(error.Message, Alert.Error);
        }
    }

    private void Build()
    {
        root.Background = (Brush)Resource("EstiBackground");
        root.ColumnDefinitions.Add(new() { Width = new(200) });
        root.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });

        nav.Background = (Brush)Resource("EstiLayer");
        nav.ItemsSource = new[] { Home, Billing }.Concat(new[] { OfficeStore.Filings, OfficeStore.Billables, OfficeStore.Incoming, OfficeStore.Outgoing, OfficeStore.Contracts, OfficeStore.Parties, OfficeStore.Engineers, OfficeStore.Company }
            .Select(k => k.Title)).ToList();
        AutomationProperties.SetName(nav, "Sections");
        var credit = Text("Holagundi Works\noffice@hcworks.in\nMade in Hosapete, IN", caption: true);
        credit.Margin = new(12, 16, 12, 8);
        nav.Footer = credit;
        nav.SelectionChanged += (_, _) => Try(Open);
        Grid.SetRowSpan(nav, 3);
        root.Children.Add(nav);

        var header = new Grid { Padding = new(12, 6, 12, 6), ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        heading.FontFamily = (FontFamily)Resource("EstiFont");
        heading.FontSize = Size("EstiTitleSize");
        heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        heading.Foreground = (Brush)Resource("EstiText");
        add.Style = (Style)Resource("AccentButtonStyle");
        add.Click += (_, _) => Try(() =>
        {
            list.SelectedItem = null;
            Edit(kind!, null);
        });
        search.TextChanged += (_, _) => Try(Fill);
        Grid.SetColumn(search, 1);
        Grid.SetColumn(add, 2);
        header.Children.Add(heading);
        header.Children.Add(search);
        header.Children.Add(add);
        Grid.SetColumn(header, 1);
        root.Children.Add(header);

        records.ColumnDefinitions.Add(new() { Width = new(380) });
        records.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        AutomationProperties.SetName(list, "Records");
        list.SelectionChanged += (_, _) => Try(() =>
        {
            if (list.SelectedItem is not FrameworkElement { Tag: (OfficeKind of, OfficeRecord record) }) return;
            Edit(of, record);
        });
        records.Children.Add(list);
        Grid.SetColumn(editor, 1);
        records.Children.Add(editor);
        dashboard.Content = board;
        Grid.SetColumnSpan(dashboard, 2);
        records.Children.Add(dashboard);
        Grid.SetColumn(records, 1);
        Grid.SetRow(records, 1);
        root.Children.Add(records);
        var told = new Grid { ColumnSpacing = 8, Margin = new(16, 4, 16, 6) };
        told.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        told.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        told.Children.Add(statusIcon);
        Grid.SetColumn(status, 1);
        told.Children.Add(status);
        Grid.SetColumn(told, 1);
        Grid.SetRow(told, 2);
        root.Children.Add(told);
    }

    private async Task Start()
    {
        if (started) return;
        started = true;
        try
        {
            var folder = CompanyFolder();
            var accounts = new CompanyAccounts(folder);
            if (accounts.Required && !await SignIn(accounts)) { Close(); return; }
            store = new OfficeStore(folder);
            nav.SelectedIndex = 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException
            or InvalidDataException or Microsoft.Data.Sqlite.SqliteException)
        {
            Tell(error.Message, Alert.Error);
        }
    }

    // The company ARTO works in, found as ARTO finds it.
    private static string CompanyFolder()
    {
        var arto = SuiteApps.Find(SuiteApp.Arto, AppContext.BaseDirectory);
        var beside = arto is null ? null : Path.GetDirectoryName(arto);
        var data = beside is not null && File.Exists(Path.Combine(beside, "ESTI.portable")) ? Path.Combine(beside, "Data")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ESTI");
        var last = Path.Combine(data, "company.txt");
        var folder = File.Exists(last) && File.ReadAllText(last).Trim() is { Length: > 0 } kept && CompanyWorkspace.IsCompany(kept) ? kept : data;
        Directory.CreateDirectory(folder);
        return folder;
    }

    private async Task<bool> SignIn(CompanyAccounts accounts)
    {
        var name = new TextBox { Header = "User name" };
        var password = new PasswordBox { Header = "Password" };
        var said = Text("");
        var panel = new StackPanel { Spacing = 8, MinWidth = 320 };
        foreach (var child in new UIElement[] { name, password, said }) panel.Children.Add(child);
        var failed = 0;
        var ask = new ContentDialog
        {
            Title = "Sign in to ARTO Office", Content = panel, PrimaryButtonText = "Sign in", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = root.XamlRoot
        };
        ask.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            if (failed >= 5) await Task.Delay(TimeSpan.FromSeconds(10));
            var (typedName, typed) = (name.Text, password.Password);
            var who = await Task.Run(() => accounts.SignIn(typedName, typed));
            // Pay and contracts are for those who run the firm.
            if (who is null || who.Role < UserRole.Manager)
            {
                failed++;
                said.Text = who is null ? "The user name or password is not correct."
                    : "Only a manager or an administrator can open ARTO Office.";
                password.Password = "";
                args.Cancel = true;
            }
            deferral.Complete();
        };
        return await ask.ShowAsync() == ContentDialogResult.Primary;
    }

    private void Open()
    {
        if (store is null || nav.SelectedItem is not string title) return;
        kind = OfficeStore.Kinds.FirstOrDefault(k => k.Title == title);
        heading.Text = title;
        search.Text = "";
        var company = kind == OfficeStore.Company;
        add.Visibility = search.Visibility = company || kind is null ? Visibility.Collapsed : Visibility.Visible;
        if (kind is null) search.Visibility = Visibility.Collapsed;
        records.ColumnDefinitions[0].Width = company ? new(0) : new(380);
        form.Children.Clear();
        dashboard.Visibility = kind is null ? Visibility.Visible : Visibility.Collapsed;
        list.Visibility = editor.Visibility = kind is null ? Visibility.Collapsed : Visibility.Visible;
        Fill();
        if (company) Edit(OfficeStore.Company, store.CompanyProfile());
    }

    private void Show(OfficeKind of, OfficeRecord record)
    {
        nav.SelectedItem = of.Title;
        list.SelectedItem = list.Items.OfType<FrameworkElement>().FirstOrDefault(i => i.Tag is (OfficeKind, OfficeRecord r) && r.Id == record.Id);
    }

    private static string Said(string date) =>
        DateOnly.TryParseExact(date, "yyyy-MM-dd", out var day) ? day.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) : date;

    private static FrameworkElement Row(string first, string second, OfficeKind of, OfficeRecord record, Alert alert = Alert.None)
    {
        var row = new StackPanel { Padding = new(0, 2, 0, 2), Tag = (of, record) };
        row.Children.Add(Text(first));
        if (second.Length > 0) row.Children.Add(alert == Alert.None ? Text(second, caption: true) : AlertView.Tag(alert, second));
        AutomationProperties.SetName(row, first);
        return row;
    }

    private void Fill()
    {
        if (store is null) return;
        list.Items.Clear();
        if (kind is null)
        {
            if (nav.SelectedItem as string == Billing) BillingPanel();
            else Board();
            return;
        }
        if (kind == OfficeStore.Company) return;
        var wanted = search.Text.Trim();
        var found = store.All(kind).Where(r => wanted.Length == 0 || r.Number.Contains(wanted, StringComparison.OrdinalIgnoreCase)
            || r.Values.Values.Any(v => v.Contains(wanted, StringComparison.OrdinalIgnoreCase)));
        // What is still owed comes first, the soonest at the top.
        if (kind == OfficeStore.Filings) found = found.OrderBy(r => r["state"] == "Filed").ThenBy(r => r["due"], StringComparer.Ordinal);
        foreach (var record in found)
        {
            var (first, second) = kind == OfficeStore.Parties ? (record["name"], record["type"])
                : kind == OfficeStore.Engineers ? (record["name"], record["designation"])
                : kind == OfficeStore.Contracts ? ($"{record.Number}  {record["title"]}", $"{record["party"]} · {record["status"]}")
                : kind == OfficeStore.Filings ? ($"{record["title"]} {record["period"]}".TrimEnd(), $"Due {Said(record["due"])} · {record["state"]} · {record["repeats"]}")
                : kind == OfficeStore.Billables ? ($"{record.Number}  {record["title"]}", $"{record["party"]} · {Rupees(record["amount"])} · {record["state"]}")
                : ($"{record.Number}  {record["subject"]}", $"{Said(record["date"])} · {record["party"]} · {record["state"]}");
            list.Items.Add(Row(first, second, kind, record, Due(kind, record)));
        }
    }

    // What is overdue or due soon stands out in every list.
    private static Alert Due(OfficeKind of, OfficeRecord record) => of == OfficeStore.Filings
        ? record["state"] == "Due" ? Alerts.ForDue(record["due"], DateOnly.FromDateTime(DateTime.Today)) : Alerts.ForState(record["state"])
        : Alert.None;

    private static string Rupees(string amount) =>
        "₹" + (decimal.TryParse(amount, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : 0).ToString("N2", India);

    private void BillingPanel()
    {
        board.Children.Clear();
        board.Children.Add(Text("Bills, receipts, accounts, GST, TDS and salaries open in a window of their own. " +
            "One person at a time can have them open."));
        var open = Command("Open billing", OpenBilling);
        open.Style = (Style)Resource("AccentButtonStyle");
        board.Children.Add(open);
    }

    // The billing program sits in a folder beside this one; ARTO_BILLING names another for development.
    private void OpenBilling()
    {
        if (store is null) return;
        var program = Environment.GetEnvironmentVariable("ARTO_BILLING") is { Length: > 0 } named ? named
            : Path.Combine(AppContext.BaseDirectory, "Billing", "ArtoBilling.exe");
        if (!File.Exists(program))
        {
            Tell("Billing is not installed. Run the ARTO suite setup again.", Alert.Error);
            return;
        }
        var company = Path.GetDirectoryName(store.Folder)!;
        var firm = store.CompanyProfile();
        void Details(Practice practice)
        {
            practice.Name = firm["name"];
            practice.Address = firm["address"];
            practice.Phone = firm["phone"];
            practice.Email = firm["email"];
            practice.Pan = firm["pan"];
            practice.Gstin = firm["gstin"];
            practice.StateCode = State(firm["gstin"], practice.StateCode);
        }
        CompanyBooks.Start(CompanyBooks.Folder(company), Details);
        CompanyBooks.Fill(CompanyBooks.Folder(company), Details, store.Clients().Select(c =>
        {
            var client = new Client { Name = c.Name, ContactPerson = c.Contact, Address = c.Address, Phone = c.Phone, Email = c.Email, Pan = c.Pan, Gstin = c.Gstin };
            client.StateCode = State(c.Gstin, client.StateCode);
            return client;
        }));
        var start = new ProcessStartInfo(program) { UseShellExecute = false };
        start.ArgumentList.Add("--company");
        start.ArgumentList.Add(company);
        using var started = Process.Start(start);
        Tell("Billing is opening.", Alert.Information);
    }

    private static double Size(string key) => (double)Microsoft.UI.Xaml.Application.Current.Resources[key];

    // A GSTIN starts with the number of the state it was given in.
    private static string State(string gstin, string usual) => gstin.Length >= 2 && int.TryParse(gstin[..2], out _) ? gstin[..2] : usual;

    private void Board()
    {
        if (store is null) return;
        board.Children.Clear();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var notices = store.Attention(today);
        var filings = store.All(OfficeStore.Filings).Where(f => f["state"] == "Due").OrderBy(f => f["due"], StringComparer.Ordinal).ToList();
        var items = store.All(OfficeStore.Billables).Where(b => b["state"] == "To bill").OrderBy(b => b["date"], StringComparer.Ordinal).ToList();
        var dueSoon = notices.Where(n => n.Kind == OfficeStore.Filings.Name).ToList();
        var unbilled = items.Sum(b => decimal.TryParse(b["amount"], NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0);

        var cards = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        Card("Filings due soon", dueSoon.Count.ToString(India), $"{dueSoon.Count(n => n.Due < today)} overdue", OfficeStore.Filings,
            dueSoon.Any(n => n.Due < today) ? Alert.Error : dueSoon.Count > 0 ? Alert.Warning : Alert.None);
        Card("To bill", Rupees(unbilled.ToString(CultureInfo.InvariantCulture)), Counted.Of(items.Count, "item"), OfficeStore.Billables);
        Card("Active contracts", store.All(OfficeStore.Contracts).Count(c => c["status"] == "Active").ToString(India),
            $"{notices.Count(n => n.Kind == OfficeStore.Contracts.Name)} ending or ended", OfficeStore.Contracts);
        Card("Letters to follow up", notices.Count(n => n.Kind == OfficeStore.Incoming.Name || n.Kind == OfficeStore.Outgoing.Name).ToString(India),
            "within a week", OfficeStore.Incoming);
        board.Children.Add(cards);

        Section("Filings", filings.Select(f => (OfficeStore.Filings, f, $"{f["title"]} {f["period"]}".TrimEnd(),
            $"Due {Said(f["due"])}{When(f["due"])}")), "No filing is listed. Add them under Filings, with the dates your accountant gives.");
        Section("To bill", items.Select(b => (OfficeStore.Billables, b, $"{b.Number}  {b["title"]}",
            $"{b["party"]} · {Rupees(b["amount"])} · since {Said(b["date"])}")), "Nothing is waiting to be billed.");
        Section("Contracts and follow-ups", notices.Where(n => n.Kind != OfficeStore.Filings.Name && n.Kind != OfficeStore.Billables.Name)
            .Select(n =>
            {
                var of = OfficeStore.Kinds.First(k => k.Name == n.Kind);
                return (of, store.All(of).First(r => r.Id == n.Id), n.Text, n.Due.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture));
            }), "Nothing is due.");

        string When(string due)
        {
            if (!DateOnly.TryParseExact(due, "yyyy-MM-dd", out var day)) return "";
            var left = day.DayNumber - today.DayNumber;
            return left < 0 ? $" · {Counted.Of(-left, "day")} overdue" : left == 0 ? " · today" : $" · in {Counted.Of(left, "day")}";
        }

        void Card(string label, string figure, string note, OfficeKind of, Alert alert = Alert.None)
        {
            var inside = new StackPanel { MinWidth = 160 };
            inside.Children.Add(Text(label, caption: true));
            inside.Children.Add(Text(figure, title: true));
            inside.Children.Add(alert == Alert.None ? Text(note, caption: true) : AlertView.Tag(alert, note));
            var card = new Button { Content = inside, Padding = new(8), HorizontalContentAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(card, label);
            card.Click += (_, _) => nav.SelectedItem = of.Title;
            cards.Children.Add(card);
        }

        void Section(string title, IEnumerable<(OfficeKind Of, OfficeRecord Record, string First, string Second)> rows, string none)
        {
            var head = Text(title);
            head.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            head.Margin = new(0, 12, 0, 0);
            board.Children.Add(head);
            var all = rows.ToList();
            if (all.Count == 0) board.Children.Add(Text(none, caption: true));
            foreach (var (of, record, first, second) in all.Take(8))
            {
                var row = new Button
                {
                    Content = Row(first, second, of, record, Due(of, record)), HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left
                };
                AutomationProperties.SetName(row, first);
                row.Click += (_, _) => Try(() => Show(of, record));
                board.Children.Add(row);
            }
            if (all.Count > 8) board.Children.Add(Text($"and {all.Count - 8} more under {all[0].Of.Title}", caption: true));
        }
    }

    private void Edit(OfficeKind of, OfficeRecord? record)
    {
        if (store is null) return;
        form.Children.Clear();
        if (record?.Number.Length > 0) form.Children.Add(Text(record.Number, title: true));
        if (of == OfficeStore.Company) form.Children.Add(Text("ARTO puts these details on its drawings, tenders and reports. Bank and TAN stay in ARTO Office.", caption: true));
        if (of == OfficeStore.Parties) form.Children.Add(Text("ARTO chooses a project's client, contractor and third parties from this list.", caption: true));
        if (of == OfficeStore.Engineers) form.Children.Add(Text("ARTO chooses who prepared and who checked a project from this list.", caption: true));
        var onlyFor = new List<(FrameworkElement Control, string Type)>();
        ComboBox? type = null;
        var read = new Dictionary<string, Func<string>>();
        foreach (var field in of.Fields)
        {
            var label = field.Required ? field.Label + " *" : field.Label;
            var value = record?[field.Key] ?? "";
            if (field.Kind == OfficeFieldKind.Choice)
            {
                var choice = new ComboBox { Header = label, ItemsSource = field.Choices, HorizontalAlignment = HorizontalAlignment.Stretch };
                choice.SelectedItem = value.Length > 0 ? value : field.Key is "status" or "state" or "channel" or "repeats" ? field.Choices[0] : null;
                read[field.Key] = () => choice.SelectedItem as string ?? "";
                form.Children.Add(choice);
                if (field.Key == "type") type = choice;
            }
            else if (field.Kind == OfficeFieldKind.Logo) LogoField(field, value, read);
            else if (field.Kind is OfficeFieldKind.Party or OfficeFieldKind.Project)
            {
                var names = field.Kind == OfficeFieldKind.Project ? store.Projects()
                    : store.All(OfficeStore.Parties).Select(p => p["name"]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                // A name not on the list may be typed: a letter can come from anyone.
                var party = new AutoSuggestBox { Header = label, Text = value, ItemsSource = names };
                party.TextChanged += (_, args) =>
                {
                    if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
                        party.ItemsSource = names.Where(n => n.Contains(party.Text, StringComparison.OrdinalIgnoreCase)).ToList();
                };
                read[field.Key] = () => party.Text;
                form.Children.Add(party);
            }
            else
            {
                var box = new TextBox
                {
                    // Before the text: a text box that takes one line drops the others as they are set.
                    AcceptsReturn = field.Kind == OfficeFieldKind.Long,
                    Header = label, Text = field.Kind == OfficeFieldKind.Date ? Said(value) : value, IsSpellCheckEnabled = field.Kind == OfficeFieldKind.Long,
                    TextWrapping = field.Kind == OfficeFieldKind.Long ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    MinHeight = field.Kind == OfficeFieldKind.Long ? 56 : 24,
                    PlaceholderText = field.Kind == OfficeFieldKind.Date ? "dd-mm-yyyy" : ""
                };
                if (field.Key == "date" && record is null) box.Text = DateTime.Today.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
                // A text box breaks lines with a return alone.
                read[field.Key] = () => box.Visibility == Visibility.Collapsed ? "" : box.Text.Replace("\r\n", "\n").Replace('\r', '\n');
                form.Children.Add(box);
                if (field.For.Length > 0) onlyFor.Add((box, field.For));
            }
        }
        // A field that only one type has shows once that type is chosen.
        void Fit() { foreach (var (control, name) in onlyFor) control.Visibility = type?.SelectedItem as string == name ? Visibility.Visible : Visibility.Collapsed; }
        if (type is not null) type.SelectionChanged += (_, _) => Fit();
        Fit();
        var save = Command("Save", () =>
        {
            var saved = store.Save(of, record?.Id ?? "", read.ToDictionary(r => r.Key, r => r.Value()));
            if (of != OfficeStore.Company)
            {
                Fill();
                list.SelectedItem = list.Items.OfType<FrameworkElement>().FirstOrDefault(i => i.Tag is (OfficeKind, OfficeRecord r) && r.Id == saved.Id);
            }
            Edit(of, saved);
            Tell(saved.Number.Length > 0 ? $"Saved as {saved.Number}." : "Saved.", Alert.Success);
        });
        save.Style = (Style)Resource("AccentButtonStyle");
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(0, 8, 0, 0) };
        actions.Children.Add(save);
        form.Children.Add(actions);
        if (of == OfficeStore.Engineers && record is not null) actions.Children.Add(Command("Remove…", () => _ = Remove(record)));
        if (record is null || record.Number.Length == 0) return;

        actions.Children.Add(Command("Attach file…", () => _ = Attach(of, record)));
        foreach (var file in store.Attachments(record))
            form.Children.Add(new HyperlinkButton { Content = Path.GetFileName(file), Padding = new(0) }.Opening(file, this));
    }

    private void LogoField(OfficeField field, string value, Dictionary<string, Func<string>> read)
    {
        var kept = value;
        var shown = new ContentControl { IsTabStop = false };
        void Draw()
        {
            shown.Content = store!.LogoPath(kept) is { } path
                ? new Image { Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(path)), MaxHeight = 96, MaxWidth = 240, HorizontalAlignment = HorizontalAlignment.Left }
                : Text("None. A PNG or JPEG of up to 2 MB.", caption: true);
        }
        Draw();
        read[field.Key] = () => kept;
        var choose = Command("Choose logo…", () => _ = Choose());
        var clear = Command("Remove logo", () => { kept = ""; Draw(); });
        form.Children.Add(Text(field.Label));
        form.Children.Add(shown);
        form.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { choose, clear } });

        async Task Choose()
        {
            var picker = new FileOpenPicker(AppWindow.Id);
            foreach (var extension in new[] { ".png", ".jpg", ".jpeg" }) picker.FileTypeFilter.Add(extension);
            if (await picker.PickSingleFileAsync() is { } picked) Try(() => { kept = store!.ImportLogo(picked.Path); Draw(); });
        }
    }

    private async Task Remove(OfficeRecord engineer)
    {
        var ask = new ContentDialog
        {
            Title = $"Remove {engineer["name"]}?", Content = "Projects keep the details they already saved.", PrimaryButtonText = "Remove",
            CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close, XamlRoot = root.XamlRoot
        };
        if (await ask.ShowAsync() != ContentDialogResult.Primary) return;
        Try(() =>
        {
            store!.RemoveEngineer(engineer.Id);
            form.Children.Clear();
            Fill();
            Tell("Removed.", Alert.Success);
        });
    }

    private async Task Attach(OfficeKind of, OfficeRecord record)
    {
        var picker = new FileOpenPicker(AppWindow.Id);
        picker.FileTypeFilter.Add("*");
        if (await picker.PickSingleFileAsync() is not { } picked) return;
        Try(() =>
        {
            store!.Attach(record, picked.Path);
            Edit(of, record);
        });
    }

    internal void OpenFile(string file) => Try(() =>
    {
        // A document is opened; a program someone filed is only shown where it is.
        var program = Path.GetExtension(file).ToLowerInvariant() is ".exe" or ".com" or ".bat" or ".cmd" or ".ps1" or ".vbs" or ".js" or ".msi" or ".lnk" or ".scr" or ".hta";
        using var started = Process.Start(program ? new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"")
            : new ProcessStartInfo(file) { UseShellExecute = true });
    });
}

internal static class Links
{
    public static HyperlinkButton Opening(this HyperlinkButton button, string file, MainWindow window)
    {
        button.Click += (_, _) => window.OpenFile(file);
        return button;
    }
}
