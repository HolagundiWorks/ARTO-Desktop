namespace Arto.Cad;

/// <summary>A door or window read from the lines or block it is drawn as. Lengths are in drawing units.</summary>
/// <param name="FlipX">Hinged at the other jamb than Draft's own door block.</param>
/// <param name="FlipY">Opening to the other side of the wall.</param>
public sealed record FoundOpening(bool Window, string Kind, Pt Middle, Pt Along, double Width, double Thickness, bool FlipX, bool FlipY, IReadOnlyList<int> Ids);

/// <param name="Doors">Every door object; those of <paramref name="Openings"/> are among them.</param>
public sealed record FoundPlan(IReadOnlyList<int> Walls, IReadOnlyList<int> Doors, IReadOnlyList<int> Windows, IReadOnlyList<FoundOpening> Openings);

/// <summary>
/// Tells the walls, doors and windows of a plan drawn as plain lines, by rule and without a model. The main wall is two
/// parallel lines 230 mm apart in a metric drawing and 9" in an imperial one; walls of other standard sizes count only
/// where they join it. Openings are looked for in the walls found.
/// </summary>
public static class WallFinder
{
    private const int MostFaces = 60_000;
    private const double Cell = 500, Widest = 600, Inch = 25.4;

    public static double MainWall(bool imperial) => imperial ? 9 * Inch : 230;

    /// <summary>The thicknesses walls are built to, in millimetres. Inch sizes are true inches, not metric ones converted.</summary>
    public static double[] Sizes(bool imperial) =>
        WallStandards.Materials.SelectMany(m => WallStandards.Sizes(m, imperial)).Select(s => Math.Round(s, 3)).Distinct().Order().ToArray();

    private sealed class Face(Seg line, Entity of, int index)
    {
        public readonly int Index = index;
        public readonly Pt A = line.A, B = line.B, U = (line.B - line.A).Unit;
        public readonly double Length = line.Length;
        public readonly Entity Of = of;
        /// <summary>A block is never a wall face, but may be the frame of a window.</summary>
        public readonly bool Wall = of is not (InsertEntity or WallEntity);
        public readonly List<(double From, double To)> Used = [];
        public List<Side> Sides = [];
    }

    /// <summary>A line running beside a face: how far to its left, and the stretch of the face it runs beside.</summary>
    private readonly record struct Side(Face Other, double Gap, double From, double To);

    /// <summary>A stretch between two faces, kept as its centre line and thickness.</summary>
    private sealed class Band(Pt a, Pt b, double thickness, Face one, Face two)
    {
        public readonly Pt A = a, B = b, U = (b - a).Unit;
        public readonly double Length = a.DistanceTo(b), Thickness = thickness;
        public readonly Face One = one, Two = two;
        public (double Along, double Across) Local(Pt p) => (Pt.Dot(p - A, U), Pt.Cross(U, p - A));
        public bool Holds(Pt p, double slack) => Local(p) is var (x, y) && x >= -slack && x <= Length + slack && Math.Abs(y) <= Thickness / 2 + slack;
        public Band Part(double from, double to) => new(A + U * from, A + U * to, Thickness, One, Two);
    }

    private sealed class Plan
    {
        public required Drawing Drawing;
        public required double Millimetres;
        public List<Entity> Entities = [];
        public List<Face> Faces = [];
        public Dictionary<int, List<Curve>> Curves = [];
        public Dictionary<int, string> Known = [];
        public Grid<int> Near = new();
        /// <summary>The walls already made.</summary>
        public List<Band> Standing = [];
    }

    private sealed class Grid<T>
    {
        private readonly Dictionary<(int, int), List<T>> cells = [];
        private static int At(double v) => (int)Math.Floor(v / Cell);

        public void Add(Pt a, Pt b, T item)
        {
            foreach (var key in Along(a, b, 0))
                if (cells.TryGetValue(key, out var list)) list.Add(item);
                else cells[key] = [item];
        }

