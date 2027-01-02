namespace Arto.Cad;

public static partial class Commands
{
    private static IEnumerable<Prompt> Polygon(Session s)
    {
        var sides = new Prompt(Ask.Number, "Number of sides <6>");
        yield return sides;
        var n = sides.Entered ? 6 : (int)sides.Value;
        if (n is < 3 or > 360) throw new ArgumentException("A polygon has from 3 to 360 sides.");
        var centre = new Prompt(Ask.Point, "Specify centre");
        yield return centre;
        if (centre.Entered) yield break;
        var how = new Prompt(Ask.Word, "Radius is to the <Inscribed: corners>", "Inscribed", "Circumscribed");
        yield return how;
        var round = how.Keyword == "Circumscribed";
        PolyEntity Shape(Pt to)
        {
            var (radius, turn) = (centre.Point.DistanceTo(to), (to - centre.Point).Angle);
            // To the middle of a side, the corners lie further out and half a step round.
            if (round) (radius, turn) = (radius / Math.Cos(Math.PI / n), turn + Math.PI / n);
            return new(Enumerable.Range(0, n).Select(i => new Vertex(centre.Point + Pt.Polar(turn + i * Math.Tau / n, radius))).ToArray(), true);
        }
        var size = new Prompt(Ask.Distance, "Specify radius") { From = centre.Point, Preview = p => [Shape(p)] };
        yield return size;
        if (size.Entered || size.Value <= 0) yield break;
        // A typed radius gives a level lower side.
        Add(s, Shape(size.Point != default ? size.Point : centre.Point + Pt.Polar(-Math.PI / 2 + (round ? 0 : Math.PI / n), size.Value)));
    }

    /// <summary>A smooth curve through the points, kept as a fine polyline.</summary>
    private static IEnumerable<Prompt> Spline(Session s)
    {
        var points = new List<Pt>();
        static PolyEntity Through(IReadOnlyList<Pt> p)
        {
            const int Steps = 12;
            var made = new List<Vertex> { new(p[0]) };
            for (var i = 0; i + 1 < p.Count; i++)
            {
                Pt a = p[Math.Max(i - 1, 0)], b = p[i], c = p[i + 1], d = p[Math.Min(i + 2, p.Count - 1)];
                for (var k = 1; k <= Steps; k++)
                {
                    double t = (double)k / Steps, t2 = t * t, t3 = t2 * t;
                    made.Add(new((b * 2 + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * t2 + (b * 3 - a - c * 3 + d) * t3) * 0.5));
                }
            }
            return new(made, false);
        }
        while (true)
        {
            var next = new Prompt(Ask.Point, points.Count == 0 ? "Specify first point" : "Specify next point")
            {
                From = points.Count > 0 ? points[^1] : null, Preview = points.Count == 0 ? null : p => [Through([.. points, p])]
            };
            yield return next;
            if (next.Entered) break;
            points.Add(next.Point);
        }
        if (points.Count > 1) Add(s, Through(points));
    }

    private static IEnumerable<Prompt> Donut(Session s)
    {
        var inner = new Prompt(Ask.Distance, "Inside diameter");
        yield return inner;
        var outer = new Prompt(Ask.Distance, "Outside diameter");
        yield return outer;
        if (outer.Entered || outer.Value <= 0 || inner.Value >= outer.Value) throw new ArgumentException("The outside must be wider than the inside.");
        while (true)
        {
            var at = new Prompt(Ask.Point, "Specify centre");
            yield return at;
            if (at.Entered) yield break;
            // Round the outside and back round the inside, so that the fill leaves the hole.
            IEnumerable<Pt> Ring(double r, int way) => Enumerable.Range(0, 49).Select(i => at.Point + Pt.Polar(way * i * Math.Tau / 48, r));
            var outline = Ring(outer.Value / 2, 1).Concat(inner.Value > 0 ? Ring(inner.Value / 2, -1) : []).ToArray();
            Add(s, new HatchEntity(outline, "FILL", outer.Value / 4, 0));
        }
    }

