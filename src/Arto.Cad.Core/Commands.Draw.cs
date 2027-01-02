namespace Arto.Cad;

public static partial class Commands
{
    // Plain shapes go on the current layer. Rooms and building parts keep the layer their command chose.
    private static T Add<T>(Session s, T entity) where T : Entity =>
        (T)s.Drawing.Add(entity is RoomEntity or ElementEntity ? entity : entity with { Layer = "" });

    private static IEnumerable<Prompt> Line(Session s)
    {
        var first = new Prompt(Ask.Point, "Specify first point");
        yield return first;
        if (first.Entered) yield break;
        var points = new List<Pt> { first.Point };
        var made = new List<int>();
        while (true)
        {
            var from = points[^1];
            var next = new Prompt(Ask.Point, "Specify next point", "Close", "Undo")
            {
                From = from, Preview = p => [new LineEntity(from, p)]
            };
            yield return next;
            if (next.Entered) yield break;
            if (next.Keyword == "Undo")
            {
                if (made.Count == 0) continue;
                s.Drawing.Remove([made[^1]]);
                made.RemoveAt(made.Count - 1);
                points.RemoveAt(points.Count - 1);
                continue;
            }
            if (next.Keyword == "Close")
            {
                if (made.Count > 1) Add(s, new LineEntity(from, points[0]));
                yield break;
            }
            if (next.Point.DistanceTo(from) <= Geo.Eps) continue;
            made.Add(Add(s, new LineEntity(from, next.Point)).Id);
            points.Add(next.Point);
        }
    }

    private static IEnumerable<Prompt> Polyline(Session s)
    {
        var first = new Prompt(Ask.Point, "Specify start point");
        yield return first;
        if (first.Entered) yield break;
        var vertices = new List<Vertex> { new(first.Point) };
        var arc = false;
        PolyEntity? drawn = null;
        // The direction a tangent arc leaves the last point in.
        Pt Tangent()
        {
            if (vertices.Count < 2) return new(1, 0);
            var (a, bulge) = vertices[^2];
            var chord = vertices[^1].P - a;
            return Pt.Polar(chord.Angle + 2 * Math.Atan(bulge), 1);
        }
        double Bulge(Pt to)
        {
            var chord = to - vertices[^1].P;
            var tangent = Tangent();
            var angle = Math.Atan2(Pt.Cross(tangent, chord), Pt.Dot(tangent, chord));
            return Math.Abs(angle) > Math.PI - 1e-6 ? 0 : Math.Tan(angle / 2);
        }
        void Show(bool closed)
        {
            if (vertices.Count < 2)
            {
                if (drawn is not null) s.Drawing.Remove([drawn.Id]);
                drawn = null;
                return;
            }
            var poly = new PolyEntity([.. vertices], closed);
            if (drawn is null) drawn = Add(s, poly);
            else s.Drawing.Replace(drawn = poly with { Id = drawn.Id, Layer = drawn.Layer });
        }
        while (true)
        {
            var from = vertices[^1].P;
            var next = new Prompt(Ask.Point, arc ? "Specify arc end point" : "Specify next point", arc ? "Line" : "Arc", "Close", "Undo")
            {
                From = from,
                Preview = p => [new PolyEntity([new(from, arc ? Bulge(p) : 0), new(p)], false)]
            };
            yield return next;
            if (next.Entered) yield break;
            switch (next.Keyword)
            {
                case "Arc": arc = true; continue;
                case "Line": arc = false; continue;
                case "Undo":
                    if (vertices.Count > 1)
                    {
                        vertices.RemoveAt(vertices.Count - 1);
                        vertices[^1] = vertices[^1] with { Bulge = 0 };
                        Show(false);
                    }
                    continue;
                case "Close":
                    if (vertices.Count < 2) continue;
                    if (arc) vertices[^1] = vertices[^1] with { Bulge = Bulge(vertices[0].P) };
                    Show(true);
                    yield break;
            }
            if (next.Point.DistanceTo(from) <= Geo.Eps) continue;
            vertices[^1] = vertices[^1] with { Bulge = arc ? Bulge(next.Point) : 0 };
            vertices.Add(new(next.Point));
            Show(false);
        }
    }

    private static PolyEntity Box(Pt a, Pt b) =>
        new([new(a), new(new(b.X, a.Y)), new(b), new(new(a.X, b.Y))], true);

