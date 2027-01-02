namespace Arto.Cad;

/// <summary>
/// Walls are two face lines on A-WALL, so that every change command works on them. A door or window cuts both faces,
/// closes the cut with jambs and puts a block in it.
/// </summary>
public static class Walls
{
    /// <summary>The corners of a line run beside <paramref name="path"/>, to its left when <paramref name="left"/> is positive.</summary>
    public static List<Pt> Beside(IReadOnlyList<Pt> path, bool closed, double left)
    {
        var n = path.Count;
        var points = new List<Pt>(n);
        for (var i = 0; i < n; i++)
        {
            Pt? before = i > 0 || closed ? (path[i] - path[(i + n - 1) % n]).Unit : null;
            Pt? after = i < n - 1 || closed ? (path[(i + 1) % n] - path[i]).Unit : null;
            var (a, b) = ((before ?? after!.Value).Left, (after ?? before!.Value).Left);
            // A mitre: along the bisector, far enough to stay the same distance from both stretches.
            var spread = 1 + Pt.Dot(a, b);
            points.Add(spread < 1e-6 ? path[i] + a * left : path[i] + (a + b) * (left / spread));
        }
        return points;
    }

    /// <summary>The face lines of a wall along <paramref name="path"/>, with end caps when it is open.</summary>
    public static IEnumerable<LineEntity> Lines(IReadOnlyList<Pt> path, bool closed, double left, double right)
    {
        var one = Beside(path, closed, left);
        var two = Beside(path, closed, -right);
        for (var i = 0; i < path.Count - (closed ? 0 : 1); i++)
        {
            var j = (i + 1) % path.Count;
            yield return new LineEntity(one[i], one[j]);
            yield return new LineEntity(two[i], two[j]);
        }
        if (closed) yield break;
        yield return new LineEntity(one[0], two[0]);
        yield return new LineEntity(one[^1], two[^1]);
    }

    /// <summary>Where an opening would go: its middle on the wall's centre line, the wall's direction and thickness.</summary>
    public sealed record Place(Pt Middle, Pt Along, double Thickness, Entity First, Seg FirstFace, Entity Second, Seg SecondFace)
    {
        public double Angle => Along.Angle;
    }

    private static IEnumerable<(Entity Entity, Seg Face)> Faces(Drawing drawing) => drawing.Entities
        .Where(e => e is LineEntity or PolyEntity && drawing.Editable(e))
        .SelectMany(e => e.Curves(drawing).OfType<Seg>().Select(s => (e, s)));

