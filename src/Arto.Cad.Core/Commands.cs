using System.Globalization;
namespace Arto.Cad;

/// <param name="Host">The window carries it out, so a script cannot use it.</param>
/// <param name="ScriptOnly">Kept for scripts and the AI agent; the user is not offered it and cannot start it.</param>
public sealed record Command(string Name, string[] Aliases, string Help, Func<Session, IEnumerable<Prompt>> Run, bool Host = false, bool ScriptOnly = false);

/// <summary>The commands architects use for 2D drafting, under their AutoCAD names and aliases.</summary>
public static partial class Commands
{
    public static Command? Find(string word) => All.FirstOrDefault(c => c.Name.Equals(word, StringComparison.OrdinalIgnoreCase)
        || c.Aliases.Contains(word, StringComparer.OrdinalIgnoreCase));

    public static IEnumerable<Command> Matching(string start) =>
        All.Where(c => !c.ScriptOnly && (c.Name.StartsWith(start, StringComparison.OrdinalIgnoreCase) || c.Aliases.Contains(start, StringComparer.OrdinalIgnoreCase)))
            .OrderByDescending(c => c.Aliases.Contains(start, StringComparer.OrdinalIgnoreCase));

    /// <summary>What Quantity surveying has: measuring, and what changes only the view of the drawing.</summary>
    public static readonly IReadOnlySet<string> Measuring = new HashSet<string>(StringComparer.Ordinal)
    {
        "DIST", "AREA", "TAKEOFF", "UNDO", "REDO", "SAVE", "HELP", "HISTORY",
        "LEVEL", "TAB", "TRACE", "ZOOM", "ZOOMALL", "ORTHO", "POLAR", "OSNAP", "-OSNAP", "LWDISPLAY"
    };