    private static IEnumerable<Prompt> CircleCommand(Session s)
    {
        var centre = new Prompt(Ask.Point, "Specify centre point");
        yield return centre;
        if (centre.Entered) yield break;
        var radius = new Prompt(Ask.Distance, "Specify radius", "Diameter")
        {
            From = centre.Point, Preview = p => [new CircleEntity(centre.Point, centre.Point.DistanceTo(p))]
        };
        yield return radius;
        var value = radius.Value;
        if (radius.Keyword == "Diameter")
        {
            var diameter = new Prompt(Ask.Distance, "Specify diameter") { From = centre.Point };
            yield return diameter;
            value = diameter.Value / 2;
        }
        if (value > 0) Add(s, new CircleEntity(centre.Point, value));
    }

    private static IEnumerable<Prompt> Arc(Session s)
    {
        var a = new Prompt(Ask.Point, "Specify start point of arc");
        yield return a;
        if (a.Entered) yield break;
        var b = new Prompt(Ask.Point, "Specify second point on arc") { From = a.Point, Preview = p => [new LineEntity(a.Point, p)] };
        yield return b;
        if (b.Entered) yield break;
        ArcEntity? Through(Pt end) => Geo.Circle3(a.Point, b.Point, end) is { } c
            ? new ArcEntity(c.Center, c.Radius, c.Sweep > 0 ? c.From : c.From + c.Sweep, Math.Abs(c.Sweep)) : null;
        var end = new Prompt(Ask.Point, "Specify end point of arc")
        {
            From = b.Point, Preview = p => Through(p) is { } shown ? [shown] : []
        };
        yield return end;
        if (end.Entered) yield break;
        Add(s, Through(end.Point) ?? throw new ArgumentException("Those three points are in line."));
    }

    private static IEnumerable<Prompt> Ellipse(Session s)
    {
        var first = new Prompt(Ask.Point, "Specify axis end point", "Center");
        yield return first;
        if (first.Entered) yield break;
        Pt centre, end;
        if (first.Keyword == "Center")
        {
            var middle = new Prompt(Ask.Point, "Specify centre");
            yield return middle;
            if (middle.Entered) yield break;
            var axis = new Prompt(Ask.Point, "Specify axis end point") { From = middle.Point, Preview = p => [new LineEntity(middle.Point, p)] };
            yield return axis;
            if (axis.Entered) yield break;
            (centre, end) = (middle.Point, axis.Point);
        }
        else
        {
            var other = new Prompt(Ask.Point, "Specify other end of the axis") { From = first.Point, Preview = p => [new LineEntity(first.Point, p)] };
            yield return other;
            if (other.Entered) yield break;
            (centre, end) = ((first.Point + other.Point) * 0.5, other.Point);
        }
        var major = end - centre;
        if (major.Length <= Geo.Eps) throw new ArgumentException("An ellipse needs an axis with a length.");
        var half = new Prompt(Ask.Distance, "Specify half length of the other axis")
        {
            From = centre, Preview = p => [new EllipseEntity(centre, major, centre.DistanceTo(p) / major.Length)]
        };
        yield return half;
        if (half.Entered) yield break;
        if (half.Value <= 0) throw new ArgumentException("The other axis needs a length.");
        Add(s, new EllipseEntity(centre, major, half.Value / major.Length));
    }

    private static IEnumerable<Prompt> Text(Session s)
    {
        var at = new Prompt(Ask.Point, "Specify start point of text");
        yield return at;
        if (at.Entered) yield break;
        var height = new Prompt(Ask.Distance, $"Specify height <{s.Drawing.Format(s.Drawing.TextHeight)}>") { From = at.Point };
        yield return height;
        if (!height.Entered && height.Value > 0) { s.Drawing.TextHeight = height.Value; }
        var angle = new Prompt(Ask.Number, "Specify rotation angle <0>");
        yield return angle;
        var y = at.Point;
        while (true)
        {
            var text = new Prompt(Ask.Text, "Enter text") { Rest = true };
            yield return text;
            if (text.Entered) yield break;
            var rotation = angle.Value * Math.PI / 180;
            Add(s, new TextEntity(y, s.Drawing.TextHeight, rotation, text.Text));
            y += Pt.Polar(rotation, 1).Left * (-s.Drawing.TextHeight * 1.6);
        }
    }

    /// <summary>The usual layer for a kind of writing, or the current one when the drawing has no such layer.</summary>
    private static string LayerFor(Session s, string name) => s.Drawing.Layers.Any(l => l.Name == name) ? name : s.Drawing.CurrentLayer;

