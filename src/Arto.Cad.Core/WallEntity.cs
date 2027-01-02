using System.Globalization;

namespace Arto.Cad;

/// <summary>A wall's make-up. The finish is on both faces; sizes are in millimetres.</summary>
public sealed record WallType(string Code, string Material, double Core, double Finish, double Height, string Spec = "");

public static class WallTypes
{
    private const string Key = "walltype.";
    // Imperial walls are built to inch sizes: a 9" wall is 228.6, not 230.
    private static readonly WallType[] ImperialUsual =
    [
        new("WT1", "Brick", 228.6, 0, 3048),
        new("WT2", "Brick", 114.3, 0, 3048),
        new("WT3", "Brick, plastered", 228.6, 0, 3048),
        new("WT4", "RCC", 152.4, 0, 3048),
        new("WT5", "Block", 203.2, 0, 3048),
        new("PW", "Parapet", 114.3, 0, 1066.8),
        new("CW", "Compound wall", 228.6, 0, 1828.8)
    ];

    private static readonly WallType[] Usual =
    [
        new("WT1", "Brick", 230, 0, 3000),
        new("WT2", "Brick", 115, 0, 3000),
        new("WT3", "Brick, plastered", 230, 0, 3000),
        new("WT4", "RCC", 150, 0, 3000),
        new("WT5", "Block", 200, 0, 3000),
        new("PW", "Parapet", 115, 0, 1000),
        new("CW", "Compound wall", 230, 0, 1800)
    ];

    public static IReadOnlyList<WallType> All(Drawing drawing)
    {
        var types = (drawing.Imperial ? ImperialUsual : Usual).Concat(WallStandards.Types(drawing.Imperial))
            .ToDictionary(t => t.Code, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in drawing.Info)
            if (key.StartsWith(Key, StringComparison.Ordinal) && value.Split('|') is [var material, var core, var finish, var height, .. var spec])
                types[key[Key.Length..]] = new(key[Key.Length..], material, Number(core), Number(finish), Number(height), spec.Length > 0 ? spec[0] : "");
        return types.Values.OrderBy(t => t.Code, StringComparer.OrdinalIgnoreCase).ToList();

        static double Number(string text) => double.TryParse(text, CultureInfo.InvariantCulture, out var value) ? value : 0;
    }

    public static void Set(Drawing drawing, WallType type)
    {
        drawing.Info[Key + type.Code.ToUpperInvariant()] = string.Create(CultureInfo.InvariantCulture,
            $"{type.Material.Replace('|', ' ')}|{type.Core}|{type.Finish}|{type.Height}|{(type.Spec ?? "").Replace('|', ' ')}");
        drawing.Changed();
    }
}

internal readonly record struct Reach(double Left, double Foot, double Right, double Top)
{
    public static Reach Around(IEnumerable<Pt> points, double margin)
    {
        double left = double.MaxValue, foot = double.MaxValue, right = double.MinValue, top = double.MinValue;
        foreach (var p in points)
            (left, foot, right, top) = (Math.Min(left, p.X), Math.Min(foot, p.Y), Math.Max(right, p.X), Math.Max(top, p.Y));
        return new(left - margin, foot - margin, right + margin, top + margin);
    }

    public bool Holds(Pt p) => p.X >= Left && p.X <= Right && p.Y >= Foot && p.Y <= Top;
    public bool Touches(Reach o) => o.Right >= Left && o.Left <= Right && o.Top >= Foot && o.Foot <= Top;
    public bool Touches(Seg s) => Math.Max(s.A.X, s.B.X) >= Left && Math.Min(s.A.X, s.B.X) <= Right
        && Math.Max(s.A.Y, s.B.Y) >= Foot && Math.Min(s.A.Y, s.B.Y) <= Top;
}