    /// <summary>The wall at a picked point, or null. Its faces are two parallel lines on one layer, 50 to 600 mm apart.</summary>
    public static Place? Find(Drawing drawing, Pt pick)
    {
        var mm = 0.001 / drawing.MetresPerUnit;
        // A wall object knows its own centre and thickness.
        var held = drawing.Entities.OfType<WallEntity>().Where(drawing.Editable)
            .SelectMany(w => w.Stretches().Select(s => (Wall: w, Stretch: s, Away: s.DistanceTo(pick))))
            .Where(x => x.Away <= x.Wall.Thickness / 2 + 100 * mm).OrderBy(x => x.Away).FirstOrDefault();
        if (held.Wall is not null)
        {
            var way = (held.Stretch.B - held.Stretch.A).Unit;
            var middle = held.Stretch.A + way * Math.Clamp(Pt.Dot(pick - held.Stretch.A, way), 0, held.Stretch.Length);
            return new(middle, way, held.Wall.Thickness, held.Wall, held.Stretch, held.Wall, held.Stretch);
        }
        var faces = Faces(drawing).ToList();
        // Faces on a wall layer are tried first; a pick between two faces is nearer than a wall's thickness to one.
        foreach (var (entity, face) in faces.Where(f => f.Face.DistanceTo(pick) <= 600 * mm)
                     .OrderBy(f => f.Entity.Layer.Contains("WALL", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                     .ThenBy(f => f.Face.DistanceTo(pick)))
        {
            var along = (face.B - face.A).Unit;
            var station = Pt.Dot(pick - face.A, along);
            var on = face.A + along * station;
            var other = faces
                .Where(f => f.Entity.Layer.Equals(entity.Layer, StringComparison.OrdinalIgnoreCase)
                    && Math.Abs(Pt.Cross(along, (f.Face.B - f.Face.A).Unit)) < 1e-6
                    && f.Face.Param(on) is >= 0 and <= 1)
                .Select(f => (f.Entity, f.Face, Gap: Pt.Dot(f.Face.A - face.A, along.Left)))
                .Where(f => Math.Abs(f.Gap) >= 50 * mm && Math.Abs(f.Gap) <= 600 * mm)
                // The face on the picked side of a line, when there is a wall on each side of it.
                .OrderBy(f => f.Gap * Pt.Dot(pick - face.A, along.Left) >= 0 ? 0 : 1).ThenBy(f => Math.Abs(f.Gap))
                .FirstOrDefault();
            if (other.Entity is null) continue;
            return new(on + along.Left * (other.Gap / 2), along, Math.Abs(other.Gap), entity, face, other.Entity, other.Face);
        }
        return null;
    }

    /// <summary>Cuts an opening of <paramref name="width"/> in both faces and closes it with jambs.</summary>
    public static void Cut(Drawing drawing, Place place, double width)
    {
        var (from, to) = (place.Middle - place.Along * (width / 2), place.Middle + place.Along * (width / 2));
        (double, double) Span(Seg face)
        {
            var (a, b) = (face.Param(from), face.Param(to));
            var (low, high) = (Math.Min(a, b), Math.Max(a, b));
            if (low < -1e-9 || high > 1 + 1e-9) throw new InvalidOperationException("The wall is not long enough there.");
            return (low, high);
        }
        var first = Span(place.FirstFace);
        var second = Span(place.SecondFace);
        var layer = place.First.Layer;

        // Both faces may belong to one polyline, a room drawn as a rectangle and offset, so each object is opened once.
        foreach (var id in new[] { place.First.Id, place.Second.Id }.Distinct().ToArray())
            Rebuild(drawing, drawing.Find(id)!, curve =>
            {
                foreach (var (face, span) in new[] { (place.FirstFace, first), (place.SecondFace, second) })
                    if (curve is Seg seg && seg == face) return [seg.Part(0, span.Item1), seg.Part(span.Item2, 1)];
                return [curve];
            });
        foreach (var t in new[] { from, to })
        {
            var side = place.Along.Left * (place.Thickness / 2);
            drawing.Add(new LineEntity(t - side, t + side) { Layer = layer });
        }
    }

    /// <summary>Puts the pieces that <paramref name="keep"/> leaves of each curve in the place of an object.</summary>
    private static void Rebuild(Drawing drawing, Entity entity, Func<Curve, IEnumerable<Curve>> keep)
    {
        var curves = entity.Curves(drawing).ToList();
        drawing.Remove([entity.Id]);
        foreach (var piece in curves.SelectMany(keep).Where(p => p.Length > Geo.Eps))
        {
            Entity part = piece is Seg s ? new LineEntity(s.A, s.B)
                : new ArcEntity(((ArcCurve)piece).Center, ((ArcCurve)piece).Radius,
                    ((ArcCurve)piece).Sweep > 0 ? ((ArcCurve)piece).From : ((ArcCurve)piece).From + ((ArcCurve)piece).Sweep,
                    Math.Abs(((ArcCurve)piece).Sweep));
            drawing.Add(part with { Layer = entity.Layer, Source = entity.Source, Tags = entity.Tags });
        }
    }

    /// <summary>
    /// Draws a new wall and cleans where it meets the walls already there: an end inside a wall runs to that wall's
    /// centre, and whatever face lines lie within the other wall's body are taken out.
    /// </summary>
    public static void Build(Drawing drawing, IReadOnlyList<Pt> path, bool closed, double left, double right, string layer)
    {
        if (path.Count < 2) return;
        var centre = closed ? Beside(path, true, (left - right) / 2) : Beside(path, false, (left - right) / 2);
        var half = (left + right) / 2;
        if (!closed)
            foreach (var (end, next) in new[] { (0, 1), (centre.Count - 1, centre.Count - 2) })
            {
                if (Find(drawing, centre[end]) is not { } wall) continue;
                var along = (centre[end] - centre[next]).Unit;
                var across = Pt.Cross(wall.Along, along);
                if (Math.Abs(across) < 0.1 || Math.Abs(Pt.Cross(wall.Along, centre[end] - wall.Middle)) > wall.Thickness / 2 + Geo.Eps) continue;
                centre[end] = centre[next] + along * (Pt.Cross(wall.Along, wall.Middle - centre[next]) / across);
            }

        var faces = Lines(centre, closed, half, half).ToList();
        var one = Beside(centre, closed, half);
        var two = Beside(centre, closed, -half);
        var bodies = Enumerable.Range(0, centre.Count - (closed ? 0 : 1))
            .Select(i => (Pt[])[one[i], one[(i + 1) % centre.Count], two[(i + 1) % centre.Count], two[i]]).ToList();

        var walls = Faces(drawing).Where(f => f.Entity.Layer.Contains("WALL", StringComparison.OrdinalIgnoreCase)).ToList();
        var mm = 0.001 / drawing.MetresPerUnit;
        var others = new List<Pt[]>();
        var met = new HashSet<int>();
        foreach (var (entity, face) in walls)
        {
            if (!bodies.Any(b => Pieces(face, b).Any(p => Within(b, p.At(0.5))))) continue;
            met.Add(entity.Id);
            var along = (face.B - face.A).Unit;
            // The other face of this wall: the nearest parallel line that runs beside it.
            var partner = walls.Where(f => f.Entity.Layer.Equals(entity.Layer, StringComparison.OrdinalIgnoreCase)
                    && Math.Abs(Pt.Cross(along, (f.Face.B - f.Face.A).Unit)) < 1e-6)
                .Select(f => (f.Face, Gap: Pt.Dot(f.Face.A - face.A, along.Left),
                    From: Math.Max(0, Math.Min(Pt.Dot(f.Face.A - face.A, along), Pt.Dot(f.Face.B - face.A, along))),
                    To: Math.Min(face.Length, Math.Max(Pt.Dot(f.Face.A - face.A, along), Pt.Dot(f.Face.B - face.A, along)))))
                .Where(f => Math.Abs(f.Gap) >= 50 * mm && Math.Abs(f.Gap) <= 600 * mm && f.To > f.From + Geo.Eps)
                .OrderBy(f => Math.Abs(f.Gap)).FirstOrDefault();
            // A lone line on a wall layer has no other face.
            if (partner.Face is null || partner.Face.Length <= Geo.Eps) continue;
            var (a, b) = (face.A + along * partner.From, face.A + along * partner.To);
            others.Add([a, b, b + along.Left * partner.Gap, a + along.Left * partner.Gap]);
        }

        IEnumerable<Curve> Outside(Curve curve, List<Pt[]> solid) => curve is Seg seg
            ? solid.Aggregate(new List<Seg> { seg }, (kept, body) => kept.SelectMany(k => Pieces(k, body))
                .Where(p => !Within(body, p.At(0.5))).ToList())
            : [curve];

        foreach (var id in met)
        {
            var entity = drawing.Find(id)!;
            Rebuild(drawing, entity, c => Outside(c, bodies));
        }
        foreach (var line in faces)
            foreach (var piece in Outside(new Seg(line.A, line.B), others).OfType<Seg>().Where(p => p.Length > Geo.Eps))
                drawing.Add(new LineEntity(piece.A, piece.B) { Layer = layer });
    }

    /// <summary>A line cut where it crosses the edges of an outline.</summary>
    internal static IEnumerable<Seg> Pieces(Seg line, Pt[] outline)
    {
        var cuts = outline.SelectMany((p, i) => Geo.Intersect(line, new Seg(p, outline[(i + 1) % outline.Length])))
            .Select(line.Param).Where(t => t > 1e-9 && t < 1 - 1e-9).Append(0).Append(1).Order().ToList();
        return cuts.Zip(cuts.Skip(1)).Where(c => c.Second - c.First > 1e-9).Select(c => (Seg)line.Part(c.First, c.Second));
    }

    /// <summary>Inside an outline and not on its edge.</summary>
    internal static bool Within(Pt[] outline, Pt p) =>
        Geo.Inside(outline, p) && outline.Select((a, i) => new Seg(a, outline[(i + 1) % outline.Length])).All(e => e.DistanceTo(p) > 1e-6);

    /// <summary>The door block of a size: hinged at the left jamb of the far face, opening away from the wall.</summary>
    /// <param name="kind">Empty for a single swing leaf, or Double, Sliding, Folding, Pocket or Garage.</param>
    public static string Door(Drawing drawing, double width, double thickness, string kind = "")
    {
        var name = $"DOOR_{Size(drawing, width)}_{Size(drawing, thickness)}{Suffix(kind)}";
        var (hinge, face, t) = (new Pt(-width / 2, thickness / 2), thickness / 2, thickness);
        var far = new Pt(width / 2, face);
        Entity[] drawn = kind switch
        {
            "Double" =>
            [
                new LineEntity(hinge, hinge + new Pt(0, width / 2)), new ArcEntity(hinge, width / 2, 0, Math.PI / 2),
                new LineEntity(far, far + new Pt(0, width / 2)), new ArcEntity(far, width / 2, Math.PI / 2, Math.PI / 2)
            ],
            "Sliding" =>
            [
                new LineEntity(new(-width / 2, t / 8), new(width / 20, t / 8)), new LineEntity(new(-width / 20, -t / 8), new(width / 2, -t / 8))
            ],
            // One leaf that slides into the wall beside it, drawn half open.
            "Pocket" =>
            [
                new LineEntity(new(-width / 2, -t / 12), new(0, -t / 12)), new LineEntity(new(-width / 2, t / 12), new(0, t / 12)),
                new LineEntity(new(0, -t / 12), new(0, t / 12)), new LineEntity(new(width / 2, -t / 12), new(width / 2, t / 12))
            ],
            // The shutter across the opening.
            "Garage" => [new LineEntity(new(-width / 2, t / 8), new(width / 2, t / 8)), new LineEntity(new(-width / 2, -t / 8), new(width / 2, -t / 8))],
            "Folding" => Enumerable.Range(0, 4).Select(i => (Entity)new LineEntity(
                new(-width / 2 + i * width / 4, face + (i % 2) * width / 5), new(-width / 2 + (i + 1) * width / 4, face + ((i + 1) % 2) * width / 5))).ToArray(),
            _ => [new LineEntity(hinge, hinge + new Pt(0, width)), new ArcEntity(hinge, width, 0, Math.PI / 2)]
        };
        drawing.Blocks.TryAdd(name, new(default, drawn.Select((e, i) => e with { Id = -i - 1, Layer = "0" }).ToArray()));
        return name;
    }

    /// <summary>A gate of two leaves opening one way.</summary>
    public static string Gate(Drawing drawing, double width, double thickness)
    {
        var name = $"GATE_{Size(drawing, width)}_{Size(drawing, thickness)}";
        var (left, right) = (new Pt(-width / 2, thickness / 2), new Pt(width / 2, thickness / 2));
        Entity[] drawn =
        [
            new LineEntity(left, left + new Pt(0, width / 2)), new ArcEntity(left, width / 2, 0, Math.PI / 2),
            new LineEntity(right, right + new Pt(0, width / 2)), new ArcEntity(right, width / 2, Math.PI / 2, Math.PI / 2)
        ];
        drawing.Blocks.TryAdd(name, new(default, drawn.Select((e, i) => e with { Id = -i - 1, Layer = "0" }).ToArray()));
        return name;
    }

    private static string Suffix(string kind) => kind.Length > 0 ? "_" + kind.ToUpperInvariant() : "";

    /// <summary>The window block of a size: the sill lines on both faces and the glass between them.</summary>
    /// <param name="kind">Empty for a fixed window, or Sliding, Casement or Ventilator.</param>
    public static string Window(Drawing drawing, double width, double thickness, string kind = "")
    {
        var name = $"WINDOW_{Size(drawing, width)}_{Size(drawing, thickness)}{Suffix(kind)}";
        var (half, g) = (width / 2, thickness / 12);
        List<(Pt A, Pt B)> lines = [(new(-half, -thickness / 2), new(half, -thickness / 2)), (new(-half, thickness / 2), new(half, thickness / 2))];
        if (kind == "Sliding") lines.AddRange([(new(-half, g), new(width / 20, g)), (new(-width / 20, -g), new(half, -g))]);
        else if (kind == "Ventilator") lines.AddRange([(new(-half, -g), new(half, g)), (new(-half, g), new(half, -g))]);
        else lines.AddRange([(new(-half, -g), new(half, -g)), (new(-half, g), new(half, g))]);
        if (kind == "Casement") lines.Add((new(0, -g), new(0, g)));
        drawing.Blocks.TryAdd(name, new(default, lines.Select((l, i) => (Entity)new LineEntity(l.A, l.B) { Id = -i - 1, Layer = "0" }).ToArray()));
        return name;
    }

    private static string Size(Drawing drawing, double value) =>
        Math.Round(value, drawing.Units is "mm" ? 0 : 3).ToString(System.Globalization.CultureInfo.InvariantCulture).Replace('.', 'P');
}
