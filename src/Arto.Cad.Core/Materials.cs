namespace Arto.Cad;

/// <summary>
/// The hatches of what a plan or section cuts through, by material, at the material's own size: walls by their wall
/// type, columns, beams and slabs as concrete. The plan's hatches are made again whenever the walls or columns change.
/// </summary>
public static class Materials
{
    /// <summary>Marks a hatch made here, so that it is made again and a hatch drawn by hand is left alone.</summary>
    public const string Mark = "MAT";
    private const string Setting = "draft.hatch", Layer = "A-ANNO-PATT";

    /// <summary>The pattern and its spacing in millimetres on the building, not on the paper.</summary>
    public static (string Pattern, double Millimetres) Of(string material)
    {
        var m = material.ToUpperInvariant();
        if (m.Contains("RCC") || m.Contains("CONC") || m.Contains("PCC")) return ("CONCRETE", 75);
        if (m.Contains("BLOCK") || m.Contains("AAC")) return ("ANSI37", 100);
        if (m.Contains("STONE")) return ("ANSI37", 150);
        return ("ANSI31", 75);
    }

    public static (string Pattern, double Millimetres) Concrete => Of("RCC");

    public static (string Pattern, double Millimetres) Of(Drawing drawing, WallEntity wall) =>
        Of(WallTypes.All(drawing).FirstOrDefault(t => t.Code == wall.Type)?.Material ?? "");

    public static bool On(Drawing drawing) => !drawing.Info.TryGetValue(Setting, out var value) || value != "off";

    public static void Turn(Drawing drawing, bool on)
    {
        if (on) drawing.Info.Remove(Setting);
        else drawing.Info[Setting] = "off";
        drawing.Changed();
        Sync(drawing);
    }

