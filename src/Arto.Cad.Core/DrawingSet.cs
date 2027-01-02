using System.Globalization;

namespace Arto.Cad;

/// <summary>
/// A project kept as separate drawing files in one folder: one for each floor and discipline, one for the site, and one for
/// each section and elevation. The names are made here. A file of another discipline lays its floor's architecture plan
/// underneath, and sections and elevations are drawn again from the plans when a plan is saved.
/// </summary>
public static class DrawingSet
{
    public const string NameKey = "draft.set.name", KindKey = "draft.set.kind", FloorKey = "draft.set.floor", ViewKey = "draft.view";
    public const string Architecture = "Architecture", Structural = "Structural", Site = "Site", View = "View";
    public const string FirstFloor = "Ground";
    /// <summary>Where the single drawing is moved to when it is split.</summary>
    public const string Originals = "Before split";
    public static readonly IReadOnlyList<string> Kinds = [Architecture, "Electrical", "Plumbing", Structural, Site, "Concept"];

    public static string Get(Drawing drawing, string key) => drawing.Info.GetValueOrDefault(key, "");
    public static bool Is(Drawing drawing) => Get(drawing, NameKey).Length > 0;

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    public static string KindOfTab(string tab) => tab == "Working" ? Architecture : tab;
    public static string TabOfKind(string kind) => kind == Architecture ? "Working" : kind;

    /// <summary>Which discipline's file an object belongs in. Columns stay with the walls, which are read with them.</summary>
    public static string KindOf(Entity entity) =>
        entity.Layer.EndsWith("-COLS", StringComparison.OrdinalIgnoreCase) ? Architecture : KindOfTab(Disciplines.Owner(entity.Layer));

    public static string FileName(string name, string kind, string floor)
    {
        var made = kind == Site ? $"{name}-{Site}" : kind == View ? $"{name}-{floor}" : $"{name}-{kind}-{floor}";
        foreach (var c in Path.GetInvalidFileNameChars()) made = made.Replace(c, '_');
        return made + ".dxf";
    }

    private static string PathOf(string folder, string name, string kind, string floor) => Path.Combine(folder, FileName(name, kind, floor));

    private static IEnumerable<Storey> Floors(Drawing drawing) => drawing.Levels.Where(l => Levels.IsFloor(l.Name)).OrderBy(l => l.Elevation);

    public static string LowestFloor(Drawing drawing) => Floors(drawing).FirstOrDefault()?.Name ?? FirstFloor;

