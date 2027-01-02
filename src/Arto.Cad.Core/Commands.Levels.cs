using System.Globalization;

namespace Arto.Cad;

public static partial class Commands
{
    private static IEnumerable<Prompt> Level(Session s)
    {
        var drawing = s.Drawing;
        var action = new Prompt(Ask.Word, "Level option", s.MeasureOnly ? ["Set", "Trace", "Centre", "?"]
            : ["New", "Set", "Copy", "Trace", "Elevation", "Height", "Centre", "Delete", "?"]);
        yield return action;
        if (action.Entered) yield break;
        if (action.Keyword == "?")
        {
            if (drawing.Levels.Count == 0) s.Say("No levels yet: every object is on one floor. LEVEL New makes the first one.");
            foreach (var level in drawing.Levels.OrderByDescending(l => l.Elevation))
                s.Say($"{(Same(level.Name, drawing.CurrentLevel) ? "*" : " ")} {level.Name}  {drawing.Format(level.Elevation)}  " +
                    $"({drawing.Entities.Count(e => Same(e.Level, level.Name))} objects){(Same(level.Name, drawing.TraceLevel) ? "  traced" : "")}");
            yield break;
        }

        if (action.Keyword == "Centre") { CentrePlan(s); yield break; }
        var name = new Prompt(Ask.Text, action.Keyword switch
        {
            "New" => "Name of the new level (one word)", "Copy" => "Copy this level's objects to level",
            "Trace" => "Level to show faded underneath, or Off", _ => "Level name"
        });
        yield return name;
        if (name.Entered) yield break;
        if (action.Keyword is "New" or "Elevation" or "Height" or "Delete") s.OwnLevels(name.Text);
        var set = DrawingSet.Is(drawing);
        var kind = DrawingSet.Get(drawing, DrawingSet.KindKey) is { Length: > 0 } held && held != DrawingSet.View && held != DrawingSet.Site
            ? held : DrawingSet.Architecture;
        if (set && action.Keyword == "Trace" && !Same(name.Text, "Off"))
        {
            s.Say("Each floor is its own file here. XREF Attach lays another floor's plan underneath.");
            yield break;
        }
        var found = drawing.Levels.FirstOrDefault(l => Same(l.Name, name.Text));
        if (Levels.IsCentre(name.Text) && action.Keyword is "New" or "Set")
        {
            CentrePlan(s);
            yield break;
        }
        if (action.Keyword == "New")
        {
            if (found is not null) throw new InvalidOperationException($"There is a level {found.Name} already.");
            Levels.Check(name.Text);
        }
        else if (action.Keyword == "Trace" && Same(name.Text, "Off"))
        {
            drawing.TraceLevel = "";
            drawing.Changed();
            yield break;
        }
        else if (found is null) throw new InvalidOperationException($"There is no level {name.Text}. LEVEL ? lists them.");

        if (action.Keyword == "Elevation" && !Levels.IsFloor(name.Text))
            throw new InvalidOperationException("Choose a floor to change its elevation.");
        switch (action.Keyword)
        {
            case "Height":
                var floors = drawing.Levels.Where(l => Levels.IsFloor(l.Name)).OrderBy(l => l.Elevation).ToList();
                var index = floors.IndexOf(found!);
                if (index <= 0) throw new InvalidOperationException("Choose an upper floor. The lowest floor sets the datum.");
                var rise = new Prompt(Ask.Distance, $"Height from {floors[index - 1].Name} to {found!.Name}");
                yield return rise;
                if (rise.Entered) yield break;
                if (rise.Value <= 0) throw new InvalidOperationException("Floor-to-floor height must be positive.");
                if (rise.Value * drawing.MetresPerUnit * 1000 <= Standards.Height(drawing, "slab"))
                    throw new InvalidOperationException("Floor-to-floor height must exceed slab thickness.");
                var delta = floors[index - 1].Elevation + rise.Value - found.Elevation;
                var upper = floors.Skip(index).ToHashSet();
                Levels.Apply(drawing, drawing.Levels.Select(l => new LevelEntry(l.Name, l.Name,
                    upper.Contains(l) ? l.Elevation + delta : l.Elevation)).ToList());
                break;
            case "New":
            case "Elevation":
                var height = new Prompt(Ask.Text, $"Elevation of the floor <{drawing.Format(found?.Elevation ?? 0)}>");
                yield return height;
                var elevation = found?.Elevation ?? 0;
                if (!height.Entered)
                    elevation = s.ParseLength(height.Text) ?? throw new InvalidOperationException("The elevation is a number, such as 3000 or -2400.");
                if (action.Keyword == "Elevation")
                {
                    Levels.Apply(drawing, drawing.Levels.Select(l => new LevelEntry(l.Name, l.Name,
                        l == found ? elevation : l.Elevation)).ToList());
                    break;
                }
                else
                {
                    var entries = drawing.Levels.Select(l => new LevelEntry(l.Name, l.Name, l.Elevation)).ToList();
                    entries.Add(new(null, name.Text, elevation));
                    Levels.Apply(drawing, entries);
                    if (set)
                    {
                        s.Request("DRAWING", $"{(Levels.IsView(name.Text) ? DrawingSet.View : kind)} {name.Text}");
                        break;
                    }
                    if (Levels.IsCentre(drawing.CurrentLevel))
                        Disciplines.Open(drawing, Disciplines.Tabs.First(t => t.Name == "Working"));
                    drawing.CurrentLevel = name.Text;
                    s.Selection.Clear();
                }
                break;
            case "Set":
                var localDetail = Levels.IsView(found!.Name) && Design.In(drawing).Any(p => p.View == "Section" && Same(p.Anchor.Level, found.Name));
                if (set && !localDetail)
                {
                    s.Request("DRAWING", $"{(Levels.IsView(found!.Name) ? DrawingSet.View : kind)} {found.Name}");
                    yield break;
                }
                if (set && localDetail) Disciplines.Open(drawing, Disciplines.Tabs.First(t => t.Name == "Working"));
                if (Levels.IsCentre(drawing.CurrentLevel))
                    Disciplines.Open(drawing, Disciplines.Tabs.First(t => t.Name == "Working"));
                drawing.CurrentLevel = found!.Name;
                if (Same(drawing.TraceLevel, found.Name)) drawing.TraceLevel = "";
                s.Selection.Clear();
                break;
            case "Trace":
                if (Same(found!.Name, drawing.CurrentLevel)) throw new InvalidOperationException("That is the current level.");
                drawing.TraceLevel = found.Name;
                break;
            case "Copy":
                if (Same(found!.Name, drawing.CurrentLevel)) throw new InvalidOperationException("That is the current level.");
                if (set)
                {
                    s.Request("DRAWING", $"Copy {kind} {found.Name}");
                    yield break;
                }
                var copies = drawing.Entities.Where(e => Same(e.Level, drawing.CurrentLevel) && e.Layer != Levels.Layer &&
                    !e.Key.StartsWith("view:", StringComparison.Ordinal)).ToList();
                foreach (var entity in copies) drawing.Add(entity with { Level = found.Name });
                s.Say($"{copies.Count} objects copied to {found.Name}.");
                break;
            case "Delete":
                if (Same(found!.Name, drawing.CurrentLevel)) throw new InvalidOperationException("Set another level first.");
                if (drawing.Entities.Any(e => Same(e.Level, found.Name) && !Same(e.Layer, Levels.Layer)))
                    throw new InvalidOperationException($"{found.Name} has objects on it. Erase them first.");
                if (set && System.IO.Path.GetDirectoryName(s.DrawingFile?.Invoke()) is { } folder
                    && DrawingSet.HasFloor(folder, DrawingSet.Get(drawing, DrawingSet.NameKey), found.Name))
                    throw new InvalidOperationException($"{found.Name} has its own files. Remove them from the folder first.");
                Levels.Apply(drawing, drawing.Levels.Where(l => l != found).Select(l => new LevelEntry(l.Name, l.Name, l.Elevation)).ToList());
                break;
        }
        drawing.Changed();

        static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
    }

