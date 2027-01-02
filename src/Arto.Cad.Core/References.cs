namespace Arto.Cad;

/// <summary>
/// Another drawing laid underneath: a copy held as one grey, locked block at its own coordinates, read again when
/// its file changes.
/// </summary>
public static class References
{
    private const string Prefix = "XREF-", Key = "xref.";
    public const string Layer = "X-REF";

    /// <summary>The attached drawings by block name, with the file each was read from.</summary>
    public static IReadOnlyList<(string Block, string File)> All(Drawing drawing) => drawing.Info
        .Where(i => i.Key.StartsWith(Key, StringComparison.Ordinal)).Select(i => (i.Key[Key.Length..], i.Value)).OrderBy(x => x.Item1).ToList();

    public static string Name(string file)
    {
        var stem = Path.GetFileNameWithoutExtension(file).ToUpperInvariant();
        return Prefix + new string(stem.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').Take(40).ToArray());
    }

    /// <summary>Attaches a drawing, or reads it again in place when it is attached already.</summary>
    public static void Attach(Drawing drawing, Drawing other, string name, string file)
    {
        // Walls, dimensions and the like become the plain lines and words they are drawn as.
        var flat = other.Snapshot();
        flat.Entities.Clear();
        foreach (var entity in other.Entities.Where(other.Visible))
            foreach (var part in entity is IComposite composite ? composite.Parts(other) : [entity])
                flat.Entities.Add(part with { Layer = "0" });
        if (flat.Entities.Count == 0) throw new InvalidOperationException("The file has no objects to lay underneath.");
        foreach (var (block, content) in flat.Blocks.ToArray())
            flat.Blocks[block] = content with { Entities = content.Entities.Select(e => e with { Layer = "0" }).ToArray() };

        var placed = drawing.Entities.OfType<InsertEntity>().Where(i => i.Block == name).ToList();
        drawing.Blocks.Remove(name);
        var made = drawing.ImportAsBlock(flat, name);
        var fresh = drawing.Entities.OfType<InsertEntity>().Last(i => i.Block == made);
        // Where it had been moved to, it stays.
        if (placed.Count > 0) drawing.Remove([fresh.Id]);
        else
        {
            if (!drawing.Layers.Any(l => l.Name == Layer)) drawing.SetLayer(new(Layer, 8, Locked: true));
            drawing.Replace(fresh with { Layer = Layer, Level = drawing.Levels.Count > 0 ? Drawing.EveryLevel : "" });
        }
        drawing.Info[Key + name] = file;
        drawing.Changed();
    }

    public static int Detach(Drawing drawing)
    {
        var all = All(drawing);
        foreach (var (name, _) in all)
        {
            drawing.Remove(drawing.Entities.OfType<InsertEntity>().Where(i => i.Block == name).Select(i => i.Id).ToList());
            drawing.Blocks.Remove(name);
            drawing.Info.Remove(Key + name);
        }
        if (all.Count > 0) drawing.Changed();
        return all.Count;
    }
}

public static partial class Commands
{
    private static IEnumerable<Prompt> SectionView(Session s) => ViewOf(s, true);
    private static IEnumerable<Prompt> ElevationView(Session s) => ViewOf(s, false);

    private static IEnumerable<Prompt> ViewOf(Session s, bool cut)
    {
        var word = cut ? "section" : "elevation";
        var start = new Prompt(Ask.Point, $"Specify the start of the {word} line");
        yield return start;
        if (start.Entered) yield break;
        var end = new Prompt(Ask.Point, "Specify its end") { From = start.Point, Preview = p => [new LineEntity(start.Point, p)] };
        yield return end;
        if (end.Entered) yield break;
        if (start.Point.DistanceTo(end.Point) <= Geo.Eps) throw new InvalidOperationException("Pick two different ends for the view line.");
        Prompt? side = null;
        if (s.Scripting)
        {
            // Existing scripts may still supply an explicit direction and placement.
            side = new Prompt(Ask.Point, "Pick the side you look towards") { From = (start.Point + end.Point) * 0.5 };
            yield return side;
        }
        var towards = side is null || side.Entered ? Elevator.LookTowards(s.Drawing, start.Point, end.Point, cut) : side.Point;
        if (DrawingSet.Is(s.Drawing))
        {
            s.Request("VIEW", FormattableString.Invariant(
                $"{(cut ? "cut" : "seen")} {start.Point.X} {start.Point.Y} {end.Point.X} {end.Point.Y} {towards.X} {towards.Y}"));
            yield break;
        }
        if (side is null || side.Entered)
        {
            AutomaticView(s, cut, start.Point, end.Point, towards);
            yield break;
        }
        var cutLayer = EnsureLayer(s, "A-SECT", 7);
        var seenLayer = EnsureLayer(s, "A-ELEV", 8);
        if (s.Drawing.Levels.Any(l => Levels.IsFloor(l.Name))) EnsureLayer(s, Levels.Layer, 8, "CENTER");
        var at = new Prompt(Ask.Point, $"Specify where the {word} goes (its left end at ground level)")
        {
            Preview = p => Elevator.Make(s.Drawing, start.Point, end.Point, side.Point, p, cut, cutLayer, seenLayer)
        };
        yield return at;
        if (at.Entered) yield break;
        foreach (var entity in Elevator.Make(s.Drawing, start.Point, end.Point, side.Point, at.Point, cut, cutLayer, seenLayer)) s.Drawing.Add(entity);
        s.Say($"The {word} is drawn from the plan as it is now. Make it again after the plan changes.");
    }