    private static IEnumerable<Prompt> MText(Session s)
    {
        var corner = new Prompt(Ask.Point, "Specify first corner");
        yield return corner;
        if (corner.Entered) yield break;
        var size = new Prompt(Ask.Distance, "Specify width or opposite corner <no wrap>") { From = corner.Point, Preview = p => [Box(corner.Point, p)] };
        yield return size;
        var width = size.Entered ? 0 : size.Point != default ? Math.Abs(size.Point.X - corner.Point.X) : Math.Max(0, size.Value);
        // A box dragged the other way still starts at its top left corner.
        var at = size.Point != default ? new Pt(Math.Min(corner.Point.X, size.Point.X), Math.Max(corner.Point.Y, size.Point.Y)) : corner.Point;
        var typed = new List<string>();
        Entity? drawn = null;
        while (true)
        {
            var line = new Prompt(Ask.Text, "Enter text (Enter on an empty line ends)") { Rest = true };
            yield return line;
            if (line.Entered) yield break;
            typed.Add(line.Text.Replace(@"\P", "\n"));
            var text = new MTextEntity(at, s.Drawing.TextHeight, 0, width, string.Join('\n', typed));
            // Each line shows as it is entered.
            if (drawn is null) drawn = s.Drawing.Add(text with { Layer = LayerFor(s, "A-ANNO-TEXT") });
            else s.Drawing.Replace(drawn = text with { Id = drawn.Id, Layer = drawn.Layer });
        }
    }

    private static IEnumerable<Prompt> RadialDimension(Session s, bool diameter)
    {
        var pick = new Prompt(Ask.Object, "Select a circle or arc");
        yield return pick;
        if (pick.Entered) yield break;
        var (centre, radius) = pick.Object switch
        {
            CircleEntity c => (c.Center, c.Radius),
            ArcEntity a => (a.Center, a.Radius),
            _ => throw new ArgumentException("Select a circle or arc.")
        };
        RadialDimEntity Make(Pt line) => new(centre, radius, line, diameter, s.Drawing.TextHeight) { Layer = LayerFor(s, "A-ANNO-DIMS") };
        var at = new Prompt(Ask.Point, "Specify where to write the value") { Preview = p => [Make(p)] };
        yield return at;
        if (at.Entered) yield break;
        var made = (RadialDimEntity)s.Drawing.Add(Make(at.Point));
        s.Say($"Dimension text = {s.Drawing.Format(made.Value)}");
    }

    private static IEnumerable<Prompt> AngleDimension(Session s)
    {
        var first = new Prompt(Ask.Object, "Select first line", "Vertex");
        yield return first;
        if (first.Entered) yield break;
        Pt centre, a, b;
        if (first.Keyword == "Vertex")
        {
            var vertex = new Prompt(Ask.Point, "Specify angle vertex");
            yield return vertex;
            if (vertex.Entered) yield break;
            var one = new Prompt(Ask.Point, "Specify first angle end point") { From = vertex.Point, Preview = p => [new LineEntity(vertex.Point, p)] };
            yield return one;
            if (one.Entered) yield break;
            var two = new Prompt(Ask.Point, "Specify second angle end point") { From = vertex.Point, Preview = p => [new LineEntity(vertex.Point, p)] };
            yield return two;
            if (two.Entered) yield break;
            (centre, a, b) = (vertex.Point, one.Point, two.Point);
        }
        else
        {
            var second = new Prompt(Ask.Object, "Select second line");
            yield return second;
            if (second.Entered) yield break;
            if (first.Object is not LineEntity one || second.Object is not LineEntity two || one.Id == two.Id)
                throw new ArgumentException("Select two different lines.");
            (centre, a, b) = Edit.Corner(one, first.Point, two, second.Point);
        }
        if (centre.DistanceTo(a) <= Geo.Eps || centre.DistanceTo(b) <= Geo.Eps) throw new ArgumentException("The angle needs two directions.");
        AngleDimEntity Make(Pt line) => new(centre, a, b, line, s.Drawing.TextHeight) { Layer = LayerFor(s, "A-ANNO-DIMS") };
        var at = new Prompt(Ask.Point, "Specify dimension arc location") { Preview = p => centre.DistanceTo(p) > Geo.Eps ? [Make(p)] : [] };
        yield return at;
        if (at.Entered) yield break;
        if (centre.DistanceTo(at.Point) <= Geo.Eps) throw new ArgumentException("Place the arc away from the vertex.");
        var made = (AngleDimEntity)s.Drawing.Add(Make(at.Point));
        s.Say(FormattableString.Invariant($"Dimension text = {made.Degrees:0.##}°"));
    }

