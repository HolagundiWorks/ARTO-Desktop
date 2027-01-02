using Esti.WinUI;

namespace Arto.Cad;

/// <summary>
/// The drawing's part of the menu bar, which is the same in both modes and on every page. A command that the page or
/// the mode does not take is inactive, never hidden, so that each keeps its place.
/// </summary>
internal sealed class DrawingMenu
{
    public List<MenuEntry> File { get; } = [];
    public List<MenuEntry> Edit { get; } = [];
    public List<MenuEntry> Draw { get; } = [];
    public List<MenuEntry> Annotate { get; } = [];
    public List<MenuEntry> View { get; } = [];
    public List<MenuEntry> Quantities { get; } = [];
    public List<MenuEntry> Project { get; } = [];
    public List<MenuEntry> Help { get; } = [];

    /// <param name="shown">The drawing on screen, or null where there is none.</param>
    public DrawingMenu(Func<DraftWorkspace?> shown)
    {
        var (file, edit, draw, annotate, view, quantities, project, help) = (File, Edit, Draw, Annotate, View, Quantities, Project, Help);
        static List<MenuEntry> Group(List<MenuEntry> parent, string title)
        {
            var group = new List<MenuEntry>();
            parent.Add(new(title, "", "", null, Items: group));
            return group;
        }
        void Add(List<MenuEntry> parent, string title, Action<DraftWorkspace> run, Func<DraftWorkspace, bool> allowed, string keys) =>
            parent.Add(new(title, "", "", () => shown()?.FromMenu(run), () => shown() is { } drawing && allowed(drawing), keys));
        // For what only Drafting does.
        void ActionItem(List<MenuEntry> parent, string title, Action<DraftWorkspace> run, string keys = "") =>
            Add(parent, title, run, drawing => !drawing.Measuring, keys);
        void Item(List<MenuEntry> parent, string title, string command, string keys = "") =>
            Add(parent, title, drawing => drawing.Run(command.Split(' ')), drawing => drawing.Takes(command), keys);

        Item(file, "Import drawing…", "IMPORT");
        Item(file, "Attach reference drawing…", "XREF Attach");
        Item(file, "Recover unsaved drawing…", "RECOVER");
        var output = Group(file, "Plot and export");
        Item(output, "Plot to PDF…", "PLOT", "Ctrl+P");
        Item(output, "Save building permit copy…", "PERMIT");
        Item(output, "Export schedules to Excel…", "SCHEDULE Export");
        Item(output, "Open in ARTO Sheets", "SHEETS");

        Item(edit, "Undo", "UNDO", "Ctrl+Z");
        Item(edit, "Redo", "REDO", "Ctrl+Y");
        Item(edit, "Select similar (Magic Wand)", "MAGICWAND", "MW");
        Item(edit, "Move", "MOVE");
        Item(edit, "Offset", "OFFSET");
        ActionItem(edit, "Cut", d => d.EditCommand("CUTCLIP"), "Ctrl+X");
        ActionItem(edit, "Copy", d => d.EditCommand("COPYCLIP"), "Ctrl+C");
        ActionItem(edit, "Paste", d => d.EditCommand("PASTECLIP"), "Ctrl+V");
        ActionItem(edit, "Paste to original coordinates", d => d.EditCommand("PASTEORIG"), "");
        ActionItem(edit, "Erase", d => d.EditCommand("ERASE"), "Del");
        ActionItem(edit, "Select all", d => d.SelectAll(), "Ctrl+A");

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
            var parent = Group(draw, title);
            foreach (var group in groups)
            {
                var branch = Group(parent, group.Title);
                foreach (var tool in group.Tools)
                    Item(branch, tool.Title, tool.Command, tool.Keys);
            }
        }
        Elements("Building", ElementGroup.Building);
        Elements("Structure", ElementGroup.Structure);
        var services = Group(draw, "Services");
        var electrical = Group(services, "Electrical");
        Item(electrical, "Number new points", "ELECTRICAL Number");
        Item(electrical, "Renumber all", "ELECTRICAL All");
        Item(electrical, "Check wiring", "ELECTRICAL Check");
        Item(electrical, "Set symbol type", "ELECTRICAL Kind");
        Item(electrical, "Electrical load settings", "ELECTRICAL Set");
        Item(electrical, "Clear numbers", "ELECTRICAL Clear");
        Item(services, "Plumbing drawing", "TAB Plumbing");
        Item(services, "Duct", "DUCT");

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

