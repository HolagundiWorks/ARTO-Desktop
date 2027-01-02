namespace Arto.Cad;

public static partial class Commands
{
    private static IEnumerable<Prompt> NoteCommand(Session s)
    {
        var title = new Prompt(Ask.Text, "Note title, or ? to list", "?");
        yield return title;
        if (title.Keyword == "?")
        {
            var all = Notes.All(s.Drawing);
            s.Say(all.Count == 0 ? "No notes yet." : string.Join(Environment.NewLine, all.Select(n => $"{n.Title}: {n.Body.Replace("\n", " \\n ")}")));
            s.Request("HISTORY", "show");
            yield break;
        }
        if (title.Entered) yield break;
        var body = new Prompt(Ask.Text, @"Note text, with \n between rows") { Rest = true };
        yield return body;
        if (body.Entered)
        {
            s.Say(Notes.Delete(s.Drawing, title.Text) ? $"Note {title.Text} deleted." : "Nothing written; no note made.");
            yield break;
        }
        Notes.Keep(s.Drawing, new(title.Text, body.Text.Replace("\\n", "\n")));
        s.Say($"Note {title.Text.Trim()} kept with the drawing.");
    }

    private static IEnumerable<Prompt> Legend(Session s)
    {
        var trade = new Prompt(Ask.Word, "Legend of <Electrical>", "Electrical", "Plumbing", "Air");
        yield return trade;
        var name = trade.Entered ? "Electrical" : trade.Keyword;
        var body = Notes.Legend(s.Drawing, name switch { "Plumbing" => "P-", "Air" => "M-", _ => "E-" });
        if (body.Length == 0) throw new InvalidOperationException($"No {name.ToLowerInvariant()} symbols are placed yet.");
        Notes.Keep(s.Drawing, new($"{(name == "Air" ? "Air conditioning" : name)} legend", body));
        s.Say($"{name} legend kept in the notes.");
    }

    /// <summary>Takes notes or a legend drawn beside the plan into the notes, row by row from the top.</summary>
    private static IEnumerable<Prompt> ToNote(Session s)
    {
        var objects = Objects();
        yield return objects;
        var chosen = Chosen(s, objects);
        var texts = chosen.OfType<TextEntity>().Select(t => (t.At, t.Height, Text: t.Text))
            .Concat(chosen.OfType<MTextEntity>().Select(t => (t.At, t.Height, Text: t.Text))).ToList();
        if (texts.Count == 0) throw new InvalidOperationException("Pick the writing, and any symbols, of the note or legend.");
        var title = new Prompt(Ask.Text, "Note title");
        yield return title;
        if (title.Entered) yield break;
        var symbols = chosen.OfType<InsertEntity>().ToList();
        var rows = new List<string>();
        foreach (var text in texts.OrderByDescending(t => t.At.Y).ThenBy(t => t.At.X))
        {
            // The symbol beside the words goes before them.
            var symbol = symbols.Where(i => Math.Abs(i.At.Y - text.At.Y) <= text.Height * 2.5).MinBy(i => i.At.DistanceTo(text.At));
            if (symbol is not null) symbols.Remove(symbol);
            rows.Add((symbol is null ? "" : $"[{symbol.Block}] ") + text.Text.Replace("\\P", " ").Replace('\n', ' '));
        }
        if (Notes.Find(s.Drawing, title.Text) is not null) throw new InvalidOperationException($"There is a note called {title.Text} already.");
        Notes.Keep(s.Drawing, new(title.Text, string.Join('\n', rows)));
        s.Drawing.Remove(chosen.Select(e => e.Id));
        s.Say($"Moved into note {title.Text.Trim()}.");
    }

    private static IEnumerable<Prompt> MaterialHatch(Session s)
    {
        var state = new Prompt(Ask.Word, $"Material hatches <{(Materials.On(s.Drawing) ? "On" : "Off")}>", "On", "Off");
        yield return state;
        Materials.Turn(s.Drawing, state.Entered ? Materials.On(s.Drawing) : state.Keyword == "On");
        s.Say(Materials.On(s.Drawing) ? "Cut walls and columns are hatched by material." : "Material hatches are off.");
    }

