using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Esti.WinUI;

/// <summary>The shell: main menus are the tabs along the top, and the open tab's items fill the floating side pane.</summary>
public sealed partial class ProjectWindow
{
    private readonly MenuPane sidebar = new();
    private string? shownMenu;
    private string? helpTopic;

    private void BuildMenus()
    {
        foreach (var title in IsBuilder ? new[] { "File", "Company", "Project", "Stores", "Rates", "Administration", "Help" }
            : ["File", "Company", "Project", "Reference", "Administration", "Help"])
            ShellMenu.Items.Add(new SelectorBarItem { Text = title, Tag = title });

        var settingsKey = new KeyboardAccelerator { Key = (Windows.System.VirtualKey)188, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        settingsKey.Invoked += (_, args) => { if (dialogOpen) return; args.Handled = true; Go("settings"); };
        ShellRoot.KeyboardAccelerators.Add(settingsKey);
    }

    private void ShowMenu(string menu)
    {
        shownMenu = menu;
        sidebar.Show(Entries(menu));
    }

    private List<MenuEntry> Entries(string menu)
    {
        var items = new List<MenuEntry>();
        switch (menu)
        {
            case "Help": AddHelpItems(items); break;
            case "File": AddFileItems(items); break;
            case "Company": AddCompanyItems(items); break;
            case "Project": AddProjectItems(items); break;
            case "Administration": AddAdministrationItems(items); break;
            case "Stores":
                foreach (var (title, section) in new[] { ("Purchase orders", "stores-orders"), ("Stock", "stores-stock"), ("Suppliers", "stores-suppliers"),
                    ("Items and warehouses", "stores-items") }) items.Add(Page(title, section));
                break;
            default: AddReferenceItems(items); break;
        }
        return items;
    }

    private MenuEntry Submenu(string title, params (string Title, string Section)[] pages) => Group(title, [.. pages.Select(page =>
        Page(page.Title, page.Section, page.Section == "zoning" || IsReferencePage(page.Section) ? null : () => HasWorkbook))]);

    private static bool IsReferencePage(string section) => section is "materials" or "branded-works" or "is-standards"
        || section.StartsWith("rates:", StringComparison.Ordinal);

    /// <summary>Everything that opens, saves or closes, in the same order in ARTO and COBIT.</summary>
    private void AddFileItems(List<MenuEntry> items)
    {
        if (IsClient)
        {
            items.Add(Command("New project", "Ctrl+N", () => NewProject(this, new RoutedEventArgs())));
            items.Add(Command("Projects on the server", "Ctrl+O", () => OpenProject(this, new RoutedEventArgs())));
            items.Add(First(Command("Save", "Ctrl+S", () => SaveProject(this, new RoutedEventArgs()), () => SaveEditor is not null)));
            items.Add(Command("Close project", "Ctrl+W", () => CloseProject(this, new RoutedEventArgs()), () => HasWorkbook));
            items.Add(First(Page("Settings", "settings", shortcut: "Ctrl+,")));
            items.Add(Command("Exit", "Alt+F4", async () => await CloseWhenReady()));
            return;
        }
        items.Add(Command("New project", "Ctrl+N", () => NewProject(this, new RoutedEventArgs())));
        if (IsBuilder) items.Add(Command("Open tender…", null, async () => await Run(OpenTender)));
        items.Add(Command("Add existing project…", "Ctrl+O", () => OpenProject(this, new RoutedEventArgs())));
        if (!IsBuilder) items.Add(Command("Open project read-only…", null, () => OpenReadOnly(this, new RoutedEventArgs())));
        items.Add(First(Command("Save", "Ctrl+S", () => SaveProject(this, new RoutedEventArgs()), () => SaveEditor is not null)));
        if (!IsBuilder) items.Add(Command("Duplicate project…", "Ctrl+Shift+S", () => DuplicateProject(this, new RoutedEventArgs()),
            () => HasWorkbook && !readOnly));
        items.Add(Command("Close project", "Ctrl+W", () => CloseProject(this, new RoutedEventArgs()),
            () => HasWorkbook || SaveEditor is not null));
        items.Add(First(Page("Office server", "office-server")));
        if (IsBuilder) items.Add(Page("Phone", "phone"));
        items.Add(First(Page("Settings", "settings", shortcut: "Ctrl+,")));
        items.Add(Command("Exit", "Alt+F4", async () => await CloseWhenReady()));
    }

    /// <summary>What runs across all projects, then the registers.</summary>
    private void AddCompanyItems(List<MenuEntry> items)
    {
        if (IsClient)
        {
            items.Add(Page("Projects", "projects"));
        }
        else
        {
            items.Add(First(Page("Dashboard", "home")));
            items.Add(Page("Projects", "projects"));
            items.Add(Page("Tenders", "company-tenders"));
            items.Add(Page("Transmittals", "company-documents"));
            if (IsBuilder) items.Add(Page("Schedule", "company-schedule"));
        }
        items.Add(First(Page("Company profile", CompanySection)));
        items.Add(Page("Clients", "Clients"));
        if (!IsBuilder) items.Add(Page("Contractors", "Contractors"));
        if (!IsBuilder && SuiteApps.Find(SuiteApp.Office, AppContext.BaseDirectory) is not null)
        {
            items.Add(First(Command("ARTO Office", null, async () => await Run(() => { OpenOffice(); return Task.CompletedTask; }))));
        }
    }

    /// <summary>A project's modules in the order the work is done.</summary>
    private void AddProjectItems(List<MenuEntry> items)
    {
        items.Add(Page("Project dashboard", "dashboard", () => HasWorkbook));
        items.Add(Submenu("Setup", ("Project details", "details"), ("Project zoning", "project-zoning"), ("Building and levels", "levels")));
        if (!IsBuilder) items.Add(Page("Measure", "measure", () => CanMeasure));
        List<MenuEntry> quantities = [.. Submenu("Quantities", ("Scope of work", "elements"), ("Level specifications", "level-specifications"),
            ("Measured elements", "measured-elements"), ("Room finish schedule", "room-finishes")).Items!];
        quantities.Add(Command("Drawing takeoff", null, async () => await Run(OpenTakeoff), () => HasWorkbook && !readOnly));
        if (!IsBuilder) quantities.Add(Page("Priced bill of quantities", "draft-boq", () => HasWorkbook));
        items.Add(Group("Quantities", quantities));
        items.Add(Submenu(IsBuilder ? "Estimating" : "Estimates", ("Quantity mapper", "mapper"), ("Estimates", "estimates"), ("Tenders and bids", "tenders"),
            ("Schedule of quantities", "agreement")));
        items.Add(Submenu(IsBuilder ? "Execution" : "Bills", IsBuilder
            ? [("Schedule", "schedule"), ("Material requirement", "material-needs"), ("Site records", "site"), ("RA bills", "billing"), ("Deviations and extra items", "additional-work"), ("Transmittals", "transmittals")]
            : [("Site records", "site"), ("RA bills", "billing"), ("Deviations and extra items", "additional-work"), ("Transmittals", "transmittals")]));
    }

    /// <summary>Rates first, then catalogues and regulations.</summary>
    private void AddReferenceItems(List<MenuEntry> items)
    {
        if (IsBuilder) items.Add(Page("My rate lists", "my-rates"));
        items.Add(Group("PWD schedule of rates", [.. new[] { ("Materials", "Materials"), ("Work items", "Works"), ("Notes", "Notes"),
            ("Labour", "Labour"), ("Hire charges", "Hire charges") }.Select(rate => Page(rate.Item1, $"rates:{rate.Item2}"))]));
        items.Add(Page("Market rates", "market-rates"));
        items.Add(Page("Mapped items", "mapped-items"));
        items.Add(Page("Resource library", "library"));
        if (IsBuilder) { items.Add(First(Page("IS standards", "is-standards"))); return; }
        items.Add(First(Submenu("Catalogues", ("Branded materials", "materials"), ("Branded works", "branded-works"))));
        items.Add(Submenu("Regulations", ("Zoning", "zoning"), ("IS standards", "is-standards")));
    }

    private void AddHelpItems(List<MenuEntry> items)
    {
        if (IsBuilder) items.Add(Topic("COBIT guide", "COBIT guide", "F1"));
        else items.Add(Topic("Quick start", "Quick start", "F1"));
        if (!IsBuilder)
        {
            items.Add(Topic("User manual", "User manual"));
            items.Add(Topic("Keyboard shortcuts", "Keyboard shortcuts"));
        }
        items.Add(First(Group("More help topics", [.. new[] { "Install and migrate", "Backup and recovery", "Troubleshooting", "What's new", "Privacy" }
            .Select(topic => Topic(topic, topic))])));
        items.Add(Page("Support and about", "support"));
    }

    // Items inside a group carry their icon where one is listed.
    private static readonly Dictionary<string, string> MenuIcons = new()
    {
        ["New project"] = "document--add", ["Open project…"] = "folder--open", ["Open project read-only…"] = "view",
        ["Open tender…"] = "document", ["Add existing project…"] = "folder--open", ["Open company…"] = "enterprise", ["New company…"] = "document--add", ["Projects"] = "list", ["Tenders"] = "partnership",  ["Project dashboard"] = "dashboard", ["Save"] = "save", ["Duplicate project…"] = "copy", ["Close project"] = "close",
        ["Projects list"] = "list", ["ARTO Office"] = "money", ["Projects on the server"] = "list", ["Settings"] = "settings", ["Exit"] = "logout",
        ["Dashboard"] = "dashboard", ["Project details"] = "information", ["Project zoning"] = "map",
        ["Building and levels"] = "building", ["Scope of work"] = "list--checked", ["Level specifications"] = "layers",
        ["Measured elements"] = "ruler", ["Room finish schedule"] = "floorplan", ["Estimates"] = "calculator",
        ["Tenders and bids"] = "partnership", ["Schedule of quantities"] = "license", ["RA bills"] = "receipt", ["Site records"] = "list--checked", ["Users and sign-in"] = "partnership", ["Lock"] = "license", ["Deviations and extra items"] = "license", ["Transmittals"] = "document", ["Priced bill of quantities"] = "calculator",
        ["Company profile"] = "enterprise", ["Schedule"] = "list--checked", ["Purchase orders"] = "receipt", ["Stock"] = "box", ["Suppliers"] = "partnership", ["Material requirement"] = "box", ["Items and warehouses"] = "catalog",
        ["My rate lists"] = "money", ["COBIT guide"] = "help", ["Clients"] = "user--multiple", ["Contractors"] = "tools",
        ["Quantity mapper"] = "link", ["Mapped items"] = "category", ["Materials"] = "box", ["Work items"] = "list", ["Notes"] = "document",
        ["Labour"] = "user--multiple", ["Hire charges"] = "tools",
        ["Zoning"] = "map", ["Branded materials"] = "box", ["Branded works"] = "category", ["Resource library"] = "catalog",
        ["IS standards"] = "book", ["PWD schedule of rates"] = "money", ["Market rates"] = "money",
        ["Quick start"] = "help", ["User manual"] = "book", ["Keyboard shortcuts"] = "keyboard",
        ["More help topics"] = "information", ["Back up company…"] = "save", ["Restore company…"] = "upload", ["Network sharing"] = "partnership", ["Office server"] = "enterprise", ["Phone"] = "link", ["Setup"] = "information", ["Quantities"] = "list--checked", ["Measure"] = "ruler", ["Bills"] = "receipt",
        ["Estimating"] = "calculator", ["Execution"] = "receipt", ["Catalogues"] = "catalog", ["Regulations"] = "book", ["Database"] = "catalog", ["Drawing takeoff"] = "ruler", ["Support and about"] = "information"
    };

    private static string MenuIcon(string text) => MenuIcons.GetValueOrDefault(text, "document");

    private static MenuEntry First(MenuEntry entry) => entry with { First = true };

    private static MenuEntry Group(string text, IReadOnlyList<MenuEntry> items) => new(text, MenuIcon(text), "", null, Items: items);

    private MenuEntry Page(string text, string page, Func<bool>? enabled = null, string? shortcut = null) =>
        new(text, MenuIcon(text), page, () => { if (!dialogOpen) Go(page); }, enabled, shortcut);

    private MenuEntry Command(string text, string? shortcut, Action run, Func<bool>? enabled = null) =>
        new(text, MenuIcon(text), "", () => { if (!dialogOpen) run(); }, enabled, shortcut);

    private MenuEntry Topic(string text, string topic, string? shortcut = null) =>
        new(text, MenuIcon(text), "help:" + topic, () => { if (!dialogOpen) OpenHelp(topic); }, null, shortcut);

    private async void SelectMenu(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (syncingSidebar || sender.SelectedItem?.Tag is not string menu || menu == shownMenu) return;
        if (busy) { SetSidebarSelection(activeSection); return; }
        ShowMenu(menu);
        RefreshMenus();
        // File is a list of commands, so choosing it opens no page.
        var first = menu switch
        {
            "File" => null, "Administration" => "database", "Company" => IsClient ? "projects" : "home", "Project" => HasWorkbook ? "dashboard" : "projects", "Stores" => "stores-orders", "Rates" => "my-rates",
            "Reference" => "zoning", _ => "support"
        };
        if (first is not null) await NavigateToSection(first);
    }

    private void SetSidebarSelection(string section)
    {
        var menu = section switch
        {
            "home" or "projects" or "company-tenders" or "company-documents" or "company-schedule" or "Company settings" or "Clients" or "Contractors"
                => "Company",
            "settings" => "File",
            "database" or "users" or "sharing" => "Administration",
            "office-server" or "phone" => "File",
            "zoning" or "materials" or "branded-works" or "library" or "is-standards" or "rates" or "market-rates" or "rate-card-unavailable" or "mapped-items" or "mapped-item-edit" => "Reference",
            "support" => "Help",
            _ when section.StartsWith("stores-", StringComparison.Ordinal) => "Stores",
            _ => HasWorkbook && ProjectTab(section) is not null ? "Project" : "Company"
        };
        if (IsBuilder && (section == "my-rates" || menu == "Reference" && section != "zoning")) menu = "Rates";
        var tag = section switch
        {
            "specifications" => "elements",
            "estimate-edit" or "draft" or "assembly" or "measurement-edit" or "price" or "rate-analysis" => "estimates",
            "bill" or "received-bill" => "billing",
            "mapped-item-edit" => "mapped-items",
            "mapped-use" or "links" => "estimates",
            "additional-work-edit" => "additional-work",
            "transmittal-edit" or "drawing-tree" => "transmittals",
            "bid" => "tenders",
            "task-edit" or "work-calendar" => "schedule",
            "stores-order" => "stores-orders",
            "stores-move" => "stores-stock",
            "stores-supplier" => "stores-suppliers",
            "rates" => $"rates:{rateCategory}",
            "support" => helpTopic is null ? "support" : "help:" + helpTopic,
            _ => section
        };
        syncingSidebar = true;
        try
        {
            if (shownMenu != menu) ShowMenu(menu);
            ShellMenu.SelectedItem = ShellMenu.Items.First(item => (string)item.Tag == menu);
            sidebar.Select(tag);
        }
        finally { syncingSidebar = false; }
        RefreshMenus();
    }

    private void RefreshMenus() => sidebar.Refresh();

    private async void Go(string section) => await NavigateToSection(section);

    private async void OpenHelp(string topic) => await Run(async () =>
    {
        if (await CanLeave()) ShowSupport(topic);
    });
}