    public static readonly IReadOnlyList<Command> All =
    [
        // Architecture
        new("WALL", ["WA"], "[Material/Thickness/Plaster/Style/Centre/Left/Right] point point… [Close/Undo]", Wall, ScriptOnly: true),
        new("PLASTER", ["PL-WALL"], "None|Single|Double|Mixed walls", Plaster),
        new("WALLJOIN", ["WJ"], "On|Off: merge walls where they meet", WallJoin),
        new("WALLTYPE", ["WT"], "code material core finish height", WallStyle),
        new("STANDARDS", ["STD"], "project sizes; in scripts Door|Window|Column|Beam|Height …",
            s => s.Scripting ? StandardSizes(s) : Do(() => s.Request("STANDARDS", ""))),


        new("SYNC", [], "share the project and quantities with ARTO, live", s => Do(() => s.Request("SYNC", ""))),
        new("VERSION", ["VER"], "version history: save the chosen tabs, compare, restore", s => Do(() => s.Request("VERSIONS", "")), true),
        new("SLAB", [], "[Thickness] corner corner | Polygon corners…", Slab),
        new("FLOOROPENING", ["FO"], "corner corner", FloorOpening),
        new("SHAFT", [], "corner corner", Shaft),
        new("DUCT", [], "corner corner", Duct),
        new("ROOF", [], "corner corner slope way", Roof),
        new("PARAPET", [], "point point… [Close]", Parapet),
        new("RAMP", [], "rise one-in foot way-up", Ramp),
        new("RAILING", ["RAIL"], "point point… ⏎", Railing),
        new("COUNTER", ["CTR"], "depth point point… ⏎", Counter),
        new("CABINET", ["CAB"], "Base|Wall|Tall corner along widths", Cabinets),
        new("PARKING", ["PARK"], "count corner way", ParkingBays),
        new("COMPOUNDWALL", ["CWALL"], "point point… [Close]", CompoundWall),
        new("GATE", [], "[Width] middle-on-wall…", Gate),
        new("PLOTLINE", ["PLOTOUTLINE"], "corner corner | Polygon corners…", PlotOutline),
        new("BUILTUP", [], "[Exempt] corner corner | Polygon corners…", BuiltUpOutline),
        new("TAG", [], "component text-place…", Tag),
        new("SPEC", [], "code description", Spec),
        new("SPECLIST", ["SPECS"], "the specification list in a window", s => Do(() => s.Request("SPECS", ""))),
        new("SCHEDULE", ["SCH"], string.Join('|', Schedules.Names) + " [Place point/Export], or Update: counts the tables placed again, or Export: all of them to Excel", ScheduleCommand),
        new("SECTION", ["SEC"], "pick two ends of the cut line to generate a section", SectionView),
        new("ELEVATION", ["ELEV"], "pick two ends of the view line to generate an elevation", ElevationView),
        new("XREF", ["XR"], "[Attach/Reload/Detach] another drawing underneath", Reference),
        new("DRAWING", ["DRG"], "[Architecture/Electrical/Plumbing/Structural/Site/Concept/Split/List] the files of a project", DrawingFiles, true),
        new("ROOM", ["RM"], "point-inside|Rectangle corner corner|Polyline corners… ⏎|Object closed-polyline name…", Room),
        new("FINISH", ["FIN"], "surface finish [Floor/Wall/Ceiling/Skirting/Area/Length] text-place…: gives a surface its finish and its quantity", FinishCommand),
        new("DOOR", ["DR"], "[Size/Width] middle-on-wall swing-side…", Door),
        new("WINDOW", ["WIN"], "[Size/Width] middle-on-wall…", WindowOpening),
        new("NORTH", [], "[Pick] angle; north on the drawing and the title plate", SetNorth),
        new("RENUMBER", ["RN"], "close the gaps in door and window codes and numbers",
            s => Do(() => s.Say($"{Openings.Renumber(s.Drawing)} doors and windows renumbered."))),
        new("GRID", ["GR"], "point x-bays y-bays | Columns columns ⏎: a grid through the columns picked | Add | Remove", Grid),
        new("COLUMN", ["COL"], "[Size/Round/Grid] point…", Column),
        new("BEAM", ["BM"], "[Width] start end…", Beam),
        new("LEVEL", ["LVL"], "New/Set/Copy/Trace/Elevation/Height/Delete/? name, or Centre for the foundation plan", Level),
        new("BARSET", [], "member property value: edit a reinforcement property using underscores for spaces", BarSet),
        new("BARSECTION", ["BSEC"], "member point: draw a schematic reinforcement section", BarSection),
        new("FOOTING", ["FTG"], "width length centre…: rectangular footing outlines on the centre-line plan", Footing),
        new("TAB", [], "All/Concept/Working/Electrical/Plumbing/Structural/Site", Tab),
        new("TRACE", [], "Off/discipline", TraceDiscipline),
        new("LINTEL", ["LT"], "doors-and-windows ⏎", Lintel),
        new("LEVELMARK", ["LM"], "point [value]…", LevelMark),
        new("ANNOTATE", ["AN", "ANN"], string.Join('/', Annotations) + " …", Annotate),
        new("STAIR", ["ST"], "[Kind/Width/WInders/Construction/WAist/SLab/RType/RAiling/RAilSides/…] corner direction or Fit [Outline] area: draws the plan and section",
            s => DesignForm(s, "STAIR")),
        new("-STAIR", ["-ST"], "STAIR with its options at the command bar", s => MakeDesign(s, "STAIR")),
        new("LIFT", ["LF"], "[Width/Depth/CarWidth/…] door-middle direction [section-place]: a lift shaft in plan and section", s => DesignForm(s, "LIFT")),
        new("-LIFT", [], "LIFT with its options at the command bar", s => MakeDesign(s, "LIFT")),
        new("ESCALATOR", ["ESC"], "[Rise/Angle/Width/…] corner direction [elevation-place]", s => DesignForm(s, "ESCALATOR")),
        new("-ESCALATOR", [], "ESCALATOR with its options at the command bar", s => MakeDesign(s, "ESCALATOR")),
        new("BALUSTRADE", ["BAL"], "[Length/Height/Rise/POsts/Gap/…] corner: a balustrade in elevation", s => DesignForm(s, "BALUSTRADE")),
        new("-BALUSTRADE", [], "BALUSTRADE with its options at the command bar", s => MakeDesign(s, "BALUSTRADE")),
        new("STAIREDIT", ["SE", "LIFTEDIT"], "staircase-lift-escalator-or-balustrade option value… ⏎: draws every view of it again", EditDesign),
        new("LIBRARY", ["LIB"], "name|? [Rotate] point…", LibraryBlock),
        // Draw
        new("LINE", ["L"], "point point… [Close/Undo]", Line),
        new("XLINE", ["XL"], "[Hor/Ver/Ang] point through…", XLine),
        new("PLINE", ["PL"], "point point… [Arc/Line/Close/Undo]", Polyline),
        new("RECTANG", ["REC", "RECTANGLE"], "corner other-corner|length,width [Area/Dimensions/Rotation]", Rectangle),
        new("CIRCLE", ["C"], "centre radius [Diameter]", CircleCommand),
        new("ARC", ["A"], "start point-on-arc end", Arc),
        new("ELLIPSE", ["EL"], "axis-end axis-end half-width, or [Center] centre axis-end half-width", Ellipse),
        new("TEXT", ["T", "DT", "DTEXT"], "point height angle text", Text),
        new("MTEXT", ["MT"], "corner width text… (\\P breaks a line)", MText),
        // Modify
        new("TEXTEDIT", ["ED", "DDEDIT"], "object new-text", TextEditCommand),
        new("POLYGON", ["POL"], "sides centre Inscribed|Circumscribed radius", Polygon),
        new("SPLINE", ["SPL"], "point point… ⏎", Spline),
        new("DONUT", ["DO"], "inside outside centre…", Donut),
        new("REVCLOUD", ["RC"], "corner corner", RevisionCloud),
        new("BREAK", ["BR"], "object-at-first-point second-point", Break),
        new("LENGTHEN", ["LEN"], "amount object…", Lengthen),
        new("ALIGN", ["AL"], "objects ⏎ source destination [source destination]", Align),
        new("PEDIT", ["PE"], "object [Close/Open/Reverse/Join]", Pedit),
        new("DIVIDE", ["DIV"], "object parts", Divide),
        new("GROUP", ["G"], "objects ⏎", Group),
        new("UNGROUP", [], "objects ⏎", Ungroup),
        new("QSELECT", ["QS"], "type or layer", QuickSelect),
        new("FIND", [], "text [replacement]", Find),
        new("PURGE", ["PU"], "remove unused blocks and empty layers", Purge),
        new("OVERKILL", ["OV"], "objects ⏎ (removes duplicates, merges overlapping lines)", Overkill),
        new("WIPEOUT", ["WO"], "corner corner corner… ⏎", Wipeout),
        new("ROOMDIM", ["RDIM"], "point-inside… or All", RoomDimension),
        new("DIMCONTINUE", ["DCO"], "point…", DimContinue),
        new("DIMBASELINE", ["DBA"], "point…", DimBaseline),
        new("DIMSTYLE", ["D"], "Tick|Arrow|Dot height", DimStyle),
        new("BEDIT", ["BE"], "block", BlockEdit),
        new("BCLOSE", ["BC"], "[Save/Discard]", BlockClose),
        new("ERASE", ["E"], "objects ⏎", Erase),
        new("COPYCLIP", [], "objects ⏎ (Ctrl+C)", CopyClip),
        new("CUTCLIP", [], "objects ⏎ (Ctrl+X)", CutClip),
        new("PASTECLIP", [], "point (Ctrl+V)", PasteClip),
        new("PASTEORIG", [], "paste where it was copied from", PasteOriginal),
        new("MOVE", ["M"], "objects ⏎ base second", Move),
        new("COPY", ["CO", "CP"], "objects ⏎ base second…", Copy),
        new("ROTATE", ["RO"], "objects ⏎ base angle", Rotate),
        new("SCALE", ["SC"], "objects ⏎ base factor", Scale),
        new("MIRROR", ["MI"], "objects ⏎ point point [Yes/No erase source]", Mirror),
        new("OFFSET", ["O"], "distance object side…", Offset),
        new("TRIM", ["TR"], "pick the pieces to remove", Trim),
        new("EXTEND", ["EX"], "pick near the ends to lengthen", Extend),
        new("FILLET", ["F"], "[Radius] line line", Fillet),
        new("CHAMFER", ["CHA"], "[Distance] line line", Chamfer),
        new("STRETCH", ["S"], "corner corner base second", Stretch),
        new("ARRAY", ["AR"], "objects ⏎ Rectangular|Polar …", Array),
        new("JOIN", ["J"], "objects ⏎", Join),
        new("EXPLODE", ["X"], "objects ⏎", Explode),
        new("MATCHPROP", ["MA"], "source objects… (copies layer)", Match),
        new("BSTATE", ["BS"], "block ⏎ visibility state or flip name", BlockState),
        // Blocks and annotation
        new("BLOCK", ["B"], "name base objects ⏎", MakeBlock),
        new("INSERT", ["I"], "name point scale angle", Insert),
        new("ELECTRICAL", ["ELEC"], "[Number/All/Check/Kind/Set/Clear] numbers the electrical points, checks their wiring and works the schedules", ElectricalCommand),
        new("OPENINGEDIT", ["OE"], "doors-and-windows ⏎ [Type/Height/Sill/Move] value… ⏎", OpeningEdit),
        new("LINEWALLS", ["LW", "CLWALL"], "lines ⏎ [wall-type or thickness]: makes walls of their centre lines", LineWalls),
        new("TEXTALIGN", ["TXTALIGN", "TA"], "texts ⏎ Left/Centre/Right/Top/Middle/Bottom [point]", TextAlign),
        new("TEXTSPREAD", ["FIXTXT", "TS"], "texts ⏎ Vertical/Horizontal: pushes overlapping text apart", TextSpread),
        new("TEXTFIT", ["TF"], "texts ⏎: sizes text to the room or outline it is in", TextFit),
        new("AREATABLE", ["POLYAREA", "AT"], "closed-shapes ⏎ letters [place]: numbered areas and a table", AreaTable),
        new("LINEGRID", ["DGRID"], "rows columns corner corner", LineGrid),
        Window("PERMIT", [], "save a copy on building permit (BP-) layers"),
        new("AUTONUMBER", ["NUM", "TCOUNT"], "objects ⏎ [Prefix/Start/sTep/Digits/sUffix/Order/Into] ⏎, or no objects and a click for each: numbers things in order", AutoNumber),
        new("NUMBERCOPY", ["INCCOPY", "INCARRAY"], "objects ⏎ [Step/Count] base second…: copies with their numbers going up", NumberCopy),
        new("AUTODIM", ["ADIM"], "[All/Bottom/Top/Left/Right] dimension chains outside the walls, or ROoms, Walls, Grid, Columns; CLear takes them out. Run again, it draws its own afresh", AutoDimension),
        new("DIMLINEAR", ["DLI", "DIM"], "point point line-position", s => Dimension(s, false)),
        new("DIMALIGNED", ["DAL"], "point point line-position", s => Dimension(s, true)),
        new("DIMRADIUS", ["DRA"], "circle-or-arc text-position", s => RadialDimension(s, false)),
        new("DIMDIAMETER", ["DDI"], "circle-or-arc text-position", s => RadialDimension(s, true)),
        new("DIMANGULAR", ["DAN"], "line line arc-position, or [Vertex] vertex point point arc-position", AngleDimension),
        new("LEADER", ["LE", "MLEADER", "MLD"], "arrow-point point… ⏎ text…", Leader),
        new("HATCH", ["H"], "pattern spacing points-inside… or [Select] objects ⏎", Hatch),
        new("DIST", ["DI"], "point point", Distance),
        new("AREA", ["AA"], "points… ⏎ or [Object]", AreaCommand),
        new("ROOMTAG", ["RT"], "closed-object name", RoomTag),
        new("PANELTAKEOFF", [], "Extract tagged slab bays and bars", PanelTakeoff),
        new("TAKEOFF", ["TO"], "[Length/Area/Count/List/Remove]", TakeoffCommand),
        // Layers and drawing setup
        new("LAYER", ["LA"], "layer panel; in scripts [Set/New/ON/OFF/Color/Ltype/LWeight/LOck/Unlock/?]",
            s => s.Scripting ? LayerCommand(s) : Do(() => s.Request("LAYERS", ""))),
        new("-LAYER", ["-LA"], "[Set/New/ON/OFF/Color/Ltype/LWeight/LOck/Unlock/?]", LayerCommand),
        new("LAYISO", [], "objects ⏎", IsolateLayers),
        new("LAYUNISO", [], "", UnisolateLayers),
        new("LAYOFF", [], "pick objects", LayerOff),
        new("LAYON", [], "", LayerOn),
        new("CHLAYER", [], "layer objects ⏎", ChangeLayer),
        new("LAYERSET", ["LAYRESET"], string.Join('|', LayerMap.Sets.Keys) + ": adds the standard layers, or puts them back to their standard look", LayerSet),
        new("LAYERSTATE", ["LAS"], "Save|Restore|Delete name: which layers are shown, locked and how they look", LayerState),
        new("TRACEWALLS", ["TW"], "objects: makes walls of parallel face lines", TraceWalls),
        new("FINDWALLS", ["FW"], "objects [Metric/Imperial/Thickness] OK Walls|Layer|No Component|Layer|No: makes walls, doors and windows of a plain plan, or only puts them on their layers", FindWalls),
        new("RUN", [], "Walls|Layer|No Component|Layer|No: makes walls, doors and windows of what you drew, or of what is selected, and works out the quantities", RunPlan),
        new("MAGICWAND", ["MW", "WAND"], "choose an item type, pick objects or All, then Enter to keep the selection", MagicWand),
        new("WALLWAND", ["WW"], "wall-line…: picks the walls joined to a line and makes walls of them", WallWand),
        new("CALIBRATE", ["CAL"], "objects point point real-length: scales an import to its true size", Calibrate),
        new("TOLEVEL", ["PLACE"], "objects base level place: moves part of an import onto a floor and the standard layers", ToLevel),
        new("NOTE", [], "title text: keeps a note with the drawing; ? lists them", NoteCommand),
        new("NOTES", [], "the notes and legends in a window", s => s.Scripting ? NoteCommand(s) : Do(() => s.Request("NOTES", ""))),
        new("LEGEND", [], "Electrical|Plumbing|Air: a legend of the symbols placed, kept in the notes", Legend),
        new("TONOTE", [], "objects title: moves writing and symbols beside the plan into a note", ToNote),
        new("MATHATCH", [], "On|Off: hatches cut walls and columns by material", MaterialHatch),
        new("LAYMAP", ["LAYTRANS"], "[Suggest/Auto/Map source standard] puts other layers on the standard set", LayerMapping),
        new("UNITS", ["UN"], "mm|cm|m, or in|ft: what a typed number means", Units),
        new("TEXTSIZE", [], "height", TextSize),
        new("SIZING", ["SZ"], "end end Compact/Cozy/Regular", Sizing),
        new("LTSCALE", ["LTS"], "factor for dashes and gaps", LineTypeScale),
        // Session
        new("UNDO", ["U"], "", s => Do(() => { if (!s.Step(back: true)) s.Say("Nothing to undo."); })),
        new("REDO", [], "", s => Do(() => { if (!s.Step(back: false)) s.Say("Nothing to redo."); })),
        new("ORTHO", [], "F8", s => Do(() => { s.Ortho = !s.Ortho; if (s.Ortho) s.Polar = false; s.Say($"Ortho {(s.Ortho ? "on" : "off")}"); })),
        new("POLAR", [], "F10", s => Do(() => { s.Polar = !s.Polar; if (s.Polar) s.Ortho = false; s.Say($"Polar tracking {(s.Polar ? "on" : "off")}"); })),
        new("LWDISPLAY", ["LWT"], "show line weights on screen", s => Do(() => { s.ShowWeights = !s.ShowWeights; s.Say($"Line weights {(s.ShowWeights ? "shown" : "hidden")}"); })),
        new("OSNAP", ["OS"], "object snap window; in scripts END,MID,CEN,QUA,INT,INS,PER,NEA or ON/OFF (F3)",
            s => s.Scripting ? SnapSettings(s) : Do(() => s.Request("OSNAP", "")), true),
        new("-OSNAP", ["-OS"], "object snap modes at the command bar", SnapSettings, true),
        new("HELP", ["?"], "", Help),
        Window("SAVE", ["QSAVE"], "save DXF"),
        Window("IMPORT", [], "bring a DWG, DXF or PDF into this drawing"),
        Window("PROJECTTREE", [], "browse floors, views and schedules"),
        Window("FLOORS", [], "edit project floor heights"),
        Window("RECOVER", [], "open unsaved work left by a crash"),
        Window("SHEETS", [], "open this project in ARTO Sheets"),
        new("PLOT", ["PRINT"], "pick an area, or Enter for the whole drawing, to PDF [Paper/Block/Scale/Colour]", PlotCommand, true),
        Window("TITLEBLOCK", ["TB", "NAMEPLATE"], "design the title block used when plotting"),
        new("PROJECT", ["PJ"], "project, client, sheet and firm details; in scripts field value, or ?",
            s => s.Scripting ? ProjectDetails(s) : Do(() => s.Request("PROJECT", ""))),
        new("ZOOM", ["Z"], "All, Extents, Window, In, Out", Zoom, true),
        new("ZOOMALL", ["ZA"], "fit the current view, including traced geometry", s => Do(() => s.Request("ZOOM", "All")), true),
        Window("AGENT", ["AI"], "set up the AI agent"),
        Window("ATTACH", [], "give the AI a text file or an image to work from"),
        Window("DETACH", [], "take away what is attached for the AI"),
        Window("HISTORY", [], "show or hide the command history (F2)")
    ];

