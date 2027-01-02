namespace Arto.Cad;

public static partial class Commands
{
    private static IEnumerable<Prompt> XLine(Session s)
    {
        var reach = 1000 / s.Drawing.MetresPerUnit;
        var first = new Prompt(Ask.Point, "Specify a point", "Hor", "Ver", "Ang");
        yield return first;
        if (first.Entered) yield break;

        double? angle = first.Keyword switch { "Hor" => 0, "Ver" => Math.PI / 2, _ => null };
        if (first.Keyword == "Ang")
        {
            var given = new Prompt(Ask.Number, "Angle of the line in degrees <0>");
            yield return given;
            angle = given.Value * Math.PI / 180;
        }
        if (angle is { } fixedAt)
        {
            while (true)
            {
                var through = new Prompt(Ask.Point, "Specify through point") { Preview = p => [new XLineEntity(p, fixedAt, reach)] };
                yield return through;
                if (through.Entered) yield break;
                Add(s, new XLineEntity(through.Point, fixedAt, reach));
            }
        }
        var root = first.Point;
        while (true)
        {
            var through = new Prompt(Ask.Point, "Specify through point")
            {
                From = root,
                Preview = p => p.DistanceTo(root) > 1e-9 ? [new XLineEntity(root, (p - root).Angle, reach)] : []
            };
            yield return through;
            if (through.Entered) yield break;
            if (through.Point.DistanceTo(root) > 1e-9) Add(s, new XLineEntity(root, (through.Point - root).Angle, reach));
        }
    }

    /// <summary>Writing heights on the printed sheet, in millimetres.</summary>
    private static readonly (string Name, double Paper)[] TextSizings = [("Compact", 1.8), ("Cozy", 2.5), ("Regular", 3.5)];

    // Symbols drawn between picked points: their writing is resized, and their shape stays where it was put.
    private static readonly string[] Spanning = ["Section", "Slope", "Steps", "Fall", "Break", "Detail", "Enlarge"];

    /// <summary>
    /// Sizes all writing and dimensions so that they read when the area picked is printed on an A3 sheet at a usual
    /// scale.
    /// </summary>
    private static IEnumerable<Prompt> Sizing(Session s)
    {
        var one = new Prompt(Ask.Point, "Pick one end of the drawing <all of it>");
        yield return one;
        Pt low, high;
        if (one.Entered)
        {
            var points = s.Drawing.Entities.Where(e => s.Drawing.Visible(e) && e is not XLineEntity)
                .SelectMany(e => Geo.Flatten(e.Curves(s.Drawing))).ToList();
            if (points.Count == 0) { s.Say("There is nothing to size for yet. Pick two ends instead."); yield break; }
            (low, high) = (new(points.Min(p => p.X), points.Min(p => p.Y)), new(points.Max(p => p.X), points.Max(p => p.Y)));
        }
        else
        {
            var two = new Prompt(Ask.Point, "Pick the other end") { From = one.Point, Preview = p => [Box(one.Point, p)] };
            yield return two;
            if (two.Entered) yield break;
            (low, high) = (one.Point, two.Point);
        }
        var pick = new Prompt(Ask.Word, "Text size <Cozy>", [.. TextSizings.Select(t => t.Name)]);
        yield return pick;
        var sizing = TextSizings.First(t => t.Name == (pick.Entered ? "Cozy" : pick.Keyword));

        var millimetres = 1000 * s.Drawing.MetresPerUnit;
        var (width, height) = (Math.Abs(high.X - low.X) * millimetres, Math.Abs(high.Y - low.Y) * millimetres);
        // The room inside the margins of an A3 sheet.
        var needed = Math.Max(width / 390, height / 277);
        if (needed <= 0) { s.Say("The two ends are the same point."); yield break; }
        int[] scales = [1, 2, 5, 10, 20, 25, 50, 75, 100, 150, 200, 250, 500, 1000, 2000, 5000];
        var scale = scales.FirstOrDefault(n => n >= needed, scales[^1]);
        var size = sizing.Paper * scale / millimetres;
        var factor = size / s.Drawing.TextHeight;

        var changed = 0;
        Entity? Resized(Entity entity) => entity switch
        {
            TextEntity t => t with { Height = size },
            MTextEntity m => m with { Height = size },
            DimEntity d => d with { Height = size },
            RadialDimEntity r => r with { Height = size },
            AngleDimEntity a => a with { Height = size },
            LeaderEntity l => l with { Height = size },
            RoomEntity o => o with { Height = size },
            FinishEntity f => f with { Height = size },
            _ => null
        };
        foreach (var entity in s.Drawing.Entities.ToArray())
        {
            // The title block is sized with its sheet, and a grid letter with its bubble.
            if (entity.Layer is "A-ANNO-TTLB" or "A-GRID-IDEN") continue;
            if (entity is InsertEntity insert && insert.Block.StartsWith("ANNO-", StringComparison.Ordinal))
            {
                if (Spanning.Contains(insert.Block.Split('-')[1]))
                {
                    var block = s.Drawing.Blocks[insert.Block];
                    s.Drawing.Blocks[insert.Block] = block with
                    {
                        Entities = block.Entities.Select(e => e is TextEntity t ? t with { Height = t.Height * factor } : e).ToArray()
                    };
                    s.Drawing.Replace(insert with { });
                }
                else s.Drawing.Replace(insert with { ScaleX = insert.ScaleX * factor, ScaleY = insert.ScaleY * factor });
                changed++;
            }
            else if (Resized(entity) is { } resized)
            {
                s.Drawing.Replace(resized);
                changed++;
            }
        }
        s.Drawing.TextHeight = size;
        s.Drawing.Changed();
        s.Say($"Text is {s.Drawing.Format(size)} high ({sizing.Paper} mm at 1:{scale} on A3). {changed} object(s) resized.");
    }
}