internal sealed class WallSurroundings
{
    public WallSurroundings(Drawing drawing)
    {
        // The margin is that of a touching line, so nothing that meets is passed over.
        var walls = drawing.Entities.OfType<WallEntity>().ToList();
        // Where one wall stops and another starts, both reach on to the other's far face, so the corner is filled.
        var ends = walls.Where(w => !w.Closed && w.Path.Count > 1)
            .SelectMany(w => new[] { (Wall: w, At: w.Path[0], Out: (w.Path[0] - w.Path[1]).Unit), (Wall: w, At: w.Path[^1], Out: (w.Path[^1] - w.Path[^2]).Unit) })
            .ToList();
        Paths = new Dictionary<int, IReadOnlyList<Pt>>();
        if (WallJoins.On(drawing))
            foreach (var wall in walls.Where(w => !w.Closed && w.Path.Count > 1))
            {
                double Reaching(Pt at, Pt outward) => ends
                    .Where(e => e.Wall.Id != wall.Id && e.Wall.Level == wall.Level && e.At.DistanceTo(at) <= 1e-6 && Math.Abs(Pt.Dot(e.Out, outward)) < 0.1)
                    .Select(e => e.Wall.Thickness / 2).DefaultIfEmpty(0).Max();
                var path = wall.Path.ToArray();
                var (head, tail) = ((path[0] - path[1]).Unit, (path[^1] - path[^2]).Unit);
                path[0] += head * Reaching(wall.Path[0], head);
                path[^1] += tail * Reaching(wall.Path[^1], tail);
                Paths[wall.Id] = path;
            }
        Walls = [.. walls.SelectMany(w => (w with { Path = Paths.GetValueOrDefault(w.Id, w.Path) }).Bodies()
            .Select(body => (w.Id, w.Level, body, Reach.Around(body, 1))))];
        Openings = [.. drawing.Entities.OfType<InsertEntity>().Where(i => Arto.Cad.Openings.Letter(i.Block) is not null)
            .Select(i => (i, Pt.Polar(i.Rotation, 1)))];
        Columns = [.. drawing.Entities.Where(Junctions.IsColumn)
            .Select(c => (c.Level, Body: Junctions.Outline(drawing, c)))
            .Where(c => c.Body.Length > 2)
            .Select(c => (c.Level, c.Body, Reach.Around(c.Body, 1)))];
    }

    /// <summary>The paths of open walls as they are drawn, carried into their corners.</summary>
    public Dictionary<int, IReadOnlyList<Pt>> Paths { get; }
    public (int Id, string Level, Pt[] Body, Reach Box)[] Walls { get; }
    public (InsertEntity Insert, Pt Turn)[] Openings { get; }
    public (string Level, Pt[] Body, Reach Box)[] Columns { get; }
}

/// <summary>
/// A wall held as one object: its centre line, its core and the finish on each face. Faces, joins with other walls and
/// the gaps at doors and windows are worked out as it is drawn, so they follow every change.
/// </summary>
public sealed record WallEntity(IReadOnlyList<Pt> Path, bool Closed, double Core, double Finish, string Type) : Entity, IComposite
{
    /// <summary>The plaster on the two faces, as ten times the coats on one and the coats on the other. Not drawn.</summary>
    public int Plaster { get; init; }
    public double Thickness => Core + 2 * Finish;
    public override string Kind => "WALL";
    public double Length => Stretches().Sum(s => s.Length);

    public IEnumerable<Seg> Stretches() =>
        Enumerable.Range(0, Path.Count - (Closed ? 0 : 1)).Select(i => new Seg(Path[i], Path[(i + 1) % Path.Count])).Where(s => s.Length > Geo.Eps);

    // The solid rectangles of the wall, to join other walls to.
    internal IEnumerable<Pt[]> Bodies() => Stretches().Select(s =>
    {
        var side = (s.B - s.A).Unit.Left * (Thickness / 2);
        return (Pt[])[s.A + side, s.B + side, s.B - side, s.A - side];
    });

    /// <summary>The doors and windows standing in this wall: the middle, direction and width of each.</summary>
    public IEnumerable<(InsertEntity Opening, Pt Middle, Pt Along, double Width)> Openings(Drawing drawing)
    {
        var reach = Reach.Around(Path, Thickness / 2 + Geo.Eps);
        foreach (var (insert, turn) in drawing.Surroundings.Openings)
        {
            if (!reach.Holds(insert.At) || insert.Level != Level && Level.Length > 0) continue;
            foreach (var stretch in Stretches())
            {
                var along = (stretch.B - stretch.A).Unit;
                if (Math.Abs(Pt.Cross(along, turn)) > 0.02 || stretch.DistanceTo(insert.At) > Thickness / 2 + Geo.Eps) continue;
                var spread = insert.Curves(drawing).SelectMany(c => Geo.Flatten([c])).Select(p => Pt.Dot(p - insert.At, along)).ToList();
                if (spread.Count == 0) break;
                double low = spread.Min(), high = spread.Max();
                yield return (insert, stretch.A + along * (Pt.Dot(insert.At - stretch.A, along) + (low + high) / 2), along, high - low);
                break;
            }
        }
    }