    /// <summary>Prefer the project's ground plan. A saved section or services sheet never becomes the entry point.</summary>
    public static string? ProjectPlan(string folder, string name)
    {
        var files = Directory.GetFiles(folder, "*.dxf");
        if (files.Length == 0) return null;
        var ground = PathOf(folder, name, Architecture, FirstFloor);
        if (File.Exists(ground)) return ground;
        var plans = files.Where(file => Path.GetFileNameWithoutExtension(file).Contains("-Architecture-", StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file, StringComparer.OrdinalIgnoreCase).ToList();
        if (plans.Count > 0) return plans[0];
        var main = Path.Combine(folder, name + ".dxf");
        if (File.Exists(main)) return main;
        if (files.Length == 1 && !Levels.IsView(Path.GetFileNameWithoutExtension(files[0]))) return files[0];
        throw new InvalidOperationException("The folder has no unique architectural plan. Check the project folder.");
    }

    private static bool Underlay(Entity entity) => Same(entity.Layer, References.Layer)
        || entity is InsertEntity insert && insert.Block.StartsWith("XREF-", StringComparison.Ordinal);

    /// <summary>A drawing with the project's settings, layers and levels, and nothing drawn: one file of the set.</summary>
    public static Drawing Part(Drawing from, string name, string kind, string floor)
    {
        var part = from.Snapshot();
        part.Entities.Clear();
        foreach (var key in part.Info.Keys.Where(k => k == ViewKey || k.StartsWith("xref.", StringComparison.Ordinal)).ToArray())
        {
            if (key.StartsWith("xref.", StringComparison.Ordinal)) part.Blocks.Remove(key[5..]);
            part.Info.Remove(key);
        }
        (part.Info[NameKey], part.Info[KindKey], part.Info[FloorKey]) = (name, kind, floor);
        if (!Floors(part).Any()) part.Levels.Add(new(FirstFloor, 0));
        if ((kind == View || Levels.IsCentre(floor)) && !part.Levels.Any(l => Same(l.Name, floor))) part.Levels.Add(new(floor, 0));
        part.CurrentLevel = kind == Site ? LowestFloor(part) : floor;
        part.TraceLevel = "";
        var tab = Disciplines.Tabs.FirstOrDefault(t => t.Name == TabOfKind(kind));
        if (tab is not null) Disciplines.Open(part, tab);
        if (Levels.IsCentre(floor)) part.CurrentLayer = Levels.CentreLayer;
        if (kind == View)
        {
            var notes = part.Layers.FirstOrDefault(l => Same(l.Name, "A-ANNO-TEXT")) ?? LayerMap.Standard.First(l => l.Name == "A-ANNO-TEXT");
            part.SetLayer(notes);
            part.CurrentLayer = notes.Name;
        }
        part.Changed();
        return part;
    }

    /// <summary>Whether <see cref="Open"/> would find the file, and not have to make it.</summary>
    public static bool Exists(string folder, Drawing from, string kind, string floor) =>
        File.Exists(PathOf(folder, Get(from, NameKey), kind, floor));

    /// <summary>The file of a floor and discipline, made empty when it is not there yet.</summary>
    public static string Open(string folder, Drawing from, string kind, string floor)
    {
        var name = Get(from, NameKey);
        var path = PathOf(folder, name, kind, floor);
        if (File.Exists(path)) return path;
        var part = Part(from, name, kind, floor);
        if (kind == View) Levels.Annotate(part);
        LayUnder(part, folder);
        Dxf.Save(part, path);
        return path;
    }

    /// <summary>Lays the floor's architecture plan under a file of another discipline, or reads it again.</summary>
    public static void LayUnder(Drawing part, string folder)
    {
        var (name, kind, floor) = (Get(part, NameKey), Get(part, KindKey), Get(part, FloorKey));
        if (name.Length == 0 || kind is Architecture or View || Levels.IsCentre(floor)) return;
        var file = PathOf(folder, name, Architecture, kind == Site ? LowestFloor(part) : floor);
        if (!File.Exists(file)) return;
        var block = References.Name(file);
        var plan = Dxf.Read(File.ReadAllBytes(file)).Drawing;
        // An empty plan is remembered, and laid under once it has something in it.
        if (plan.Entities.Any(plan.Visible)) References.Attach(part, plan, block, Path.GetFileName(file));
        else part.Info["xref." + block] = Path.GetFileName(file);
    }

    /// <summary>
    /// Splits one drawing into the files of a set, beside it, and moves it into a folder of its own so that it is not
    /// counted a second time. Nothing is written when any of the files is there already.
    /// </summary>
    public static IReadOnlyList<string> Split(string path, Drawing drawing)
    {
        if (Is(drawing)) throw new InvalidOperationException("This drawing is one file of a set already.");
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var name = Path.GetFileNameWithoutExtension(path);
        var whole = drawing.Snapshot();
        if (whole.Levels.Count == 0) Levels.Add(whole, FirstFloor, 0);
        var floors = Floors(whole).Select(l => l.Name).ToList();
        if (floors.Count == 0) floors.Add(FirstFloor);
        var lowest = floors[0];

        var parts = new Dictionary<(string Kind, string Floor), Drawing>();
        Drawing Of(string kind, string floor)
        {
            if (!parts.TryGetValue((kind, floor), out var part)) parts[(kind, floor)] = part = Part(whole, name, kind, floor);
            return part;
        }
        void Put(string kind, string floor, Entity entity) => Of(kind, floor).Entities.Add(entity with { Level = floor });
        // Every floor has its plan, even one with nothing on it yet.
        foreach (var floor in floors) Of(Architecture, floor);
        if (whole.Levels.Any(l => Levels.IsCentre(l.Name))) Of(Structural, Levels.Centre);
        foreach (var view in whole.Levels.Where(l => Levels.IsView(l.Name))) Of(View, view.Name);

        foreach (var entity in whole.Entities.Where(e => !Underlay(e)))
        {
            var kind = KindOf(entity);
            if (Levels.IsView(entity.Level)) Put(View, whole.Levels.First(l => Same(l.Name, entity.Level)).Name, entity);
            else if (Levels.IsCentre(entity.Level)) Put(Structural, Levels.Centre, entity);
            else if (Same(entity.Layer, Levels.Layer)) continue;
            else if (kind == Site) Of(Site, lowest).Entities.Add(entity);
            else if (entity.Level == Drawing.EveryLevel || entity.Level.Length == 0)
            {
                // The grid is on every floor's plan; anything else that stands on all floors is kept once.
                if (entity.Layer.Contains("GRID", StringComparison.OrdinalIgnoreCase))
                    foreach (var floor in floors) Of(Architecture, floor).Entities.Add(entity);
                else Put(kind, lowest, entity);
            }
            else Put(kind, floors.FirstOrDefault(f => Same(f, entity.Level)) ?? lowest, entity);
        }

        var made = parts.Select(p => (Path: PathOf(folder, name, p.Key.Kind, p.Key.Floor), p.Key.Kind, Part: p.Value))
            // The plans first, so that the others can lay them underneath.
            .OrderBy(p => p.Kind != Architecture).ToList();
        var originals = Path.Combine(folder, Originals);
        var kept = Path.Combine(originals, Path.GetFileName(path));
        if (made.Select(p => p.Path).Append(kept).FirstOrDefault(File.Exists) is { } there)
            throw new InvalidOperationException($"{Path.GetFileName(there)} is there already, so nothing was split.");
        var written = new List<string>();
        try
        {
            foreach (var (file, _, part) in made)
            {
                LayUnder(part, folder);
                Dxf.Save(part, file);
                written.Add(file);
            }
            Directory.CreateDirectory(originals);
            File.Move(path, kept);
        }
        catch
        {
            foreach (var file in written) File.Delete(file);
            throw;
        }
        return made.Select(p => p.Path).ToList();
    }

    private static IEnumerable<string> Files(string folder, string name, string rest) =>
        Directory.GetFiles(folder, "*.dxf").Where(f => Path.GetFileName(f).StartsWith($"{name}-{rest}", StringComparison.OrdinalIgnoreCase)).Order();

    /// <summary>The files a set has, by the part of each name after the project's.</summary>
    public static IReadOnlyList<string> List(string folder, string name) =>
        Files(folder, name, "").Select(f => Path.GetFileNameWithoutExtension(f)[(name.Length + 1)..]).ToList();

    public static bool HasFloor(string folder, string name, string floor) =>
        Kinds.Where(k => k != Site).Any(k => File.Exists(PathOf(folder, name, k, floor)));

    // The walls, openings, columns and beams of every floor, put together for a section or elevation to be taken through.
    internal static Drawing Compose(string folder, Drawing like)
    {
        var name = Get(like, NameKey);
        var whole = like.Snapshot();
        whole.Entities.Clear();
        whole.Levels.RemoveAll(l => !Levels.IsFloor(l.Name));
        foreach (var file in Files(folder, name, Architecture + "-").Concat(Files(folder, name, Structural + "-")))
        {
            var plan = Dxf.Read(File.ReadAllBytes(file)).Drawing;
            // A plan not opened since the levels changed may list one that is gone. It counts only with something drawn on it.
            foreach (var level in Floors(plan).Where(l => !whole.Levels.Any(w => Same(w.Name, l.Name)) && plan.Entities.Any(e => Same(e.Level, l.Name))))
                whole.Levels.Add(level);
            foreach (var (block, content) in plan.Blocks) whole.Blocks.TryAdd(block, content);
            foreach (var entity in plan.Entities.Where(e => !Underlay(e) && Levels.IsFloor(e.Level) && !Same(e.Layer, Levels.Layer)))
                whole.Add(entity);
        }
        return whole;
    }

    private static readonly string[] Generated = ["A-SECT", "A-ELEV", Levels.Layer];

    // Draws the view again in its own file. What was added on other layers stays.
    private static void Draw(Drawing view, Drawing plans)
    {
        var said = Get(view, ViewKey).Split(' ');
        double Number(int i) => double.Parse(said[i], CultureInfo.InvariantCulture);
        var name = Get(view, FloorKey);
        foreach (var layer in Generated)
            view.SetLayer(view.Layers.FirstOrDefault(l => Same(l.Name, layer)) ?? LayerMap.Standard.First(l => l.Name == layer));
        var made = Elevator.Make(plans, new(Number(1), Number(2)), new(Number(3), Number(4)), new(Number(5), Number(6)), new(0, 0),
            said[0] == "cut", "A-SECT", "A-ELEV", includeMarks: false);
        view.Entities.RemoveAll(e => Generated.Contains(e.Layer, StringComparer.OrdinalIgnoreCase));
        view.Levels.RemoveAll(l => Levels.IsFloor(l.Name));
        view.Levels.AddRange(Floors(plans));
        var group = view.FreeGroup();
        foreach (var entity in made) view.Add(entity with { Id = 0, Level = name, Group = group });
        Levels.Annotate(view);
    }

    /// <summary>Makes the file of a new section or elevation and returns it.</summary>
    public static string CreateView(string folder, Drawing from, bool cut, Pt start, Pt end, Pt towards)
    {
        var name = Get(from, NameKey);
        var word = cut ? "Section" : "Elevation";
        var number = 1;
        while (File.Exists(PathOf(folder, name, View, $"{word}-{number}"))) number++;
        var view = Part(from, name, View, $"{word}-{number}");
        view.Info[ViewKey] = FormattableString.Invariant($"{(cut ? "cut" : "seen")} {start.X:R} {start.Y:R} {end.X:R} {end.Y:R} {towards.X:R} {towards.Y:R}");
        Draw(view, Compose(folder, from));
        var path = PathOf(folder, name, View, $"{word}-{number}");
        Dxf.Save(view, path);
        return path;
    }

    private static string Drawn(Drawing view)
    {
        var only = Drawing.New();
        foreach (var layer in view.Layers.Where(l => Generated.Contains(l.Name, StringComparer.OrdinalIgnoreCase))) only.SetLayer(layer);
        foreach (var entity in view.Entities.Where(e => Generated.Contains(e.Layer, StringComparer.OrdinalIgnoreCase)))
            only.Add(entity with { Id = 0, Group = "", Level = "" });
        return Dxf.Write(only);
    }

    /// <summary>Draws the open section or elevation again from the plans.</summary>
    public static void RedrawOpen(string folder, Drawing view)
    {
        if (Get(view, KindKey) != View) return;
        if (Get(view, ViewKey).Length > 0) Draw(view, Compose(folder, view));
        else Levels.Annotate(view);
        view.Changed();
    }

    /// <summary>Draws the sections and elevations again from the plans, and says which changed or could not be drawn.</summary>
    /// <param name="open">The file that is open, which its own window redraws.</param>
    public static IReadOnlyList<string> Redraw(string folder, Drawing from, string? open = null)
    {
        var said = new List<string>();
        var name = Get(from, NameKey);
        Drawing? plans = null;
        foreach (var file in Files(folder, name, "").Where(f => open is null || !Path.GetFullPath(f).Equals(Path.GetFullPath(open), StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var view = Dxf.Read(File.ReadAllBytes(file)).Drawing;
                if (Get(view, NameKey) != name || Get(view, KindKey) != View) continue;
                plans ??= Compose(folder, from);
                var before = Drawn(view);
                if (Get(view, ViewKey).Length > 0) Draw(view, plans);
                else
                {
                    view.Levels.RemoveAll(l => Levels.IsFloor(l.Name));
                    view.Levels.AddRange(Floors(plans));
                    Levels.Annotate(view);
                }
                if (Drawn(view) == before) continue;
                Backup.Keep(file, DateTime.UtcNow);
                Dxf.Save(view, file);
                said.Add($"{Path.GetFileName(file)} is drawn again.");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
                or InvalidOperationException or FormatException or IndexOutOfRangeException)
            {
                said.Add($"{Path.GetFileName(file)} is left as it was. {exception.Message}");
            }
        }
        return said;
    }

    /// <summary>
    /// Gives ARTO the quantities of files just split, and empties those of the single drawing they came from, which
    /// would otherwise be counted twice.
    /// </summary>
    public static void Publish(string database, string original, IReadOnlyList<string> files)
    {
        Drawing? last = null;
        foreach (var file in files)
        {
            var part = Dxf.Read(File.ReadAllBytes(file)).Drawing;
            if (new SharedSync(database).Sync(part, Path.GetFileName(file), change => change(part))) Dxf.Save(part, file);
            last = part;
        }
        if (last is null) return;
        var nothing = last.Snapshot();
        nothing.Entities.Clear();
        new SharedSync(database).Sync(nothing, Path.GetFileName(original), change => change(nothing));
    }
}