    /// <summary>Makes the plan's hatches fit what is drawn.</summary>
    /// <returns>Whether anything changed.</returns>
    public static bool Sync(Drawing drawing)
    {
        var wanted = On(drawing) ? Wanted(drawing) : [];
        var there = drawing.Entities.OfType<HatchEntity>().Where(h => h.Key == Mark).ToList();
        static string Text(HatchEntity h) => FormattableString.Invariant(
            $"{h.Level}|{h.Pattern}|{h.Spacing:0.####}|{string.Join(';', h.Outline.Select(p => FormattableString.Invariant($"{p.X:0.###},{p.Y:0.###}")))}");
        if (there.Select(Text).Order(StringComparer.Ordinal).SequenceEqual(wanted.Select(Text).Order(StringComparer.Ordinal))) return false;
        drawing.Remove(there.Select(h => h.Id));
        if (wanted.Count == 0) return true;
        if (!drawing.Layers.Any(l => l.Name.Equals(Layer, StringComparison.OrdinalIgnoreCase)))
            drawing.SetLayer(LayerMap.Standard.First(l => l.Name == Layer));
        // Added as they are: not redrawn as sketches on the Concept tab, nor moved to the level being drawn on.
        var (tab, level) = (drawing.Tab, drawing.CurrentLevel);
        try
        {
            drawing.Tab = "All";
            foreach (var hatch in wanted)
            {
                drawing.CurrentLevel = hatch.Level;
                drawing.Add(hatch);
            }
        }
        finally { (drawing.Tab, drawing.CurrentLevel) = (tab, level); }
        return true;
    }

    private static List<HatchEntity> Wanted(Drawing drawing)
    {
        var mm = 0.001 / drawing.MetresPerUnit;
        var made = new List<HatchEntity>();
        var mine = drawing.Entities.OfType<HatchEntity>().Where(h => h.Key != Mark).ToList();
        void Add(Entity of, IReadOnlyList<Pt> outline, (string Pattern, double Millimetres) material)
        {
            // Where a hatch was drawn by hand, that one stands.
            var middle = new Pt(outline.Average(p => p.X), outline.Average(p => p.Y));
            if (mine.Any(h => h.Level == of.Level && Walls.Within([.. h.Outline], middle))) return;
            made.Add(new HatchEntity(outline, material.Pattern, material.Millimetres * mm, 0) { Layer = Layer, Level = of.Level, Key = Mark });
        }
        bool Sketch(Entity e) => e.Layer.StartsWith("SK-", StringComparison.OrdinalIgnoreCase);

        foreach (var wall in drawing.Entities.OfType<WallEntity>().Where(w => !Sketch(w)))
        {
            var material = Of(drawing, wall);
            foreach (var piece in Cores(drawing, wall)) Add(wall, piece, material);
        }
        foreach (var poly in drawing.Entities.OfType<PolyEntity>().Where(p => p.Closed && p.Vertices.Count >= 3 && !Sketch(p)))
        {
            var column = poly.Layer.EndsWith("-COLS", StringComparison.OrdinalIgnoreCase);
            var wall = poly.Layer.Equals("A-WALL", StringComparison.OrdinalIgnoreCase);
            if (!column && !wall) continue;
            var outline = Geo.Flatten(poly.Curves(drawing)).Distinct().ToList();
            if (outline.Count < 3) continue;
            // An outline brought in as a wall is hatched only when it is thin enough to be one, not the whole of a room.
            var around = outline.Select((p, i) => p.DistanceTo(outline[(i + 1) % outline.Count])).Sum();
            if (wall && 2 * Geo.Area(poly.Curves(drawing).ToList()) / Math.Max(around, Geo.Eps) > 500 * mm) continue;
            Add(poly, outline, column ? Concrete : Of(""));
        }
        return made;
    }

    // Each straight stretch of a wall's core, broken at its doors and windows and mitred at its corners.
    private static IEnumerable<Pt[]> Cores(Drawing drawing, WallEntity wall)
    {
        var path = wall.Path;
        var count = path.Count - (wall.Closed ? 0 : 1);
        var half = wall.Core / 2;
        var openings = wall.Openings(drawing).ToList();

        // Where the face lines of this stretch and the next meet, on one side.
        Pt Corner(int at, double side)
        {
            var p = path[at];
            Pt? before = wall.Closed || at > 0 ? (p - path[(at - 1 + path.Count) % path.Count]).Unit : null;
            Pt? after = wall.Closed || at < path.Count - 1 ? (path[(at + 1) % path.Count] - p).Unit : null;
            var a = (before ?? after!.Value).Left;
            var b = (after ?? before!.Value).Left;
            var spread = 1 + Pt.Dot(a, b);
            // A wall that doubles back has no corner to mitre.
            return spread < 0.2 ? p + a * side : p + (a + b) * (side / spread);
        }

        for (var i = 0; i < count; i++)
        {
            var next = (i + 1) % path.Count;
            var run = path[next] - path[i];
            var length = path[i].DistanceTo(path[next]);
            if (length <= Geo.Eps || half <= Geo.Eps) continue;
            var (along, side) = (run.Unit, run.Unit.Left * half);
            var holes = openings.Where(o => new Seg(path[i], path[next]).DistanceTo(o.Middle) <= wall.Thickness / 2 + Geo.Eps)
                .Select(o => (From: Pt.Dot(o.Middle - path[i], along) - o.Width / 2, To: Pt.Dot(o.Middle - path[i], along) + o.Width / 2))
                .Concat(Junctions.Covered(drawing.Surroundings.Columns.Where(c => c.Level == wall.Level).Select(c => c.Body),
                    new Seg(path[i], path[next]), half))
                .Concat(Junctions.Covered(WallJoins.Stronger(drawing, wall), new Seg(path[i], path[next]), half))
                .OrderBy(o => o.From).ToList();
            var from = 0.0;
            foreach (var (start, end) in holes.Append((From: length, To: length)))
            {
                var to = Math.Min(start, length);
                if (to - from > Geo.Eps)
                {
                    var head = from <= Geo.Eps;
                    var tail = to >= length - Geo.Eps;
                    yield return
                    [
                        head ? Corner(i, half) : path[i] + along * from + side,
                        tail ? Corner(next, half) : path[i] + along * to + side,
                        tail ? Corner(next, -half) : path[i] + along * to - side,
                        head ? Corner(i, -half) : path[i] + along * from - side
                    ];
                }
                from = Math.Max(from, end);
            }
        }
    }
}
