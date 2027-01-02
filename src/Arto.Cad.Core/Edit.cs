namespace Arto.Cad;

/// <summary>Trim, extend, offset, fillet and join, all worked on runs of curves.</summary>
public static class Edit
{
    public static (List<Curve> Curves, bool Closed)? PathOf(Entity entity, Drawing drawing) => entity switch
    {
        LineEntity or ArcEntity => (entity.Curves(drawing).ToList(), false),
        CircleEntity => (entity.Curves(drawing).ToList(), true),
        PolyEntity poly => (poly.Edges().ToList(), poly.Closed),
        // Trimmed or offset, an ellipse carries on as a polyline.
        EllipseEntity ellipse => (ellipse.Curves(drawing).ToList(), ellipse.Full),
        _ => null
    };

    public static Entity? Build(IReadOnlyList<Curve> curves, bool closed, Entity like)
    {
        curves = curves.Where(c => c.Length > Geo.Eps).ToList();
        if (curves.Count == 0) return null;
        Entity built;
        if (curves is [Seg line]) built = new LineEntity(line.A, line.B);
        else if (curves is [ArcCurve arc])
            built = Math.Abs(arc.Sweep) >= Math.Tau - 1e-9 ? new CircleEntity(arc.Center, arc.Radius)
                : new ArcEntity(arc.Center, arc.Radius, arc.Sweep > 0 ? arc.From : arc.From + arc.Sweep, Math.Abs(arc.Sweep));
        else
        {
            var vertices = curves.Select(c => new Vertex(c.Start, c is ArcCurve a ? Math.Tan(a.Sweep / 4) : 0)).ToList();
            if (!closed) vertices.Add(new(curves[^1].End));
            built = new PolyEntity(vertices, closed);
        }
        return built with { Id = like.Id, Layer = like.Layer, Tags = like.Tags, Source = like.Source };
    }

    /// <summary>A position along a run of curves: the curve's index plus its parameter.</summary>
    private static double Locate(IReadOnlyList<Curve> curves, Pt p)
    {
        var best = Enumerable.Range(0, curves.Count).MinBy(i => curves[i].DistanceTo(p));
        return best + Math.Clamp(curves[best].Param(p), 0, 1);
    }

    private static List<Curve> Between(IReadOnlyList<Curve> curves, double from, double to)
    {
        var parts = new List<Curve>();
        for (var i = (int)from; i < to - 1e-9; i++)
        {
            var a = Math.Max(0, from - i);
            var b = Math.Min(1, to - i);
            if (b - a > 1e-9) parts.Add(curves[i % curves.Count].Part(a, b));
        }
        return parts;
    }

    /// <summary>Removes the piece under <paramref name="pick"/>, up to the nearest crossings on each side.</summary>
    public static List<Entity> Trim(Drawing drawing, Entity target, Pt pick)
    {
        if (PathOf(target, drawing) is not var (curves, closed)) throw new InvalidOperationException("That object cannot be trimmed.");
        var others = drawing.Entities.Where(e => e.Id != target.Id && drawing.Visible(e)).SelectMany(e => e.Curves(drawing)).ToList();
        var n = curves.Count;
        var cuts = Enumerable.Range(0, n)
            .SelectMany(i => others.SelectMany(o => Geo.Intersect(curves[i], o)).Select(p => i + Math.Clamp(curves[i].Param(p), 0, 1)))
            .Where(t => closed || t > 1e-7 && t < n - 1e-7)
            .Order().ToList();
        for (var i = cuts.Count - 1; i > 0; i--)
            if (cuts[i] - cuts[i - 1] < 1e-7) cuts.RemoveAt(i);
        if (cuts.Count < (closed ? 2 : 1)) throw new InvalidOperationException("No crossing to trim at.");
        var at = Locate(curves, pick);
        var kept = new List<List<Curve>>();
        if (closed)
        {
            var below = cuts.LastOrDefault(t => t <= at, cuts[^1] - n);
            var above = cuts.FirstOrDefault(t => t > at, cuts[0] + n);
            var from = above % n;
            var to = (below + n) % n;
            if (to <= from) to += n;
            kept.Add(Between(curves, from, to));
        }
        else
        {
            var below = cuts.LastOrDefault(t => t <= at, 0);
            var above = cuts.FirstOrDefault(t => t > at, n);
            kept.Add(Between(curves, 0, below));
            kept.Add(Between(curves, above, n));
        }
        return kept.Select(part => Build(part, false, target)).OfType<Entity>().ToList();
    }

