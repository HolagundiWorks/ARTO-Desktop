using System.Globalization;

namespace Arto.Cad;

public static partial class Commands
{
    /// <summary>The kinds of annotation symbol, as typed after ANNOTATE.</summary>
    public static readonly IReadOnlyList<string> Annotations =
    [
        "Viewmark", "Elevation", "Callout", "Section", "Level", "Spot", "North", "Needle", "Room", "Title", "Bar",
        "Slope", "Steps", "Fall", "Break", "DoorTag", "WindowTag", "Detail", "Enlarge", "Notes", "Access", "Roof"
    ];

    /// <summary>
    /// Symbols of a working drawing. Each is placed as one block, sized from the text height, so that it moves and
    /// erases as one.
    /// </summary>
    private static IEnumerable<Prompt> Annotate(Session s)
    {
        var pick = new Prompt(Ask.Word, "Annotation", [.. Annotations]);
        yield return pick;
        if (pick.Entered) yield break;
        var kind = pick.Keyword;
        var u = s.Drawing.TextHeight;
        const double Quarter = Math.PI / 2;

        Prompt At(string message) => new(Ask.Point, message);
        Prompt Words(string message, string usual) => new(Ask.Text, usual.Length > 0 ? $"{message} <{usual}>" : message) { Rest = !s.Scripting };
        static string Or(Prompt asked, string usual) => asked.Entered || asked.Text.Length == 0 ? usual : asked.Text;
        // A click places the symbol with its usual writing, which is then changed in Properties. A script gives its own.
        var typed = s.Scripting;
        // The way from a point to the one picked, or up.
        static Pt Toward(Pt from, Prompt picked) => picked.Entered || picked.Point.DistanceTo(from) < 1e-9 ? new Pt(0, 1) : (picked.Point - from).Unit;
        static double Readable(double angle)
        {
            while (angle > Math.PI / 2 + 1e-9) angle -= Math.PI;
            while (angle <= -Math.PI / 2 + 1e-9) angle += Math.PI;
            return angle;
        }

        // Writing centred on a height, rather than standing on it.
        static Entity Write(Pt at, double height, string text, double angle = 0, bool centred = true) =>
            new TextEntity(at - Pt.Polar(angle, 1).Left * (height * 0.36), height, angle, text, centred ? 1 : 0) { Layer = "0" };
        static Entity Line(Pt a, Pt b) => new LineEntity(a, b) { Layer = "0" };
        static Entity Ring(Pt centre, double radius) => new CircleEntity(centre, radius) { Layer = "0" };
        static Entity Shape(params Pt[] points) => new PolyEntity(points.Select(p => new Vertex(p)).ToArray(), true) { Layer = "0" };
        Entity Fill(params Pt[] points) => new HatchEntity(points, "FILL", u / 4, 0) { Layer = "0" };
        static Entity On(Entity entity, string layer) => entity with { Layer = layer };

        void Place(Pt anchor, List<Entity> parts, string layer = "A-ANNO-SYMB")
        {
            var standard = LayerMap.Standard.First(l => l.Name == layer);
            EnsureLayer(s, standard.Name, standard.Color, standard.LineType);
            foreach (var used in parts.Select(p => p.Layer).Where(l => l != "0").Distinct())
            {
                var also = LayerMap.Standard.First(l => l.Name == used);
                EnsureLayer(s, also.Name, also.Color, also.LineType);
            }
            var n = 1;
            while (s.Drawing.Blocks.ContainsKey($"ANNO-{kind}-{n}")) n++;
            s.Drawing.Blocks[$"ANNO-{kind}-{n}"] = new(anchor, parts.Select((e, i) => e with { Id = -i - 1 }).ToArray());
            s.Drawing.Add(new InsertEntity($"ANNO-{kind}-{n}", anchor) { Layer = layer });
        }

        // An isosceles triangle pointing the way the view looks.
        Pt[] Pointer(Pt centre, Pt way) => [centre + way.Left * (2 * u) - way * (1.3 * u), centre + way * (1.3 * u), centre - way.Left * (2 * u) - way * (1.3 * u)];
        IEnumerable<Entity> Arrow(Pt from, Pt to)
        {
            var way = (to - from).Unit;
            return [Line(from, to), Fill(to, to - way * u + way.Left * (0.3 * u), to - way * u - way.Left * (0.3 * u))];
        }

        while (true)
        {
            switch (kind)
            {
                case "Viewmark" or "Elevation":
                {
                    var at = At("Specify where the mark stands");
                    yield return at;
                    if (at.Entered) yield break;
                    var toward = new Prompt(Ask.Point, "Specify the way it looks <up>") { From = at.Point };
                    yield return toward;
                    var label = Words("Letter", "A");
                    if (typed) yield return label;
                    var (p, way) = (at.Point, Toward(at.Point, toward));
                    var parts = new List<Entity> { Shape(Pointer(p, way)) };
                    if (kind == "Viewmark") parts.Add(Write(p - way * (0.35 * u), u, Or(label, "A")));
                    else
                    {
                        var turn = Math.Abs(way.X) > Math.Abs(way.Y) ? Quarter : 0;
                        parts.Add(Write(p - way * (2.3 * u), u, $"ELEV. {Or(label, "A")}", turn));
                    }
                    Place(p, parts);
                    break;
                }
                case "Callout":
                {
                    var at = At("Specify the centre of the bubble");
                    yield return at;
                    if (at.Entered) yield break;
                    var toward = new Prompt(Ask.Point, "Specify the way it looks <up>") { From = at.Point };
                    yield return toward;
                    var number = Words("Section number", "1");
                    if (typed) yield return number;
                    var sheet = Words("Sheet number", "A-01");
                    if (typed) yield return sheet;
                    var (p, way, r) = (at.Point, Toward(at.Point, toward), 1.8 * u);
                    var side = way.Left;
                    // The black between the circle and the point of the square around it.
                    var black = new List<Pt> { p + side * (r * Math.Sqrt(2)), p + way * (r * Math.Sqrt(2)), p - side * (r * Math.Sqrt(2)) };
                    for (var i = 0; i <= 16; i++)
                    {
                        var a = Math.PI * i / 16;
                        black.Add(p - side * (r * Math.Cos(a)) + way * (r * Math.Sin(a)));
                    }
                    Place(p, [Fill([.. black]), Ring(p, r), Line(p - new Pt(r, 0), p + new Pt(r, 0)),
                        Write(p + new Pt(0, r * 0.45), u * 0.9, Or(number, "1")), Write(p - new Pt(0, r * 0.45), u * 0.7, Or(sheet, "A-01"))]);
                    break;
                }
                case "Section":
                {
                    var first = At("Specify the start of the section line");
                    yield return first;
                    if (first.Entered) yield break;
                    var second = new Prompt(Ask.Point, "Specify the end") { From = first.Point };
                    yield return second;
                    if (second.Entered || second.Point.DistanceTo(first.Point) < 1e-9) yield break;
                    var look = At("Pick the side the section looks to");
                    yield return look;
                    var label = Words("Letter", "A");
                    if (typed) yield return label;
                    var (a, b) = (first.Point, second.Point);
                    var along = (b - a).Unit;
                    var way = !look.Entered && Pt.Cross(along, look.Point - a) < 0 ? along.Left * -1 : along.Left;
                    var parts = new List<Entity> { On(Line(a, b), "A-ANNO-SECT") };
                    foreach (var centre in new[] { a + along * (2 * u) + way * (1.8 * u), b - along * (2 * u) + way * (1.8 * u) })
                    {
                        parts.Add(Shape(Pointer(centre, way)));
                        parts.Add(Write(centre - way * (0.35 * u), u, Or(label, "A")));
                    }
                    Place(a, parts);
                    break;
                }
                case "Level" or "Spot":
                {
                    var at = At("Pick the point to mark");
                    yield return at;
                    if (at.Entered) yield break;
                    var floor = s.Drawing.Levels.FirstOrDefault(l => l.Name.Equals(s.Drawing.CurrentLevel, StringComparison.OrdinalIgnoreCase))?.Elevation ?? 0;
                    var usual = Elevation(s.Drawing, floor);
                    var value = Words("Level", usual);
                    if (typed) yield return value;
                    var p = at.Point;
                    var words = Or(value, usual);
                    if (kind == "Level")
                    {
                        var top = p + new Pt(0, 1.2 * u);
                        Place(p, [Shape(p, top - new Pt(u, 0), top + new Pt(u, 0)), Fill(p, top - new Pt(u, 0), top),
                            Line(top + new Pt(u, 0), top + new Pt(6 * u, 0)), Write(top + new Pt(1.5 * u, 0.8 * u), u, words, 0, false)]);
                    }
                    else
                    {
                        Pt[] Quadrant(double from) => [p, .. Enumerable.Range(0, 9).Select(i => p + Pt.Polar(from + Quarter * i / 8, u))];
                        Place(p, [Ring(p, u), Fill(Quadrant(0)), Fill(Quadrant(Math.PI)), Line(p - new Pt(u, 0), p + new Pt(6 * u, 0)),
                            Line(p - new Pt(0, u), p + new Pt(0, u)), Write(p + new Pt(1.5 * u, 0.8 * u), u, words, 0, false)]);
                    }
                    break;
                }
                case "North" or "Needle":
                {
                    var at = At("Specify the centre of the north point");
                    yield return at;
                    if (at.Entered) yield break;
                    var toward = new Prompt(Ask.Point, "Specify north <the drawing's north>") { From = at.Point };
                    yield return toward;
                    var (p, way) = (at.Point, toward.Entered ? North.Way(s.Drawing) : Toward(at.Point, toward));
                    var side = way.Left;
                    if (kind == "North")
                    {
                        var r = 4 * u;
                        Place(p, [Ring(p, r), Fill(p + way * r, p - way * (0.64 * r) + side * (0.77 * r), p, p - way * (0.64 * r) - side * (0.77 * r)),
                            Write(p + way * (r + u), u, "N")]);
                    }
                    else
                    {
                        var (tip, notch) = (p + way * (5 * u), p - way * (2 * u));
                        var (left, right) = (p - way * (4 * u) + side * (2 * u), p - way * (4 * u) - side * (2 * u));
                        Place(p, [Shape(tip, left, notch, right), Fill(tip, notch, right), Write(tip + way * u, u, "N")]);
                    }
                    break;
                }
                case "Room":
                {
                    var at = At("Pick a point inside the room");
                    yield return at;
                    if (at.Entered) yield break;
                    var name = Words("Room name", "ROOM");
                    if (typed) yield return name;
                    var p = at.Point;
                    var found = Boundary.Room(s.Drawing, p) is { } outline
                        ? $"{Math.Abs(outline.Select((v, i) => Pt.Cross(v, outline[(i + 1) % outline.Count])).Sum()) / 2 * s.Drawing.MetresPerUnit * s.Drawing.MetresPerUnit:0.00} m²"
                        : "";
                    var area = Words("Area", found);
                    if (typed) yield return area;
                    var parts = new List<Entity> { Write(p, u, Or(name, "ROOM").ToUpperInvariant()) };
                    if (Or(area, found) is { Length: > 0 } size) parts.Add(Write(p - new Pt(0, 1.5 * u), 0.8 * u, size));
                    Place(p, parts);
                    break;
                }
                case "Title" or "Bar":
                {
                    var at = At("Specify where the drawing title starts");
                    yield return at;
                    if (at.Entered) yield break;
                    var number = Words("Drawing number", "01");
                    if (typed) yield return number;
                    var name = Words("Drawing name", "PLAN");
                    if (typed) yield return name;
                    var scale = Words("Scale", "1:100");
                    if (typed) yield return scale;
                    var (p, title, under) = (at.Point, Or(name, "PLAN").ToUpperInvariant(), $"SCALE: {Or(scale, "1:100")}");
                    var width = Math.Max(title.Length * 1.05 * u, under.Length * 0.75 * u) + 2 * u;
                    if (kind == "Title")
                    {
                        var r = 2.2 * u;
                        Place(p, [Ring(p, r), Write(p, 1.3 * u, Or(number, "01")), Line(p + new Pt(r, 0), p + new Pt(r + width, 0)),
                            Write(p + new Pt(r + u, u), 1.3 * u, title, 0, false), Write(p + new Pt(r + u, -u), u, under, 0, false)]);
                    }
                    else
                        Place(p, [Write(p, 1.8 * u, Or(number, "01")), Line(p + new Pt(2 * u, -1.8 * u), p + new Pt(2 * u, 1.8 * u)),
                            Write(p + new Pt(3 * u, 0.8 * u), 1.3 * u, title, 0, false), Write(p + new Pt(3 * u, -u), u, under, 0, false)]);
                    break;
                }
                case "Slope" or "Steps" or "Fall":
                {
                    var first = At("Specify the start of the arrow");
                    yield return first;
                    if (first.Entered) yield break;
                    var second = new Prompt(Ask.Point, "Specify the end") { From = first.Point };
                    yield return second;
                    if (second.Entered || second.Point.DistanceTo(first.Point) < 1e-9) yield break;
                    var usual = kind == "Slope" ? "i=8.33%" : kind == "Fall" ? "i=0.50%" : "3";
                    var words = Words(kind == "Steps" ? "Number of steps" : "Slope", usual);
                    if (typed) yield return words;
                    var (a, b) = (first.Point, second.Point);
                    var way = (b - a).Unit;
                    var turn = Readable(way.Angle);
                    var up = Pt.Polar(turn, 1).Left;
                    var parts = new List<Entity>(Arrow(a, b));
                    if (kind != "Fall")
                    {
                        parts.Add(Ring(a - way * (0.35 * u), 0.35 * u));
                        parts.Add(Write(a - way * (1.6 * u), u, "S"));
                    }
                    if (kind == "Steps")
                    {
                        var count = int.TryParse(Or(words, usual), CultureInfo.InvariantCulture, out var given) ? Math.Clamp(given, 1, 100) : 3;
                        for (var i = 0; i < count; i++)
                            parts.Add(Write(a + way * (a.DistanceTo(b) * (i + 0.5) / count) - up * u, 0.8 * u, (i + 1).ToString(CultureInfo.InvariantCulture), turn));
                    }
                    else parts.Add(Write((a + b) * 0.5 + up * u, u, Or(words, usual), turn));
                    Place(a, parts);
                    break;
                }
                case "Break":
                {
                    var first = At("Specify the start of the break line");
                    yield return first;
                    if (first.Entered) yield break;
                    var second = new Prompt(Ask.Point, "Specify the end") { From = first.Point };
                    yield return second;
                    if (second.Entered || second.Point.DistanceTo(first.Point) < 1e-9) yield break;
                    var (a, b) = (first.Point, second.Point);
                    var (along, middle) = ((b - a).Unit, (a + b) * 0.5);
                    Pt[] path = [a, middle - along * u, middle - along * (0.4 * u) + along.Left * (2.5 * u),
                        middle + along * (0.4 * u) - along.Left * (2.5 * u), middle + along * u, b];
                    Place(a, [new PolyEntity(path.Select(p => new Vertex(p)).ToArray(), false) { Layer = "0" }]);
                    break;
                }
                case "DoorTag" or "WindowTag":
                {
                    var at = At("Specify the centre of the tag");
                    yield return at;
                    if (at.Entered) yield break;
                    var usual = (kind == "DoorTag" ? "D" : "W")
                        + (s.Drawing.Entities.OfType<InsertEntity>().Count(i => i.Block.StartsWith($"ANNO-{kind}-", StringComparison.Ordinal)) + 1)
                        .ToString(CultureInfo.InvariantCulture);
                    var mark = Words("Mark", usual);
                    if (typed) yield return mark;
                    Place(at.Point, [Ring(at.Point, 1.6 * u), Write(at.Point, u, Or(mark, usual))]);
                    break;
                }
                case "Detail":
                {
                    var corner = At("Specify a corner of the part to detail");
                    yield return corner;
                    if (corner.Entered) yield break;
                    var other = new Prompt(Ask.Point, "Specify the opposite corner") { From = corner.Point, Preview = p => [Box(corner.Point, p)] };
                    yield return other;
                    if (other.Entered) yield break;
                    var tag = At("Specify where the detail mark stands");
                    yield return tag;
                    if (tag.Entered) yield break;
                    var number = Words("Detail number", "01");
                    if (typed) yield return number;
                    var (a, b, t, r) = (corner.Point, other.Point, tag.Point, 2.6 * u);
                    var near = new Pt(Math.Clamp(t.X, Math.Min(a.X, b.X), Math.Max(a.X, b.X)), Math.Clamp(t.Y, Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y)));
                    var parts = new List<Entity>
                    {
                        On(Shape(a, new(b.X, a.Y), b, new(a.X, b.Y)), "A-ANNO-NOTE"), Ring(t, r), Line(t - new Pt(r, 0), t + new Pt(r, 0)),
                        Write(t + new Pt(0, r * 0.45), u, "DET."), Write(t - new Pt(0, r * 0.45), u, Or(number, "01"))
                    };
                    if (near.DistanceTo(t) > r) parts.Add(Line(near, t + (near - t).Unit * r));
                    Place(t, parts);
                    break;
                }
                case "Enlarge":
                {
                    var first = At("Specify the centre of the part to enlarge");
                    yield return first;
                    if (first.Entered) yield break;
                    var small = new Prompt(Ask.Distance, "Specify its radius") { From = first.Point };
                    yield return small;
                    var second = At("Specify the centre of the enlargement");
                    yield return second;
                    var large = new Prompt(Ask.Distance, "Specify its radius") { From = second.Point };
                    yield return large;
                    var (a, b, r, q) = (first.Point, second.Point, Math.Abs(small.Value), Math.Abs(large.Value));
                    if (r <= 0 || q <= 0 || second.Entered) yield break;
                    var parts = new List<Entity> { Ring(a, r), Ring(b, q) };
                    var apart = a.DistanceTo(b);
                    if (apart > Math.Abs(r - q))
                    {
                        // The lines that touch both circles on the outside.
                        var lean = Math.Acos((r - q) / apart);
                        foreach (var angle in new[] { (b - a).Angle + lean, (b - a).Angle - lean })
                            parts.Add(Line(a + Pt.Polar(angle, r), b + Pt.Polar(angle, q)));
                    }
                    Place(a, parts, "A-ANNO-NOTE");
                    break;
                }
                case "Notes":
                {
                    var at = At("Specify the top left of the notes");
                    yield return at;
                    if (at.Entered) yield break;
                    var lines = new List<string> { "NOTE:" };
                    while (true)
                    {
                        var line = Words("Enter a note (Enter on an empty line ends)", "");
                        yield return line;
                        if (line.Entered) break;
                        lines.Add(line.Text);
                    }
                    var p = at.Point;
                    var width = lines.Max(l => l.Length) * 0.7 * u + 2 * u;
                    var parts = lines.Select((l, i) => Write(p + new Pt(u, -u * (1.5 + i * 1.6)), u, l, 0, false)).ToList();
                    parts.Add(Shape(p, p + new Pt(width, 0), p + new Pt(width, -u * (1.4 + lines.Count * 1.6)), p - new Pt(0, u * (1.4 + lines.Count * 1.6))));
                    Place(p, parts, "A-ANNO-NOTE");
                    break;
                }
                case "Access":
                {
                    var at = At("Specify the tip of the arrow");
                    yield return at;
                    if (at.Entered) yield break;
                    var toward = new Prompt(Ask.Point, "Specify the way it points <up>") { From = at.Point };
                    yield return toward;
                    var words = Words("Words", "ACCESS");
                    if (typed) yield return words;
                    // The tip is picked first, so the second point gives the way from it.
                    var (p, way) = (at.Point, Toward(at.Point, toward));
                    var side = way.Left;
                    var neck = p - way * (2 * u);
                    var tail = p - way * (4.5 * u);
                    Place(p, [Shape(p, neck + side * (2 * u), neck + side * u, tail + side * u, tail - side * u, neck - side * u, neck - side * (2 * u)),
                        Write(tail - way * (1.2 * u), u, Or(words, "ACCESS"), Readable(way.Angle + Quarter))]);
                    break;
                }
                default: // Roof
                {
                    var at = At("Specify where the roof slope is marked");
                    yield return at;
                    if (at.Entered) yield break;
                    var toward = new Prompt(Ask.Point, "Specify the way it falls <up>") { From = at.Point };
                    yield return toward;
                    var material = Words("Material", "CLAY TILE");
                    if (typed) yield return material;
                    var slope = Words("Slope", "i=30%");
                    if (typed) yield return slope;
                    var (p, way) = (at.Point, Toward(at.Point, toward));
                    var turn = Readable(way.Angle + Quarter);
                    Place(p, [Fill(p + way * (1.5 * u), p + way.Left * (2 * u), p - way.Left * (2 * u)),
                        Write(p - way * u, u, Or(slope, "i=30%"), turn), Write(p - way * (2.5 * u), u, Or(material, "CLAY TILE"), turn)]);
                    break;
                }
            }
        }
    }
}
