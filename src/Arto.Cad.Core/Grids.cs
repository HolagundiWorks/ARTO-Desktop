using System.Globalization;

namespace Arto.Cad;

/// <summary>
/// The column grid: numbered lines one way and lettered lines the other, each with its bubble. It is worked in its own
/// frame, turned by <see cref="Angle"/>, so that a building at an angle has one too.
/// </summary>
public sealed record Grids(double[] Xs, double[] Ys, double Angle)
{
    public const string Lines = "A-GRID", Marks = "A-GRID-IDEN";

    private Pt Out(double x, double y) => Pt.Polar(Angle, 1) * x + Pt.Polar(Angle, 1).Left * y;

    /// <summary>A to Z, then AA, AB and on.</summary>
    public static string Letters(int i) => i < 26 ? ((char)('A' + i)).ToString() : Letters(i / 26 - 1) + Letters(i % 26);

    private static bool OnGrid(Entity e) => e.Layer.Equals(Lines, StringComparison.OrdinalIgnoreCase) || e.Layer.Equals(Marks, StringComparison.OrdinalIgnoreCase);

    public void Draw(Drawing drawing)
    {
        var mm = 0.001 / drawing.MetresPerUnit;
        foreach (var name in new[] { Lines, Marks })
            if (!drawing.Layers.Any(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) drawing.SetLayer(LayerMap.Standard.First(l => l.Name == name));
        var level = drawing.Levels.Count > 0 ? Drawing.EveryLevel : "";
        var (extend, radius) = (1500 * mm, 300 * mm);
        void Axis(Pt from, Pt to, string mark)
        {
            drawing.Add(new LineEntity(from, to) { Layer = Lines, Level = level });
            // The bubbles have a layer of their own, so that they are not dashed like the axes.
            var bubble = from - (to - from).Unit * radius;
            drawing.Add(new CircleEntity(bubble, radius) { Layer = Marks, Level = level });
            drawing.Add(new TextEntity(bubble - new Pt(0, radius * 0.55), radius * 1.1, 0, mark, 1) { Layer = Marks, Level = level });
        }
        // A single line one way still needs a length to be drawn at.
        var (bottom, top) = Ys.Length > 0 ? (Ys[0], Ys[^1]) : (0, 0);
        var (left, right) = Xs.Length > 0 ? (Xs[0], Xs[^1]) : (0, 0);
        for (var i = 0; i < Xs.Length; i++)
            Axis(Out(Xs[i], bottom - extend), Out(Xs[i], top + extend), (i + 1).ToString(CultureInfo.InvariantCulture));
        for (var i = 0; i < Ys.Length; i++) Axis(Out(left - extend, Ys[i]), Out(right + extend, Ys[i]), Letters(i));
    }

    public static bool Any(Drawing drawing) => drawing.Entities.Any(e => OnGrid(e) && drawing.Visible(e));

    public static void Clear(Drawing drawing) => drawing.Remove(drawing.Entities.Where(e => OnGrid(e) && drawing.Visible(e)).Select(e => e.Id).ToList());

    /// <summary>The grid as it stands, or null.</summary>
    public static Grids? Read(Drawing drawing)
    {
        var lines = drawing.Entities.OfType<LineEntity>().Where(l => l.Layer.Equals(Lines, StringComparison.OrdinalIgnoreCase) && drawing.Visible(l) && l.A.DistanceTo(l.B) > Geo.Eps).ToList();
        if (lines.Count == 0) return null;
        var angle = Square(lines.Select(l => (l.B - l.A).Angle));
        var u = Pt.Polar(angle, 1);
        List<double> xs = [], ys = [];
        foreach (var line in lines)
        {
            var way = (line.B - line.A).Unit;
            if (Math.Abs(Pt.Cross(way, u)) > 0.999) xs.Add(Pt.Dot(line.A, u));
            else if (Math.Abs(Pt.Dot(way, u)) > 0.999) ys.Add(Pt.Dot(line.A, u.Left));
        }
        return new([.. xs.Order()], [.. ys.Order()], angle);
    }

    // The direction most things run in, between -45 and 45 degrees, since a grid is square.
    private static double Square(IEnumerable<double> angles) => angles.Select(a => Math.Round((a - Math.Round(a / (Math.PI / 2)) * (Math.PI / 2)) * 1e4) / 1e4)
        .GroupBy(a => a).OrderByDescending(g => g.Count()).ThenBy(g => Math.Abs(g.Key)).First().Key;

    /// <summary>The columns among some objects: what is on a column layer, else closed shapes, circles and blocks of a column's size.</summary>
    public static List<Entity> Columns(Drawing drawing, IEnumerable<Entity> chosen)
    {
        var mm = 0.001 / drawing.MetresPerUnit;
        var shapes = chosen.Where(e => e is PolyEntity { Closed: true } or CircleEntity or InsertEntity { Code: "" }).ToList();
        var known = shapes.Where(e => e.Layer.Contains("COL", StringComparison.OrdinalIgnoreCase)).ToList();
        return known.Count > 0 ? known : shapes.Where(e => Box(drawing, e, 0) is var (a, b) && b.X - a.X >= 100 * mm && b.Y - a.Y >= 100 * mm
            && b.X - a.X <= 2500 * mm && b.Y - a.Y <= 2500 * mm).ToList();
    }

    private static (Pt Min, Pt Max) Box(Drawing drawing, Entity entity, double angle)
    {
        var u = Pt.Polar(angle, 1);
        var points = Geo.Flatten(entity.Curves(drawing)).Select(p => new Pt(Pt.Dot(p, u), Pt.Dot(p, u.Left))).ToList();
        return points.Count == 0 ? (default, default) : (new(points.Min(p => p.X), points.Min(p => p.Y)), new(points.Max(p => p.X), points.Max(p => p.Y)));
    }

    /// <summary>
    /// A line through every row and column of columns. Those whose middles are within <paramref name="slack"/> of one
    /// another share a line, which goes through the middle that most of them have.
    /// </summary>
    public static Grids Through(Drawing drawing, IReadOnlyList<Entity> columns, double slack)
    {
        var edges = columns.OfType<PolyEntity>().SelectMany(p => p.Edges().OfType<Seg>()).Where(s => s.Length > Geo.Eps).Select(s => (s.B - s.A).Angle)
            .Concat(columns.OfType<InsertEntity>().Select(i => i.Rotation)).ToList();
        var angle = edges.Count > 0 ? Square(edges) : 0;
        var middles = columns.Select(c => Box(drawing, c, angle)).Select(b => (b.Min + b.Max) * 0.5).ToList();
        double[] Shared(IEnumerable<double> values)
        {
            var groups = new List<List<double>>();
            foreach (var value in values.Order())
                if (groups.Count > 0 && value - groups[^1][0] <= slack) groups[^1].Add(value);
                else groups.Add([value]);
            var near = 0.001 / drawing.MetresPerUnit;
            return groups.Select(g => g.GroupBy(v => Math.Round(v / near)).OrderByDescending(same => same.Count()).First().Average()).ToArray();
        }
        return new(Shared(middles.Select(p => p.X)), Shared(middles.Select(p => p.Y)), angle);
    }

    /// <summary>The grid with a line more, through a point.</summary>
    public Grids With(Pt at, bool numbered)
    {
        var u = Pt.Polar(Angle, 1);
        return numbered ? this with { Xs = [.. Xs.Append(Pt.Dot(at, u)).Order()] } : this with { Ys = [.. Ys.Append(Pt.Dot(at, u.Left)).Order()] };
    }

    /// <summary>The grid without the line nearest to a point.</summary>
    public Grids Without(Pt at)
    {
        var u = Pt.Polar(Angle, 1);
        var (x, y) = (Pt.Dot(at, u), Pt.Dot(at, u.Left));
        var nearX = Xs.Length == 0 ? double.MaxValue : Xs.Min(v => Math.Abs(v - x));
        var nearY = Ys.Length == 0 ? double.MaxValue : Ys.Min(v => Math.Abs(v - y));
        return nearX <= nearY ? this with { Xs = Xs.Where(v => Math.Abs(v - x) > nearX).ToArray() } : this with { Ys = Ys.Where(v => Math.Abs(v - y) > nearY).ToArray() };
    }
}

public static partial class Commands
{
    private static IEnumerable<Prompt> Grid(Session s)
    {
        var at = new Prompt(Ask.Point, "Specify the first grid intersection", "Columns", "Add", "Remove");
        yield return at;
        if (at.Entered) yield break;
        if (at.Keyword == "Columns")
        {
            foreach (var prompt in GridOfColumns(s)) yield return prompt;
            yield break;
        }
        if (at.Keyword.Length > 0)
        {
            foreach (var prompt in ChangeGrid(s, at.Keyword == "Add")) yield return prompt;
            yield break;
        }
        var across = new Prompt(Ask.Text, "Bay widths along X (3000,4500 or 3x4000)");
        yield return across;
        var up = new Prompt(Ask.Text, "Bay widths along Y");
        yield return up;
        var xs = Stations(at.Point.X, across.Entered ? [] : Bays(s, across.Text));
        var ys = Stations(at.Point.Y, up.Entered ? [] : Bays(s, up.Text));
        if (xs.Length < 2 && ys.Length < 2) yield break;
        // One line alone is only where the others start.
        if (xs.Length < 2) DrawOneWay(new([], ys, 0), xs[0]);
        else if (ys.Length < 2) DrawOneWay(new(xs, [], 0), ys[0]);
        else new Grids(xs, ys, 0).Draw(s.Drawing);

        void DrawOneWay(Grids grid, double from)
        {
            var first = s.Drawing.Entities.Count;
            grid.Draw(s.Drawing);
            var by = grid.Xs.Length > 0 ? new Pt(0, from) : new Pt(from, 0);
            foreach (var entity in s.Drawing.Entities.Skip(first).ToList()) s.Drawing.Replace(entity.Apply(Xf.Move(by)));
        }
        static double[] Stations(double from, double[] bays) => bays.Aggregate(new List<double> { from }, (all, bay) => { all.Add(all[^1] + bay); return all; }).ToArray();
    }

