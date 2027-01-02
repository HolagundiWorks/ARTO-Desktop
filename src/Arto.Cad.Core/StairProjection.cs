namespace Arto.Cad;

/// <summary>Projects the individual treads, rather than the developed detail, onto a building view.</summary>
internal static class StairProjection
{
    internal readonly record struct Edge(Pt Left, Pt Right);

    // Edges run across the flight, looking up. A landing occupies the interval between flights.
    internal static IEnumerable<Edge> Edges(Stair s)
    {
        var (w, x, y) = (s.Width, s.FirstRun, s.Across);
        for (var i = 0; i < s.First; i++)
            yield return new(new(i * s.Going, w), new(i * s.Going, 0));
        if (!s.Two) yield break;
        foreach (var (inner, outer) in s.WinderLines()) yield return new(inner, outer);
        for (var i = 0; i < s.Second; i++)
            yield return s.Returns
                ? new(new(x - i * s.Going, y - w), new(x - i * s.Going, y))
                : new(new(x + s.Landing - w, w + i * s.Going), new(x + s.Landing, w + i * s.Going));
    }

    internal static IEnumerable<(double A, double B)> Draw(Drawing drawing, Design.Placed plan, Seg line, Pt across,
        double floor, Pt at, bool cut, string cutLayer, string seenLayer, List<Entity> made)
    {
        if (plan.Anchor is not PolyEntity { Vertices.Count: > 1 } outline) yield break;
        var s = Stair.Of(plan.Answers);
        var origin = outline.Vertices[0].P;
        var along = (outline.Vertices[1].P - origin).Unit;
        var hand = plan.Answers["TUrn"] == "Right" ? -1 : 1;
        var scale = 0.001 / drawing.MetresPerUnit;
        var axis = (line.B - line.A).Unit;
        Pt Project(Pt p)
        {
            var delta = origin - line.A + (along * p.X + along.Left * (p.Y * hand)) * scale;
            return new(Pt.Dot(delta, axis), Pt.Dot(delta, across));
        }
        var edges = Edges(s).Select(e => new Edge(Project(e.Left), Project(e.Right))).ToList();
        var rail = plan.Answers["RType"] == "None" ? 0 : plan.Answers.Number("RAiling") * scale;
        var sides = plan.Answers["RAilSides"];
        void Line(double x, double z, double y, double h, string layer)
        {
            var a = at + new Pt(x, floor + z);
            var b = at + new Pt(y, floor + h);
            if (a.DistanceTo(b) > Geo.Eps) made.Add(new LineEntity(a, b) { Layer = layer });
        }
        for (var i = 1; i < edges.Count; i++)
        {
            var (a, b) = (edges[i - 1], edges[i]);
            var points = new[] { a.Left, a.Right, b.Right, b.Left };
            var stations = new List<double>();
            for (var j = 0; j < points.Length; j++)
            {
                var p = points[j];
                var q = points[(j + 1) % points.Length];
                if (Math.Abs(p.Y) <= Geo.Eps || !cut && p.Y > 0) stations.Add(p.X);
                if (p.Y * q.Y < 0) stations.Add(p.X + (q.X - p.X) * p.Y / (p.Y - q.Y));
            }
            if (stations.Count == 0) continue;
            var (lo, hi) = (Math.Max(0, stations.Min()), Math.Min(line.Length, stations.Max()));
            if (hi - lo <= Geo.Eps) continue;
            var landing = s.Two && s.Winders == 0 && i == s.First;
            var z = i * s.Riser * scale;
            var depth = (landing ? s.Slab : s.Folded ? s.Waist : s.Waist / Math.Cos(s.Pitch)) * scale;
            var layer = cut ? cutLayer : seenLayer;
            Line(lo, z, hi, z, layer);
            var forward = a.Left.X + a.Right.X <= b.Left.X + b.Right.X;
            var (from, to) = forward ? (lo, hi) : (hi, lo);
            var acrossFlight = Math.Abs(a.Left.X + a.Right.X - b.Left.X - b.Right.X) <= Geo.Eps;
            var rise = acrossFlight ? 0 : s.Riser * scale;
            if (!acrossFlight && (!cut || a.Left.Y * a.Right.Y <= 0))
                Line(from, z - rise, from, z, layer);
            if (i == edges.Count - 1 && !acrossFlight && (!cut || b.Left.Y * b.Right.Y <= 0))
                Line(to, z, to, s.Rise * scale, layer);
            var under = z - depth;
            Line(from, under - (landing || s.Folded ? 0 : rise), to, under, layer);
            if (s.Folded && !landing) Line(from, under - rise, from, under, layer);
            if (rail > 0)
            {
                void Rail(Pt p, Pt q)
                {
                    if (Math.Max(p.Y, q.Y) < -Geo.Eps) return;
                    var start = Math.Clamp(p.X, 0, line.Length);
                    var end = Math.Clamp(q.X, 0, line.Length);
                    if (Math.Abs(end - start) <= Geo.Eps) return;
                    var endHeight = z + rail + (landing ? 0 : s.Riser * scale);
                    Line(start, z + rail, end, endHeight, seenLayer);
                    if (plan.Answers["RType"] == "Horizontal")
                        for (var n = 1; n < 4; n++)
                            Line(start, z + rail * n / 4, end, endHeight - rail * (4 - n) / 4, seenLayer);
                    if (plan.Answers["RType"] is "Glass" or "Solid")
                        Line(start, z + rail - 50 * scale, end, endHeight - 50 * scale, seenLayer);
                    if (plan.Answers["RType"] == "Balusters") Line(start, z, start, z + rail, seenLayer);
                }
                if (sides != "Right") Rail(a.Left, b.Left);
                if (sides != "Left") Rail(a.Right, b.Right);
            }
            yield return (lo, hi);
        }
    }
}
