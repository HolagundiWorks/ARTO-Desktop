using System.Globalization;

namespace Arto.Cad;

public static partial class Commands
{
    /// <summary>Changes several doors and windows at once: their type, height or sill, or slides them along their walls.</summary>
    private static IEnumerable<Prompt> OpeningEdit(Session s)
    {
        var drawing = s.Drawing;
        var pick = new Prompt(Ask.Objects, "Select doors and windows");
        yield return pick;
        var openings = Chosen(s, pick).OfType<InsertEntity>().Where(i => i.Block.Split('_') is ["DOOR" or "WINDOW", _, _, ..]).ToList();
        if (openings.Count == 0) throw new InvalidOperationException("Select doors or windows, or ALL.");
        while (true)
        {
            var what = new Prompt(Ask.Word, $"Change {openings.Count} doors and windows <done>", "Type", "Height", "Sill", "Move");
            yield return what;
            if (what.Entered) yield break;
            var changed = 0;
            void Each(Func<InsertEntity, InsertEntity?> change)
            {
                foreach (var id in openings.Select(o => o.Id))
                    if (drawing.Find(id) is InsertEntity now && change(now) is { } next) { drawing.Replace(next); changed++; }
            }
            if (what.Keyword == "Type")
            {
                var code = new Prompt(Ask.Text, "Type, such as D2 or W1");
                yield return code;
                if (code.Entered) continue;
                var group = Standards.Find(drawing, Standards.Door, code.Text.Trim()) is not null ? Standards.Door
                    : Standards.Find(drawing, Standards.Window, code.Text.Trim()) is not null ? Standards.Window
                    : throw new InvalidOperationException($"There is no door or window type {code.Text.Trim()}. STANDARDS makes one.");
                var type = Placing.Use(drawing, group, code.Text);
                // A door type goes to the doors and a window type to the windows.
                Each(now => now.Block.StartsWith(group == Standards.Door ? "DOOR" : "WINDOW", StringComparison.Ordinal)
                    && double.TryParse(now.Block.Split('_')[2].Replace('P', '.'), CultureInfo.InvariantCulture, out var thick)
                    ? now with { Block = Placing.Block(drawing, group, type, thick), Code = type.Code } : null);
            }
            else if (what.Keyword == "Move")
            {
                var by = new Prompt(Ask.Distance, "How far along the wall, right or up (negative for left or down)");
                yield return by;
                if (by.Entered) continue;
                Each(now =>
                {
                    var way = Pt.Polar(now.Rotation, 1);
                    if (way.X < -1e-6 || Math.Abs(way.X) <= 1e-6 && way.Y < 0) way *= -1;
                    var to = now.At + way * by.Value;
                    var half = double.Parse(now.Block.Split('_')[1].Replace('P', '.'), CultureInfo.InvariantCulture) / 2;
                    // It stays in the wall it is in.
                    return drawing.Entities.OfType<WallEntity>().SelectMany(w => w.Stretches()).Any(stretch => stretch.DistanceTo(now.At) < Mm(s, 5)
                        && stretch.DistanceTo(to + way * half) < Mm(s, 5) && stretch.DistanceTo(to - way * half) < Mm(s, 5)) ? now with { At = to } : null;
                });
            }
            else
            {
                var size = new Prompt(Ask.Distance, what.Keyword == "Height" ? "Height of the opening" : "Sill height");
                yield return size;
                if (size.Entered || size.Value < 0) continue;
                var mm = Millimetres(s, size.Value);
                Each(now => what.Keyword == "Height" ? now with { Height = mm } : now.Block.StartsWith("WINDOW", StringComparison.Ordinal) ? now with { Sill = mm } : null);
            }
            s.Say($"{changed} changed{(changed < openings.Count ? $", {openings.Count - changed} left as they were" : "")}.");
        }
    }

