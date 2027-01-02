namespace Arto.Cad;

/// <summary>A tab over the drawing: which layers it shows, and the layer it draws on.</summary>
public sealed record DisciplineTab(string Name, string Title, string Layer);

/// <summary>The discipline tabs. A tab only hides layers from view and plot; the drawing keeps everything.</summary>
public static class Disciplines
{
    public static readonly IReadOnlyList<DisciplineTab> Tabs =
    [
        new("All", "All layers", ""), new("Concept", "Concept", SketchLayer), new("Working", "Working drawing", "A-WALL"), new("Electrical", "Electrical", "E-LITE"),
        new("Plumbing", "Plumbing", "P-PIPE"), new("Structural", "Structural", "S-BEAM"), new("Site", "Site plan", "L-SITE")
    ];

    /// <summary>Rough design sketches. What is drawn on the Concept tab stays on it, apart from the working drawings.</summary>
    public const string SketchLayer = "X-SKCH";
    public static bool Sketch(string layer) => layer.Equals(SketchLayer, StringComparison.OrdinalIgnoreCase)
        || layer.StartsWith("SK-", StringComparison.OrdinalIgnoreCase);

    /// <summary>The tab whose own work a layer is; the others only read it as background. P-FIXT is plumbing's.</summary>
    public static string Owner(string layer) => Sketch(layer) ? "Concept" : layer.Split('-')[0].ToUpperInvariant() switch
    {
        "E" or "M" => "Electrical",
        "P" => "Plumbing",
        "S" => "Structural",
        "L" or "C" => "Site",
        _ => "Working"
    };

    // What a services drawing is read against.
    private static readonly string[] Background =
        ["0", "A-WALL", "A-DOOR", "A-GLAZ", "A-COLS", "S-COLS", "A-GRID", "A-GRID-IDEN", "A-AREA-IDEN", "A-FLOR-STRS", "A-FLOR-EVTR",
            "A-ANNO-TEXT", "A-ANNO-TTLB", "A-ANNO-LEVL", "X-REF"];
    private static readonly string[] Site =
        ["0", "A-WALL", "A-ROOF", "A-GRID", "A-GRID-IDEN", "A-ANNO-TEXT", "A-ANNO-DIMS", "A-ANNO-TTLB", "A-ANNO-LEVL", "X-REF"];

    // What the frame is read against.
    private static readonly string[] Frame =
        ["0", "A-WALL", "A-COLS", "A-GRID", "A-GRID-IDEN", "A-ANNO-TEXT", "A-ANNO-DIMS", "A-ANNO-TTLB", "A-ANNO-LEVL", "X-REF"];

    public static bool Shows(string tab, string layer)
    {
        bool In(string[] names) => names.Contains(layer, StringComparer.OrdinalIgnoreCase);
        bool Starts(string prefix) => layer.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        return tab switch
        {
            // Layers from elsewhere that are not a services or site layer are part of the working drawing.
            // With the sanitary fittings, which a working drawing is read with.
            "Concept" => In(["0", "A-ANNO-LEVL"]) || Sketch(layer),
            "Working" => In(["P-FIXT"]) || !Starts("E-") && !Starts("P-") && !Starts("M-") && !Starts("L-") && !Starts("C-") && !Sketch(layer),
            "Electrical" => In(Background) || Starts("E-") || Starts("M-"),
            "Plumbing" => In(Background) || Starts("P-"),
            "Structural" => In(Frame) || Starts("S-"),
            "Site" => In(Site) || Starts("L-") || Starts("C-"),
            _ => true
        };
    }

    /// <summary>Whether a tab offers the blocks of a library group, such as PLMB.</summary>
    public static bool Offers(string tab, string group) => tab switch
    {
        "Working" => group is "DOOR" or "WIND" or "FURN" or "INTR" or "PLMB" or "PEOP" or "ELVN",
        "Concept" => group is "FURN" or "PEOP" or "TREE" or "VEHC",
        "Electrical" => group is "ELEC" or "HVAC",
        "Plumbing" => group is "PLMB",
        // The frame is drawn, not placed.
        "Structural" => false,
        "Site" => group is "TREE" or "PALM" or "SHRB" or "PERN" or "LAND" or "VEHC",
        _ => true
    };

    // The layers a discipline draws on, listed when its tab is opened.
    private static readonly Dictionary<string, string[]> Own = new()
    {
        ["Concept"] = [SketchLayer], ["Working"] = ["A-WALL", "A-DOOR", "A-GLAZ", "A-FURN", "A-ANNO-TEXT", "A-ANNO-DIMS"],
        ["Electrical"] = ["E-LITE", "E-POWR"], ["Plumbing"] = ["P-FIXT", "P-PIPE"],
        ["Structural"] = ["S-COLS", "S-BEAM", "S-FNDN", "S-LNTL", Levels.CentreLayer], ["Site"] = ["L-SITE", "L-PLNT", "C-PROP"]
    };