        public IEnumerable<T> Around(Pt a, Pt b, double reach) =>
            Along(a, b, reach).Where(cells.ContainsKey).SelectMany(k => cells[k]).Distinct();

        private static HashSet<(int, int)> Along(Pt a, Pt b, double reach)
        {
            var keys = new HashSet<(int, int)>();
            var steps = (int)Math.Ceiling(a.DistanceTo(b) / (Cell / 2));
            for (var i = 0; i <= steps; i++)
            {
                var p = steps == 0 ? a : a + (b - a) * ((double)i / steps);
                for (var x = At(p.X - reach); x <= At(p.X + reach); x++)
                    for (var y = At(p.Y - reach); y <= At(p.Y + reach); y++) keys.Add((x, y));
            }
            return keys;
        }
    }

    // Reading the drawing. Everything from here on is in millimetres.

    private static Plan Gather(Drawing drawing, IEnumerable<Entity> chosen, bool drawn = false)
    {
        var k = drawing.MetresPerUnit * 1000;
        var scale = Xf.Scale(default, k);
        var plan = new Plan { Drawing = drawing, Millimetres = k };
        foreach (var entity in chosen)
        {
            if (entity is not (LineEntity or PolyEntity or ArcEntity or InsertEntity)) continue;
            var known = Kind(entity);
            // What the user has just drawn is on whichever layer was current, so that layer does not make it a wall.
            if (drawn && known == "A-WALL" && entity.Source.Length == 0) known = null;
            // A layer that says it is furniture, text or anything else is not looked at.
            if (known is not null and not ("A-WALL" or "A-DOOR" or "A-GLAZ")) continue;
            var curves = entity.Curves(drawing).Select(c => Scaled(c, k)).ToList();
            if (curves.Count is 0 or > 2000 || curves.Any(c => c.Length > 1e7)) continue;
            if (known is not null) plan.Known[entity.Id] = known;
            plan.Entities.Add(entity);
            plan.Curves[entity.Id] = curves;
            foreach (var curve in curves) plan.Near.Add(curve.Start, curve.End, entity.Id);
            // The square of a column is not four walls.
            if (entity is PolyEntity { Closed: true, Vertices.Count: 4 } && curves.All(c => c.Length <= 900) && curves.Min(c => c.Length) > 150) continue;
            foreach (var seg in curves.OfType<Seg>().Where(s => s.Length >= 90))
                plan.Faces.Add(new(seg, entity, plan.Faces.Count));
            if (plan.Faces.Count > MostFaces) throw new InvalidOperationException($"Find walls in a part at a time: up to {MostFaces} lines.");
        }
        // Walls made before are there to join to and to stand openings in; they are not looked for again.
        var levels = plan.Entities.Select(e => e.Level).ToHashSet();
        foreach (var wall in drawing.Entities.OfType<WallEntity>().Where(w => levels.Contains(w.Level)))
            foreach (var stretch in wall.Stretches())
            {
                var side = (stretch.B - stretch.A).Unit.Left * (wall.Thickness / 2);
                Face Made(Pt by) => new(new Seg((stretch.A + by) * k, (stretch.B + by) * k), wall, plan.Faces.Count);
                var one = Made(side);
                plan.Faces.Add(one);
                var two = Made(side * -1);
                plan.Faces.Add(two);
                plan.Standing.Add(new(stretch.A * k, stretch.B * k, wall.Thickness * k, one, two));
            }
        var grid = new Grid<Face>();
        foreach (var face in plan.Faces) grid.Add(face.A, face.B, face);
        foreach (var face in plan.Faces)
            foreach (var other in grid.Around(face.A, face.B, Widest))
            {
                if (other == face || Math.Abs(Pt.Cross(face.U, other.U)) > 0.01) continue;
                double s = Pt.Dot(other.A - face.A, face.U), t = Pt.Dot(other.B - face.A, face.U);
                double from = Math.Max(0, Math.Min(s, t)), to = Math.Min(face.Length, Math.Max(s, t));
                if (to - from < 50) continue;
                // Measured in the middle of where both run, so that a hair of skew does not matter.
                var at = Math.Abs(t - s) < 1e-9 ? 0 : ((from + to) / 2 - s) / (t - s);
                var gap = Pt.Cross(face.U, other.A + (other.B - other.A) * at - face.A);
                if (Math.Abs(gap) is >= 2 and <= Widest) face.Sides.Add(new(other, gap, from, to));
            }
        return plan;
    }

