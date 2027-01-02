namespace Arto.Cad;

public static partial class Commands
{
    // Moves objects to a standard layer, each keeping the name of the layer it came from.
    private static int ToLayer(Drawing drawing, IEnumerable<int> ids, string layer)
    {
        if (!drawing.Layers.Any(l => l.Name.Equals(layer, StringComparison.OrdinalIgnoreCase)))
            drawing.SetLayer(LayerMap.Standard.First(l => l.Name.Equals(layer, StringComparison.OrdinalIgnoreCase)));
        var wanted = ids.ToHashSet();
        var moved = 0;
        for (var i = 0; i < drawing.Entities.Count; i++)
        {
            var entity = drawing.Entities[i];
            if (!wanted.Contains(entity.Id) || entity.Layer.Equals(layer, StringComparison.OrdinalIgnoreCase)) continue;
            drawing.Entities[i] = entity with { Layer = layer, Source = entity.Source.Length > 0 ? entity.Source : entity.Layer };
            moved++;
        }
        if (moved > 0) drawing.Changed();
        return moved;
    }

    // The Concept tab shows sketch layers only, so what is identified would go out of sight there.
    private static void ShowIdentified(Session s)
    {
        if (s.Drawing.Tab == "Concept") s.Drawing.Tab = "All";
    }

    // Puts wall lines on A-WALL and, when asked, makes walls of them. Lines that pair up with nothing stay lines.
    private static string Convert(Session s, IReadOnlyList<int> ids, bool walls)
    {
        ShowIdentified(s);
        ToLayer(s.Drawing, ids, "A-WALL");
        if (!walls) return $"{ids.Count} wall lines on A-WALL";
        if (ids.Count > WallTrace.Most) return $"{ids.Count} wall lines on A-WALL, too many to make walls of at once: use TRACEWALLS on a part at a time";
        var made = WallTrace.Trace(s.Drawing, ids).Walls;
        return made > 0 ? $"{made} walls made of {ids.Count} lines" : $"{ids.Count} wall lines on A-WALL";
    }

    private static IEnumerable<Prompt> FindWalls(Session s)
    {
        var objects = Objects();
        yield return objects;
        foreach (var step in Identify(s, Plain(s, Chosen(s, objects)), false)) yield return step;
    }

    // Components already made are left as they are.
    private static List<int> Plain(Session s, IEnumerable<Entity> of) => of
        .Where(e => s.Drawing.Editable(e) && e is not WallEntity && !(e is InsertEntity insert && Openings.Letter(insert.Block) is not null)).Select(e => e.Id).ToList();

    /// <summary>The Run button: makes walls, doors and windows of what was drawn, or of what is selected.</summary>
    private static IEnumerable<Prompt> RunPlan(Session s)
    {
        if (!Levels.IsFloor(s.Drawing.CurrentLevel)) throw new InvalidOperationException("RUN makes walls of a floor plan. Go to a floor first.");
        var from = s.Selection.Count > 0 ? s.Selection.Select(s.Drawing.Find).OfType<Entity>().ToList() : [.. s.Drawing.Entities];
        s.Show([]);
        var ids = Plain(s, from.Where(e => !Levels.IsCentre(e.Level)));
        if (ids.Count == 0) throw new InvalidOperationException("Nothing here to make walls of. Draw the two faces of each wall with LINE, PLINE or OFFSET first.");
        foreach (var step in Identify(s, ids, true)) yield return step;
    }