    private static IEnumerable<Prompt> SnapSettings(Session s)
    {
        while (true)
        {
            var modes = new Prompt(Ask.Text, $"Snap modes <{(s.OSnap ? string.Join(',', s.Snaps) : "off")}> ({string.Join(' ', SnapModes.All)}, ON, OFF)");
            yield return modes;
            if (modes.Entered) yield break;
            var word = modes.Text.ToUpperInvariant();
            if (word is "ON" or "OFF") s.OSnap = word == "ON";
            else if (SnapModes.Parse(word) is { Count: > 0 } chosen) (s.Snaps, s.OSnap) = (chosen, true);
            else { s.Say($"Choose from {string.Join(", ", SnapModes.All)}, ON or OFF."); continue; }
            s.Say(s.OSnap ? $"Object snap: {string.Join(", ", s.Snaps)}" : "Object snap off");
            yield break;
        }
    }

    private static Command Window(string name, string[] aliases, string help) =>
        new(name, aliases, help, s => Do(() => s.Request(name, "")), true);

    private static IEnumerable<Prompt> Do(Action action)
    {
        action();
        yield break;
    }

    private static IEnumerable<Prompt> Help(Session s) => Do(() =>
    {
        foreach (var command in All.Where(c => !c.ScriptOnly && s.Allows(c)))
            s.Say($"{command.Name}{(command.Aliases.Length > 0 ? $" ({string.Join(", ", command.Aliases)})" : "")}  {command.Help}");
        s.Say("ARTO by Holagundi Works · office@hcworks.in · Made in Hosapete, IN");
        s.Request("HISTORY", "show");
    });