    private static Curve Scaled(Curve curve, double k) => curve switch
    {
        Seg s => new Seg(s.A * k, s.B * k),
        ArcCurve a => a with { Center = a.Center * k, Radius = a.Radius * k },
        _ => curve
    };

    /// <summary>What the object's own layer, or the one it was imported from, says it is.</summary>
    private static string? Kind(Entity entity) =>
        entity.Layer != "0" && !Disciplines.Sketch(entity.Layer) && LayerMap.IsStandard(entity.Layer) ? entity.Layer
            : LayerMap.Suggest(entity.Source.Length > 0 ? entity.Source : entity.Layer);

    // Walls.

    private static double Slack(double size) => Math.Min(5, size * 0.05);

    /// <summary>Every stretch that could be a wall of one of the sizes, and those that have lines all along inside, as a window has.</summary>
    private static (List<Band> Solid, List<Band> Lined) Bands(Plan plan, double[] sizes)
    {
        var (solid, lined) = (new List<Band>(), new List<Band>());
        foreach (var face in plan.Faces)
            foreach (var side in face.Sides)
            {
                if (side.Other.Index < face.Index || face.Of is WallEntity || side.Other.Of is WallEntity) continue;
                var size = sizes.MinBy(s => Math.Abs(s - Math.Abs(side.Gap)));
                if (Math.Abs(size - Math.Abs(side.Gap)) > Slack(size)) continue;
                if (Repeats(face, side)) continue;
                var left = face.U.Left * (side.Gap / 2);
                var band = new Band(face.A + face.U * side.From + left, face.A + face.U * side.To + left, Math.Abs(side.Gap), face, side.Other);
                if (Covered(Inside(band)) >= 0.9 * band.Length) lined.Add(band);
                else if (face.Wall && side.Other.Wall) solid.Add(band);
            }
        return (solid, lined);
    }

    // Stair treads, tiles and hatching: a third line as far again on either side.
    private static bool Repeats(Face face, Side side)
    {
        var spare = Math.Max(3, Math.Abs(side.Gap) * 0.04);
        bool Again(Face at, double gap, double length) => at.Sides.Any(s => Math.Abs(s.Gap - gap) <= spare && s.To - s.From >= length / 2);
        var length = side.To - side.From;
        // The next line beyond the other face, seen from it: it may run the other way.
        var beyond = Pt.Dot(face.U, side.Other.U) > 0 ? side.Gap : -side.Gap;
        return Again(face, -side.Gap, length) || Again(side.Other, beyond, length);
    }

    /// <summary>The lines running along inside a band, by where they run and how far across.</summary>
    private static List<(double From, double To, double Across, Face Line)> Inside(Band band) => band.One.Sides
        .Where(s => s.Other != band.Two)
        .Select(s =>
        {
            var (a, across) = band.Local(s.Other.A);
            var (b, _) = band.Local(s.Other.B);
            return (From: Math.Max(0, Math.Min(a, b)), To: Math.Min(band.Length, Math.Max(a, b)), Across: across, Line: s.Other);
        })
        .Where(l => l.To - l.From > 50 && Math.Abs(l.Across) < band.Thickness / 2 - 8).ToList();