    /// <param name="drawn">Drawn here by the user: the thickness is asked for only when the usual one finds nothing.</param>
    private static IEnumerable<Prompt> Identify(Session s, List<int> ids, bool drawn)
    {
        if (ids.Count == 0) yield break;
        var imperial = !drawn && s.Drawing.Info.GetValueOrDefault(Drawing.ImportSystem) is { Length: > 0 } system ? system == "imperial" : s.Drawing.Imperial;
        var main = WallFinder.MainWall(imperial);
        var found = drawn ? WallFinder.Find(s.Drawing, ids, imperial, main, true) : null;
        bool None() => found is null || found.Walls.Count + found.Doors.Count + found.Windows.Count == 0;
        if (drawn && None()) s.Say($"No walls {(imperial ? $"{main / 25.4:0.##}\"" : $"{main:0.#} mm")} thick were found. Choose Thickness if yours are different.");
        while (None())
        {
            var size = new Prompt(Ask.Word, $"Main walls are {(imperial ? $"{main / 25.4:0.##}\"" : $"{main:0.#} mm")} thick <OK>", "OK", "Metric", "Imperial", "Thickness");
            yield return size;
            if (size.Entered || size.Keyword == "OK")
            {
                found = WallFinder.Find(s.Drawing, ids, imperial, main, drawn);
                break;
            }
            if (size.Keyword is "Metric" or "Imperial")
            {
                imperial = size.Keyword == "Imperial";
                main = WallFinder.MainWall(imperial);
                continue;
            }
            var typed = new Prompt(Ask.Number, $"Thickness in {(imperial ? "inches" : "millimetres")}");
            yield return typed;
            if (typed.Entered) continue;
            var wanted = typed.Value * (imperial ? 25.4 : 1);
            if (wanted is >= 50 and <= 600) main = wanted;
            else if (s.Scripting) throw new InvalidOperationException("A wall is 50 to 600 mm thick.");
            else s.Say("A wall is 50 to 600 mm thick.");
        }

        if (found is null || None())
            throw new InvalidOperationException($"No walls {(imperial ? $"{main / 25.4:0.##}\"" : $"{main:0.#} mm")} thick were found. Check the size with CALIBRATE, or give another thickness.");

        // Each kind is lit up in the drawing while it is asked about, and nothing moves without a yes.
        var said = new List<string>();
        if (found.Walls.Count > 0)
        {
            s.Show(found.Walls);
            var walls = new Prompt(Ask.Word, $"{found.Walls.Count} wall lines are highlighted. Make them walls, or only change their layer <Walls>", "Walls", "Layer", "No");
            yield return walls;
            if (walls.Keyword != "No") said.Add(Convert(s, found.Walls, walls.Keyword != "Layer"));
        }
        foreach (var (window, all, layer, word) in new[] { (false, found.Doors, "A-DOOR", "door"), (true, found.Windows, "A-GLAZ", "window") })
        {
            if (all.Count == 0) continue;
            var whole = found.Openings.Where(o => o.Window == window).ToList();
            var rest = all.Except(whole.SelectMany(o => o.Ids)).ToList();
            s.Show(all);
            var ask = whole.Count > 0
                ? new Prompt(Ask.Word, $"{whole.Count} {word}s{(rest.Count > 0 ? $" and {rest.Count} other {word} objects" : "")} are highlighted. Make them {word} components, or only change their layer <Component>", "Component", "Layer", "No")
                : new Prompt(Ask.Word, $"{rest.Count} {word} objects are highlighted. Put them on {layer} <Layer>", "Layer", "No");
            yield return ask;
            if (ask.Keyword == "No") continue;
            if (ask.Keyword == "Layer" || whole.Count == 0) { said.Add($"{ToLayer(s.Drawing, all, layer)} {word} objects on {layer}"); continue; }
            ShowIdentified(s);
            ToLayer(s.Drawing, rest, layer);
            said.Add($"{Components.Replace(s.Drawing, whole, imperial)} {word} components" + (rest.Count > 0 ? $" and {rest.Count} objects on {layer} whose size was not clear" : ""));
        }
        s.Show([]);
        if (said.Count == 0) { s.Say("Nothing was changed."); yield break; }
        // Last, so that the hatch of a wall stops at the doors and windows just put in it.
        Materials.Sync(s.Drawing);
        ShowIdentified(s);
        s.Say(string.Join("; ", said) + ". WALLWAND picks a wall that was missed.");
        SayQuantities(s);
    }

    // The quantities are worked out from the walls, doors and windows themselves, so they are new as soon as those are.
    private static void SayQuantities(Session s)
    {
        var rows = Takeoff.Counted(s.Drawing).Where(r => r.Mark.StartsWith("Wall ", StringComparison.Ordinal)
            || r.Mark.StartsWith("Door ", StringComparison.Ordinal) || r.Mark.StartsWith("Window ", StringComparison.Ordinal)).ToList();
        if (rows.Count == 0) return;
        s.Say("Quantities now:");
        foreach (var row in rows) s.Say("  " + Takeoff.Line(row));
    }

    private static IEnumerable<Prompt> WallWand(Session s)
    {
        var picked = new List<int>();
        while (true)
        {
            var line = new Prompt(Ask.Object, picked.Count == 0 ? "Pick a line of a wall" : $"{picked.Count} lines picked. Pick another wall, pick one again to drop it, or Enter when done");
            yield return line;
            if (line.Entered) break;
            var (ids, thickness) = WallFinder.Joined(s.Drawing, line.Object!, line.Point);
            if (ids.Count == 0)
            {
                const string none = "No line runs beside that one 50 to 600 mm away, so it is not a wall drawn as two lines.";
                if (s.Scripting) throw new InvalidOperationException(none);
                s.Say(none);
                continue;
            }
            if (picked.Contains(line.Object!.Id)) picked.RemoveAll(ids.Contains);
            else
            {
                picked.AddRange(ids.Except(picked).ToList());
                s.Say($"{ids.Count} lines of walls {Standards.Show(s.Drawing, thickness)} thick.");
            }
            s.Show(picked);
        }
        if (picked.Count == 0) yield break;
        var how = new Prompt(Ask.Word, "Make them walls, or only change their layer <Walls>", "Walls", "Layer");
        yield return how;
        s.Show([]);
        s.Say(Convert(s, picked, how.Keyword != "Layer") + ".");
        Materials.Sync(s.Drawing);
        if (how.Keyword != "Layer") SayQuantities(s);
    }

    private static IEnumerable<Prompt> Calibrate(Session s)
    {
        var objects = Objects();
        yield return objects;
        var chosen = Chosen(s, objects);
        if (chosen.Count == 0) yield break;
        var first = new Prompt(Ask.Point, "First end of a length you know, or Enter if the size is right");
        yield return first;
        if (first.Entered) { s.Say("The size is kept."); yield break; }
        var second = new Prompt(Ask.Point, "Other end of it") { From = first.Point, Preview = p => [new LineEntity(first.Point, p)] };
        yield return second;
        if (second.Entered) yield break;
        var now = first.Point.DistanceTo(second.Point);
        if (now <= Geo.Eps) throw new InvalidOperationException("Pick two different points.");
        var real = new Prompt(Ask.Distance, $"Its real length <{s.Drawing.Format(now)}>");
        yield return real;
        if (real.Entered) { s.Say("The size is kept."); yield break; }
        if (real.Value <= 0) throw new InvalidOperationException("Give a length more than nothing.");
        var scale = Xf.Scale(first.Point, real.Value / now);
        foreach (var entity in chosen) s.Drawing.Replace(entity.Apply(scale));
        s.Say(FormattableString.Invariant($"Scaled by {real.Value / now:0.####}. FINDWALLS now looks for the walls, doors and windows."));
    }
}