    private static IEnumerable<Prompt> Leader(Session s)
    {
        var tip = new Prompt(Ask.Point, "Specify arrow point");
        yield return tip;
        if (tip.Entered) yield break;
        var points = new List<Pt> { tip.Point };
        LeaderEntity Make(IEnumerable<Pt> path, string text) => new([.. path], text, s.Drawing.TextHeight) { Layer = LayerFor(s, "A-ANNO-TEXT") };
        while (true)
        {
            var next = new Prompt(Ask.Point, points.Count == 1 ? "Specify next point" : "Specify next point <text>")
            {
                From = points[^1], Preview = p => [Make(points.Append(p), "")]
            };
            yield return next;
            if (next.Entered) break;
            if (next.Point.DistanceTo(points[^1]) > Geo.Eps) points.Add(next.Point);
        }
        if (points.Count < 2) yield break;
        var typed = new List<string>();
        LeaderEntity? drawn = null;
        while (true)
        {
            var line = new Prompt(Ask.Text, "Enter text (Enter on an empty line ends)") { Rest = true };
            yield return line;
            if (line.Entered) break;
            typed.Add(line.Text.Replace(@"\P", "\n"));
            var made = Make(points, string.Join('\n', typed));
            if (drawn is null) drawn = (LeaderEntity)s.Drawing.Add(made);
            else s.Drawing.Replace(drawn = made with { Id = drawn.Id, Layer = drawn.Layer });
        }
        // An arrow without a note.
        if (drawn is null) s.Drawing.Add(Make(points, ""));
    }

    private static IEnumerable<Prompt> Dimension(Session s, bool aligned)
    {
        var a = new Prompt(Ask.Point, "Specify first extension line origin");
        yield return a;
        if (a.Entered) yield break;
        var b = new Prompt(Ask.Point, "Specify second extension line origin") { From = a.Point, Preview = p => [new LineEntity(a.Point, p)] };
        yield return b;
        if (b.Entered) yield break;
        DimEntity Make(Pt line)
        {
            var middle = (a.Point + b.Point) * 0.5;
            // As in AutoCAD: pull the line up or down for a horizontal dimension, sideways for a vertical one.
            var mode = aligned ? "A" : Math.Abs(line.Y - middle.Y) * Math.Abs(b.Point.X - a.Point.X)
                >= Math.Abs(line.X - middle.X) * Math.Abs(b.Point.Y - a.Point.Y) ? "H" : "V";
            return new DimEntity(a.Point, b.Point, line, mode, s.Drawing.TextHeight)
            {
                Layer = s.Drawing.CurrentLayer, Ends = s.Drawing.Entities.OfType<DimEntity>().LastOrDefault()?.Ends ?? s.Drawing.DimEnds
            };
        }
        var line = new Prompt(Ask.Point, "Specify dimension line location") { Preview = p => [Make(p)] };
        yield return line;
        if (line.Entered) yield break;
        var made = Make(line.Point);
        var layer = s.Drawing.Layers.Any(l => l.Name == "A-ANNO-DIMS") ? "A-ANNO-DIMS" : s.Drawing.CurrentLayer;
        s.Drawing.Add(made with { Layer = layer });
        s.Say($"Dimension text = {s.Drawing.Format(made.Value)}");
    }

    private static IEnumerable<Prompt> Hatch(Session s)
    {
        var pattern = new Prompt(Ask.Word, "Pattern <ANSI31>", HatchEntity.Patterns);
        yield return pattern;
        var name = pattern.Entered ? "ANSI31" : pattern.Keyword;
        // Grids and bricks are sized to the material, not to the text.
        var usual = name switch { "NET" => 0.6, "BRICK" => 0.075, _ => 0 } / s.Drawing.MetresPerUnit;
        if (usual == 0) usual = s.Drawing.TextHeight / 2;
        var spacing = new Prompt(Ask.Distance, $"Spacing <{s.Drawing.Format(usual)}>");
        yield return spacing;
        var gap = spacing.Entered ? usual : spacing.Value;
        if (gap <= 0) throw new ArgumentException("Spacing must be greater than zero.");
        var layer = s.Drawing.Layers.Any(l => l.Name == "A-ANNO-PATT") ? "A-ANNO-PATT" : s.Drawing.CurrentLayer;
        void Fill(IReadOnlyList<Pt> outline) => s.Drawing.Add(new HatchEntity(outline, name, gap, 0) { Layer = layer });
        while (true)
        {
            var point = new Prompt(Ask.Point, "Pick a point inside a region", "Select");
            yield return point;
            if (point.Entered) yield break;
            if (point.Keyword != "Select")
            {
                if (Boundary.Find(s.Drawing, point.Point) is { } found) Fill(found);
                else s.Say("No closed region around that point.");
                continue;
            }
            var objects = new Prompt(Ask.Objects, "Select closed objects");
            yield return objects;
            var made = 0;
            foreach (var entity in objects.Ids.Select(s.Drawing.Find).OfType<Entity>())
            {
                if (Edit.PathOf(entity, s.Drawing) is not (var curves, true)) continue;
                var outline = Geo.Flatten(curves);
                outline.RemoveAt(outline.Count - 1);
                Fill(outline);
                made++;
            }
            s.Say(made > 0 ? $"{made} hatched" : "Select closed polylines or circles.");
            yield break;
        }
    }