    private static List<(double From, double To)> Union(IEnumerable<(double From, double To)> parts, double bridge = 1)
    {
        var made = new List<(double From, double To)>();
        foreach (var part in parts.OrderBy(p => p.From))
            if (made.Count > 0 && part.From <= made[^1].To + bridge) made[^1] = (made[^1].From, Math.Max(made[^1].To, part.To));
            else made.Add(part);
        return made;
    }

    private static double Covered(IEnumerable<(double From, double To, double Across, Face Line)> lines) =>
        Union(lines.Select(l => (l.From, l.To))).Sum(p => p.To - p.From);

    /// <summary>Whether a band meets another as walls do: at a corner or junction, or in line with it across an opening.</summary>
    private static bool Meets(Band one, Band two, double opening, out int end)
    {
        end = 0;
        var turn = Pt.Cross(one.U, two.U);
        if (Math.Abs(turn) > 0.2)
        {
            var at = Pt.Cross(two.A - one.A, two.U) / turn;
            var over = Pt.Cross(two.A - one.A, one.U) / turn;
            var reach = (one.Thickness + two.Thickness) / 2 / Math.Abs(turn) + 30;
            if (over < -reach || over > two.Length + reach || at < -reach || at > one.Length + reach) return false;
            end = at < reach ? -1 : at > one.Length - reach ? 1 : 0;
            return true;
        }
        if (Math.Abs(turn) > 0.01) return false;
        var (a, across) = one.Local(two.A);
        var (b, _) = one.Local(two.B);
        if (Math.Abs(across) > Math.Abs(one.Thickness - two.Thickness) / 2 + 30) return false;
        var between = Math.Max(Math.Min(a, b) - one.Length, -Math.Max(a, b));
        end = Math.Min(a, b) > one.Length / 2 ? 1 : -1;
        return between <= (Math.Abs(one.Thickness - two.Thickness) <= 6 ? opening : 60);
    }

    /// <summary>The bands that are walls: long ones of the main size, then whatever joins them.</summary>
    private static List<Band> Walls(List<Band> bands, double main, IReadOnlyList<Band> standing, Band? seed = null)
    {
        const double opening = 3700;
        var walls = new List<Band>();
        var fresh = new Queue<Band>();
        bool Main(Band b) => Math.Abs(b.Thickness - main) <= Slack(main);

        // One side of a line is one wall: a cupboard drawn against a wall is not a second one.
        void Take(Band band)
        {
            var (a, _) = band.Local(band.One.A);
            var way = Pt.Dot(band.U, band.One.U) > 0 ? 1 : -1;
            var other = Pt.Dot(band.U, band.Two.U) > 0 ? 1 : -1;
            var (b, _) = band.Local(band.Two.A);
            var free = Less([(0, band.Length)], band.One.Used.Select(u => (a + way * u.From, a + way * u.To)));
            free = Less(free, band.Two.Used.Select(u => (b + other * u.From, b + other * u.To)));
            foreach (var (from, to) in free.Where(f => f.To - f.From >= 90))
            {
                var part = band.Part(from, to);
                band.One.Used.Add(Ordered((from - a) * way, (to - a) * way));
                band.Two.Used.Add(Ordered((from - b) * other, (to - b) * other));
                walls.Add(part);
                fresh.Enqueue(part);
            }
        }

        var left = bands.OrderByDescending(Main).ThenByDescending(b => b.Length).ToList();
        if (seed is not null) Take(seed);
        else
        {
            walls.AddRange(standing);
            foreach (var wall in standing) fresh.Enqueue(wall);
            foreach (var band in left.Where(b => Main(b) && b.Length >= 600).ToList())
            {
                Take(band);
                left.Remove(band);
            }
        }
        while (true)
        {
            while (fresh.TryDequeue(out var wall))
            {
                var joined = left.Where(b => b.Thickness <= main + Slack(main)
                    && (Main(b) || b.Length >= Math.Max(300, 1.5 * b.Thickness))
                    && Meets(b, wall, opening, out var end) && (end != 0 || b.Length >= 600)).ToList();
                foreach (var band in joined)
                {
                    left.Remove(band);
                    Take(band);
                }
            }
            // A thicker wall is believed only when it is held at both ends.
            var thick = left.FirstOrDefault(b => b.Thickness > main + Slack(main) && b.Length >= 600
                && new[] { -1, 1 }.All(e => walls.Any(w => Math.Abs(Pt.Cross(b.U, w.U)) > 0.2 && Meets(b, w, opening, out var end) && end == e)));
            if (thick is null) break;
            left.Remove(thick);
            Take(thick);
        }
        if (seed is not null) return walls;
        // A short pair of lines that touches nothing is something else.
        return walls.Where(w => w.Length >= 1500 || walls.Any(o => o != w && Meets(w, o, opening, out _))).ToList();
    }