    /// <summary>A revision cloud round a rectangle.</summary>
    private static IEnumerable<Prompt> RevisionCloud(Session s)
    {
        var first = new Prompt(Ask.Point, "Specify first corner");
        yield return first;
        if (first.Entered) yield break;
        PolyEntity Cloud(Pt to)
        {
            var (a, c) = (first.Point, to);
            // Counter-clockwise, so that every arc bulges outward.
            var (l, r, b, t) = (Math.Min(a.X, c.X), Math.Max(a.X, c.X), Math.Min(a.Y, c.Y), Math.Max(a.Y, c.Y));
            Pt[] corners = [new(l, b), new(r, b), new(r, t), new(l, t)];
            var arc = Math.Max(s.Drawing.TextHeight * 3, Math.Max(r - l, t - b) / 40);
            var made = new List<Vertex>();
            for (var i = 0; i < 4; i++)
            {
                var (from, side) = (corners[i], corners[(i + 1) % 4] - corners[i]);
                var count = Math.Max(1, (int)Math.Round(side.Length / arc));
                for (var k = 0; k < count; k++) made.Add(new(from + side * ((double)k / count), 0.5));
            }
            return new(made, true);
        }
        var other = new Prompt(Ask.Point, "Specify opposite corner") { From = first.Point, Offsets = true, Preview = p => [Cloud(p)] };
        yield return other;
        if (!other.Entered) Add(s, Cloud(other.Point));
    }

    private static List<Curve> PathCurves(Session s, Entity entity, out bool closed)
    {
        if (Edit.PathOf(entity, s.Drawing) is not var (curves, isClosed)) throw new InvalidOperationException("Pick a line, arc, circle or polyline.");
        closed = isClosed;
        return curves;
    }

    // How far along a path the point nearest to p is.
    private static double Station(IReadOnlyList<Curve> curves, Pt p)
    {
        var (best, at, before) = (double.MaxValue, 0.0, 0.0);
        foreach (var curve in curves)
        {
            var t = Math.Clamp(curve.Param(p), 0, 1);
            var away = curve.At(t).DistanceTo(p);
            if (away < best) (best, at) = (away, before + t * curve.Length);
            before += curve.Length;
        }
        return at;
    }

    private static List<Curve> Stretch(IReadOnlyList<Curve> curves, double from, double to)
    {
        var made = new List<Curve>();
        var before = 0.0;
        foreach (var curve in curves)
        {
            var (a, b) = (Math.Max(0, (from - before) / curve.Length), Math.Min(1, (to - before) / curve.Length));
            if (b - a > 1e-9) made.Add(curve.Part(a, b));
            before += curve.Length;
        }
        return made;
    }

    private static IEnumerable<Prompt> Break(Session s)
    {
        var pick = new Prompt(Ask.Object, "Select object at the first break point");
        yield return pick;
        if (pick.Entered || pick.Object is null) yield break;
        var second = new Prompt(Ask.Point, "Specify second break point");
        yield return second;
        if (second.Entered) yield break;
        var target = pick.Object;
        var curves = PathCurves(s, target, out var closed);
        double length = curves.Sum(c => c.Length), a = Station(curves, pick.Point), b = Station(curves, second.Point);
        List<List<Curve>> kept;
        // Round a closed shape the piece from the first point to the second goes, counted the way it was drawn.
        if (closed) kept = [b > a ? [.. Stretch(curves, b, length), .. Stretch(curves, 0, a)] : Stretch(curves, b, a)];
        else kept = [Stretch(curves, 0, Math.Min(a, b)), Stretch(curves, Math.Max(a, b), length)];
        var pieces = kept.Where(k => k.Count > 0).Select(k => Edit.Build(k, false, target)!).ToList();
        if (pieces.Count == 0) { s.Drawing.Remove([target.Id]); yield break; }
        s.Drawing.Replace(pieces[0] with { Id = target.Id });
        foreach (var extra in pieces.Skip(1)) s.Drawing.Add(extra with { Id = 0 });
    }

