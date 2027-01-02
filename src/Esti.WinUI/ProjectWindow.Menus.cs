using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Esti.WinUI;

/// <summary>The shell: one menu bar for every page and both modes, and a floating side pane with the items of the part in use.</summary>
public sealed partial class ProjectWindow
{
    private readonly MenuPane sidebar = new();
    private string? shownMenu;
    private string? helpTopic;

    // The parts of the app. The side pane shows the one in use, and the command bar finds the pages of them all.
    private static string[] PaneMenus => IsBuilder ? ["File", "Company", "Project", "Stores", "Rates", "Administration", "Help"]
        : ["File", "Company", "Project", "Reference", "Administration", "Help"];
    private readonly List<(MenuFlyoutItemBase Item, Func<bool> Enabled)> menuItems = [];
    private readonly List<(MenuBarItem Item, Func<bool> Enabled)> menuTitles = [];

    private void BuildMenus()
    {
        if (IsBuilder)
            foreach (var title in PaneMenus) AddMenu(title, Entries(title));
        else
        {
            var drawing = new Arto.Cad.DrawingMenu(() => Drawn);
            // Saves whichever of the two is on screen.
            var file = Anywhere(Entries("File")).Select(entry => entry.Text != "Save" ? entry : entry with
            {
                Enabled = () => Drawn is not null || SaveEditor is not null,
                Run = () => { if (Drawn is { } shown) shown.FromMenu(d => d.Run(["SAVE"])); else entry.Run!(); }
            }).ToList();
            var administration = Group("Administration", Estimation(Entries("Administration")
                .ConvertAll(entry => entry with { Enabled = () => CanAdminister })));
            var end = file.FindIndex(entry => entry.Text == "Office server");
            AddMenu("File", [.. file[..end], .. Parted(drawing.File), .. file[end..^2], First(Group("Company", Estimation(Entries("Company")))),
                administration, .. file[^2..]]);
            AddMenu("Edit", drawing.Edit);
            AddMenu("Draw", drawing.Draw);
            AddMenu("Annotate", drawing.Annotate);
            AddMenu("View", drawing.View);
            // The project's parameters are declared on its Setup pages, which Drafting may ask for.
            var project = Entries("Project").SelectMany(entry => entry.Text == "Setup" ? Anywhere([entry]) : Estimation([entry])).ToList();
            var quantities = project.First(entry => entry.Text == "Quantities");
            var measure = project.First(entry => entry.Text == "Measure");
            AddMenu("Quantities", [measure, .. quantities.Items!, .. Parted(drawing.Quantities)]);
            // The drawing's own details join the pages that list and issue it.
            AddMenu("Project", [.. project.Where(entry => entry != quantities && entry != measure).Select(entry => entry.Text != "Drawings" ? entry
                : entry with { Items = [.. drawing.Project, .. Parted(entry.Items!)] })]);
            AddMenu("Reference", [.. Estimation(Entries("Reference")), First(Command("SOR item reference", null, ToggleSorReference))]);
            AddMenu("Help", [.. Anywhere(Entries("Help")), .. Parted(drawing.Help)]);
        }

        var settingsKey = new KeyboardAccelerator { Key = (Windows.System.VirtualKey)188, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        settingsKey.Invoked += (_, args) => { if (dialogOpen) return; args.Handled = true; Go("settings"); };
        ShellRoot.KeyboardAccelerators.Add(settingsKey);
    }

    private static IEnumerable<MenuEntry> Parted(IEnumerable<MenuEntry> entries) => entries.Select((entry, index) => index == 0 ? First(entry) : entry);

    /// <summary>Pages of Quantity surveying, inactive while Drafting has the window.</summary>
    private List<MenuEntry> Estimation(IEnumerable<MenuEntry> entries) => [.. entries.Select(entry => entry.Items is { } items
        ? entry with { Items = Estimation(items) } : entry with { Enabled = () => !IsDrafting && entry.Available })];

    /// <summary>What may also be asked for while Drafting. It opens in Quantity surveying, after the drawing has been saved.</summary>
    private List<MenuEntry> Anywhere(IEnumerable<MenuEntry> entries) => [.. entries.Select(entry => entry.Items is { } items
        ? entry with { Items = Anywhere(items) } : entry.Text == "Exit" ? entry : entry with { Run = async () =>
        {
            if (IsDrafting) await Run(SwitchWorkspace);
            if (!IsDrafting) entry.Run!();
        } })];

    private void AddMenu(string title, IReadOnlyList<MenuEntry> entries)
    {
        var menu = new MenuBarItem { Title = title };
        Fill(menu.Items, entries);
        Menus.Items.Add(menu);
        menuTitles.Add((menu, () => Any(entries)));
    }

    // A menu or a group is inactive once everything in it is.
    private static bool Any(IReadOnlyList<MenuEntry> lines) => lines.Any(line => line.Items is { } items ? Any(items) : line.Available);

    private void Fill(IList<MenuFlyoutItemBase> into, IReadOnlyList<MenuEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (entry.First && into.Count > 0) into.Add(new MenuFlyoutSeparator());
            if (entry.Items is { } items)
            {
                var group = new MenuFlyoutSubItem { Text = entry.Text };
                Fill(group.Items, items);
                group.Loading += (_, _) => group.IsEnabled = Any(items);
                menuItems.Add((group, () => Any(items)));
                into.Add(group);
                continue;
            }
            var item = new MenuFlyoutItem { Text = entry.Text, KeyboardAcceleratorTextOverride = entry.Shortcut ?? "" };
            item.Click += (_, _) => { if (entry.Available) entry.Run!(); };
            // Each time its menu opens, for what it depends on may have changed since.
            item.Loading += (_, _) => item.IsEnabled = entry.Available;
            menuItems.Add((item, () => entry.Available));
            into.Add(item);
        }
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
            items.Add(First(Page("Company dashboard", "home")));
            items.Add(Page("Projects", "projects"));
            items.Add(Page("All tenders", "company-tenders"));
            items.Add(Page("All transmittals", "company-documents"));
            if (IsBuilder) items.Add(Page("All schedules", "company-schedule"));
        }
        if (IsBuilder)
        {
            items.Add(First(Page("Company profile", CompanySection)));
            items.Add(Page("Clients", "Clients"));
        }
        // The company, its engineers, clients and third parties are kept there, on the PC that holds the company.
        else if (!IsClient) items.Add(First(Command("ARTO Office", null, async () => await Run(() => { OpenOffice(); return Task.CompletedTask; }))));
    }

    /// <summary>A project's modules in the order the work is done.</summary>
    private void AddProjectItems(List<MenuEntry> items)
    {
        items.Add(Page("Project dashboard", "dashboard", () => HasWorkbook));
        List<MenuEntry> setup = [.. Submenu("Setup", ("Project details", "details"), ("Project zoning", "project-zoning"), ("Building and levels", "levels")).Items!];
        if (!IsBuilder) setup.Add(Page("Standard sizes and types", "standards", () => SyncLink is not null));
        items.Add(Group("Setup", setup));
        if (!IsBuilder) items.Add(Page("Measure", "measure", () => CanMeasure));
        List<MenuEntry> quantities = [.. Submenu("Quantities", ("Scope of work", "elements"), ("Specifications", "specifications"), ("Level specifications", "level-specifications"),
            ("Quantity mapper", "mapper"), ("Measured elements", "measured-elements"), ("Room finish schedule", "room-finishes")).Items!];
        // The two ways to measure come first: the project's own drawings, which the Measure page has, and a DXF from elsewhere.
        quantities[0] = First(quantities[0]);
        quantities.Insert(0, Command("Drawing takeoff", null, async () => await Run(OpenTakeoff), () => HasWorkbook && !readOnly));
        if (!IsBuilder) quantities.Add(Page("Priced bill of quantities", "draft-boq", () => HasWorkbook));
        if (!IsBuilder) items.Add(Submenu("Drawings", ("Drawing tree", "drawing-tree"), ("Transmittals", "transmittals")));
        items.Add(Group("Quantities", quantities));
        items.Add(Submenu(IsBuilder ? "Estimating" : "Estimates and tenders", ("Estimates", "estimates"), ("Tenders and bids", "tenders"),
            ("Schedule of quantities", "agreement")));
        items.Add(Submenu(IsBuilder ? "Execution" : "Site and bills", IsBuilder
            ? [("Schedule", "schedule"), ("Material requirement", "material-needs"), ("Site records", "site"), ("RA bills", "billing"), ("Deviations and extra items", "additional-work"), ("Transmittals", "transmittals")]
            : [("Site records", "site"), ("RA bills", "billing"), ("Deviations and extra items", "additional-work")]));
    }

    /// <summary>Rates first, then catalogues and regulations.</summary>
    private void AddReferenceItems(List<MenuEntry> items)
    {
        if (IsBuilder) items.Add(Page("My rate lists", "my-rates"));
        items.Add(Group("PWD schedule of rates", [.. new[] { ("Materials", "Materials"), ("Work items", "Works"), ("Notes", "Notes"),
            ("Labour", "Labour"), ("Hire charges", "Hire charges") }.Select(rate => Page(rate.Item1, $"rates:{rate.Item2}"))]));
        items.Add(Page("Market rates", "market-rates"));
        if (!IsBuilder) items.Add(Page("Contractor rates", "contractor-rates"));
        items.Add(Page("Mapped items", "mapped-items"));
        items.Add(Page("Resource library", "library"));
        if (IsBuilder) { items.Add(First(Page("IS standards", "is-standards"))); return; }
        items.Add(First(Submenu("Catalogues", ("Branded materials", "materials"), ("Branded works", "branded-works"))));
        items.Add(Submenu("Regulations", ("Zoning calculator", "zoning"), ("IS standards", "is-standards")));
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
        ["New project"] = "document--add", ["Open project read-only…"] = "view",
        ["Open tender…"] = "document", ["Add existing project…"] = "folder--open", ["New company…"] = "document--add", ["Projects"] = "list", ["All tenders"] = "partnership", ["All transmittals"] = "document", ["All schedules"] = "list--checked", ["Project dashboard"] = "dashboard", ["Save"] = "save", ["Duplicate project…"] = "copy", ["Close project"] = "close",
        ["ARTO Office"] = "money", ["Projects on the server"] = "list", ["Settings"] = "settings", ["Exit"] = "logout",
        ["Company dashboard"] = "dashboard", ["Project details"] = "information", ["Project zoning"] = "map",
        ["Building and levels"] = "building", ["Standard sizes and types"] = "ruler", ["Scope of work"] = "list--checked", ["Level specifications"] = "layers",
        ["Measured elements"] = "ruler", ["Room finish schedule"] = "floorplan", ["Estimates"] = "calculator",
        ["Tenders and bids"] = "partnership", ["Schedule of quantities"] = "license", ["RA bills"] = "receipt", ["Site records"] = "list--checked", ["Users and sign-in"] = "partnership", ["Lock"] = "license", ["Deviations and extra items"] = "license", ["Transmittals"] = "document", ["Priced bill of quantities"] = "calculator",
        ["Company profile"] = "enterprise", ["Schedule"] = "list--checked", ["Purchase orders"] = "receipt", ["Stock"] = "box", ["Suppliers"] = "partnership", ["Material requirement"] = "box", ["Items and warehouses"] = "catalog",
        ["My rate lists"] = "money", ["COBIT guide"] = "help", ["Clients"] = "user--multiple", ["Contractor rates"] = "tools",
        ["Quantity mapper"] = "link", ["Mapped items"] = "category", ["Materials"] = "box", ["Work items"] = "list", ["Notes"] = "document",
        ["Labour"] = "user--multiple", ["Hire charges"] = "tools",
        ["Zoning calculator"] = "map", ["Specifications"] = "book", ["Drawings"] = "floorplan", ["Drawing tree"] = "list", ["Branded materials"] = "box", ["Branded works"] = "category", ["Resource library"] = "catalog",
        ["IS standards"] = "license", ["PWD schedule of rates"] = "book", ["Market rates"] = "money",
        ["Quick start"] = "help", ["User manual"] = "book", ["Keyboard shortcuts"] = "keyboard",
        ["More help topics"] = "information", ["Back up company…"] = "save", ["Restore company…"] = "upload", ["Network sharing"] = "partnership", ["Office server"] = "enterprise", ["Phone"] = "link", ["Setup"] = "information", ["Quantities"] = "list--checked", ["Measure"] = "ruler", ["Estimates and tenders"] = "calculator", ["Site and bills"] = "receipt",
        ["Estimating"] = "calculator", ["Execution"] = "receipt", ["Catalogues"] = "box", ["Regulations"] = "map", ["Database"] = "catalog", ["Drawing takeoff"] = "ruler", ["Support and about"] = "information"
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

    private void SetSidebarSelection(string section)
    {
        var menu = section switch
        {
            "home" or "projects" or "company-tenders" or "company-documents" or "company-schedule" or "Company settings" or "Clients"
                => "Company",
            "settings" => "File",
            "database" or "users" or "sharing" => "Administration",
            "office-server" or "phone" => "File",
            "zoning" or "materials" or "branded-works" or "library" or "is-standards" or "rates" or "market-rates" or "contractor-rates" or "rate-card-unavailable" or "mapped-items" or "mapped-item-edit" => "Reference",
            "support" => "Help",
            _ when section.StartsWith("stores-", StringComparison.Ordinal) => "Stores",
            _ => HasWorkbook && ProjectTab(section) is not null ? "Project" : "Company"
        };
        if (IsBuilder && (section == "my-rates" || menu == "Reference" && section != "zoning")) menu = "Rates";
        var tag = section switch
        {
            "estimate-edit" or "draft" or "assembly" or "measurement-edit" or "price" or "rate-analysis" => "estimates",
            "bill" or "received-bill" => "billing",
            "mapped-item-edit" => "mapped-items",
            "mapped-use" or "links" => "estimates",
            "additional-work-edit" => "additional-work",
            "transmittal-edit" => "transmittals",
            "bid" => "tenders",
            "task-edit" or "work-calendar" => "schedule",
            "stores-order" => "stores-orders",
            "stores-move" => "stores-stock",
            "stores-supplier" => "stores-suppliers",
            "rates" => $"rates:{rateCategory}",
            "support" => helpTopic is null ? "support" : "help:" + helpTopic,
            _ => section
        };
        if (shownMenu != menu) ShowMenu(menu);
        sidebar.Select(tag);
        RefreshMenus();
    }

    private void RefreshMenus()
    {
        sidebar.Refresh();
        foreach (var (item, enabled) in menuItems) item.IsEnabled = enabled();
        foreach (var (item, enabled) in menuTitles) item.IsEnabled = enabled();
    }

    private async void Go(string section) => await NavigateToSection(section);

    private async void OpenHelp(string topic) => await Run(async () =>
    {
        if (await CanLeave()) ShowSupport(topic);
    });
}
