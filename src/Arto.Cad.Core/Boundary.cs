namespace Arto.Cad;

/// <summary>
/// The smallest closed region around a point, bounded by lines, polylines, arcs and circles, which need not be joined into
/// one object. Shapes standing free inside the region (islands) are cut out of it: each is joined to the outline by a cut of no
/// width, walked there and back, so that filling and measuring treat the result as one outline.
/// </summary>
public static class Boundary
{
    private const int MaxSegments = 6000;

    /// <summary>
    /// The room around a point. Once walls are made, only walls and columns bound it, so a bed or a wardrobe in it does not
    /// take its floor away. Where they do not close it, or a plan is still lines, whatever is drawn does.
    /// </summary>
    public static List<Pt>? Room(Drawing drawing, Pt inside) =>
        (drawing.Entities.Any(e => e is WallEntity && drawing.Visible(e))
            ? Find(drawing, inside, e => e.Layer.StartsWith("A-WALL", StringComparison.OrdinalIgnoreCase) || Junctions.IsColumn(e)) : null)
        ?? Find(drawing, inside);

    public static List<Pt>? Find(Drawing drawing, Pt inside) => Find(drawing, inside, _ => true);

    private static List<Pt>? Find(Drawing drawing, Pt inside, Func<Entity, bool> bounds)
    {
        var source = drawing.Entities.Where(e => e is LineEntity or PolyEntity or ArcEntity or CircleEntity && drawing.Visible(e) && bounds(e))
            .SelectMany(e =>
            {
                var points = Geo.Flatten(e.Curves(drawing));
                return points.Zip(points.Skip(1), (a, b) => new Seg(a, b));
            })
            // Walls close their rooms across doorways, so their faces are taken uncut.
            .Concat(drawing.Entities.OfType<WallEntity>().Where(drawing.Visible).SelectMany(w => w.Faces(drawing, false)).Select(f => f.Line))
            .Where(s => s.Length > Geo.Eps).ToList();
        if (source.Count > MaxSegments) throw new InvalidOperationException("Too many lines to find a boundary; select a closed outline instead.");

        // Ends this close are one point: a hundredth of a millimetre.
        var near = 0.00001 / drawing.MetresPerUnit;
        var nodes = new List<Pt>();
        var cells = new Dictionary<(long, long), List<int>>();
        int Node(Pt p)
        {
            var (x, y) = ((long)Math.Floor(p.X / (near * 2)), (long)Math.Floor(p.Y / (near * 2)));
            for (var dx = -1; dx <= 1; dx++)
                for (var dy = -1; dy <= 1; dy++)
                    if (cells.TryGetValue((x + dx, y + dy), out var found))
                        foreach (var i in found)
                            if (nodes[i].DistanceTo(p) <= near) return i;
            nodes.Add(p);
            if (!cells.TryGetValue((x, y), out var list)) cells[(x, y)] = list = [];
            list.Add(nodes.Count - 1);
            return nodes.Count - 1;
        }

        var edges = new Dictionary<int, HashSet<int>>();
        var reaches = source.Select(s => Reach.Around([s.A, s.B], near)).ToArray();
        for (var at = 0; at < source.Count; at++)
        {
            var segment = source[at];
            var cuts = new List<double> { 0, 1 };
            var slack = near / segment.Length;
            for (var against = 0; against < source.Count; against++)
            {
                // Lines that are nowhere near one another cannot meet.
                if (against == at || !reaches[at].Touches(reaches[against])) continue;
                var other = source[against];
                // Crossings, and ends of other lines that touch this one.
                foreach (var p in Geo.Intersect(segment, other, unbounded: true).Append(other.A).Append(other.B))
                {
                    var t = segment.Param(p);
                    if (t > -slack && t < 1 + slack && segment.At(Math.Clamp(t, 0, 1)).DistanceTo(p) <= near && other.DistanceTo(p) <= near)
                        cuts.Add(Math.Clamp(t, 0, 1));
                }
            }
            cuts.Sort();
            var last = Node(segment.A);
            foreach (var t in cuts.Skip(1))
            {
                var next = Node(segment.At(t));
                if (next == last) continue;
                (edges.TryGetValue(last, out var from) ? from : edges[last] = []).Add(next);
                (edges.TryGetValue(next, out var back) ? back : edges[next] = []).Add(last);
                last = next;
            }
        }

        var around = edges.ToDictionary(e => e.Key, e => e.Value.OrderBy(v => (nodes[v] - nodes[e.Key]).Angle).ToList());
        var walked = new HashSet<(int, int)>();
        List<Pt>? best = null;
        var smallest = double.MaxValue;
        var home = -1;
        // The outsides of the separate groups of lines, which may stand inside the chosen face.
        var outsides = new List<(int Group, List<Pt> Outline)>();
        var group = Groups(edges);
        foreach (var (start, targets) in around)
            foreach (var target in targets)
            {
                if (walked.Contains((start, target))) continue;
                var face = new List<int>();
                var (u, v) = (start, target);
                while (walked.Add((u, v)))
                {
                    face.Add(u);
                    var list = around[v];
                    var w = list[(list.IndexOf(u) - 1 + list.Count) % list.Count];
                    (u, v) = (v, w);
                }
                Unspike(face);
                if (face.Count < 3) continue;
                var outline = face.Select(i => nodes[i]).ToList();
                var area = 0.0;
                for (var i = 0; i < outline.Count; i++) area += Pt.Cross(outline[i] - inside, outline[(i + 1) % outline.Count] - inside);
                // Inner faces run counter-clockwise; the outside runs the other way.
                if (area > 0 && area < smallest && Geo.Inside(outline, inside)) (best, smallest, home) = (outline, area, group[face[0]]);
                else if (area < 0) outsides.Add((group[face[0]], outline));
            }
        return best is null ? null : CutOut(best, outsides.Where(o => o.Group != home && Geo.Inside(best, o.Outline[0])).Select(o => o.Outline).ToList());
    }

    private static List<Pt> CutOut(List<Pt> outline, List<List<Pt>> islands)
    {
        // An island within another island belongs to that one, not to this region.
        foreach (var island in islands.Where(i => !islands.Any(o => o != i && Geo.Inside(o, i[0]))))
        {
            var (at, from, _) = Enumerable.Range(0, outline.Count)
                .SelectMany(i => Enumerable.Range(0, island.Count).Select(j => (i, j, outline[i].DistanceTo(island[j]))))
                .MinBy(c => c.Item3);
            outline = [.. outline[..(at + 1)], .. island[from..], .. island[..(from + 1)], .. outline[at..]];
        }
        return outline;
    }

    private static Dictionary<int, int> Groups(Dictionary<int, HashSet<int>> edges)
    {
        var group = new Dictionary<int, int>();
        foreach (var start in edges.Keys)
        {
            var open = new Stack<int>([start]);
            while (open.TryPop(out var node))
                if (group.TryAdd(node, start))
                    foreach (var next in edges[node]) open.Push(next);
        }
        return group;
    }

    /// <summary>Takes out lines that stick into a face and go nowhere.</summary>
    private static void Unspike(List<int> face)
    {
        for (var i = 0; face.Count > 2 && i < face.Count; i++)
        {
            var next = (i + 1) % face.Count;
            var after = (i + 2) % face.Count;
            if (face[i] != face[after]) continue;
            foreach (var index in new[] { next, after }.OrderDescending()) face.RemoveAt(index);
            i = -1;
        }
    }
}
