using Microsoft.UI.Xaml.Controls;

namespace Arto.Cad;

internal sealed partial class DraftWorkspace
{
    private MenuBar Menu()
    {
        var bar = new MenuBar();
        IList<MenuFlyoutItemBase> MenuItems(string title)
        {
            var menu = new MenuBarItem { Title = title };
            bar.Items.Add(menu);
            return menu.Items;
        }
        IList<MenuFlyoutItemBase> Group(IList<MenuFlyoutItemBase> parent, string title)
        {
            var group = new MenuFlyoutSubItem { Text = title };
            parent.Add(group);
            return group.Items;
        }
        void ActionItem(IList<MenuFlyoutItemBase> parent, string title, Action run, string keys = "")
        {
            var item = new MenuFlyoutItem { Text = title, KeyboardAcceleratorTextOverride = keys };
            item.Click += (_, _) => { input.Focus(Microsoft.UI.Xaml.FocusState.Programmatic); run(); };
            parent.Add(item);
        }
        void Item(IList<MenuFlyoutItemBase> parent, string title, string command, string keys = "") =>
            ActionItem(parent, title, () => Run(command.Split(' ')), keys);

        var file = MenuItems("File");
        Item(file, "Import drawing…", "IMPORT", "Ctrl+O");
        Item(file, "Save", "SAVE", "Ctrl+S");
        Item(file, "Recover…", "RECOVER");
        ActionItem(file, "Return to estimating", returnToProject);

        var edit = MenuItems("Edit");
        Item(edit, "Undo", "UNDO", "Ctrl+Z");
        Item(edit, "Redo", "REDO", "Ctrl+Y");
        Item(edit, "Magic Wand", "MAGICWAND", "MW");
        Item(edit, "Move", "MOVE");
        Item(edit, "Offset", "OFFSET");
        ActionItem(edit, "Cut", () => EditCommand("CUTCLIP"), "Ctrl+X");
        ActionItem(edit, "Copy", () => EditCommand("COPYCLIP"), "Ctrl+C");
        ActionItem(edit, "Paste", () => EditCommand("PASTECLIP"), "Ctrl+V");
        ActionItem(edit, "Paste to original coordinates", () => EditCommand("PASTEORIG"), "");
        ActionItem(edit, "Erase", () => EditCommand("ERASE"), "Del");
        ActionItem(edit, "Select all", session.SelectAll, "Ctrl+A");

        var draw = MenuItems("Draw");
        Item(draw, "Line", "LINE");
        Item(draw, "Polyline", "PLINE");
        Item(draw, "Rectangle", "RECTANG");
        Item(draw, "Circle", "CIRCLE");
        Item(draw, "Arc", "ARC");
        Item(draw, "Construction line", "XLINE");
        Item(draw, "Hatch", "HATCH");
        Item(draw, "Insert block", "INSERT");

        void Elements(string title, ElementGroup[] groups)
        {
            var parent = MenuItems(title);
            foreach (var group in groups)
            {
                var branch = Group(parent, group.Title);
                foreach (var tool in group.Tools)
                    Item(branch, tool.Title, tool.Command, tool.Keys);
            }
        }
        Elements("Building", ElementGroup.Building);
        Elements("Structure", ElementGroup.Structure);

        var services = MenuItems("Services");
        var electrical = Group(services, "Electrical");
        Item(electrical, "Number new points", "ELECTRICAL Number");
        Item(electrical, "Renumber all", "ELECTRICAL All");
        Item(electrical, "Check wiring", "ELECTRICAL Check");
        Item(electrical, "Identify symbol", "ELECTRICAL Kind");
        Item(electrical, "Load settings", "ELECTRICAL Set");
        Item(electrical, "Clear numbers", "ELECTRICAL Clear");
        Item(services, "Plumbing plan", "TAB Plumbing");
        Item(services, "Duct", "DUCT");

        var annotate = MenuItems("Annotate");
        var dimensions = Group(annotate, "Dimensions");
        Item(dimensions, "Building exterior", "AUTODIM All");
        Item(dimensions, "Rooms", "AUTODIM ROoms");
        Item(dimensions, "Walls", "AUTODIM Walls");
        Item(dimensions, "Grid", "AUTODIM Grid");
        Item(dimensions, "Columns", "AUTODIM Columns");
        Item(dimensions, "Clear dimensions", "AUTODIM CLear");
        var text = Group(annotate, "Text");
        Item(text, "Align", "TEXTALIGN");
        Item(text, "Spread overlapping text", "TEXTSPREAD");
        Item(text, "Fit text to room", "TEXTFIT");
        Item(annotate, "Tag", "TAG");
        Item(annotate, "Level mark", "LEVELMARK");
        Item(annotate, "Number objects", "AUTONUMBER");
        Item(annotate, "Copy with increasing numbers", "NUMBERCOPY");

        var views = MenuItems("Views");
        Item(views, "Project tree", "PROJECTTREE");
        Item(views, "Draw section line", "SECTION");
        Item(views, "Draw elevation line", "ELEVATION");
        Item(views, "Zoom All", "ZOOMALL", "Z A");
        Item(views, "Zoom extents", "ZOOM Extents", "Z E");
        Item(views, "Layers", "LAYER");
        Item(views, "Attach drawing underneath…", "XREF Attach");
        Item(views, "Object snap settings…", "OSNAP");
        Item(views, "Command history", "HISTORY", "F2");

        var quantities = MenuItems("Quantities");
        Item(quantities, "Extract slab bays and bars…", "PANELTAKEOFF");
        Item(quantities, "Measure quantity", "TAKEOFF");
        Item(quantities, "List takeoff", "TAKEOFF List");
        Item(quantities, "Bill of quantities (BOQ)", "SCHEDULE BOQ");
        var architecturalSchedules = Group(quantities, "Architectural schedules");
        Item(architecturalSchedules, "Openings", "SCHEDULE Openings");
        Item(architecturalSchedules, "Finishes", "SCHEDULE Finishes");
        Item(architecturalSchedules, "Finish quantities", "SCHEDULE FinishQuantities");
        Item(architecturalSchedules, "Furniture", "SCHEDULE Furniture");
        Item(architecturalSchedules, "Cabinets", "SCHEDULE Cabinets");
        Item(architecturalSchedules, "Walls", "SCHEDULE Walls");
        Item(architecturalSchedules, "Specifications", "SCHEDULE Specifications");
        Item(architecturalSchedules, "Areas", "SCHEDULE Areas");
        var structuralSchedules = Group(quantities, "Structural schedules");
        Item(structuralSchedules, "Columns", "SCHEDULE Columns");
        Item(structuralSchedules, "Structure", "SCHEDULE Structure");
        Item(structuralSchedules, "Stairs", "SCHEDULE Stairs");
        Item(structuralSchedules, "Bars", "SCHEDULE Bars");
        var electricalSchedules = Group(quantities, "Electrical schedules");
        Item(electricalSchedules, "Boards", "SCHEDULE Boards");
        Item(electricalSchedules, "Points", "SCHEDULE Points");
        Item(electricalSchedules, "Load", "SCHEDULE Load");
        Item(electricalSchedules, "Circuits", "SCHEDULE Circuits");
        Item(electricalSchedules, "Cables", "SCHEDULE Cables");
        Item(electricalSchedules, "Switches", "SCHEDULE Switches");
        var drawingSchedules = Group(quantities, "Drawing schedules");
        Item(drawingSchedules, "Levels", "SCHEDULE Levels");
        Item(drawingSchedules, "Layers", "SCHEDULE Layers");
        Item(quantities, "Areas with a table", "AREATABLE");
        Item(quantities, "Update placed schedules", "SCHEDULE Update");

        var project = MenuItems("Project");
        Item(project, "Floor levels…", "FLOORS");
        Item(project, "Project details…", "PROJECT");
        Item(project, "Standards…", "STANDARDS");
        Item(project, "Specifications…", "SPECLIST");
        Item(project, "List project drawings", "DRAWING List");
        Item(project, "Split into floor and discipline files…", "DRAWING Split");
        Item(project, "Sync project quantities", "SYNC");
        Item(project, "Version history…", "VERSION");

        var output = MenuItems("Output");
        Item(output, "Plot to PDF…", "PLOT", "Ctrl+P");
        Item(output, "Save permit copy…", "PERMIT");
        Item(output, "Export schedules to Excel…", "SCHEDULE Export");
        Item(output, "Title block designer…", "TITLEBLOCK");
        Item(output, "Open Sheets in Launcher", "SHEETS");

        var agent = MenuItems("Agent");
        Item(agent, "Agent settings…", "AGENT");
        Item(agent, "Attach text or images…", "ATTACH");
        Item(agent, "Manage attachments", "DETACH");
        Item(agent, "All commands", "HELP");
        return bar;
    }
}