    private static (double, double) Ordered(double a, double b) => a < b ? (a, b) : (b, a);

    private static List<(double From, double To)> Less(List<(double From, double To)> whole, IEnumerable<(double From, double To)> taken)
    {
        foreach (var pair in taken)
        {
            var (a, b) = Ordered(pair.From, pair.To);
            whole = whole.SelectMany(k => new[] { (From: k.From, To: Math.Min(k.To, a)), (From: Math.Max(k.From, b), To: k.To) }).Where(k => k.To - k.From > 1e-6).ToList();
        }
        return whole;
    }

    /// <summary>The objects the walls are drawn with: their faces, and the short lines that close their ends.</summary>
    private static HashSet<int> WallObjects(Plan plan, List<Band> walls, HashSet<int> not, IReadOnlyList<FoundOpening>? openings)
    {
        var found = new HashSet<int>();
        foreach (var group in walls.SelectMany(w => new[] { (w, Face: w.One), (w, Face: w.Two) }).GroupBy(f => f.Face.Of.Id))
        {
            if (not.Contains(group.Key)) continue;
            var covered = group.GroupBy(g => g.Face).Sum(face => Union(face.Select(f =>
                Ordered(Pt.Dot(f.w.A - f.Face.A, f.Face.U), Pt.Dot(f.w.B - f.Face.A, f.Face.U)))).Sum(p => p.To - p.From));
            var whole = plan.Curves[group.Key].Sum(c => c.Length);
            // At an outer corner a face runs on by the thickness of the wall it meets.
            if (covered >= 0.5 * whole || covered + 2 * group.Max(g => g.w.Thickness) >= whole && covered > 0) found.Add(group.Key);
        }
        foreach (var wall in walls)
            foreach (var id in plan.Near.Around(wall.A, wall.B, wall.Thickness))
            {
                if (found.Contains(id) || not.Contains(id)) continue;
                var curves = plan.Curves[id];
                if (curves is not [Seg line] || line.Length > wall.Thickness + 20) continue;
                var across = Math.Abs(Pt.Dot((line.B - line.A).Unit, wall.U)) < 0.05 && line.Length >= wall.Thickness * 0.8;
                if (across && wall.Holds(line.A, 10) && wall.Holds(line.B, 10)
                    && wall.Local(line.At(0.5)).Along is var x && (x <= 10 || x >= wall.Length - 10 || Edge(line.At(0.5)))) found.Add(id);
            }
        return found;

        // The side of a window whose wall has faces that run past it. Picked by hand, no windows have been looked for.
        bool Edge(Pt p) => openings is null || openings.Any(o => Math.Abs(p.DistanceTo(o.Middle * plan.Millimetres) - o.Width * plan.Millimetres / 2) <= 15);
    }

    // Openings.