    private static IEnumerable<Prompt> Distance(Session s)
    {
        var a = new Prompt(Ask.Point, "Specify first point");
        yield return a;
        if (a.Entered) yield break;
        var b = new Prompt(Ask.Point, "Specify second point") { From = a.Point, Preview = p => [new LineEntity(a.Point, p)] };
        yield return b;
        if (b.Entered) yield break;
        var d = b.Point - a.Point;
        s.Say($"Distance = {s.Drawing.Format(d.Length)}, angle = {Geo.Positive(d.Angle) * 180 / Math.PI:0.##}°, " +
            $"ΔX = {s.Drawing.Format(d.X)}, ΔY = {s.Drawing.Format(d.Y)}");
    }

    private static string AreaText(Session s, double area, double perimeter) =>
        $"Area = {area * s.Drawing.MetresPerUnit * s.Drawing.MetresPerUnit:0.00} m² " +
        $"({area * s.Drawing.MetresPerUnit * s.Drawing.MetresPerUnit / 0.09290304:0.00} sq ft), perimeter = {perimeter * s.Drawing.MetresPerUnit:0.000} m";

    private static IEnumerable<Prompt> AreaCommand(Session s)
    {
        var points = new List<Pt>();
        while (true)
        {
            var next = new Prompt(Ask.Point, points.Count == 0 ? "Specify first corner" : "Specify next corner",
                points.Count == 0 ? ["Object"] : [])
            {
                From = points.Count > 0 ? points[^1] : null,
                Preview = points.Count > 0 ? p => [new PolyEntity([.. points.Append(p).Select(q => new Vertex(q))], true)] : null
            };
            yield return next;
            if (next.Keyword == "Object")
            {
                var pick = new Prompt(Ask.Object, "Select a closed object");
                yield return pick;
                if (pick.Entered) yield break;
                if (Edit.PathOf(pick.Object!, s.Drawing) is not (var curves, true))
                    throw new ArgumentException("Select a closed polyline or circle.");
                s.Say(AreaText(s, Geo.Area(curves), curves.Sum(c => c.Length)));
                yield break;
            }
            if (next.Entered) break;
            points.Add(next.Point);
        }
        if (points.Count < 3) yield break;
        var outline = new PolyEntity(points.Select(p => new Vertex(p)).ToArray(), true).Edges().ToList();
        s.Say(AreaText(s, Geo.Area(outline), outline.Sum(c => c.Length)));
    }

    private static IEnumerable<Prompt> RoomTag(Session s)
    {
        var pick = new Prompt(Ask.Object, "Select the room's closed outline");
        yield return pick;
        if (pick.Entered) yield break;
        if (Edit.PathOf(pick.Object!, s.Drawing) is not (var curves, true))
            throw new ArgumentException("Select a closed polyline or circle.");
        var name = new Prompt(Ask.Text, "Room name") { Rest = true };
        yield return name;
        if (name.Entered) yield break;
        var points = Geo.Flatten(curves);
        var middle = new Pt((points.Min(p => p.X) + points.Max(p => p.X)) / 2, (points.Min(p => p.Y) + points.Max(p => p.Y)) / 2);
        var area = Geo.Area(curves) * s.Drawing.MetresPerUnit * s.Drawing.MetresPerUnit;
        var layer = s.Drawing.Layers.Any(l => l.Name == "A-ANNO-TEXT") ? "A-ANNO-TEXT" : s.Drawing.CurrentLayer;
        var height = s.Drawing.TextHeight;
        s.Drawing.Add(new TextEntity(middle, height, 0, name.Text.ToUpperInvariant(), 1) { Layer = layer });
        s.Drawing.Add(new TextEntity(middle - new Pt(0, height * 1.5), height * 0.8, 0, $"{area:0.00} m²", 1) { Layer = layer });
    }
}