    /// <summary>Lengthens the end nearer to <paramref name="pick"/> up to the next object it would meet.</summary>
    public static Entity Extend(Drawing drawing, Entity target, Pt pick)
    {
        if (PathOf(target, drawing) is not var (curves, closed) || closed) throw new InvalidOperationException("Pick a line, arc or open polyline.");
        var atStart = pick.DistanceTo(curves[0].Start) < pick.DistanceTo(curves[^1].End);
        var index = atStart ? 0 : curves.Count - 1;
        var curve = curves[index];
        double? best = null;
        foreach (var other in drawing.Entities.Where(e => e.Id != target.Id && drawing.Visible(e)).SelectMany(e => e.Curves(drawing)))
            foreach (var p in Geo.Intersect(curve, other, unbounded: true).Where(p => Geo.On(other, p)))
            {
                var t = curve.Param(p);
                if (curve is ArcCurve arc)
                {
                    // How far round the circle from the end being extended.
                    var span = Math.Abs(arc.Sweep);
                    var turn = Geo.Positive(((p - arc.Center).Angle - arc.From) * Math.Sign(arc.Sweep));
                    if (turn <= span + 1e-9) continue;
                    t = atStart ? (turn - Math.Tau) / span : turn / span;
                }
                if (atStart ? t >= -1e-7 : t <= 1 + 1e-7) continue;
                if (best is null || (atStart ? t > best : t < best)) best = t;
            }
        if (best is not { } end) throw new InvalidOperationException("Nothing to extend to.");
        curves[index] = atStart ? curve.Part(end, 1) : curve.Part(0, end);
        return Build(curves, false, target)!;
    }

    /// <summary>A copy at <paramref name="distance"/> on the side of <paramref name="side"/>.</summary>
    public static Entity Offset(Drawing drawing, Entity source, double distance, Pt side)
    {
        if (source is XLineEntity guide)
        {
            var normal = Pt.Polar(guide.Angle, 1).Left;
            return guide with { Id = 0, At = guide.At + normal * (Pt.Cross(Pt.Polar(guide.Angle, 1), side - guide.At) < 0 ? -distance : distance) };
        }
        if (PathOf(source, drawing) is not var (curves, closed)) throw new InvalidOperationException("That object cannot be offset.");
        var near = curves.MinBy(c => c.DistanceTo(side))!;
        var onLeft = near is ArcCurve arc
            ? side.DistanceTo(arc.Center) < arc.Radius == arc.Sweep > 0
            : Pt.Cross(near.End - near.Start, side - near.Start) > 0;
        var left = onLeft ? distance : -distance;
        var moved = curves.Select(c => c.Offset(left)).OfType<Curve>().ToList();
        if (moved.Count == 0) throw new InvalidOperationException("The offset is larger than the radius.");
        for (var i = 0; i < moved.Count - (closed && moved.Count > 1 ? 0 : 1); i++)
        {
            var j = (i + 1) % moved.Count;
            var corner = (moved[i].End + moved[j].Start) * 0.5;
            if (moved[i].End.DistanceTo(moved[j].Start) <= Geo.Eps) continue;
            var meet = Geo.Intersect(moved[i], moved[j], unbounded: true).OrderBy(p => p.DistanceTo(corner)).Cast<Pt?>().FirstOrDefault();
            if (meet is not { } at) continue;
            moved[i] = moved[i].Part(0, moved[i].Param(at));
            moved[j] = moved[j].Part(moved[j].Param(at), 1);
        }
        return Build(moved, closed, source with { Id = 0, Tags = [] })!;
    }