    private static List<FoundOpening> Windows(Plan plan, List<Band> walls, List<Band> lined, HashSet<int> taken)
    {
        const double least = 300, most = 3700;
        var found = new List<FoundOpening>();
        // Between two wall ends, with sill lines of its own.
        foreach (var band in lined.Where(b => b.Length is >= least and <= most).OrderByDescending(b => b.Length))
        {
            bool Held(Pt end) => walls.Any(w => Math.Abs(Pt.Cross(w.U, band.U)) < 0.02
                ? Math.Abs(w.Local(end).Across) <= 30 && w.Holds(end, 60) : w.Holds(end, 60));
            if (Held(band.A) && Held(band.B)) Add(band, true);
        }
        // Or drawn between faces that run past it.
        foreach (var wall in walls)
            foreach (var (from, to) in Union(Inside(wall).Select(l => (l.From, l.To)), 5).Where(p => p.To - p.From is >= least and <= most))
            {
                var band = wall.Part(from, to);
                var lines = Inside(wall).Where(l => l.From < to && l.To > from).ToList();
                bool Jamb(double at) => plan.Near.Around(wall.A + wall.U * at, wall.A + wall.U * at, 100).Any(id => plan.Curves[id].OfType<Seg>().Any(s =>
                    Math.Abs(Pt.Dot((s.B - s.A).Unit, wall.U)) < 0.05 && s.Length >= wall.Thickness * 0.8 && Math.Abs(wall.Local(s.A).Along - at) < 15
                    && Math.Abs(wall.Local(s.At(0.5)).Across) < 15));
                // One line alone may be the centre line of the wall; between two jambs it is glass.
                if (lines.Select(l => Math.Round(l.Across / 5)).Distinct().Count() >= 2 || Jamb(from) && Jamb(to)) Add(band, false);
            }
        return found;

        void Add(Band band, bool sills)
        {
            var ids = new List<int>();
            foreach (var id in plan.Near.Around(band.A, band.B, band.Thickness))
            {
                if (taken.Contains(id)) continue;
                var insert = plan.Drawing.Find(id) is InsertEntity;
                var points = Geo.Flatten(plan.Curves[id]);
                // A block may have sills that stand out from the wall; loose lines are kept to the opening itself.
                var slack = insert ? 150 : 12;
                if (!points.All(p => band.Local(p) is var (x, y) && x >= -slack && x <= band.Length + slack && Math.Abs(y) <= band.Thickness / 2 + slack)) continue;
                var edge = !insert && plan.Curves[id] is [Seg s] && Math.Abs(Pt.Dot((s.B - s.A).Unit, band.U)) < 0.05
                    && s.Length >= band.Thickness * 0.8 && band.Local(s.A).Along is var at && (at <= 12 || at >= band.Length - 12);
                if (!edge) ids.Add(id);
            }
            if (ids.Count == 0) return;
            taken.UnionWith(ids);
            var k = plan.Millimetres;
            found.Add(new(true, "Fixed", (band.A + band.B) * (0.5 / k), band.U, band.Length / k, band.Thickness / k, false, false, ids));
        }
    }

    private sealed record Swing(Pt Hinge, Pt Closed, Pt Open, double Radius, Band Wall, List<int> Ids);

