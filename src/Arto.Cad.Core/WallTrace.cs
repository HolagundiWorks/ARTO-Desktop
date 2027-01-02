namespace Arto.Cad;

/// <summary>
/// Makes walls of the face lines of an imported plan: two parallel lines a wall's thickness apart become one wall on
/// their centre line, pieces in line run on across junctions, and walls that meet are joined. Gaps wider than a
/// junction stay, as the openings they are.
/// </summary>
public static class WallTrace
{
    public const int Most = 4000;

    private sealed class Face(Seg line, Entity of)
    {
        public Seg Line { get; } = line;
        public Entity Of { get; } = of;
        public List<(double From, double To)> Used { get; } = [];
    }

    private sealed class Run(Pt a, Pt b, double thickness, string level)
    {
        public Pt A = a, B = b;
        public double Thickness = thickness;
        public string Level = level;
    }

    /// <returns>How many walls were made and how many lines they were made of.</returns>
    public static (int Walls, int Lines) Trace(Drawing drawing, IReadOnlyCollection<int> ids)
    {
        var mm = 0.001 / drawing.MetresPerUnit;
        double thinnest = 60 * mm, thickest = 450 * mm, junction = 500 * mm, shortest = 100 * mm;
        var faces = drawing.Entities.Where(e => ids.Contains(e.Id) && e is LineEntity or PolyEntity)
            .SelectMany(e => e.Curves(drawing).OfType<Seg>().Where(s => s.Length > Geo.Eps).Select(s => new Face(s, e))).ToList();
        if (faces.Count > Most) throw new InvalidOperationException($"Trace a part at a time: up to {Most} lines.");

        // Every two faces that could be the two sides of one wall, the nearest first.
        var pairs = new List<(double Gap, int One, int Two)>();
        for (var i = 0; i < faces.Count; i++)
            for (var j = i + 1; j < faces.Count; j++)
            {
                var (a, b) = (faces[i].Line, faces[j].Line);
                if (faces[i].Of.Level != faces[j].Of.Level) continue;
                var along = (a.B - a.A).Unit;
                if (Math.Abs(Pt.Cross(along, (b.B - b.A).Unit)) > 0.01) continue;
                var gap = Math.Abs(Pt.Cross(along, b.A - a.A));
                if (gap >= thinnest && gap <= thickest) pairs.Add((gap, i, j));
            }

        var runs = new List<Run>();
        foreach (var (_, one, two) in pairs.OrderBy(p => p.Gap))
        {
            var (first, second) = (faces[one], faces[two]);
            var along = (first.Line.B - first.Line.A).Unit;
            double At(Pt p) => Pt.Dot(p - first.Line.A, along);
            var (s, t) = (At(second.Line.A), At(second.Line.B));
            var free = new List<(double From, double To)> { (Math.Max(0, Math.Min(s, t)), Math.Min(first.Line.Length, Math.Max(s, t))) };
            // The second face measured along itself, to leave out what another wall has taken of it.
            var backwards = t < s;
            double Own(double x) => backwards ? s - x : x - s;
            free = Less(free, first.Used);
            free = Less(free, second.Used.Select(u => backwards ? (s - u.To, s - u.From) : (s + u.From, s + u.To)));
            var side = Pt.Cross(along, second.Line.A - first.Line.A);
            foreach (var (from, to) in free.Where(f => f.To - f.From >= shortest))
            {
                var middle = along.Left * (side / 2);
                runs.Add(new(first.Line.A + along * from + middle, first.Line.A + along * to + middle, Math.Abs(side), first.Of.Level));
                first.Used.Add((from, to));
                second.Used.Add(backwards ? (Own(to), Own(from)) : (Own(from), Own(to)));
            }
        }
        if (runs.Count == 0) return (0, 0);

        Merge(runs, junction, 5 * mm);
        // Walls made before are met as well, and stay as they are.
        var standing = drawing.Entities.OfType<WallEntity>().Where(w => !ids.Contains(w.Id))
            .SelectMany(w => w.Stretches().Select(s => new Run(s.A, s.B, w.Thickness, w.Level))).ToList();
        Join(runs, standing, 30 * mm);
        runs.RemoveAll(r => r.A.DistanceTo(r.B) < shortest);
        var walls = Chains(drawing, runs, mm);

        // What became wall goes; the rest of a line that was only partly used stays.
        var taken = faces.Where(f => f.Used.Count > 0).ToList();
        bool OnFace(Pt p) => taken.Any(f => f.Line.DistanceTo(p) <= 2 * mm);
        var gone = new HashSet<int>();
        var rest = new List<Entity>();
        foreach (var group in faces.GroupBy(f => f.Of.Id))
        {
            // The jamb that closes the end of a wall goes with it.
            bool Jamb(Face f) => f.Used.Count == 0 && f.Line.Length <= junction && OnFace(f.Line.A) && OnFace(f.Line.B);
            if (!group.Any(f => f.Used.Count > 0 || Jamb(f))) continue;
            var of = group.First().Of;
            gone.Add(of.Id);
            foreach (var face in group.Where(f => !Jamb(f)))
            {
                var along = (face.Line.B - face.Line.A).Unit;
                var left = face.Used.Count == 0 ? [(0, face.Line.Length)]
                    : Less([(0, face.Line.Length)], face.Used).Where(p => p.To - p.From > junction).ToList();
                rest.AddRange(left.Select(p => new LineEntity(face.Line.A + along * p.From, face.Line.A + along * p.To)
                    { Layer = of.Layer, Level = of.Level, Source = of.Source }));
            }
        }
        drawing.Remove(gone);
        if (!drawing.Layers.Any(l => l.Name.Equals("A-WALL", StringComparison.OrdinalIgnoreCase)))
            drawing.SetLayer(LayerMap.Standard.First(l => l.Name == "A-WALL"));
        var level = drawing.CurrentLevel;
        try
        {
            foreach (var entity in rest.Concat(walls))
            {
                drawing.CurrentLevel = entity.Level;
                drawing.Add(entity);
            }
        }
        finally { drawing.CurrentLevel = level; }
        return (walls.Count, taken.Count);
    }

