using System.Globalization;

namespace Arto.Cad;

/// <summary>A room: its outline inside the walls, and what is written and finished in it.</summary>
public sealed record RoomEntity(IReadOnlyList<Pt> Outline, Pt At, string Name, double Height) : Entity, IComposite
{
    public int Number { get; init; }
    public string FloorFinish { get; init; } = "";
    public string WallFinish { get; init; } = "";
    public string CeilingFinish { get; init; } = "";
    public double CeilingHeight { get; init; }
    /// <summary>Its outline is drawn, as for a room drawn by its corners where there are no walls.</summary>
    public bool Outlined { get; init; }
    /// <summary>Its length and breadth are written under its name.</summary>
    public bool Sized { get; init; }
    public override string Kind => "ROOM";

    public string Label => Number > 0 ? string.Create(CultureInfo.InvariantCulture, $"{Openings.Floor(Level)}-R{Number:00}") : "";
    /// <summary>The floor area in square drawing units.</summary>
    public double Area => Geo.Area(Sides().Cast<Curve>().ToList());
    public double Perimeter => Sides().Sum(s => s.Length);
    public IEnumerable<Seg> Sides() => Outline.Select((p, i) => new Seg(p, Outline[(i + 1) % Outline.Count]));

    public string AreaText(Drawing drawing) =>
        (Area * drawing.MetresPerUnit * drawing.MetresPerUnit).ToString("0.00", CultureInfo.InvariantCulture) + " m²";

    /// <summary>Its length and breadth; the averages where it is not a rectangle.</summary>
    public string SizeText(Drawing drawing)
    {
        var (length, breadth, exact) = RoomSize.Of(Outline);
        return $"{(exact ? "" : "Avg ")}{drawing.Format(length)} × {drawing.Format(breadth)}";
    }

    public IEnumerable<Entity> Parts(Drawing drawing)
    {
        if (Outlined) yield return new PolyEntity([.. Outline.Select(p => new Vertex(p))], true) { Layer = Layer };
        var rows = new[] { Name, Label, Sized ? SizeText(drawing) : "", AreaText(drawing) }.Where(r => r.Length > 0).ToList();
        for (var i = 0; i < rows.Count; i++)
            yield return new TextEntity(At + new Pt(0, Height * (1.6 * (rows.Count / 2.0 - i) - 1.3)), i == 0 ? Height : Height * 0.8, 0, rows[i], 1) { Layer = Layer };
    }

    // Picked by its writing; an outline that is not drawn lies on the walls and would get in their way.
    public override IEnumerable<Curve> Curves(Drawing drawing) => Parts(drawing).SelectMany(p => p.Curves(drawing));

    public override Entity Apply(Xf xf) => this with
    {
        Outline = Outline.Select(xf.Apply).ToArray(), At = xf.Apply(At), Height = Height * xf.Factor, CeilingHeight = CeilingHeight * xf.Factor
    };

    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => this with
    {
        Outline = Outline.Select(p => inside(p) ? p + by : p).ToArray(), At = inside(At) ? At + by : At
    };

    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing) =>
        Outlined ? [("insert", At), .. Outline.Select(p => ("end", p))] : [("insert", At)];
}