    private static List<FoundOpening> Doors(Plan plan, List<Band> walls, HashSet<int> taken)
    {
        var grid = new Grid<Band>();
        foreach (var wall in walls) grid.Add(wall.A, wall.B, wall);
        var swings = new List<Swing>();
        foreach (var entity in plan.Entities.Where(e => !taken.Contains(e.Id)))
        {
            if (plan.Known.TryGetValue(entity.Id, out var known) && known == "A-GLAZ") continue;
            foreach (var arc in plan.Curves[entity.Id].OfType<ArcCurve>())
            {
                if (arc.Radius is < 340 or > 1600 || Math.Abs(arc.Sweep) is < 1.0 or > 1.92) continue;
                foreach (var (closed, open) in new[] { (arc.Start, arc.End), (arc.End, arc.Start) })
                {
                    var way = (closed - arc.Center).Unit;
                    // Hinged at a wall, and closing along it.
                    var wall = grid.Around(arc.Center, arc.Center, 400)
                        .Where(w => w.Holds(arc.Center, 120) && Math.Abs(Pt.Cross(w.U, way)) < 0.12)
                        .OrderBy(w => Math.Abs(w.Local(arc.Center).Across)).FirstOrDefault();
                    if (wall is null) continue;
                    var ids = new List<int> { entity.Id };
                    var leaf = new Seg(arc.Center, open);
                    if (entity is not InsertEntity)
                    {
                        // Its leaf: whatever lies along the open position, a line or a thin rectangle.
                        var leaves = plan.Near.Around(leaf.A, leaf.B, 60).Where(id => id != entity.Id && !taken.Contains(id)
                            && plan.Drawing.Find(id) is LineEntity or PolyEntity && Geo.Flatten(plan.Curves[id]).All(p => leaf.DistanceTo(p) <= 60)).ToList();
                        var drawn = leaves.Any(id => plan.Curves[id].Any(c => c.Length >= 0.85 * arc.Radius))
                            || plan.Curves[entity.Id].OfType<Seg>().Any(s => s.Length >= 0.85 * arc.Radius && leaf.DistanceTo(s.At(0.5)) <= 60);
                        if (!drawn) continue;
                        ids.AddRange(leaves);
                    }
                    swings.Add(new(arc.Center, closed, open, arc.Radius, wall, ids));
                    break;
                }
            }
        }
        var found = new List<FoundOpening>();
        var used = new HashSet<Swing>();
        foreach (var swing in swings)
        {
            if (!used.Add(swing)) continue;
            // Two leaves that close on each other are one door.
            var pair = swings.FirstOrDefault(o => !used.Contains(o) && o.Closed.DistanceTo(swing.Closed) <= 60 && Math.Abs(o.Radius - swing.Radius) < 60
                && Pt.Dot(o.Closed - o.Hinge, swing.Closed - swing.Hinge) < 0 && Pt.Dot(o.Open - o.Hinge, swing.Open - swing.Hinge) > 0);
            if (pair is not null) used.Add(pair);
            var wall = swing.Wall;
            Pt Centre(Pt p) => wall.A + wall.U * wall.Local(p).Along;
            var (from, to) = (Centre(swing.Hinge), Centre(pair?.Hinge ?? swing.Closed));
            var ids = swing.Ids.Concat(pair?.Ids ?? []).Distinct().ToList();
            taken.UnionWith(ids);
            var k = plan.Millimetres;
            // As DOOR places it: hinged at the left jamb, opening to the left of the wall, before it is flipped.
            var flipX = Pt.Dot(to - from, wall.U) < 0;
            var flipY = Pt.Dot(swing.Open - swing.Hinge, wall.U.Left) < 0;
            found.Add(new(false, pair is null ? "Swing" : "Double", (from + to) * (0.5 / k), wall.U, from.DistanceTo(to) / k, wall.Thickness / k, flipX, flipY, ids));
        }
        return found;
    }

