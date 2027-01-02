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
        Item(file, "Recover unsaved drawing…", "RECOVER");
        ActionItem(file, "Switch to Estimation", returnToProject);

        var edit = MenuItems("Edit");
        Item(edit, "Undo", "UNDO", "Ctrl+Z");
        Item(edit, "Redo", "REDO", "Ctrl+Y");
        Item(edit, "Select similar (Magic Wand)", "MAGICWAND", "MW");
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
        Item(electrical, "Set symbol type", "ELECTRICAL Kind");
        Item(electrical, "Electrical load settings", "ELECTRICAL Set");
        Item(electrical, "Clear numbers", "ELECTRICAL Clear");
        Item(services, "Plumbing drawing", "TAB Plumbing");
        Item(services, "Duct", "DUCT");

        var annotate = MenuItems("Annotate");
        var dimensions = Group(annotate, "Dimensions");
        Item(dimensions, "Outside of the building", "AUTODIM All");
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
        Item(annotate, "Copy and number", "NUMBERCOPY");

        var views = MenuItems("Views");
        Item(views, "Project tree", "PROJECTTREE");
        Item(views, "Draw section line", "SECTION");
        Item(views, "Draw elevation line", "ELEVATION");
        Item(views, "Zoom all", "ZOOMALL", "Z A");
        Item(views, "Zoom extents", "ZOOM Extents", "Z E");
        Item(views, "Layers", "LAYER");
        Item(views, "Attach reference drawing…", "XREF Attach");
        Item(views, "Object snap settings…", "OSNAP");
        Item(views, "Command history", "HISTORY", "F2");

        var quantities = MenuItems("Quantities");
        Item(quantities, "Read slab panels and bars…", "PANELTAKEOFF");
        Item(quantities, "Measure a quantity", "TAKEOFF");
        Item(quantities, "List measured quantities", "TAKEOFF List");
        Item(quantities, "Bill of quantities", "SCHEDULE BOQ");
        ActionItem(quantities, "Priced bill of quantities in Estimation", openPricedBoq);
        var architecturalSchedules = Group(quantities, "Architectural schedules");
        Item(architecturalSchedules, "Doors and windows", "SCHEDULE Openings");
        Item(architecturalSchedules, "Finishes", "SCHEDULE Finishes");
        Item(architecturalSchedules, "Finish quantities", "SCHEDULE FinishQuantities");
        Item(architecturalSchedules, "Furniture and fixtures", "SCHEDULE Furniture");
        Item(architecturalSchedules, "Cabinets", "SCHEDULE Cabinets");
        Item(architecturalSchedules, "Walls", "SCHEDULE Walls");
        Item(architecturalSchedules, "Specifications", "SCHEDULE Specifications");
        Item(architecturalSchedules, "Area statement", "SCHEDULE Areas");
        var structuralSchedules = Group(quantities, "Structural schedules");
        Item(structuralSchedules, "Columns", "SCHEDULE Columns");
        Item(structuralSchedules, "Structural members", "SCHEDULE Structure");
        Item(structuralSchedules, "Stairs", "SCHEDULE Stairs");
        Item(structuralSchedules, "Bar bending schedule", "SCHEDULE Bars");
        var electricalSchedules = Group(quantities, "Electrical schedules");
        Item(electricalSchedules, "Switchboards", "SCHEDULE Boards");
        Item(electricalSchedules, "Electrical points", "SCHEDULE Points");
        Item(electricalSchedules, "Connected load", "SCHEDULE Load");
        Item(electricalSchedules, "Circuits", "SCHEDULE Circuits");
        Item(electricalSchedules, "Cables", "SCHEDULE Cables");
        Item(electricalSchedules, "Switches", "SCHEDULE Switches");
        var drawingSchedules = Group(quantities, "Drawing schedules");
        Item(drawingSchedules, "Levels", "SCHEDULE Levels");
        Item(drawingSchedules, "Layers", "SCHEDULE Layers");
        Item(quantities, "Measure areas into a table", "AREATABLE");
        Item(quantities, "Update placed schedules", "SCHEDULE Update");

        var project = MenuItems("Project");
        Item(project, "Floor levels…", "FLOORS");
        Item(project, "Title block details…", "PROJECT");
        Item(project, "Standard sizes and types…", "STANDARDS");
        Item(project, "Specifications…", "SPECLIST");
        Item(project, "Project drawings", "DRAWING List");
        Item(project, "Split by floor and discipline…", "DRAWING Split");
        Item(project, "Send quantities to Estimation", "SYNC");
        Item(project, "Version history…", "VERSION");

        var output = MenuItems("Output");
        Item(output, "Plot to PDF…", "PLOT", "Ctrl+P");
        Item(output, "Save building permit copy…", "PERMIT");
        Item(output, "Export schedules to Excel…", "SCHEDULE Export");
        Item(output, "Title block designer…", "TITLEBLOCK");
        Item(output, "Open in ARTO Sheets", "SHEETS");

        var agent = MenuItems("Agent");
        Item(agent, "Agent settings…", "AGENT");
        Item(agent, "Attach text or images…", "ATTACH");
        Item(agent, "Manage attachments", "DETACH");
        Item(agent, "All commands", "HELP");
        return bar;
    }
}