    /// <summary>Makes a wall along each line picked, the line being the middle of the wall.</summary>
    private static IEnumerable<Prompt> LineWalls(Session s)
    {
        var drawing = s.Drawing;
        var objects = new Prompt(Ask.Objects, "Select the centre lines of walls");
        yield return objects;
        var lines = Chosen(s, objects).Where(e => e is LineEntity or PolyEntity && !e.Layer.Contains("GRID", StringComparison.OrdinalIgnoreCase)).ToList();
        if (lines.Count == 0) throw new InvalidOperationException("Select lines or polylines.");
        var types = WallTypes.All(drawing);
        WallType Of(string code) => types.FirstOrDefault(t => t.Code.Equals(code, StringComparison.OrdinalIgnoreCase)) ?? types[0];
        var ask = new Prompt(Ask.Text, $"Wall type or thickness ({string.Join(", ", types.Take(5).Select(t => $"{t.Code} {t.Material} {Standards.Show(drawing, t.Core + 2 * t.Finish)}"))}) <{Of(s.WallType).Code}>");
        yield return ask;
        var type = ask.Entered ? Of(s.WallType) : types.FirstOrDefault(t => t.Code.Equals(ask.Text.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? (Standards.Read(drawing, ask.Text) is { } size ? WallStandards.Matching(drawing, size, Of(s.WallType).Material) : null)
            ?? throw new InvalidOperationException($"{ask.Text.Trim()} is not a wall type or a thickness that walling is made in. WALLTYPE makes one.");
        s.WallType = type.Code;
        var layer = EnsureLayer(s, "A-WALL", 7);
        var made = 0;
        foreach (var line in lines)
        {
            var curves = line.Curves(drawing).ToList();
            var path = curves.All(c => c is Seg) ? line is PolyEntity poly ? poly.Vertices.Select(v => v.P).ToList() : [((LineEntity)line).A, ((LineEntity)line).B] : null;
            if (path is null) continue;
            drawing.Add(new WallEntity(path.ToArray(), line is PolyEntity { Closed: true }, Mm(s, type.Core), Mm(s, type.Finish), type.Code)
                { Layer = layer, Level = line.Level, Plaster = s.WallPlaster });
            drawing.Remove([line.Id]);
            made++;
        }
        s.Say($"{made} walls of {type.Code} {type.Material} made{(made < lines.Count ? $"; {lines.Count - made} with curves left" : "")}.");
    }

    // The writing among what is picked, with the box around each.
    private static List<(Entity Entity, Pt Min, Pt Max)> Writing(Session s, Prompt objects) => Chosen(s, objects).Where(e => e is TextEntity or MTextEntity).Select(e =>
    {
        var points = Geo.Flatten(e.Curves(s.Drawing));
        return (e, new Pt(points.Min(p => p.X), points.Min(p => p.Y)), new Pt(points.Max(p => p.X), points.Max(p => p.Y)));
    }).ToList();

    private static IEnumerable<Prompt> TextAlign(Session s)
    {
        var objects = Objects();
        yield return objects;
        var texts = Writing(s, objects);
        if (texts.Count == 0) throw new InvalidOperationException("Select some text.");
        var side = new Prompt(Ask.Word, "Line up <Left>", "Left", "Centre", "Right", "Top", "Middle", "Bottom");
        yield return side;
        var by = side.Entered ? "Left" : side.Keyword;
        var to = new Prompt(Ask.Point, "Specify a point to line up with <the first>");
        yield return to;
        double At((Entity, Pt Min, Pt Max) t) => by switch
        {
            "Left" => t.Min.X, "Right" => t.Max.X, "Centre" => (t.Min.X + t.Max.X) / 2, "Top" => t.Max.Y, "Bottom" => t.Min.Y, _ => (t.Min.Y + t.Max.Y) / 2
        };
        var across = by is "Left" or "Right" or "Centre";
        var line = to.Entered ? At(texts[0]) : across ? to.Point.X : to.Point.Y;
        foreach (var text in texts)
            s.Drawing.Replace(text.Entity.Apply(Xf.Move(across ? new(line - At(text), 0) : new(0, line - At(text)))));
        s.Say($"{texts.Count} lined up.");
    }

    /// <summary>Pushes writing that lies over other writing apart, the least that clears it.</summary>
    private static IEnumerable<Prompt> TextSpread(Session s)
    {
        var objects = Objects();
        yield return objects;
        var texts = Writing(s, objects);
        if (texts.Count < 2) throw new InvalidOperationException("Select two pieces of text or more.");
        var way = new Prompt(Ask.Word, "Push apart <Vertical>", "Vertical", "Horizontal");
        yield return way;
        var down = way.Keyword != "Horizontal";
        var moved = 0;
        var settled = new List<(Pt Min, Pt Max)>();
        foreach (var (entity, min, max) in down ? texts.OrderByDescending(t => t.Max.Y).ToList() : texts.OrderBy(t => t.Min.X).ToList())
        {
            var gap = (entity is TextEntity text ? text.Height : ((MTextEntity)entity).Height) * 0.4;
            var by = 0.0;
            // Past everything already settled that it would touch, however often that takes.
            for (var again = true; again;)
            {
                again = false;
                foreach (var (low, high) in settled)
                {
                    var (a, b) = down ? (min + new Pt(0, by), max + new Pt(0, by)) : (min + new Pt(by, 0), max + new Pt(by, 0));
                    if (a.X >= high.X || b.X <= low.X || a.Y >= high.Y + (down ? 0 : -Geo.Eps) || b.Y <= low.Y) continue;
                    by = down ? low.Y - gap - max.Y : high.X + gap - min.X;
                    again = true;
                }
            }
            var move = down ? new Pt(0, by) : new Pt(by, 0);
            settled.Add((min + move, max + move));
            if (by == 0) continue;
            s.Drawing.Replace(entity.Apply(Xf.Move(move)));
            moved++;
        }
        s.Say($"{moved} moved apart.");
    }

    /// <summary>Makes writing smaller until it fits the room or closed outline it stands in, and centres it there.</summary>
    private static IEnumerable<Prompt> TextFit(Session s)
    {
        var objects = Objects();
        yield return objects;
        var drawing = s.Drawing;
        var texts = Writing(s, objects);
        if (texts.Count == 0) throw new InvalidOperationException("Select some text.");
        var outlines = drawing.Entities.Where(drawing.Visible).Select(e => e switch
        {
            RoomEntity room => room.Outline, PolyEntity { Closed: true } => Geo.Flatten(e.Curves(drawing)), _ => null
        }).OfType<IReadOnlyList<Pt>>().ToList();
        var fitted = 0;
        foreach (var (entity, min, max) in texts)
        {
            var middle = (min + max) * 0.5;
            if (outlines.Where(o => Geo.Inside(o, middle)).OrderBy(o => Geo.Area(o.Select((p, i) => (Curve)new Seg(p, o[(i + 1) % o.Count])).ToList())).FirstOrDefault() is not { } outline) continue;
            if (Across(outline, middle, new(1, 0)) is not var (left, right) || Across(outline, middle, new(0, 1)) is not var (low, high)) continue;
            var centre = new Pt((left.X + right.X) / 2, (low.Y + high.Y) / 2);
            var factor = Math.Min(1, Math.Min((right.X - left.X) * 0.9 / Math.Max(max.X - min.X, Geo.Eps), (high.Y - low.Y) * 0.9 / Math.Max(max.Y - min.Y, Geo.Eps)));
            drawing.Replace(entity.Apply(Xf.Scale(middle, factor)).Apply(Xf.Move(centre - middle)));
            fitted++;
        }
        s.Say($"{fitted} of {texts.Count} fitted to what they stand in.");
    }

    /// <summary>Numbers closed shapes, writes the area in each and lists them in a table with their total.</summary>
    private static IEnumerable<Prompt> AreaTable(Session s)
    {
        var drawing = s.Drawing;
        var objects = new Prompt(Ask.Objects, "Select closed shapes");
        yield return objects;
        var shapes = Chosen(s, objects).Where(e => e is ElementEntity { Area: > 0 } or RoomEntity or CircleEntity or EllipseEntity { Full: true } || e is PolyEntity { Closed: true }).ToList();
        if (shapes.Count == 0) throw new InvalidOperationException("Select closed polylines, circles or outlines.");
        var letter = new Prompt(Ask.Text, "Letters before the number <A>");
        yield return letter;
        var prefix = letter.Entered ? "A" : letter.Text.Trim();
        var feet = drawing.Imperial;
        var unit = feet ? "sq ft" : "m²";
        var k = drawing.MetresPerUnit * drawing.MetresPerUnit * (feet ? 10.7639104 : 1);
        var layer = EnsureLayer(s, "A-ANNO-IDEN", 7);
        var h = drawing.TextHeight;
        (Pt Middle, double) Place(Entity e)
        {
            var points = e is RoomEntity room ? room.Outline : Geo.Flatten(e.Curves(drawing));
            return (new((points.Min(p => p.X) + points.Max(p => p.X)) / 2, (points.Min(p => p.Y) + points.Max(p => p.Y)) / 2), (points.Max(p => p.Y) - points.Min(p => p.Y)) / 2);
        }
        var rows = new List<IReadOnlyList<string>>();
        var total = 0.0;
        foreach (var shape in Numbering.Ordered(shapes, Place, false))
        {
            var area = Takeoff.Measure(drawing, shape, "Area").Value * k;
            total += area;
            var name = $"{prefix}{rows.Count + 1}";
            var words = area.ToString("0.00", CultureInfo.InvariantCulture);
            var middle = Place(shape).Middle;
            drawing.Add(new TextEntity(middle + new Pt(0, h * 0.3), h, 0, name, 1) { Layer = layer, Level = shape.Level });
            drawing.Add(new TextEntity(middle - new Pt(0, h * 1.2), h * 0.8, 0, $"{words} {unit}", 1) { Layer = layer, Level = shape.Level });
            rows.Add([name, words]);
        }
        rows.Add(["Total", total.ToString("0.00", CultureInfo.InvariantCulture)]);
        s.Say($"{rows.Count - 1} areas, {rows[^1][1]} {unit} in all.");
        var table = new Schedule("Areas", ["Mark", $"Area {unit}"], rows);
        var on = EnsureLayer(s, "A-ANNO-SCHD", 7);
        var at = new Prompt(Ask.Point, "Specify the top left corner of the table <none>") { Preview = p => Schedules.Table(drawing, table, p, on) };
        yield return at;
        if (!at.Entered) foreach (var entity in Schedules.Table(drawing, table, at.Point, on).ToList()) drawing.Add(entity);
    }

    /// <summary>A plain grid of lines: rows and columns filling a rectangle.</summary>
    private static IEnumerable<Prompt> LineGrid(Session s)
    {
        var rows = new Prompt(Ask.Number, "Number of rows");
        yield return rows;
        if (rows.Entered) yield break;
        var columns = new Prompt(Ask.Number, "Number of columns");
        yield return columns;
        if (columns.Entered) yield break;
        var (m, n) = (rows.Value, columns.Value);
        if (m is < 1 or > 500 || n is < 1 or > 500 || m % 1 != 0 || n % 1 != 0) throw new InvalidOperationException("Use whole numbers from 1 to 500.");
        var from = new Prompt(Ask.Point, "Specify first corner");
        yield return from;
        if (from.Entered) yield break;
        IEnumerable<Entity> Lines(Pt to)
        {
            var size = to - from.Point;
            for (var i = 0; i <= m; i++) yield return new LineEntity(from.Point + new Pt(0, size.Y * i / m), from.Point + new Pt(size.X, size.Y * i / m));
            for (var i = 0; i <= n; i++) yield return new LineEntity(from.Point + new Pt(size.X * i / n, 0), from.Point + new Pt(size.X * i / n, size.Y));
        }
        var other = new Prompt(Ask.Point, "Specify opposite corner") { From = from.Point, Offsets = true, Preview = Lines };
        yield return other;
        if (other.Entered) yield break;
        if (Math.Abs(other.Point.X - from.Point.X) <= Geo.Eps || Math.Abs(other.Point.Y - from.Point.Y) <= Geo.Eps) throw new InvalidOperationException("The grid needs a width and a height.");
        foreach (var line in Lines(other.Point).ToList()) Add(s, line);
    }
}