    private static IEnumerable<Prompt> Lengthen(Session s)
    {
        var by = new Prompt(Ask.Distance, "Length to add (negative takes away)");
        yield return by;
        if (by.Entered) yield break;
        while (true)
        {
            var pick = new Prompt(Ask.Object, "Select near the end to change");
            yield return pick;
            if (pick.Entered || pick.Object is null) yield break;
            switch (pick.Object)
            {
                case LineEntity line:
                    var far = pick.Point.DistanceTo(line.B) < pick.Point.DistanceTo(line.A);
                    var (end, other) = far ? (line.B, line.A) : (line.A, line.B);
                    if (end.DistanceTo(other) + by.Value <= Geo.Eps) { s.Say("That would leave nothing."); continue; }
                    var moved = end + (end - other).Unit * by.Value;
                    s.Drawing.Replace(far ? line with { B = moved } : line with { A = moved });
                    break;
                case ArcEntity arc:
                    var change = by.Value / arc.Radius;
                    if (arc.Sweep + change <= 1e-9 || arc.Sweep + change >= Math.Tau) { s.Say("That is more than the arc can take."); continue; }
                    var first = pick.Point.DistanceTo(arc.Center + Pt.Polar(arc.From, arc.Radius))
                        < pick.Point.DistanceTo(arc.Center + Pt.Polar(arc.From + arc.Sweep, arc.Radius));
                    s.Drawing.Replace(arc with { From = first ? arc.From - change : arc.From, Sweep = arc.Sweep + change });
                    break;
                default:
                    s.Say("Pick a line or an arc.");
                    break;
            }
        }
    }

    private static IEnumerable<Prompt> Align(Session s)
    {
        var objects = Objects();
        yield return objects;
        var chosen = Chosen(s, objects);
        if (chosen.Count == 0) yield break;
        var points = new List<Pt>();
        foreach (var message in new[] { "First source point", "First destination point", "Second source point <move only>", "Second destination point" })
        {
            var next = new Prompt(Ask.Point, message);
            yield return next;
            if (next.Entered) break;
            points.Add(next.Point);
        }
        if (points.Count < 2) yield break;
        var steps = new List<Xf> { Xf.Move(points[1] - points[0]) };
        if (points.Count == 4)
        {
            var (from, to) = (points[2] - points[0], points[3] - points[1]);
            if (from.Length < Geo.Eps || to.Length < Geo.Eps) throw new ArgumentException("The second points must differ from the first.");
            steps.Add(Xf.Rotate(points[1], to.Angle - from.Angle));
            var fit = new Prompt(Ask.Word, "Scale to fit? <No>", "Yes", "No");
            yield return fit;
            if (fit.Keyword == "Yes") steps.Add(Xf.Scale(points[1], to.Length / from.Length));
        }
        foreach (var entity in chosen) s.Drawing.Replace(steps.Aggregate(entity, (e, x) => e.Apply(x)));
    }

    private static IEnumerable<Prompt> Pedit(Session s)
    {
        var pick = new Prompt(Ask.Object, "Select polyline, line or arc");
        yield return pick;
        if (pick.Entered || pick.Object is null) yield break;
        var id = pick.Object.Id;
        while (s.Drawing.Find(id) is { } target)
        {
            var what = new Prompt(Ask.Word, "Polyline option <done>", "Close", "Open", "Reverse", "Join");
            yield return what;
            if (what.Entered) yield break;
            var curves = PathCurves(s, target, out var closed);
            if (what.Keyword is "Close" or "Open")
                s.Drawing.Replace(Edit.Build(curves, what.Keyword == "Close", target)! with { Id = id });
            else if (what.Keyword == "Reverse")
            {
                curves.Reverse();
                s.Drawing.Replace(Edit.Build(curves.Select(c => c.Part(1, 0)).ToList(), closed, target)! with { Id = id });
            }
            else
            {
                var more = Objects();
                yield return more;
                if (Edit.Join(s.Drawing, [id, .. more.Ids]) == 0) s.Say("Nothing there meets the ends.");
                else yield break;
            }
        }
    }