    private static void CentrePlan(Session s)
    {
        var drawing = s.Drawing;
        if (DrawingSet.Is(drawing))
        {
            s.Request("DRAWING", $"{DrawingSet.Structural} {Levels.Centre}");
            return;
        }
        if (s.MeasureOnly && !drawing.Levels.Any(l => Levels.IsCentre(l.Name)))
            throw new InvalidOperationException("This drawing has no centre lines yet. Switch to Draft to draw them.");
        if (!drawing.Levels.Any(l => Levels.IsFloor(l.Name))) Levels.Add(drawing, DrawingSet.FirstFloor, 0);
        if (!drawing.Levels.Any(l => Levels.IsCentre(l.Name))) Levels.Add(drawing, Levels.Centre, 0);
        drawing.CurrentLevel = Levels.Centre;
        drawing.TraceLevel = "";
        Disciplines.Open(drawing, Disciplines.Tabs.First(t => t.Name == "Structural"));
        drawing.CurrentLayer = EnsureLayer(s, Levels.CentreLayer, 8, "CENTER");
        s.Selection.Clear();
        drawing.Changed();
        s.Say("Centre lines: use LINE for axes and FOOTING for rectangular footings.");
    }

    private static IEnumerable<Prompt> Footing(Session s)
    {
        if (!Levels.IsCentre(s.Drawing.CurrentLevel))
            throw new InvalidOperationException("Open the Centre lines tab before drawing footings.");
        var width = new Prompt(Ask.Distance, "Footing width along X");
        yield return width;
        if (width.Entered) yield break;
        var depth = new Prompt(Ask.Distance, "Footing length along Y");
        yield return depth;
        if (depth.Entered) yield break;
        if (width.Value <= 0 || depth.Value <= 0) throw new InvalidOperationException("Footing dimensions must be positive.");
        PolyEntity Outline(Pt centre) => Placing.Rectangle(centre, new(1, 0), width.Value, depth.Value) with { Layer = "S-FNDN" };
        while (true)
        {
            var centre = new Prompt(Ask.Point, "Pick footing centre, or Enter to finish") { Preview = p => [Outline(p)] };
            yield return centre;
            if (centre.Entered) yield break;
            var layer = EnsureLayer(s, "S-FNDN", 30);
            if (s.Drawing.LayerOf(layer) is not { Visible: true, Locked: false })
                throw new InvalidOperationException("Show and unlock S-FNDN before placing footings.");
            s.Drawing.Add(Outline(centre.Point) with { Layer = layer });
        }
    }

