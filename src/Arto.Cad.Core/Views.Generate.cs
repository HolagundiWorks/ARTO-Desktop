namespace Arto.Cad;

/// <summary>
/// A section or elevation drawn from the walls, openings and levels of the plan. It is a drawing of them as they are
/// when it is made: it is made again after the plan changes.
/// </summary>
public static class Elevator
{
    private sealed record Opening(double Middle, double Width, double From, double To, bool Window);

    /// <summary>Look left along a cut. For an outside elevation, look towards the nearest facing wall.</summary>
    public static Pt LookTowards(Drawing drawing, Pt start, Pt end, bool cut)
    {
        var along = (end - start).Unit;
        var middle = (start + end) * 0.5;
        var side = along.Left;
        if (!cut)
        {
            var nearest = drawing.Entities.OfType<WallEntity>().Where(w => Levels.IsFloor(w.Level))
                .SelectMany(w => w.Stretches())
                .Where(line => Math.Abs(Pt.Cross(along, (line.B - line.A).Unit)) < 0.1)
                .Where(line => Math.Max(Pt.Dot(line.A - start, along), Pt.Dot(line.B - start, along)) > 0 &&
                    Math.Min(Pt.Dot(line.A - start, along), Pt.Dot(line.B - start, along)) < start.DistanceTo(end))
                .Select(line => Pt.Dot(line.At(0.5) - middle, side))
                .Where(distance => Math.Abs(distance) > Geo.Eps).OrderBy(Math.Abs).FirstOrDefault();
            if (nearest < 0) side *= -1;
        }
        return middle + side;
    }

    /// <summary>How high a wall stands on its floor.</summary>
    internal static double Tall(Drawing drawing, WallEntity wall, IReadOnlyList<(string, double)> storeys, int i, double floor, double slab)
    {
        double Units(double mm) => mm * 0.001 / drawing.MetresPerUnit;
        var type = WallTypes.All(drawing).FirstOrDefault(t => t.Code == wall.Type);
        var usual = i + 1 < storeys.Count ? storeys[i + 1].Item2 - floor - slab : Units(type?.Height > 0 ? type.Height : 3000);
        // A parapet or compound wall keeps its own low height.
        return type is { Height: > 0 and < 2000 } ? Units(type.Height) : usual;
    }

    /// <summary>The sill of a door or window above its floor, and its height, in drawing units.</summary>
    internal static (double Sill, double Height) Heights(Drawing drawing, InsertEntity opening, bool window)
    {
        double Units(double mm) => mm * 0.001 / drawing.MetresPerUnit;
        var type = Standards.Find(drawing, window ? Standards.Window : Standards.Door, opening.Code);
        if (type is not null && !Placing.Fits(drawing, type, opening)) type = null;
        var height = Units(Takeoff.OpeningHeight(drawing, opening));
        var sill = !window ? 0 : Units(opening.Sill > 0 ? opening.Sill : type?.Sill ?? Standards.Height(drawing, "sill"));
        return (sill, height);
    }