    private static IEnumerable<Prompt> Divide(Session s)
    {
        var pick = new Prompt(Ask.Object, "Select object to divide");
        yield return pick;
        if (pick.Entered || pick.Object is null) yield break;
        var count = new Prompt(Ask.Number, "Number of parts");
        yield return count;
        var n = (int)count.Value;
        if (count.Entered || n is < 2 or > 1000) throw new ArgumentException("Divide into 2 to 1000 parts.");
        var curves = PathCurves(s, pick.Object, out var closed);
        var length = curves.Sum(c => c.Length);
        // A short mark across the object at each division.
        for (var i = closed ? 0 : 1; i < n; i++)
        {
            var station = length * i / n;
            var piece = Stretch(curves, Math.Max(0, station - length * 1e-4), Math.Min(length, station + length * 1e-4))[0];
            var way = (piece.End - piece.Start).Unit.Left * s.Drawing.TextHeight;
            var at = closed && i == 0 ? curves[0].Start : piece.At(0.5);
            Add(s, new LineEntity(at - way, at + way));
        }
    }

    private static IEnumerable<Prompt> Group(Session s)
    {
        var objects = Objects();
        yield return objects;
        var chosen = Chosen(s, objects);
        if (chosen.Count < 2) yield break;
        var name = s.Drawing.FreeGroup();
        foreach (var entity in chosen) s.Drawing.Replace(entity with { Group = name });
        s.Say($"Group {name} of {chosen.Count} objects. UNGROUP parts it.");
    }

    private static IEnumerable<Prompt> Ungroup(Session s)
    {
        var objects = Objects();
        yield return objects;
        var names = Chosen(s, objects).Select(e => e.Group).Where(g => g.Length > 0).ToHashSet();
        foreach (var entity in s.Drawing.Entities.Where(e => names.Contains(e.Group)).ToArray()) s.Drawing.Replace(entity with { Group = "" });
        s.Say($"{names.Count} group(s) parted.");
    }

    private static IEnumerable<Prompt> QuickSelect(Session s)
    {
        var what = new Prompt(Ask.Text, "Object type (LINE, TEXT, INSERT…) or layer name") { Rest = true };
        yield return what;
        if (what.Entered) yield break;
        var found = s.Drawing.Entities.Where(s.Drawing.Editable)
            .Where(e => e.Kind.Equals(what.Text, StringComparison.OrdinalIgnoreCase) || e.Layer.Equals(what.Text, StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Id).ToList();
        s.SelectAfter(found);
        s.Say($"{found.Count} selected.");
    }

    private static IEnumerable<Prompt> Find(Session s)
    {
        var find = new Prompt(Ask.Text, "Text to find") { Rest = !s.Scripting };
        yield return find;
        if (find.Entered) yield break;
        bool Has(string text) => text.Contains(find.Text, StringComparison.OrdinalIgnoreCase);
        var found = s.Drawing.Entities.Where(s.Drawing.Editable).Where(e => TextEdit.Fields(s.Drawing, e.Id).Any(f => Has(f.Value)))
            .Select(e => e.Id).ToList();
        s.Say($"{found.Count} object(s) say {find.Text}.");
        if (found.Count == 0) yield break;
        var with = new Prompt(Ask.Text, "Replace with <only select them>") { Rest = !s.Scripting };
        yield return with;
        if (with.Entered) { s.SelectAfter(found); yield break; }
        foreach (var id in found)
            foreach (var label in TextEdit.Fields(s.Drawing, id).Where(f => Has(f.Value)).Select(f => f.Label).ToList())
            {
                var field = TextEdit.Fields(s.Drawing, id).First(f => f.Label == label);
                field.Set!(s.Drawing, field.Value.Replace(find.Text, with.Text, StringComparison.OrdinalIgnoreCase));
            }
    }

    private static IEnumerable<Prompt> Purge(Session s)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Use(IEnumerable<Entity> entities)
        {
            foreach (var insert in entities.OfType<InsertEntity>())
                if (used.Add(insert.Block) && s.Drawing.Blocks.TryGetValue(insert.Block, out var block)) Use(block.Entities);
        }
        Use(s.Drawing.Entities);
        // The other states of a dynamic block in use stay, to be chosen later.
        var families = used.Select(n => DynamicBlocks.Parse(n)?.Block).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unused = s.Drawing.Blocks.Keys.Where(n => !used.Contains(n) && !(DynamicBlocks.Parse(n) is { } v && families.Contains(v.Block))).ToList();
        foreach (var name in unused) s.Drawing.Blocks.Remove(name);
        // The standard layers are there to be drawn on.
        var empty = s.Drawing.Layers.Select(l => l.Name).Where(name => !LayerMap.IsStandard(name) && name != s.Drawing.CurrentLayer
            && !s.Drawing.Entities.Concat(s.Drawing.Blocks.Values.SelectMany(b => b.Entities))
                .Any(e => e.Layer.Equals(name, StringComparison.OrdinalIgnoreCase))).ToList();
        foreach (var name in empty) s.Drawing.RemoveLayer(name);
        if (unused.Count > 0) s.Drawing.Changed();
        s.Say($"Removed {unused.Count} unused block(s) and {empty.Count} empty layer(s).");
        yield break;
    }