    private static List<(double From, double To)> Less(List<(double From, double To)> whole, IEnumerable<(double From, double To)> taken)
    {
        foreach (var (a, b) in taken)
            whole = whole.SelectMany(k => new[] { (k.From, Math.Min(k.To, a)), (Math.Max(k.From, b), k.To) })
                .Where(k => k.Item2 - k.Item1 > Geo.Eps).ToList();
        return whole;
    }

    // Pieces in one line and as thick as each other become one, across the gap a crossing wall leaves.
    private static void Merge(List<Run> runs, double reach, double near)
    {
        for (var changed = true; changed;)
        {
            changed = false;
            for (var i = 0; i < runs.Count; i++)
                for (var j = runs.Count - 1; j > i; j--)
                {
                    var (a, b) = (runs[i], runs[j]);
                    if (a.Level != b.Level || Math.Abs(a.Thickness - b.Thickness) > near) continue;
                    var along = (a.B - a.A).Unit;
                    if (Math.Abs(Pt.Cross(along, b.A - a.A)) > near || Math.Abs(Pt.Cross(along, b.B - a.A)) > near) continue;
                    double At(Pt p) => Pt.Dot(p - a.A, along);
                    double from = Math.Min(At(b.A), At(b.B)), to = Math.Max(At(b.A), At(b.B)), length = a.A.DistanceTo(a.B);
                    if (from - length > reach || -to > reach) continue;
                    (a.A, a.B) = (a.A + along * Math.Min(0, from), a.A + along * Math.Max(length, to));
                    runs.RemoveAt(j);
                    changed = true;
                }
        }
    }

    // Each end that stops short of, or runs past, a crossing wall's centre line is brought to it.
    private static void Join(List<Run> runs, List<Run> standing, double spare)
    {
        foreach (var run in runs)
            foreach (var start in new[] { true, false })
            {
                var (end, other) = start ? (run.A, run.B) : (run.B, run.A);
                var along = (end - other).Unit;
                Pt? best = null;
                foreach (var cross in runs.Concat(standing))
                {
                    if (cross == run || cross.Level != run.Level) continue;
                    var across = (cross.B - cross.A).Unit;
                    var turn = Pt.Cross(along, across);
                    if (Math.Abs(turn) < 0.2) continue;
                    var meet = end + along * (Pt.Cross(cross.A - end, across) / turn);
                    var reach = (cross.Thickness + run.Thickness) / 2 + spare;
                    if (meet.DistanceTo(end) > reach || new Seg(cross.A, cross.B).DistanceTo(meet) > reach) continue;
                    if (best is null || meet.DistanceTo(end) < best.Value.DistanceTo(end)) best = meet;
                }
                if (best is not { } point || point.DistanceTo(other) <= Geo.Eps) continue;
                if (start) run.A = point;
                else run.B = point;
            }
    }

    // Runs of one thickness that meet end to end are one wall, so that their corners are mitred.
    private static List<WallEntity> Chains(Drawing drawing, List<Run> runs, double mm)
    {
        var types = WallTypes.All(drawing);
        var near = 2 * mm;
        var left = new List<Run>(runs);
        var walls = new List<WallEntity>();
        while (left.Count > 0)
        {
            var seed = left[0];
            left.RemoveAt(0);
            var path = new List<Pt> { seed.A, seed.B };
            bool Alike(Run r) => r.Level == seed.Level && Math.Abs(r.Thickness - seed.Thickness) <= 5 * mm;
            for (var forward = 0; forward < 2; forward++)
            {
                while (true)
                {
                    var end = path[^1];
                    // Only where two runs meet: at a junction of three the walls stay apart.
                    var here = left.Where(r => r.A.DistanceTo(end) <= near || r.B.DistanceTo(end) <= near).ToList();
                    if (here.Count != 1 || !Alike(here[0])) break;
                    path.Add(here[0].A.DistanceTo(end) <= near ? here[0].B : here[0].A);
                    left.Remove(here[0]);
                }
                path.Reverse();
            }
            var closed = path.Count > 3 && path[0].DistanceTo(path[^1]) <= near;
            if (closed) path.RemoveAt(path.Count - 1);
            var thickness = seed.Thickness;
            var type = types.Where(t => t.Code is not ("PW" or "CW") && Math.Abs((t.Core + 2 * t.Finish) * mm - thickness) <= 5 * mm)
                .OrderBy(t => t.Finish).ThenBy(t => t.Code.StartsWith("WT", StringComparison.Ordinal) ? 0 : 1).FirstOrDefault();
            var (core, finish) = type is null ? (thickness, 0d) : (type.Core * mm, type.Finish * mm);
            walls.Add(new WallEntity(path, closed, core, finish, type?.Code ?? "") { Layer = "A-WALL", Level = seed.Level });
        }
        return walls;
    }
}