    public static void Open(Drawing drawing, DisciplineTab tab)
    {
        drawing.Tab = tab.Name;
        if (tab.Layer.Length == 0)
        {
            // The sketch layer is left behind with its tab, or the next line drawn would be a sketch.
            if (Sketch(drawing.CurrentLayer)) drawing.CurrentLayer = "0";
            return;
        }
        // Looking at a tab is not a change to be saved.
        foreach (var name in Own[tab.Name])
            if (drawing.Layers.All(l => !l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                drawing.Layers.Add(LayerMap.Standard.First(l => l.Name == name));
        drawing.CurrentLayer = tab.Layer;
    }
}

/// <summary>A level as entered: its earlier name when it is being renamed, its name and its height.</summary>
public sealed record LevelEntry(string? Was, string Name, double Elevation);

/// <summary>
/// The floors, sections and elevations of a project, each drawn in a space of its own. A name with Section or Elevation
/// in it is a view; the others are floors, whose lines are drawn across every view.
/// </summary>
public static class Levels
{
    public const string Layer = "A-ANNO-LEVL";
    public const string Centre = "Centre-Lines";
    public const string CentreLayer = "S-GRID-CNTR";
    public static bool IsCentre(string name) => Same(name, Centre);
    public static bool IsFloor(string name) => !IsCentre(name) && !IsView(name);

    public static bool IsView(string name) =>
        name.Contains("Section", StringComparison.OrdinalIgnoreCase) || name.Contains("Elevation", StringComparison.OrdinalIgnoreCase);

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    public static void Check(string name)
    {
        if (name.Length is 0 or > 24 || name.Any(c => char.IsWhiteSpace(c) || c == '|') || name == "*" || Same(name, "Off"))
            throw new InvalidOperationException("A level name is one word of up to 24 characters.");
    }

    public static void Add(Drawing drawing, string name, double elevation)
    {
        Check(name);
        if (drawing.Levels.Any(l => Same(l.Name, name))) throw new InvalidOperationException($"There is a level {name} already.");
        // The first level takes what is drawn so far; the grid belongs to every floor.
        if (IsFloor(name) && !drawing.Levels.Any(l => IsFloor(l.Name)))
            foreach (var entity in drawing.Entities.ToArray())
                if (entity.Level.Length == 0)
                    drawing.Replace(entity with { Level = entity.Layer.Contains("GRID", StringComparison.OrdinalIgnoreCase) ? Drawing.EveryLevel : name });
        drawing.Levels.Add(new(name, elevation));
        if (drawing.CurrentLevel.Length == 0) drawing.CurrentLevel = name;
    }

    /// <summary>Validate and regenerate the views before replacing the live drawing.</summary>
    public static void Apply(Drawing drawing, IReadOnlyList<LevelEntry> entries)
    {
        var trial = drawing.Snapshot();
        Define(trial, entries);
        drawing.Restore(trial);
    }

    /// <summary>Makes the levels those listed. A level with objects on it cannot be left out.</summary>
    public static void Define(Drawing drawing, IReadOnlyList<LevelEntry> entries)
    {
        foreach (var entry in entries)
        {
            Check(entry.Name);
            if (!double.IsFinite(entry.Elevation)) throw new InvalidOperationException("Enter a finite floor elevation.");
            if (entry.Was is { } old && IsCentre(old) != IsCentre(entry.Name))
                throw new InvalidOperationException("Centre-Lines is reserved for the foundation plan.");
        }
        if (entries.GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new InvalidOperationException($"Two levels are named {twice.Key}.");
        var floors = entries.Where(e => IsFloor(e.Name)).OrderBy(e => e.Elevation).ToList();
        var slab = Standards.Height(drawing, "slab") / (drawing.MetresPerUnit * 1000);
        if (floors.Zip(floors.Skip(1)).Any(p => p.Second.Elevation - p.First.Elevation <= slab))
            throw new InvalidOperationException("Floor-to-floor height must exceed slab thickness.");
        var kept = entries.Where(e => e.Was is not null).ToDictionary(e => e.Was!, e => e, StringComparer.OrdinalIgnoreCase);
        foreach (var level in drawing.Levels.Where(l => !kept.ContainsKey(l.Name)))
            if (drawing.Entities.Any(e => Same(e.Level, level.Name) && !Same(e.Layer, Layer)))
                throw new InvalidOperationException($"{level.Name} has objects on it. Erase them first.");
        drawing.Entities.RemoveAll(e => Same(e.Layer, Layer) && IsView(e.Level) && !kept.ContainsKey(e.Level));
        // All renames at once, so that two levels can exchange names.
        string Renamed(string name) => kept.TryGetValue(name, out var to) ? to.Name : name;
        foreach (var entity in drawing.Entities.Where(e => kept.ContainsKey(e.Level) || e.Key.StartsWith("view:", StringComparison.Ordinal)).ToArray())
        {
            var key = entity.Key.StartsWith("view:", StringComparison.Ordinal) ? "view:" + Renamed(entity.Key[5..])
                : entity.Key.StartsWith("generated:", StringComparison.Ordinal) ? "generated:" + Renamed(entity.Key[10..]) : entity.Key;
            drawing.Replace(entity with { Level = Renamed(entity.Level), Key = key });
        }
        var oldFloors = drawing.Levels.Where(l => IsFloor(l.Name)).OrderBy(l => l.Elevation).ToList();
        var current = Renamed(drawing.CurrentLevel);
        var traced = Renamed(drawing.TraceLevel);
        drawing.Levels.Clear();
        drawing.CurrentLevel = "";
        foreach (var entry in entries)
            if (entry.Was is null) Add(drawing, entry.Name, entry.Elevation);
            else drawing.Levels.Add(new(entry.Name, entry.Elevation));
        drawing.CurrentLevel = drawing.Levels.FirstOrDefault(l => Same(l.Name, current))?.Name
            ?? drawing.Levels.FirstOrDefault(l => IsFloor(l.Name))?.Name ?? drawing.Levels.FirstOrDefault()?.Name ?? "";
        drawing.TraceLevel = drawing.Levels.Any(l => Same(l.Name, traced)) ? traced : "";
        foreach (var plan in Design.In(drawing).Where(p => p.Design is StairDesign && p.View == "Plan").DistinctBy(p => p.Mark).ToList())
        {
            var start = floors.FindIndex(f => Same(f.Name, plan.Anchor.Level));
            if (start < 0) continue;
            var previous = oldFloors.FindIndex(f => Same(Renamed(f.Name), plan.Anchor.Level));
            var oldBase = previous >= 0 ? oldFloors[previous].Elevation : 0;
            var datum = floors[start].Elevation;
            var answers = plan.Answers.Copy();
            var scale = drawing.MetresPerUnit * 1000;
            var follows = previous < 0 || previous + 1 >= oldFloors.Count ||
                Math.Abs(answers.Number("Rise") - (oldFloors[previous + 1].Elevation - oldBase) * scale) < 0.001;
            if (follows && start + 1 < floors.Count) answers.Set("Rise", (floors[start + 1].Elevation - datum) * scale);
            if (answers.Number("Rise") != plan.Answers.Number("Rise")) Design.Redraw(drawing, plan, answers, refreshViews: false);
            if (oldBase == datum) continue;
            var section = Design.In(drawing).FirstOrDefault(p => p.Design is StairDesign && p.Mark == plan.Mark && p.View == "Section" && IsView(p.Anchor.Level));
            if (section is null) continue;
            var move = Xf.Move(new(0, datum - oldBase));
            foreach (var e in drawing.Entities.Where(e => e.Group == section.Anchor.Group && e.Level == section.Anchor.Level).ToList())
                drawing.Replace(e.Apply(move));
        }
        Annotate(drawing);
    }

    /// <summary>Draws the line of every floor, with its name and height, in each section and elevation.</summary>
    public static void Annotate(Drawing drawing, string? newView = null)
    {
        var floors = drawing.Levels.Where(l => IsFloor(l.Name)).OrderBy(l => l.Elevation).ToList();
        var views = drawing.Levels.Where(l => IsView(l.Name)).ToList();
        foreach (var view in views)
        {
            var source = drawing.Entities.OfType<LineEntity>().FirstOrDefault(e => e.Key == "view:" + view.Name);
            if (source is null || view.Name == newView) continue;
            var key = "generated:" + view.Name;
            var cut = view.Name.Contains("Section", StringComparison.OrdinalIgnoreCase);
            var direction = Elevator.LookTowards(drawing, source.A, source.B, cut);
            var made = Elevator.Make(drawing, source.A, source.B, direction, default, cut, "A-SECT", "A-ELEV", includeMarks: false);
            drawing.Entities.RemoveAll(e => e.Key == key && Same(e.Level, view.Name));
            foreach (var entity in made) drawing.Add(entity with { Level = view.Name, Group = source.Group, Key = key });
        }
        var placed = drawing.Entities.OfType<LineEntity>().Where(e => e.Layer == Layer && e.Key.StartsWith("datum:", StringComparison.Ordinal))
            .DistinctBy(e => e.Group).ToList();
        drawing.Entities.RemoveAll(e => Same(e.Layer, Layer) && (IsView(e.Level) && e.Group.Length == 0 || e.Key.StartsWith("datum:", StringComparison.Ordinal)));
        if (floors.Count > 0 && (views.Count > 0 || placed.Count > 0))
        {
            drawing.SetLayer(drawing.Layers.FirstOrDefault(l => Same(l.Name, Layer)) ?? LayerMap.Standard.First(l => l.Name == Layer));
            foreach (var line in placed)
            {
                if (!double.TryParse(line.Key[6..], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var datum)) continue;
                foreach (var mark in Marks(drawing, floors, line.A.X, line.B.X, datum, line.Key))
                    drawing.Add(mark with { Level = line.Level, Group = line.Group });
            }
            foreach (var view in views)
            {
                var measured = drawing.Entities.Where(e => Same(e.Level, view.Name) && e is not XLineEntity && !Same(e.Layer, Layer)).ToList();
                if (measured.Count == 0) measured = drawing.Entities.Where(e => IsFloor(e.Level) && e is not XLineEntity && !Same(e.Layer, Layer)).ToList();
                var points = measured.SelectMany(e => e.Curves(drawing)).SelectMany(c => Geo.Flatten([c])).ToList();
                var (left, right) = points.Count > 0 ? (points.Min(p => p.X), points.Max(p => p.X)) : (0, 15 / drawing.MetresPerUnit);
                var h = drawing.TextHeight;
                foreach (var mark in Marks(drawing, floors, left - 4 * h, Math.Max(right, left + 10 * h) + 18 * h, 0))
                    drawing.Add(mark with { Level = view.Name });
            }
        }
        drawing.Changed();
    }

    internal static IEnumerable<Entity> Marks(Drawing drawing, IEnumerable<Storey> floors, double left, double right, double datum, string key = "")
    {
        var h = drawing.TextHeight;
        Storey? previous = null;
        foreach (var floor in floors)
        {
            var y = datum + floor.Elevation;
            var mark = new Pt(right - 13 * h, y);
            yield return new LineEntity(new(left, y), new(right, y)) { Layer = Layer, Key = key };
            yield return new PolyEntity([new(mark), new(mark + new Pt(-h / 2, h * 0.75)), new(mark + new Pt(h / 2, h * 0.75))], true)
                { Layer = Layer, Key = key };
            yield return new TextEntity(new(mark.X + h, y + h * 0.5), h, 0,
                $"{floor.Name} {Commands.Elevation(drawing, floor.Elevation)}") { Layer = Layer, Key = key };
            if (previous is not null)
            {
                var rise = floor.Elevation - previous.Elevation;
                yield return new TextEntity(new(mark.X + h, y - rise / 2), h, 0,
                    $"F to F {drawing.Format(rise)} {drawing.Units}") { Layer = Layer, Key = key };
            }
            previous = floor;
        }
    }
}

public static partial class Commands
{
    private static IEnumerable<Prompt> TraceDiscipline(Session s)
    {
        var which = new Prompt(Ask.Word, "Discipline to show faded underneath", ["Off", .. Disciplines.Tabs.Select(t => t.Name)]);
        yield return which;
        if (!which.Entered) s.Drawing.TraceTab = which.Keyword == "Off" ? "" : which.Keyword;
    }

    private static IEnumerable<Prompt> Tab(Session s)
    {
        var which = new Prompt(Ask.Word, "Tab to show", [.. Disciplines.Tabs.Select(t => t.Name)]);
        yield return which;
        if (which.Entered) yield break;
        var kind = DrawingSet.KindOfTab(which.Keyword);
        if (DrawingSet.Is(s.Drawing) && which.Keyword != "All" && kind != DrawingSet.Get(s.Drawing, DrawingSet.KindKey))
        {
            var floor = DrawingSet.Get(s.Drawing, DrawingSet.FloorKey);
            if (!Arto.Cad.Levels.IsFloor(floor)) floor = DrawingSet.LowestFloor(s.Drawing);
            s.Request("DRAWING", $"{kind} {floor}");
            yield break;
        }
        Disciplines.Open(s.Drawing, Disciplines.Tabs.First(t => t.Name == which.Keyword));
        s.Selection.Clear();
    }
}