    /// <summary>Joins two lines with an arc of <paramref name="radius"/>, or meets them in a corner when it is zero.</summary>
    public static (LineEntity First, LineEntity Second, ArcEntity? Arc) Fillet(LineEntity a, Pt pickA, LineEntity b, Pt pickB, double radius)
    {
        var (corner, endA, endB) = Corner(a, pickA, b, pickB);
        var u = (endA - corner).Unit;
        var v = (endB - corner).Unit;
        var angle = Math.Acos(Math.Clamp(Pt.Dot(u, v), -1, 1));
        var run = radius == 0 ? 0 : radius / Math.Tan(angle / 2);
        var first = corner + u * run;
        var second = corner + v * run;
        ArcEntity? arc = null;
        if (radius > 0)
        {
            var centre = corner + (u + v).Unit * (radius / Math.Sin(angle / 2));
            double from = (first - centre).Angle, sweep = Geo.Positive((second - centre).Angle - from);
            if (sweep > Math.PI) (from, sweep) = ((second - centre).Angle, Math.Tau - sweep);
            arc = new ArcEntity(centre, radius, from, sweep) { Layer = a.Layer };
        }
        return (a with { A = first, B = endA }, b with { A = second, B = endB }, arc);
    }

    /// <summary>The point where two lines meet, and the end of each to keep: the side that was picked.</summary>
    public static (Pt Corner, Pt EndA, Pt EndB) Corner(LineEntity a, Pt pickA, LineEntity b, Pt pickB)
    {
        var corner = Geo.Intersect(new Seg(a.A, a.B), new Seg(b.A, b.B), unbounded: true).Cast<Pt?>().FirstOrDefault()
            ?? throw new InvalidOperationException("The lines are parallel.");
        static Pt Keep(LineEntity line, Pt pick, Pt corner)
        {
            var toPick = pick - corner;
            var onSide = new[] { line.A, line.B }.Where(p => Pt.Dot(p - corner, toPick) > 0).ToArray();
            return (onSide.Length > 0 ? onSide : [line.A, line.B]).MaxBy(p => p.DistanceTo(corner));
        }
        return (corner, Keep(a, pickA, corner), Keep(b, pickB, corner));
    }

    /// <summary>Chains lines, arcs and open polylines that share ends into polylines.</summary>
    public static int Join(Drawing drawing, IReadOnlyList<int> ids)
    {
        // An object named twice would be joined to itself and lost.
        var parts = ids.Distinct().Select(drawing.Find).OfType<Entity>()
            .Select(e => (Entity: e, Path: PathOf(e, drawing)))
            .Where(x => x.Path is { Closed: false }).Select(x => (x.Entity, x.Path!.Value.Curves)).ToList();
        static Curve Reverse(Curve c) => c.Part(1, 0);
        var joined = 0;
        while (parts.Count > 0)
        {
            var (first, chain) = parts[0];
            parts.RemoveAt(0);
            var used = new List<int>();
            for (var i = 0; i < parts.Count; i++)
            {
                var next = parts[i].Curves;
                Pt head = chain[0].Start, tail = chain[^1].End, a = next[0].Start, b = next[^1].End;
                bool Same(Pt x, Pt y) => x.DistanceTo(y) <= 1e-4;
                List<Curve> Reversed() => Enumerable.Reverse(next).Select(Reverse).ToList();
                if (Same(tail, a)) chain.AddRange(next);
                else if (Same(tail, b)) chain.AddRange(Reversed());
                else if (Same(head, b)) chain.InsertRange(0, next);
                else if (Same(head, a)) chain.InsertRange(0, Reversed());
                else continue;
                used.Add(parts[i].Entity.Id);
                parts.RemoveAt(i);
                i = -1;
            }
            if (used.Count == 0) continue;
            var closed = chain[0].Start.DistanceTo(chain[^1].End) <= 1e-4;
            drawing.Remove(used);
            drawing.Replace(Build(chain, closed, first)!);
            joined += used.Count;
        }
        return joined;
    }
}