    /// <summary>Takes part of an imported drawing from the concept onto a floor, on the standard layers.</summary>
    private static IEnumerable<Prompt> ToLevel(Session s)
    {
        var objects = Objects();
        yield return objects;
        var ids = Chosen(s, objects).Select(e => e.Id).ToList();
        if (ids.Count == 0) yield break;
        var from = new Prompt(Ask.Point, "Base point: a point of this part that is the same on every floor");
        yield return from;
        if (from.Entered) yield break;
        var floors = s.Drawing.Levels.Where(l => Levels.IsFloor(l.Name)).Select(l => l.Name).ToList();
        var name = new Prompt(Ask.Text, $"Level to place it on{(floors.Count > 0 ? " (" + string.Join(", ", floors) + ")" : "")}");
        yield return name;
        if (name.Entered) yield break;
        var floor = s.Drawing.Levels.FirstOrDefault(l => l.Name.Equals(name.Text.Trim(), StringComparison.OrdinalIgnoreCase))?.Name;
        if (floor is null)
        {
            var storey = 3.0 / s.Drawing.MetresPerUnit;
            var usual = floors.Count == 0 ? 0 : s.Drawing.Levels.Where(l => Levels.IsFloor(l.Name)).Max(l => l.Elevation) + storey;
            var height = new Prompt(Ask.Distance, $"Elevation of the new level <{s.Drawing.Format(usual)}>");
            yield return height;
            floor = name.Text.Trim();
            if (floor.Length is 0 or > 40 || floor.Contains('|') || !Levels.IsFloor(floor)) throw new ArgumentException("Give the floor a name such as Ground or First.");
            s.Drawing.Levels.Add(new(floor, height.Entered ? usual : height.Value));
        }
        var to = new Prompt(Ask.Point, "Place the base point at <0,0>") { From = from.Point };
        yield return to;
        var move = Xf.Move((to.Entered ? default : to.Point) - from.Point);

        var parts = ids.Select(s.Drawing.Find).OfType<Entity>().Where(e => e.Key != Materials.Mark).ToList();
        // What has already been put on a standard layer stays there.
        static string Source(Entity e) => e.Layer != "0" && !Disciplines.Sketch(e.Layer) && LayerMap.IsStandard(e.Layer) ? e.Layer
            : e.Source.Length > 0 ? e.Source : e.Layer;
        var targets = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in parts.GroupBy(Source, StringComparer.OrdinalIgnoreCase))
        {
            var layer = group.Key;
            var target = layer.StartsWith("SK-", StringComparison.OrdinalIgnoreCase) ? null
                : LayerMap.IsStandard(layer) ? layer : LayerMap.Suggest(layer);
            if (target is null)
            {
                var ask = new Prompt(Ask.Text, $"Standard layer for {layer} ({group.Count()} objects), or Enter to leave it in the concept");
                yield return ask;
                if (!ask.Entered)
                    target = LayerMap.Standard.FirstOrDefault(l => l.Name.Equals(ask.Text.Trim(), StringComparison.OrdinalIgnoreCase))?.Name
                        ?? throw new ArgumentException($"{ask.Text} is not a standard layer. LAYMAP ? lists them.");
            }
            targets[layer] = target;
        }

        string Take(string layer)
        {
            if (!s.Drawing.Layers.Any(l => l.Name.Equals(layer, StringComparison.OrdinalIgnoreCase)))
                s.Drawing.SetLayer(LayerMap.Standard.First(l => l.Name.Equals(layer, StringComparison.OrdinalIgnoreCase)));
            return layer;
        }
        var (placed, kept) = (0, 0);
        foreach (var part in parts)
        {
            var target = targets[Source(part)];
            if (target is null) { kept++; continue; }
            s.Drawing.Replace(part.Apply(move) with { Id = part.Id, Layer = Take(target), Level = floor, Source = part.Source.Length > 0 ? part.Source : part.Layer });
            placed++;
        }
        // What the placed blocks are made of goes to the standard layers its names point to.
        foreach (var block in parts.OfType<InsertEntity>().Select(i => i.Block).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            if (s.Drawing.Blocks.TryGetValue(block, out var made))
                s.Drawing.Blocks[block] = made with
                {
                    Entities = made.Entities.Select(e => !LayerMap.IsStandard(e.Layer) && LayerMap.Suggest(e.Layer) is { } standard
                        ? e with { Layer = Take(standard), Source = Source(e) } : e).ToArray()
                };
        var used = s.Drawing.Entities.Concat(s.Drawing.Blocks.Values.SelectMany(b => b.Entities)).Select(e => e.Layer).ToHashSet(StringComparer.OrdinalIgnoreCase);
        s.Drawing.Layers.RemoveAll(l => targets.ContainsKey(l.Name) && !used.Contains(l.Name) && !LayerMap.IsStandard(l.Name) && l.Name != s.Drawing.CurrentLayer);
        // Wall faces brought in as lines become walls, so that they are hatched and take doors and windows.
        var faces = s.Drawing.Entities.Where(e => ids.Contains(e.Id) && e.Level == floor && e.Layer == "A-WALL" && e is LineEntity or PolyEntity)
            .Select(e => e.Id).ToHashSet();
        var traced = WallTrace.Trace(s.Drawing, faces).Walls;
        (s.Drawing.CurrentLevel, s.Drawing.Tab) = (floor, "Working");
        if (s.Drawing.CurrentLayer.StartsWith("SK-", StringComparison.OrdinalIgnoreCase)) s.Drawing.CurrentLayer = Take("A-WALL");
        s.Drawing.Changed();
        Levels.Annotate(s.Drawing);
        Materials.Sync(s.Drawing);
        s.Say($"{placed} objects placed on {floor}{(kept > 0 ? $"; {kept} left in the concept" : "")}." +
            (traced > 0 ? $" {traced} walls traced from its wall lines." : ""));
    }

    private static IEnumerable<Prompt> TraceWalls(Session s)
    {
        var objects = Objects();
        yield return objects;
        var (walls, lines) = WallTrace.Trace(s.Drawing, Chosen(s, objects).Select(e => e.Id).ToHashSet());
        if (walls == 0) throw new InvalidOperationException("No two parallel lines a wall's thickness apart (60 to 450 mm) were picked.");
        Materials.Sync(s.Drawing);
        s.Say($"{walls} walls traced from {lines} lines.");
    }
}