    /// <param name="start">One end of the line the view is taken along.</param>
    /// <param name="end">The other end.</param>
    /// <param name="towards">A point on the side looked at.</param>
    /// <param name="at">Where the left end of the ground floor goes.</param>
    public static List<Entity> Make(Drawing drawing, Pt start, Pt end, Pt towards, Pt at, bool cut, string cutLayer, string seenLayer,
        bool includeMarks = true)
    {
        var length = start.DistanceTo(end);
        if (length <= Geo.Eps) throw new InvalidOperationException("Give two different points along the view.");
        var u = (end - start).Unit;
        var v = u.Left * (Pt.Dot(towards - start, u.Left) < 0 ? -1 : 1);
        // As the person looking sees it, stations grow to the right.
        if (Pt.Dot(u, new Pt(v.Y, -v.X)) < 0) (start, end, u) = (end, start, u * -1);

        double Units(double mm) => mm * 0.001 / drawing.MetresPerUnit;
        var floors = drawing.Levels.Where(l => Levels.IsFloor(l.Name)).OrderBy(l => l.Elevation).ToList();
        var storeys = floors.Count == 0 ? [("", 0.0)] : floors.Select(f => (f.Name, f.Elevation)).ToList();
        var slab = Units(Standards.Height(drawing, "slab"));
        var made = new List<Entity>();
        var (low, high, top) = (length, 0.0, 0.0);

        void Line(double a, double z, double b, double y, string layer) =>
            made.Add(new LineEntity(at + new Pt(a, z), at + new Pt(b, y)) { Layer = layer });
        void Box(double a, double b, double z, double y, string layer, (string Pattern, double Millimetres)? material)
        {
            if (b - a <= Geo.Eps || y - z <= Geo.Eps) return;
            Pt[] corners = [at + new Pt(a, z), at + new Pt(b, z), at + new Pt(b, y), at + new Pt(a, y)];
            made.Add(new PolyEntity(corners.Select(c => new Vertex(c)).ToArray(), true) { Layer = layer });
            if (material is var (pattern, millimetres)) made.Add(new HatchEntity(corners, pattern, Units(millimetres), 0) { Layer = layer });
        }

        var drawn = 0;
        // The columns of the storey below, which pass through this one's floor.
        var below = new List<(double A, double B)>();
        var openingsAbove = new List<(double A, double B)>();
        (double First, double Last)? spanBelow = null;
        var stairs = Design.In(drawing).Where(p => p.Design is StairDesign && p.View == "Plan" && Levels.IsFloor(p.Anchor.Level)).ToList();
        for (var i = 0; i < storeys.Count; i++)
        {
            var (name, floor) = storeys[i];
            var walls = drawing.Entities.OfType<WallEntity>()
                .Where(w => name.Length == 0 || w.Level.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            double Tall(WallEntity wall) => Elevator.Tall(drawing, wall, storeys, i, floor, slab);
            List<Opening> Openings(WallEntity wall, Seg stretch) => wall.Openings(drawing)
                .Where(o => stretch.DistanceTo(o.Middle) <= wall.Thickness / 2 + Geo.Eps).Select(o =>
                {
                    var window = o.Opening.Block.StartsWith("WINDOW", StringComparison.Ordinal);
                    var (sill, height) = Heights(drawing, o.Opening, window);
                    return new Opening(Pt.Dot(o.Middle - stretch.A, (stretch.B - stretch.A).Unit), o.Width, sill, sill + height, window);
                }).ToList();

            // Where the line cuts columns and beams, worked out first: the walls are trimmed to them.
            var columns = new List<(double A, double B)>();
            var beams = new List<(double A, double B, double Deep)>();
            if (cut)
                foreach (var poly in drawing.Entities.OfType<PolyEntity>().Where(p => p.Closed && (name.Length == 0 || p.Level.Equals(name, StringComparison.OrdinalIgnoreCase))))
                {
                    var column = Junctions.IsColumn(poly);
                    if (!column && !poly.Layer.Equals("S-BEAM", StringComparison.OrdinalIgnoreCase)) continue;
                    var stations = poly.Curves(drawing).SelectMany(c => c is Seg side ? Geo.Intersect(new Seg(start, end), side).Where(p => side.Param(p) is >= 0 and <= 1) : [])
                        .Select(p => Pt.Dot(p - start, u)).Where(x => x >= 0 && x <= length).ToList();
                    if (stations.Count < 2) continue;
                    var deep = Standards.Find(drawing, Standards.Beam, poly.TypeCode) is { Height: > 0 } type ? Units(type.Height) : Units(Standards.Height(drawing, "beam"));
                    if (column) columns.Add((stations.Min(), stations.Max()));
                    else beams.Add((stations.Min(), stations.Max(), deep));
                }
            var clear = i + 1 < storeys.Count ? storeys[i + 1].Item2 - floor - slab
                : walls.Count == 0 ? Units(3000) - slab : walls.Max(Tall);
            if (clear <= 0) throw new InvalidOperationException($"Floor-to-floor height at {name} must exceed slab thickness.");

            // A wall's part of the section, less the columns and the beams that pass through it.
            void WallBox(double a, double b, double z, double y, string layer, (string Pattern, double Millimetres)? material)
            {
                List<(double A, double B, double Z, double Y)> left = [(a, b, z, y)];
                var cuts = columns.Select(c => (c.A, c.B, floor, floor + clear + slab))
                    .Concat(beams.Select(m => (m.A, m.B, floor + Math.Max(0, clear - m.Deep), floor + clear)));
                foreach (var member in cuts) left = left.SelectMany(box => Junctions.Less(box, member)).ToList();
                foreach (var (p, q, r, s) in left) Box(p, q, r, s, layer, material);
            }

            // What the line cuts through.
            var (first, last) = (double.MaxValue, double.MinValue);
            var storey = 0.0;
            if (cut)
                foreach (var wall in walls)
                    foreach (var stretch in wall.Stretches())
                    {
                        var across = Math.Abs(Pt.Cross(u, (stretch.B - stretch.A).Unit));
                        if (across < 0.1) continue;
                        foreach (var p in Geo.Intersect(new Seg(start, end), stretch))
                        {
                            var station = Pt.Dot(p - start, u);
                            if (station < 0 || station > length || stretch.Param(p) is < 0 or > 1) continue;
                            var half = wall.Thickness / 2 / across;
                            var tall = Tall(wall);
                            storey = Math.Max(storey, tall);
                            (first, last) = (Math.Min(first, station - half), Math.Max(last, station + half));
                            var (a, b) = (station - half, station + half);
                            var along = stretch.Param(p) * stretch.Length;
                            if (Openings(wall, stretch).FirstOrDefault(o => Math.Abs(o.Middle - along) < o.Width / 2) is { } hole)
                            {
                                WallBox(a, b, floor, floor + Math.Min(hole.From, tall), cutLayer, Materials.Of(drawing, wall));
                                WallBox(a, b, floor + hole.To, floor + tall, cutLayer, Materials.Of(drawing, wall));
                                if (hole.Window) Line(station, floor + hole.From, station, floor + hole.To, seenLayer);
                            }
                            else WallBox(a, b, floor, floor + tall, cutLayer, Materials.Of(drawing, wall));
                            drawn++;
                        }
                    }

            // What is seen beyond: the walls that face the viewer, nearer ones hiding those behind.
            var covered = new List<(double A, double B)>();
            var facing = walls.SelectMany(w => w.Stretches().Select(s => (Wall: w, Stretch: s)))
                .Where(x => Math.Abs(Pt.Cross(u, (x.Stretch.B - x.Stretch.A).Unit)) < 0.1)
                .Select(x => (x.Wall, x.Stretch, Away: Pt.Dot((x.Stretch.A + x.Stretch.B) * 0.5 - start, v)))
                .Where(x => x.Away > 0).OrderBy(x => x.Away);
            foreach (var (wall, stretch, _) in facing)
            {
                var (s, t) = (Pt.Dot(stretch.A - start, u), Pt.Dot(stretch.B - start, u));
                var reach = wall.Thickness / 2;
                var (from, to) = (Math.Max(0, Math.Min(s, t) - reach), Math.Min(length, Math.Max(s, t) + reach));
                if (to - from <= Geo.Eps) continue;
                var tall = Tall(wall);
                var seen = new List<(double A, double B)> { (from, to) };
                foreach (var (a, b) in covered)
                    seen = seen.SelectMany(k => new[] { (k.A, Math.Min(k.B, a)), (Math.Max(k.A, b), k.B) }).Where(k => k.Item2 - k.Item1 > Geo.Eps).ToList();
                foreach (var (a, b) in seen)
                {
                    Box(a, b, floor, floor + tall, seenLayer, null);
                    foreach (var hole in Openings(wall, stretch))
                    {
                        var middle = s + (t >= s ? 1 : -1) * hole.Middle;
                        Box(Math.Max(a, middle - hole.Width / 2), Math.Min(b, middle + hole.Width / 2), floor + hole.From, floor + hole.To, seenLayer, null);
                    }
                    (first, last, storey) = (Math.Min(first, a), Math.Max(last, b), Math.Max(storey, tall));
                    drawn++;
                }
                covered.Add((from, to));
            }

            // Columns stand through the slab above; beams hang below it and stop at the columns.
            var height = i + 1 < storeys.Count || storey <= 0 ? clear : storey;
            foreach (var (a, b) in columns)
            {
                Box(a, b, floor, floor + height + slab, cutLayer, Materials.Concrete);
                (first, last, storey) = (Math.Min(first, a), Math.Max(last, b), height);
                drawn++;
            }
            foreach (var (a, b, deep) in beams)
            {
                List<(double A, double B, double Z, double Y)> left = [(a, b, floor + Math.Max(0, height - deep), floor + height)];
                foreach (var (p, q) in columns) left = left.SelectMany(box => Junctions.Less(box, (p, q, floor, floor + height + slab))).ToList();
                foreach (var (p, q, r, t) in left) Box(p, q, r, t, cutLayer, Materials.Concrete);
                (first, last, storey) = (Math.Min(first, a), Math.Max(last, b), height);
                drawn++;
            }

            var openings = new List<(double A, double B)>();
            foreach (var stair in stairs.Where(p => p.Anchor.Level.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                // A stair inside the building is concealed by a continuous wall between it and the viewer.
                if (!cut && stair.Anchor is PolyEntity outline)
                {
                    var corners = outline.Vertices.Select(p => p.P - start).ToList();
                    var near = corners.Min(p => Pt.Dot(p, v));
                    var left = corners.Min(p => Pt.Dot(p, u));
                    var right = corners.Max(p => Pt.Dot(p, u));
                    if (facing.Any(face => face.Away < near && Tall(face.Wall) >= Math.Min(clear, Units(Stair.Of(stair.Answers).Rise))
                        && Math.Min(Pt.Dot(face.Stretch.A - start, u), Pt.Dot(face.Stretch.B - start, u)) <= left
                        && Math.Max(Pt.Dot(face.Stretch.A - start, u), Pt.Dot(face.Stretch.B - start, u)) >= right)) continue;
                }
                var spans = StairProjection.Draw(drawing, stair, new(start, end), v, floor, at, cut, cutLayer, seenLayer, made).ToList();
                if (spans.Count == 0) continue;
                var span = (A: spans.Min(p => p.A), B: spans.Max(p => p.B));
                openings.Add(span);
                (first, last) = (Math.Min(first, span.A), Math.Max(last, span.B));
                storey = Math.Max(storey, Units(Stair.Of(stair.Answers).Rise) - slab);
                drawn++;
            }
            // The floor below the storey, and the roof over the topmost, each trimmed to the columns through it.
            void Slab(double a, double b, double z, IEnumerable<(double A, double B)> through)
            {
                List<(double A, double B, double Z, double Y)> left = [(a, b, z, z + slab)];
                foreach (var (p, q) in through) left = left.SelectMany(box => Junctions.Less(box, (p, q, z, z + slab))).ToList();
                foreach (var (p, q, r, t) in left) Box(p, q, r, t, cutLayer, cut ? Materials.Concrete : null);
            }
            if (spanBelow is { } previous)
                Slab(previous.First, previous.Last, floor - slab, cut ? below.Concat(openingsAbove) : below);
            else if (first <= last)
                Slab(first, last, floor - slab, []);
            spanBelow = first <= last ? (first, last) : null;
            if (first > last)
            {
                openingsAbove.Clear();
                below.Clear();
                continue;
            }
            if (i == storeys.Count - 1) Slab(first, last, floor + storey, cut ? columns.Concat(openings) : columns);
            openingsAbove = openings;
            below = columns;
            (low, high, top) = (Math.Min(low, first), Math.Max(high, last), Math.Max(top, floor + storey + slab));
            if (floors.Count == 0)
                made.Add(new TextEntity(at + new Pt(-Units(1500), floor + Units(50)), drawing.TextHeight, 0,
                    drawing.Format(floor)) { Layer = seenLayer });
        }
        if (drawn == 0) throw new InvalidOperationException(cut
            ? "Draw the line across a wall, column, beam or stair."
            : "Draw the line outside the building, along the side to be seen.");
        // The ground.
        var ground = storeys[0].Item2;
        Line(low - Units(800), ground - slab, high + Units(800), ground - slab, cutLayer);
        if (includeMarks && floors.Count > 0)
            made.AddRange(Levels.Marks(drawing, floors, at.X + low - Units(800), at.X + high + 18 * drawing.TextHeight,
                at.Y, FormattableString.Invariant($"datum:{at.Y:R}")));
        var group = drawing.FreeGroup();
        return made.Select(e => e with { Group = group }).ToList();
    }
}