    private static IEnumerable<Prompt> DimContinue(Session s) => DimOn(s, false);
    private static IEnumerable<Prompt> DimBaseline(Session s) => DimOn(s, true);

    private static IEnumerable<Prompt> DimOn(Session s, bool baseline)
    {
        var last = s.Drawing.Entities.OfType<DimEntity>().LastOrDefault(s.Drawing.Editable)
            ?? throw new InvalidOperationException("Draw one dimension first, with DIM.");
        while (true)
        {
            DimEntity Next(Pt to)
            {
                var (foot, _, along) = last.Frame();
                // A baseline dimension sits a line further out from the objects than the one before.
                var away = foot - last.A;
                away = away.Length < Geo.Eps ? along.Left : away.Unit;
                return last with
                {
                    Id = 0, Override = "", A = baseline ? last.A : last.B, B = to,
                    Line = baseline ? last.Line + away * (last.Height * 2) : last.Line
                };
            }
            var point = new Prompt(Ask.Point, "Specify next extension line origin") { Preview = p => [Next(p)] };
            yield return point;
            if (point.Entered) yield break;
            last = (DimEntity)s.Drawing.Add(Next(point.Point));
        }
    }

    private static IEnumerable<Prompt> DimStyle(Session s)
    {
        var mark = new Prompt(Ask.Word, "Dimension ends", "Tick", "Arrow", "Dot");
        yield return mark;
        var height = new Prompt(Ask.Distance, $"Text height <{s.Drawing.Format(s.Drawing.TextHeight)}>");
        yield return height;
        if (!height.Entered && height.Value > 0) s.Drawing.TextHeight = height.Value;
        foreach (var dim in s.Drawing.Entities.OfType<DimEntity>().Where(s.Drawing.Editable).ToArray())
            s.Drawing.Replace(dim with { Ends = mark.Entered ? dim.Ends : mark.Keyword!, Height = height.Entered ? dim.Height : height.Value });
        if (!mark.Entered) s.Drawing.DimEnds = mark.Keyword!;
        s.Drawing.Changed();
    }

    private static IEnumerable<Prompt> BlockEdit(Session s)
    {
        if (s.EditingBlock is not null) throw new InvalidOperationException("Close the block being edited first, with BCLOSE.");
        var pick = new Prompt(Ask.Object, "Select a block to edit");
        yield return pick;
        if (pick.Entered || pick.Object is null) yield break;
        s.OpenBlock(pick.Object as InsertEntity ?? throw new ArgumentException("That is not a block."));
    }

    private static IEnumerable<Prompt> BlockClose(Session s)
    {
        if (s.EditingBlock is null) throw new InvalidOperationException("No block is being edited.");
        var keep = new Prompt(Ask.Word, "Keep the changes? <Save>", "Save", "Discard");
        yield return keep;
        s.CloseBlock(keep.Keyword != "Discard");
    }
}