/// <summary>The length and breadth a room is known by when it need not be a rectangle.</summary>
public static class RoomSize
{
    /// <summary>
    /// A rectangle gives its sides. Four sides that are not a rectangle give the average of each opposite pair. Any other
    /// shape gives its average reach along and across its longest side: its area over its greatest breadth, and over its
    /// greatest length. The longer one comes first.
    /// </summary>
    public static (double Length, double Breadth, bool Exact) Of(IReadOnlyList<Pt> outline)
    {
        var c = Corners(outline);
        if (c.Count < 3) return (0, 0, true);
        double one, other;
        var exact = false;
        if (c.Count == 4 && Turns(c))
        {
            var side = Enumerable.Range(0, 4).Select(i => c[(i + 1) % 4] - c[i]).ToArray();
            (one, other) = ((side[0].Length + side[2].Length) / 2, (side[1].Length + side[3].Length) / 2);
            exact = (side[0] + side[2]).Length <= 0.001 * one && (side[1] + side[3]).Length <= 0.001 * other
                && Math.Abs(Pt.Dot(side[0].Unit, side[1].Unit)) <= 0.001;
        }
        else
        {
            var along = Enumerable.Range(0, c.Count).Select(i => c[(i + 1) % c.Count] - c[i]).MaxBy(s => s.Length).Unit;
            double Reach(Pt way) => c.Max(p => Pt.Dot(p, way)) - c.Min(p => Pt.Dot(p, way));
            var area = Geo.Area(c.Select((p, i) => (Curve)new Seg(p, c[(i + 1) % c.Count])).ToList());
            (one, other) = (area / Math.Max(Reach(along.Left), Geo.Eps), area / Math.Max(Reach(along), Geo.Eps));
        }
        return (Math.Max(one, other), Math.Min(one, other), exact);
    }

    /// <summary>Whether two sides that are not neighbours cross or touch, which leaves no one area.</summary>
    public static bool Crosses(IReadOnlyList<Pt> outline)
    {
        var n = outline.Count;
        for (var i = 0; i < n; i++)
            for (var j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue;
                Pt a = outline[i], b = outline[(i + 1) % n], c = outline[j], d = outline[(j + 1) % n];
                double Side(Pt p, Pt q, Pt r) => Pt.Cross(q - p, r - p);
                if (Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0) return true;
            }
        return false;
    }

    /// <summary>A place for the writing: the middle of a rectangle, or else about the point farthest from every side.</summary>
    public static Pt Middle(IReadOnlyList<Pt> outline)
    {
        var at = new Pt(outline.Average(p => p.X), outline.Average(p => p.Y));
        if (Of(outline).Exact && Geo.Inside(outline, at)) return at;
        var sides = outline.Select((p, i) => new Seg(p, outline[(i + 1) % outline.Count])).ToList();
        var (low, high) = (new Pt(outline.Min(p => p.X), outline.Min(p => p.Y)), new Pt(outline.Max(p => p.X), outline.Max(p => p.Y)));
        const int Steps = 25;
        var clear = 0.0;
        for (var i = 0; i < Steps; i++)
            for (var j = 0; j < Steps; j++)
            {
                var p = new Pt(low.X + (high.X - low.X) * (i + 0.5) / Steps, low.Y + (high.Y - low.Y) * (j + 0.5) / Steps);
                if (Geo.Inside(outline, p) && sides.Min(side => side.DistanceTo(p)) is var room && room > clear) (at, clear) = (p, room);
            }
        return at;
    }

    // The corners that turn: a point repeated or part way along a side is not one.
    private static List<Pt> Corners(IReadOnlyList<Pt> outline)
    {
        var c = outline.Where((p, i) => p.DistanceTo(outline[(i + 1) % outline.Count]) > Geo.Eps).ToList();
        for (var i = 0; i < c.Count && c.Count > 3;)
        {
            var (before, after) = (c[i] - c[(i + c.Count - 1) % c.Count], c[(i + 1) % c.Count] - c[i]);
            if (Math.Abs(Pt.Cross(before.Unit, after.Unit)) < 1e-4 && Pt.Dot(before, after) > 0) { c.RemoveAt(i); i = Math.Max(0, i - 1); }
            else i++;
        }
        return c;
    }

    private static bool Turns(List<Pt> c)
    {
        var turns = Enumerable.Range(0, c.Count).Select(i =>
            Pt.Cross(c[(i + 1) % c.Count] - c[i], c[(i + 2) % c.Count] - c[(i + 1) % c.Count])).ToList();
        return turns.TrueForAll(t => t > 0) || turns.TrueForAll(t => t < 0);
    }
}