    /// <summary>The grid drawn from the columns picked, in place of any there was.</summary>
    private static IEnumerable<Prompt> GridOfColumns(Session s)
    {
        var drawing = s.Drawing;
        var pick = new Prompt(Ask.Objects, "Select the columns");
        yield return pick;
        var columns = Grids.Columns(drawing, Chosen(s, pick));
        if (columns.Count < 2) throw new InvalidOperationException("Select two columns or more: closed shapes, circles or blocks on a column layer.");
        var share = Usually(s, 150, 6);
        while (true)
        {
            var grid = Grids.Through(drawing, columns, share);
            var ok = new Prompt(Ask.Word, $"{columns.Count} columns give {grid.Xs.Length} numbered and {grid.Ys.Length} lettered lines; "
                + $"columns up to {drawing.Format(share)} out of line share one <draw it>", "Share", "Cancel");
            yield return ok;
            if (ok.Keyword == "Cancel") yield break;
            if (ok.Keyword == "Share")
            {
                var width = new Prompt(Ask.Distance, "How far out of line may columns on one grid line be");
                yield return width;
                if (!width.Entered && width.Value >= 0) share = width.Value;
                continue;
            }
            var had = Grids.Any(drawing);
            if (had) Grids.Clear(drawing);
            grid.Draw(drawing);
            s.Say($"Grid of {grid.Xs.Length} by {grid.Ys.Length} lines drawn through {columns.Count} columns{(had ? ", in place of the one before" : "")}.");
            yield break;
        }
    }

    private static IEnumerable<Prompt> ChangeGrid(Session s, bool add)
    {
        var grid = Grids.Read(s.Drawing) ?? throw new InvalidOperationException("There is no grid yet.");
        var numbered = true;
        if (add)
        {
            var way = new Prompt(Ask.Word, "A numbered line or a lettered one <Numbered>", "Numbered", "Lettered");
            yield return way;
            numbered = way.Keyword != "Lettered";
        }
        while (true)
        {
            var at = new Prompt(Ask.Point, add ? "Specify a point the new grid line goes through" : "Pick the grid line to take out");
            yield return at;
            if (at.Entered) yield break;
            grid = add ? grid.With(at.Point, numbered) : grid.Without(at.Point);
            Grids.Clear(s.Drawing);
            if (grid.Xs.Length + grid.Ys.Length > 0) grid.Draw(s.Drawing);
            s.Say($"{grid.Xs.Length} numbered and {grid.Ys.Length} lettered lines, marked again in order.");
        }
    }
}
