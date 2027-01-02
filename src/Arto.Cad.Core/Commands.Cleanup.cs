using System.Globalization;

namespace Arto.Cad;

public static partial class Commands
{
    // OVERKILL: what is drawn twice is kept once, and overlapping lines in one straight run become one line.
    private static IEnumerable<Prompt> Overkill(Session s)
    {
        var objects = Objects();
        yield return objects;
        var chosen = objects.Ids.Select(s.Drawing.Find).OfType<Entity>().ToList();
        var tolerance = 0.000001 / s.Drawing.MetresPerUnit * 10;
        string N(double value) => Math.Round(value / tolerance).ToString(CultureInfo.InvariantCulture);
        string P(Pt p) => N(p.X) + "," + N(p.Y);
        // Objects carrying a mark, a measurement or a group say more than their shape, and are left alone.
        bool Plain(Entity e) => e.Tags.Count == 0 && e.Key.Length == 0 && e.Group.Length == 0 && e.Source.Length == 0;

        var remove = new List<int>();
        var seen = new HashSet<string>();
        foreach (var entity in chosen.Where(Plain))
        {
            var shape = entity switch
            {
                CircleEntity c => $"C{P(c.Center)} {N(c.Radius)}",
                ArcEntity a => $"A{P(a.Center)} {N(a.Radius)} {N(a.From * a.Radius)} {N(a.Sweep * a.Radius)}",
                TextEntity t => $"T{P(t.At)} {N(t.Height)} {N(t.Rotation * 1000)} {t.Align} {t.Text}",
                InsertEntity i => $"I{P(i.At)} {i.Block} {N(i.ScaleX * 1000)} {N(i.ScaleY * 1000)} {N(i.Rotation * 1000)} {i.Code} {i.Number}",
                PolyEntity p => $"P{p.Closed} " + string.Join(' ', p.Vertices.Select(v => P(v.P) + ":" + N(v.Bulge * 1000))),
                _ => null
            };
            if (shape is not null && !seen.Add($"{entity.Layer}|{entity.Level}|{shape}")) remove.Add(entity.Id);
        }

        var lines = chosen.OfType<LineEntity>().Where(Plain).Cast<LineEntity>().ToList();
        remove.AddRange(lines.Where(l => l.A.DistanceTo(l.B) <= tolerance).Select(l => l.Id));
        var merged = new List<LineEntity>();
        // One run: the same layer and level, the same direction and the same distance from the origin.
        var runs = lines.Where(l => l.A.DistanceTo(l.B) > tolerance).Select(l =>
        {
            var way = (l.B - l.A).Unit;
            if (way.X < -1e-9 || Math.Abs(way.X) <= 1e-9 && way.Y < 0) way *= -1;
            return (Line: l, Way: way);
        }).GroupBy(r => (r.Line.Layer, r.Line.Level, Math.Round(r.Way.Angle * 1e6), N(Pt.Dot(r.Line.A, r.Way.Left))));
        foreach (var run in runs)
        {
            var way = run.First().Way;
            var pieces = run.Select(r =>
            {
                double a = Pt.Dot(r.Line.A, way), b = Pt.Dot(r.Line.B, way);
                return a <= b ? (From: a, To: b, Start: r.Line.A, End: r.Line.B, r.Line) : (From: b, To: a, Start: r.Line.B, End: r.Line.A, r.Line);
            }).OrderBy(p => p.From).ThenByDescending(p => p.To).ToList();
            var i = 0;
            while (i < pieces.Count)
            {
                var (to, end, j) = (pieces[i].To, pieces[i].End, i + 1);
                // Lines that only meet end to end stay apart.
                for (; j < pieces.Count && pieces[j].From < to - tolerance; j++)
                    if (pieces[j].To > to) (to, end) = (pieces[j].To, pieces[j].End);
                if (j - i > 1)
                {
                    remove.AddRange(pieces.Skip(i).Take(j - i).Select(p => p.Line.Id));
                    merged.Add(pieces[i].Line with { Id = 0, A = pieces[i].Start, B = end });
                }
                i = j;
            }
        }

        var gone = remove.Distinct().ToList();
        s.Drawing.Remove(gone);
        foreach (var line in merged) s.Drawing.Add(line);
        s.Say($"OVERKILL: {gone.Count - merged.Count} duplicate object(s) removed.");
    }