    /// <summary>A level as written on a drawing: metres above the datum, with its sign.</summary>
    internal static string Elevation(Drawing drawing, double value) =>
        (value * drawing.MetresPerUnit).ToString("+0.000;-0.000;±0.000", CultureInfo.InvariantCulture);

    private static IEnumerable<Prompt> LevelMark(Session s)
    {
        while (true)
        {
            var at = new Prompt(Ask.Point, "Pick the point to mark");
            yield return at;
            if (at.Entered) yield break;
            var floor = s.Drawing.Levels.FirstOrDefault(l => l.Name.Equals(s.Drawing.CurrentLevel, StringComparison.OrdinalIgnoreCase))?.Elevation ?? 0;
            var value = new Prompt(Ask.Text, $"Level <{Elevation(s.Drawing, floor)}>") { Rest = true };
            yield return value;
            var words = value.Entered ? Elevation(s.Drawing, floor) : value.Text;
            var h = s.Drawing.TextHeight;
            var layer = LayerFor(s, "A-ANNO-TEXT");
            var p = at.Point;
            s.Drawing.Add(new PolyEntity([new(p), new(p + new Pt(-h / 2, h * 0.75)), new(p + new Pt(h / 2, h * 0.75))], true) { Layer = layer });
            s.Drawing.Add(new LineEntity(p + new Pt(-h / 2, h * 0.75), p + new Pt(h * 5, h * 0.75)) { Layer = layer });
            s.Drawing.Add(new TextEntity(p + new Pt(h * 0.8, h), h, 0, words) { Layer = layer });
        }
    }
}