    /// <summary>Gives the wall a new make-up, and remakes its doors and windows to the new thickness.</summary>
    public void Remake(Drawing drawing, double core, double finish, string type)
    {
        var standing = Openings(drawing).ToList();
        drawing.Replace(this with { Core = core, Finish = finish, Type = type });
        foreach (var (opening, _, _, width) in standing)
        {
            var thick = core + 2 * finish;
            var block = opening.Block.Split('_') switch
            {
                ["DOOR", _, _, .. var rest] => Walls.Door(drawing, width, thick, rest.Length > 0 ? Title(rest[0]) : ""),
                ["WINDOW", _, _, .. var rest] => Walls.Window(drawing, width, thick, rest.Length > 0 ? Title(rest[0]) : ""),
                _ => opening.Block
            };
            drawing.Replace(opening with { Block = block });
        }
    }

    private static string Title(string word) => word[..1] + word[1..].ToLowerInvariant();

    /// <summary>The face lines, joined to other walls; with <paramref name="cut"/> they stop at doors and windows.</summary>
    public IReadOnlyList<(Seg Line, bool Outer)> Faces(Drawing drawing, bool cut = true)
    {
        var holes = !cut ? [] : Openings(drawing).Select(o =>
        {
            var (end, side) = (o.Along * (o.Width / 2), o.Along.Left * (Thickness / 2 + Geo.Eps * 10));
            return (Middle: o.Middle, o.Along, o.Width, Box: (Pt[])[o.Middle - end + side, o.Middle + end + side, o.Middle + end - side, o.Middle - end - side]);
        }).ToList();

        // Most walls are nowhere near one another: what cannot touch a piece is not cut against it, which keeps a drawing
        // of hundreds of walls quick to draw and save.
        static List<Seg> Without(List<Seg> kept, (Pt[] Body, Reach Box) cut)
        {
            var (body, box) = cut;
            bool Apart(Seg s) => !box.Touches(s);
            if (kept.TrueForAll(Apart)) return kept;
            var after = new List<Seg>(kept.Count);
            foreach (var piece in kept)
                if (Apart(piece)) after.Add(piece);
                else after.AddRange(Walls.Pieces(piece, body).Where(p => !Walls.Within(body, p.At(0.5))));
            return after;
        }

        var made = new List<(Seg, bool)>();
        void Add(double offset, bool outer)
        {
            var lines = Walls.Lines(drawing.Surroundings.Paths.GetValueOrDefault(Id, Path), Closed, offset, offset).ToList();
            var around = Reach.Around(lines.SelectMany(l => (Pt[])[l.A, l.B]), 1);
            var near = drawing.Surroundings.Walls
                .Where(w => WallJoins.On(drawing) && w.Box.Touches(around) && w.Id != Id && w.Level == Level)
                .Select(w => (w.Body, w.Box))
                .Concat(holes.Select(h => (Body: h.Box, Box: Reach.Around(h.Box, 1))))
                // A wall stops at the faces of the columns in it.
                .Concat(drawing.Surroundings.Columns.Where(c => c.Box.Touches(around) && c.Level == Level).Select(c => (c.Body, c.Box)))
                .ToList();
            foreach (var line in lines)
                made.AddRange(near
                    .Aggregate(new List<Seg> { new(line.A, line.B) }, Without)
                    .Where(p => p.Length > Geo.Eps).Select(p => (p, outer)));
        }
        Add(Thickness / 2, true);
        if (Finish > 0) Add(Core / 2, false);
        // The jambs that close each opening.
        foreach (var hole in holes)
            foreach (var at in new[] { -hole.Width / 2, hole.Width / 2 })
            {
                var (middle, side) = (hole.Middle + hole.Along * at, hole.Along.Left * (Thickness / 2));
                made.Add((new Seg(middle - side, middle + side), true));
            }
        return made;
    }

    private IReadOnlyList<(Seg Line, bool Outer)> Drawn(Drawing drawing)
    {
        if (!drawing.WallLines.TryGetValue(this, out var lines)) drawing.WallLines[this] = lines = Faces(drawing);
        return lines;
    }

    public IEnumerable<Entity> Parts(Drawing drawing) => Drawn(drawing).Select(f =>
        (Entity)new LineEntity(f.Line.A, f.Line.B) { Layer = Finish > 0 && f.Outer ? "A-WALL-FNSH" : Layer });

    public override IEnumerable<Curve> Curves(Drawing drawing) => Drawn(drawing).Select(f => (Curve)f.Line);

    public override Entity Apply(Xf xf) => this with { Path = Path.Select(xf.Apply).ToArray(), Core = Core * xf.Factor, Finish = Finish * xf.Factor };

    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => this with { Path = Path.Select(p => inside(p) ? p + by : p).ToArray() };
}