        Item(view, "Project tree", "PROJECTTREE");
        Item(view, "Draw section line", "SECTION");
        Item(view, "Draw elevation line", "ELEVATION");
        Item(view, "Zoom all", "ZOOMALL", "Z A");
        Item(view, "Zoom extents", "ZOOM Extents", "Z E");
        Item(view, "Layers", "LAYER");
        Item(view, "Object snap settings…", "OSNAP");
        Item(view, "Command history", "HISTORY", "F2");

        var measuring = Group(quantities, "Measure in the drawing");
        Item(measuring, "Measure a quantity", "TAKEOFF");
        Item(measuring, "Measure areas into a table", "AREATABLE");
        Item(measuring, "Read slab panels and bars…", "PANELTAKEOFF");
        Item(measuring, "List measured quantities", "TAKEOFF List");
        var schedules = Group(quantities, "Schedules in the drawing");
        Item(schedules, "Bill of quantities", "SCHEDULE BOQ");
        var architecturalSchedules = Group(schedules, "Architectural schedules");
        Item(architecturalSchedules, "Doors and windows", "SCHEDULE Openings");
        Item(architecturalSchedules, "Finishes", "SCHEDULE Finishes");
        Item(architecturalSchedules, "Finish quantities", "SCHEDULE FinishQuantities");
        Item(architecturalSchedules, "Furniture and fixtures", "SCHEDULE Furniture");
        Item(architecturalSchedules, "Cabinets", "SCHEDULE Cabinets");
        Item(architecturalSchedules, "Walls", "SCHEDULE Walls");
        Item(architecturalSchedules, "Specifications", "SCHEDULE Specifications");
        Item(architecturalSchedules, "Area statement", "SCHEDULE Areas");
        var structuralSchedules = Group(schedules, "Structural schedules");
        Item(structuralSchedules, "Columns", "SCHEDULE Columns");
        Item(structuralSchedules, "Structural members", "SCHEDULE Structure");
        Item(structuralSchedules, "Stairs", "SCHEDULE Stairs");
        Item(structuralSchedules, "Bar bending schedule", "SCHEDULE Bars");
        var electricalSchedules = Group(schedules, "Electrical schedules");
        Item(electricalSchedules, "Switchboards", "SCHEDULE Boards");
        Item(electricalSchedules, "Electrical points", "SCHEDULE Points");
        Item(electricalSchedules, "Connected load", "SCHEDULE Load");
        Item(electricalSchedules, "Circuits", "SCHEDULE Circuits");
        Item(electricalSchedules, "Cables", "SCHEDULE Cables");
        Item(electricalSchedules, "Switches", "SCHEDULE Switches");
        var drawingSchedules = Group(schedules, "Drawing schedules");
        Item(drawingSchedules, "Levels", "SCHEDULE Levels");
        Item(drawingSchedules, "Layers", "SCHEDULE Layers");
        Item(schedules, "Update placed schedules", "SCHEDULE Update");
        Item(quantities, "Send quantities to the project", "SYNC");

        Item(project, "Project drawings", "DRAWING List");
        Item(project, "Split by floor and discipline…", "DRAWING Split");
        Item(project, "Version history…", "VERSION");
        Item(project, "Title block details…", "PROJECT");
        Item(project, "Title block designer…", "TITLEBLOCK");

        var agent = Group(help, "AI agent");
        Item(agent, "Agent settings…", "AGENT");
        Item(agent, "Attach text or images…", "ATTACH");
        Item(agent, "Manage attachments", "DETACH");
        Item(agent, "All commands", "HELP");
    }
}