    /// <summary>Looks through some objects for the walls, doors and windows of a plan.</summary>
    /// <param name="main">The thickness of the main walls in millimetres, or zero for the usual one.</param>
    /// <param name="drawn">The user drew it here, so the wall layer it is on says nothing.</param>
    public static FoundPlan Find(Drawing drawing, IReadOnlyCollection<int> ids, bool imperial, double main = 0, bool drawn = false)
    {
        if (main <= 0) main = MainWall(imperial);
        var wanted = ids.ToHashSet();
        var plan = Gather(drawing, drawing.Entities.Where(e => wanted.Contains(e.Id)), drawn);
        var (solid, lined) = Bands(plan, Sizes(imperial).Where(s => Math.Abs(s - main) > 2 * Slack(main)).Append(main).ToArray());
        var walls = Walls(solid, main, plan.Standing);
        var taken = new HashSet<int>();
        var doors = Doors(plan, walls, taken);
        // The threshold lines across a doorway look like a piece of wall.
        var k = plan.Millimetres;
        walls.RemoveAll(w => !plan.Standing.Contains(w) && doors.Any(d => Math.Abs(Pt.Cross(d.Along, w.U)) < 0.02 && w.Length <= d.Width * k + 30
            && ((w.A + w.B) * 0.5).DistanceTo(d.Middle * k) <= (d.Width * k - w.Length) / 2 + 40));
        var windows = Windows(plan, walls, lined, taken);
        var wallIds = WallObjects(plan, walls.Except(plan.Standing).ToList(), taken, windows);
        // Layers that name what is on them are believed, for whatever the shapes did not settle.
        HashSet<int> doorIds = doors.SelectMany(d => d.Ids).ToHashSet(), windowIds = windows.SelectMany(w => w.Ids).ToHashSet();
        foreach (var (id, known) in plan.Known)
        {
            if (doorIds.Contains(id) || windowIds.Contains(id)) continue;
            if (known != "A-WALL") wallIds.Remove(id);
            (known switch { "A-WALL" => wallIds, "A-DOOR" => doorIds, _ => windowIds }).Add(id);
        }
        // A block says what it is by its name where its shape does not.
        foreach (var insert in plan.Entities.OfType<InsertEntity>().Where(i => !doorIds.Contains(i.Id) && !windowIds.Contains(i.Id) && !plan.Known.ContainsKey(i.Id)))
            if (LayerMap.Suggest(insert.Block) is "A-DOOR") doorIds.Add(insert.Id);
            else if (LayerMap.Suggest(insert.Block) is "A-GLAZ") windowIds.Add(insert.Id);
        return new([.. wallIds.Order()], [.. doorIds.Order()], [.. windowIds.Order()], [.. doors, .. windows]);
    }

    /// <summary>
    /// The wall a line belongs to and every wall of the same thickness joined to it, as the objects it is drawn with.
    /// Empty when no line runs beside the one picked. The thickness is in millimetres.
    /// </summary>
    public static (IReadOnlyList<int> Ids, double Thickness) Joined(Drawing drawing, Entity picked, Pt at)
    {
        var plan = Gather(drawing, drawing.Entities.Where(e => e.Id == picked.Id || drawing.Editable(e)));
        var point = at * plan.Millimetres;
        var face = plan.Faces.Where(f => f.Of.Id == picked.Id && f.Wall).MinBy(f => new Seg(f.A, f.B).DistanceTo(point));
        if (face is null) return ([], 0);
        var station = Pt.Dot(point - face.A, face.U);
        var usual = Sizes(false).Concat(Sizes(true)).ToArray();
        bool Usual(double gap) => usual.Any(s => Math.Abs(s - gap) <= Slack(s));
        bool Main(double gap) => new[] { 230, 9 * Inch }.Any(s => Math.Abs(s - gap) <= Slack(s));
        var sides = face.Sides.Where(s => s.Other.Wall && Math.Abs(s.Gap) >= 50 && s.To - s.From >= 90)
            .OrderBy(s => station >= s.From - 1 && station <= s.To + 1 ? 0 : 1)
            .ThenBy(s => Main(Math.Abs(s.Gap)) ? 0 : Usual(Math.Abs(s.Gap)) ? 1 : 2).ThenBy(s => Math.Abs(s.Gap)).ToList();
        if (sides.Count == 0) return ([], 0);
        var gap = Math.Abs(sides[0].Gap);
        var (solid, _) = Bands(plan, [gap]);
        var seed = solid.Where(b => b.One == face && b.Two == sides[0].Other || b.Two == face && b.One == sides[0].Other).MaxBy(b => b.Length);
        if (seed is null) return ([], 0);
        solid.Remove(seed);
        return ([.. WallObjects(plan, Walls(solid, gap, [], seed), [], null).Order()], gap);
    }
}
