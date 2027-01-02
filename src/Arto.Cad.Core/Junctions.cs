namespace Arto.Cad;

/// <summary>
/// Where elements run into one another one is kept whole and the others are trimmed to it: a column, then a beam,
/// then a slab, then a wall.
/// </summary>
public static class Junctions
{
    public static bool IsColumn(Entity entity) =>
        entity is PolyEntity { Closed: true } && entity.Layer.EndsWith("-COLS", StringComparison.OrdinalIgnoreCase);

    public static Pt[] Outline(Drawing drawing, Entity entity) => Geo.Flatten(entity.Curves(drawing).ToList()).Distinct().ToArray();

    /// <summary>The stretches of a run that columns stand on across at least a half width either side of it,
    /// as distances along it, in order and not overlapping.</summary>
    public static List<(double From, double To)> Covered(IEnumerable<Pt[]> columns, Seg run, double half)
    {
        var found = new List<(double From, double To)>();
        if (run.Length <= Geo.Eps) return found;
        var along = (run.B - run.A).Unit;
        var side = along.Left;
        // Just inside each edge of the band, so that a column flush with a face counts.
        var reach = Math.Max(0, half - Geo.Eps * 10);
        foreach (var column in columns)
        {
            List<(double From, double To)> Within(double offset)
            {
                var line = new Seg(run.A + side * offset, run.B + side * offset);
                return Walls.Pieces(line, column).Where(p => Geo.Inside(column, p.At(0.5)))
                    .Select(p => (Pt.Dot(p.A - run.A, along), Pt.Dot(p.B - run.A, along))).ToList();
            }
            var near = Within(-reach);
            var far = Within(reach);
            foreach (var (a, b) in near)
                foreach (var (c, d) in far)
                    if (Math.Min(b, d) - Math.Max(a, c) > Geo.Eps) found.Add((Math.Max(a, c), Math.Min(b, d)));
        }
        var joined = new List<(double From, double To)>();
        foreach (var (a, b) in found.OrderBy(f => f.From))
            if (joined.Count > 0 && a <= joined[^1].To + Geo.Eps) joined[^1] = (joined[^1].From, Math.Max(joined[^1].To, b));
            else joined.Add((a, b));
        return joined;
    }

    /// <summary>A rectangle of a section less another: up to four rectangles.</summary>
    public static IEnumerable<(double A, double B, double Z, double Y)> Less(
        (double A, double B, double Z, double Y) box, (double A, double B, double Z, double Y) cut)
    {
        if (cut.B <= box.A + Geo.Eps || cut.A >= box.B - Geo.Eps || cut.Y <= box.Z + Geo.Eps || cut.Z >= box.Y - Geo.Eps)
        {
            yield return box;
            yield break;
        }
        if (cut.A - box.A > Geo.Eps) yield return (box.A, cut.A, box.Z, box.Y);
        if (box.B - cut.B > Geo.Eps) yield return (cut.B, box.B, box.Z, box.Y);
        var (a, b) = (Math.Max(box.A, cut.A), Math.Min(box.B, cut.B));
        if (cut.Z - box.Z > Geo.Eps) yield return (a, b, box.Z, cut.Z);
        if (box.Y - cut.Y > Geo.Eps) yield return (a, b, cut.Y, box.Y);
    }
}