    private static IEnumerable<Prompt> PlotCommand(Session s)
    {
        string Kept(string key, string otherwise) => s.Drawing.Info.TryGetValue(key, out var value) && value.Length > 0 ? value : otherwise;
        void Keep(string key, string value)
        {
            s.Drawing.Info[key] = value;
            s.Drawing.Changed();
        }
        while (true)
        {
            var paper = Kept(Cad.Plot.PaperKey, "A3");
            var scale = Kept(Cad.Plot.ScaleKey, "Auto");
            var block = Kept(Cad.Plot.BlockKey, "Usual");
            var colour = Kept(Cad.Plot.ColourKey, "Mono");
            var first = new Prompt(Ask.Point,
                $"First corner of what to plot <whole drawing> ({paper}, {(scale == "Auto" ? "auto scale" : scale == "Fit" ? "fit" : "1:" + scale)}, {block} block, {colour})",
                "Paper", "Block", "Scale", "Colour");
            yield return first;
            if (!first.Entered && first.Keyword == "Paper")
            {
                var choice = new Prompt(Ask.Word, $"Paper <{paper}>", [.. Cad.Plot.Papers.Keys]);
                yield return choice;
                if (!choice.Entered) Keep(Cad.Plot.PaperKey, choice.Keyword);
            }
            else if (!first.Entered && first.Keyword == "Block")
            {
                var names = new List<string> { "Usual" };
                names.AddRange(PlateLibrary.For(s.DrawingFile?.Invoke()).Select(t => t.Name));
                s.Say($"Title blocks: {string.Join(", ", names)}. Design them with TITLEBLOCK.");
                var choice = new Prompt(Ask.Text, $"Title block <{block}>");
                yield return choice;
                if (choice.Entered) continue;
                var found = names.FirstOrDefault(n => n.Equals(choice.Text.Trim(), StringComparison.OrdinalIgnoreCase));
                if (found is null) s.Say($"There is no title block {choice.Text.Trim()}.");
                else Keep(Cad.Plot.BlockKey, found);
            }
            else if (!first.Entered && first.Keyword == "Scale")
            {
                var choice = new Prompt(Ask.Number, $"Scale 1: <{scale}>", "Auto", "Fit");
                yield return choice;
                if (choice.Entered) continue;
                if (choice.Keyword is "Auto" or "Fit") Keep(Cad.Plot.ScaleKey, choice.Keyword);
                else if (choice.Value > 0) Keep(Cad.Plot.ScaleKey, choice.Value.ToString("0.##", CultureInfo.InvariantCulture));
                else s.Say("Enter a scale such as 100 for 1:100.");
            }
            else if (!first.Entered && first.Keyword == "Colour")
            {
                var choice = new Prompt(Ask.Word, $"Colour <{colour}>", "Mono", "Color");
                yield return choice;
                if (!choice.Entered) Keep(Cad.Plot.ColourKey, choice.Keyword);
            }
            else
            {
                var window = "";
                if (!first.Entered)
                {
                    var second = new Prompt(Ask.Point, "Opposite corner") { From = first.Point };
                    yield return second;
                    if (second.Entered) yield break;
                    window = FormattableString.Invariant($" {first.Point.X} {first.Point.Y} {second.Point.X} {second.Point.Y}");
                }
                var denominator = scale == "Auto" ? "-1" : scale == "Fit" ? "0" : scale;
                s.Request("PLOT", $"{paper} {denominator} {colour}{window}");
                yield break;
            }
        }
    }

    private static IEnumerable<Prompt> Zoom(Session s)
    {
        var p = new Prompt(Ask.Point, "Zoom window corner, or", "All", "Extents", "Window", "In", "Out");
        yield return p;
        if (p.Entered || p.Keyword == "Extents") s.Request("ZOOM", "Extents");
        else if (p.Keyword is "All" or "In" or "Out") s.Request("ZOOM", p.Keyword);
        else
        {
            var first = p;
            if (p.Keyword == "Window")
            {
                first = new Prompt(Ask.Point, "First corner");
                yield return first;
                if (first.Entered) yield break;
            }
            var second = new Prompt(Ask.Point, "Opposite corner") { From = first.Point };
            yield return second;
            if (!second.Entered)
                s.Request("ZOOM", FormattableString.Invariant($"{first.Point.X} {first.Point.Y} {second.Point.X} {second.Point.Y}"));
        }
    }
}
