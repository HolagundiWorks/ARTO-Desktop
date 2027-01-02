namespace Arto.Cad;

/// <summary>The handles of a selected object: where they are, and the object with one of them moved.</summary>
public static class Grips
{
    public static IReadOnlyList<Pt> Of(Entity entity) => entity switch
    {
        LineEntity l => [l.A, (l.A + l.B) * 0.5, l.B],
        // The corners, then the middle of each straight edge.
        PolyEntity p => p.Vertices.Select(v => v.P).Concat(Edges(p).Select(i => (p.Vertices[i].P + p.Vertices[(i + 1) % p.Vertices.Count].P) * 0.5)).ToArray(),
        CircleEntity c => [c.Center, .. Enumerable.Range(0, 4).Select(i => c.Center + Pt.Polar(i * Math.PI / 2, c.Radius))],
        ArcEntity a => [a.Center + Pt.Polar(a.From, a.Radius), a.Center + Pt.Polar(a.From + a.Sweep / 2, a.Radius),
            a.Center + Pt.Polar(a.From + a.Sweep, a.Radius), a.Center],
        EllipseEntity e => [e.Center, e.Center + e.Major],
        TextEntity t => [t.At],
        MTextEntity m => [m.At],
        InsertEntity i => [i.At],
        XLineEntity x => [x.At],
        // The corners of the centre line, then the middle of each stretch.
        WallEntity w => [.. w.Path, .. Enumerable.Range(0, w.Path.Count - (w.Closed ? 0 : 1)).Select(i => (w.Path[i] + w.Path[(i + 1) % w.Path.Count]) * 0.5)],
        RoomEntity r => [r.At, .. r.Outline],
        ElementEntity e => e.Points,
        TagEntity t => t.Points,
        FinishEntity f => f.Points,
        DimEntity d => [d.A, d.B, d.Line],
        LeaderEntity l => l.Points,
        HatchEntity h => h.Outline,
        RadialDimEntity r => [r.Line],
        AngleDimEntity g => [g.Line],
        _ => []
    };

    // The straight edges of a polyline, by their first corner.
    private static IEnumerable<int> Edges(PolyEntity p) =>
        Enumerable.Range(0, p.Vertices.Count - (p.Closed ? 0 : 1)).Where(i => Math.Abs(p.Vertices[i].Bulge) < 1e-9);

    public static Entity Move(Entity entity, int grip, Pt to)
    {
        var by = to - Of(entity)[grip];
        Pt[] With(IReadOnlyList<Pt> points) => points.Select((p, i) => i == grip ? to : p).ToArray();
        switch (entity)
        {
            case LineEntity l:
                return grip == 0 ? l with { A = to } : grip == 2 ? l with { B = to } : entity.Apply(Xf.Move(by));
            case PolyEntity p:
                var vertices = p.Vertices.ToArray();
                if (grip < vertices.Length) vertices[grip] = vertices[grip] with { P = to };
                else
                {
                    var i = Edges(p).ElementAt(grip - vertices.Length);
                    foreach (var at in new[] { i, (i + 1) % vertices.Length }) vertices[at] = vertices[at] with { P = vertices[at].P + by };
                }
                return p with { Vertices = vertices };
            case CircleEntity c:
                return grip == 0 ? entity.Apply(Xf.Move(by)) : c with { Radius = Positive(c.Center.DistanceTo(to)) };
            case ArcEntity a:
                if (grip == 3) return entity.Apply(Xf.Move(by));
                var points = With(Of(a));
                return Through(a, points[0], points[1], points[2]);
            case EllipseEntity e:
                if (grip == 0) return entity.Apply(Xf.Move(by));
                Positive((to - e.Center).Length);
                return e with { Major = to - e.Center };
            case WallEntity w:
                var path = w.Path.ToArray();
                if (grip < path.Length) path[grip] = to;
                else foreach (var at in new[] { grip - path.Length, (grip - path.Length + 1) % path.Length }) path[at] += by;
                return w with { Path = path };
            case RoomEntity room:
                return grip == 0 ? room with { At = to } : room with { Outline = room.Outline.Select((p, i) => i == grip - 1 ? to : p).ToArray() };
            case FinishEntity finish:
                return finish with { Points = With(finish.Points) };
            case TagEntity tag:
                return tag with { Points = With(tag.Points) };
            case ElementEntity part:
                return part with { Points = With(part.Points) };
            case DimEntity d:
                return grip == 0 ? d with { A = to } : grip == 1 ? d with { B = to } : d with { Line = to };
            case LeaderEntity l:
                return l with { Points = With(l.Points) };
            case HatchEntity h:
                return h with { Outline = With(h.Outline) };
            case RadialDimEntity r:
                return r with { Line = to };
            case AngleDimEntity g:
                return g with { Line = to };
            default:
                return entity.Apply(Xf.Move(by));
        }
    }

    private static double Positive(double size) => size > Geo.Eps ? size : throw new InvalidOperationException("That would leave nothing.");

    // The arc through three points, running from the first to the last.
    private static ArcEntity Through(ArcEntity arc, Pt a, Pt b, Pt c)
    {
        var d = 2 * Pt.Cross(b - a, c - a);
        if (Math.Abs(d) < 1e-9) throw new InvalidOperationException("Those points are in a straight line.");
        double bb = Pt.Dot(b - a, b - a), cc = Pt.Dot(c - a, c - a);
        var (ab, ac) = (b - a, c - a);
        var centre = a + new Pt((ac.Y * bb - ab.Y * cc) / d, (ab.X * cc - ac.X * bb) / d);
        double from = (a - centre).Angle, middle = Geo.Positive((b - centre).Angle - from), end = Geo.Positive((c - centre).Angle - from);
        // Counter-clockwise from the first point, or else from the last.
        return middle <= end ? arc with { Center = centre, Radius = a.DistanceTo(centre), From = from, Sweep = end }
            : arc with { Center = centre, Radius = a.DistanceTo(centre), From = (c - centre).Angle, Sweep = Math.Tau - end };
    }
}

public sealed partial class Session
{
    private List<int>? keptSelection;

    /// <summary>Takes hold of a grip: the next point is where it goes. Snaps and typed coordinates work as in a command.</summary>
    public void StartGrip(int id, int grip)
    {
        if (Busy || MeasureOnly || Drawing.Find(id) is not { } entity || !Drawing.Editable(entity) || grip >= Grips.Of(entity).Count) return;
        keptSelection = [.. Selection];
        Begin("STRETCH grip", Move());
        Updated?.Invoke();

        IEnumerable<Prompt> Move()
        {
            var to = new Prompt(Ask.Point, "Specify the new place of the grip")
            {
                From = Grips.Of(entity)[grip], Preview = p => [Grips.Move(entity, grip, p)]
            };
            yield return to;
            if (!to.Entered) Drawing.Replace(Grips.Move(entity, grip, to.Point));
        }
    }
}