    private static void AutomaticView(Session s, bool cut, Pt start, Pt end, Pt towards)
    {
        var drawing = s.Drawing;
        if (!Levels.IsFloor(drawing.CurrentLevel)) throw new InvalidOperationException("Draw the view line on a floor plan.");
        var made = Elevator.Make(drawing, start, end, towards, default, cut, "A-SECT", "A-ELEV", includeMarks: false);
        var prefix = cut ? "Section-" : "Elevation-";
        var number = 1;
        while (drawing.Levels.Any(l => l.Name.Equals(prefix + number, StringComparison.OrdinalIgnoreCase))) number++;
        var name = drawing.Levels.FirstOrDefault(l => l.Name.Contains(cut ? "Section" : "Elevation", StringComparison.OrdinalIgnoreCase)
            && !drawing.Entities.Any(e => e.Level == l.Name && e.Layer != Levels.Layer))?.Name ?? prefix + number;
        if (!drawing.Levels.Any(l => Levels.IsFloor(l.Name))) Levels.Add(drawing, DrawingSet.FirstFloor, 0);
        if (!drawing.Levels.Any(l => l.Name == name)) Levels.Add(drawing, name, 0);
        Disciplines.Open(drawing, Disciplines.Tabs.First(t => t.Name == "All"));
        var layer = EnsureLayer(s, "A-ANNO-SECT", 7, "CENTER");
        var group = drawing.FreeGroup();
        var middle = (start + end) * 0.5;
        var direction = (towards - middle).Unit;
        var h = drawing.TextHeight;
        drawing.Add(new LineEntity(start, end) { Layer = layer, Group = group, Key = "view:" + name });
        drawing.Add(new LineEntity(middle, middle + direction * h * 2) { Layer = layer, Group = group });
        var label = cut ? start - (end - start).Unit * (h * 6) : middle - direction * (h * 2);
        drawing.Add(new TextEntity(label, h, 0, name, 1) { Layer = layer, Group = group });
        drawing.CurrentLevel = name;
        drawing.TraceLevel = "";
        drawing.CurrentLayer = EnsureLayer(s, "A-ANNO-TEXT", 3);
        EnsureLayer(s, "A-SECT", 7);
        EnsureLayer(s, "A-ELEV", 8);
        foreach (var entity in made) drawing.Add(entity with { Level = name, Group = group, Key = "generated:" + name });
        Levels.Annotate(drawing, name);
        s.Say($"{name} generated from the plan.");
        s.Request("ZOOM", "All");
    }

    private static IEnumerable<Prompt> DrawingFiles(Session s)
    {
        var drawing = s.Drawing;
        var what = new Prompt(Ask.Word, "Drawing <List>", [.. DrawingSet.Kinds, "Split", "List"]);
        yield return what;
        var choice = what.Entered ? "List" : what.Keyword;
        if (choice == "Split")
        {
            if (DrawingSet.Is(drawing)) throw new InvalidOperationException("This drawing is one file of a set already.");
            s.Request("DRAWING", choice);
            yield break;
        }
        if (!DrawingSet.Is(drawing))
        {
            s.Say("This is a single drawing. DRAWING Split makes a file for each floor and discipline.");
            yield break;
        }
        if (choice == "List")
        {
            s.Request("DRAWING", choice);
            yield break;
        }
        var floor = DrawingSet.LowestFloor(drawing);
        var floors = drawing.Levels.Where(l => Arto.Cad.Levels.IsFloor(l.Name)).Select(l => l.Name).ToList();
        if (floors.Contains(drawing.CurrentLevel)) floor = drawing.CurrentLevel;
        if (choice != DrawingSet.Site && floors.Count > 1)
        {
            var which = new Prompt(Ask.Text, $"Floor <{floor}>");
            yield return which;
            if (!which.Entered)
                floor = floors.FirstOrDefault(f => f.Equals(which.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException($"There is no floor {which.Text.Trim()}. LEVEL ? lists them.");
        }
        s.Request("DRAWING", $"{choice} {floor}");
    }

    private static IEnumerable<Prompt> Reference(Session s)
    {
        var what = new Prompt(Ask.Word, "Drawing underneath <Attach>", "Attach", "Reload", "Detach");
        yield return what;
        if (what.Keyword == "Detach") s.Say($"{References.Detach(s.Drawing)} reference(s) removed.");
        else s.Request("XREF", what.Entered ? "Attach" : what.Keyword);
    }
}