    private static IEnumerable<Prompt> Wipeout(Session s)
    {
        var corners = new List<Pt>();
        while (true)
        {
            var corner = new Prompt(Ask.Point, corners.Count == 0 ? "Specify first corner of the wipeout" : "Specify next corner <close>")
            {
                From = corners.Count > 0 ? corners[^1] : null,
                Preview = p => corners.Count > 0 ? [new PolyEntity([.. corners.Select(q => new Vertex(q)), new(p)], true)] : []
            };
            yield return corner;
            if (corner.Entered) break;
            corners.Add(corner.Point);
        }
        if (corners.Count < 3) throw new InvalidOperationException("A wipeout needs three corners or more.");
        Add(s, new WipeoutEntity(corners.ToArray()));
    }

    // The clear width and depth of a room, dimensioned inside it.
    private static IEnumerable<Prompt> RoomDimension(Session s)
    {
        while (true)
        {
            var pick = new Prompt(Ask.Point, "Pick inside a room", "All");
            yield return pick;
            if (pick.Entered) yield break;
            var rooms = s.Drawing.Entities.OfType<RoomEntity>().Where(s.Drawing.Visible).Cast<RoomEntity>().ToList();
            if (pick.Keyword == "All")
            {
                if (rooms.Count == 0) throw new InvalidOperationException("No rooms on this level. Name them with ROOM first.");
                var done = 0;
                foreach (var room in rooms)
                {
                    // A quarter in from the lower left, clear of the room's name.
                    var at = new Pt(room.Outline.Min(p => p.X) * 0.75 + room.Outline.Max(p => p.X) * 0.25,
                        room.Outline.Min(p => p.Y) * 0.75 + room.Outline.Max(p => p.Y) * 0.25);
                    if (DimensionRoom(s, room.Outline, at)) done++;
                }
                s.Say($"{done} room(s) dimensioned.");
                yield break;
            }
            var outline = rooms.FirstOrDefault(r => Across(r.Outline, pick.Point, new(1, 0)) is not null)?.Outline
                ?? Boundary.Room(s.Drawing, pick.Point);
            if (outline is null || !DimensionRoom(s, outline, pick.Point))
            {
                if (s.Scripting) throw new InvalidOperationException("No closed room there.");
                s.Say("No closed room there.");
            }
        }
    }

    private static bool DimensionRoom(Session s, IReadOnlyList<Pt> outline, Pt at)
    {
        if (Across(outline, at, new(1, 0)) is not { } wide || Across(outline, at, new(0, 1)) is not { } deep) return false;
        var layer = s.Drawing.Layers.Any(l => l.Name == "A-ANNO-DIMS") ? "A-ANNO-DIMS" : s.Drawing.CurrentLayer;
        foreach (var ((a, b), mode) in new[] { (wide, "H"), (deep, "V") })
            s.Drawing.Add(new DimEntity(a, b, at, mode, s.Drawing.TextHeight) { Layer = layer, Level = s.Drawing.CurrentLevel });
        return true;
    }

    // Where the straight line through a point inside the outline meets it on each side; null when the point is outside.
    private static (Pt From, Pt To)? Across(IReadOnlyList<Pt> outline, Pt at, Pt way)
    {
        var meets = new List<double>();
        for (var i = 0; i < outline.Count; i++)
        {
            Pt a = outline[i], b = outline[(i + 1) % outline.Count];
            double sideA = Pt.Dot(a - at, way.Left), sideB = Pt.Dot(b - at, way.Left);
            if (sideA > 0 == sideB > 0) continue;
            meets.Add(Pt.Dot(a + (b - a) * (sideA / (sideA - sideB)) - at, way));
        }
        if (meets.Count(m => m > 0) % 2 == 0) return null;
        return (at + way * meets.Where(m => m <= 0).Max(), at + way * meets.Where(m => m > 0).Min());
    }
}
