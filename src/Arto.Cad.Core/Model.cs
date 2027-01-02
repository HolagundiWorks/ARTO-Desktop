using System.Globalization;

namespace Arto.Cad;

/// <summary>A takeoff mark on an object. Sizes are in drawing units and multiply the measured length, area or count.</summary>
public sealed record TakeTag(string Item, string Mode, IReadOnlyList<double> Factors, bool Deduct);

/// <summary>The line patterns a layer can have. Lengths are metres on the ground at a line type scale of 1.</summary>
public static class LineTypes
{
    public const string Continuous = "CONTINUOUS";

    // Dashes and gaps in turn, so that every pattern has an even number of parts.
    public static readonly IReadOnlyDictionary<string, double[]> Patterns = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["DASHED"] = [0.25, 0.125],
        ["HIDDEN"] = [0.125, 0.0625],
        ["CENTER"] = [0.625, 0.125, 0.125, 0.125],
        ["PHANTOM"] = [0.625, 0.125, 0.125, 0.125, 0.125, 0.125],
        ["DOT"] = [0.01, 0.1]
    };

    /// <summary>The name as stored: a known pattern, or continuous.</summary>
    public static string Known(string name) => Patterns.Keys.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Continuous;
}

/// <summary>Plotted line widths in millimetres: the standard set CAD programs offer.</summary>
public static class LineWeights
{
    public static readonly double[] Standard =
        [0.05, 0.09, 0.13, 0.15, 0.18, 0.20, 0.25, 0.30, 0.35, 0.40, 0.50, 0.53, 0.60, 0.70, 0.80, 0.90, 1.00, 1.06, 1.20, 1.40, 1.58, 2.00, 2.11];

    /// <summary>The standard width nearest to the one asked for. Zero is the default.</summary>
    public static double Known(double mm) => double.IsFinite(mm) && mm > 0 ? Standard.MinBy(w => Math.Abs(w - mm)) : 0;
}

/// <param name="Weight">Line width in millimetres; zero for the usual width of that layer.</param>
public sealed record Layer(string Name, int Color, bool Visible = true, bool Locked = false, string LineType = LineTypes.Continuous,
    double Weight = 0);

/// <summary>A floor of the building. The elevation is in drawing units.</summary>
public sealed record Storey(string Name, double Elevation);

public abstract record Entity
{
    /// <summary>The floor the object is on; empty in a drawing without levels.</summary>
    public string Level { get; init; } = "";
    public int Id { get; init; }
    public string Layer { get; init; } = "0";
    public Rebar? Reinforcement { get; init; }
    public IReadOnlyList<TakeTag> Tags { get; init; } = [];
    /// <summary>The layer the object was on before the layer mapper moved it, or empty.</summary>
    public string Source { get; init; } = "";
    /// <summary>Objects with the same group name are picked together; empty for none.</summary>
    public string Group { get; init; } = "";
    /// <summary>The project type a column or beam was drawn to, such as C1; empty for none.</summary>
    public string TypeCode { get; init; } = "";
    /// <summary>A name of its own, given when something first has to find it again, as a tag does.</summary>
    public string Key { get; init; } = "";
    public abstract IEnumerable<Curve> Curves(Drawing drawing);
    public abstract Entity Apply(Xf xf);
    /// <summary>Points moved by a stretch that takes in <paramref name="inside"/>.</summary>
    public virtual Entity Stretch(Func<Pt, bool> inside, Pt by) => this;
    public virtual IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing)
    {
        foreach (var curve in Curves(drawing))
        {
            yield return ("end", curve.Start);
            yield return ("end", curve.End);
            yield return ("mid", curve.At(0.5));
            if (curve is ArcCurve arc) yield return ("center", arc.Center);
        }
    }
    public virtual string Kind => GetType().Name.Replace("Entity", "").ToUpperInvariant();
}

public sealed record LineEntity(Pt A, Pt B) : Entity
{
    public override IEnumerable<Curve> Curves(Drawing drawing) => [new Seg(A, B)];
    public override Entity Apply(Xf xf) => this with { A = xf.Apply(A), B = xf.Apply(B) };
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => this with { A = inside(A) ? A + by : A, B = inside(B) ? B + by : B };
}

/// <summary>A polyline vertex. Bulge is the tangent of a quarter of the arc angle to the next vertex, as in DXF.</summary>
public readonly record struct Vertex(Pt P, double Bulge = 0);

public sealed record PolyEntity(IReadOnlyList<Vertex> Vertices, bool Closed) : Entity
{
    public override string Kind => "PLINE";
    public override IEnumerable<Curve> Curves(Drawing drawing) => Edges();
    public IEnumerable<Curve> Edges()
    {
        for (var i = 0; i < Vertices.Count - (Closed ? 0 : 1); i++)
        {
            var (a, bulge) = Vertices[i];
            var b = Vertices[(i + 1) % Vertices.Count].P;
            if (a.DistanceTo(b) <= Geo.Eps) continue;
            if (Math.Abs(bulge) < 1e-9) { yield return new Seg(a, b); continue; }
            var chord = b - a;
            var centre = (a + b) * 0.5 + chord.Left * ((1 / bulge - bulge) / 4);
            yield return new ArcCurve(centre, centre.DistanceTo(a), (a - centre).Angle, 4 * Math.Atan(bulge));
        }
    }
    public override Entity Apply(Xf xf) =>
        this with { Vertices = Vertices.Select(v => new Vertex(xf.Apply(v.P), xf.Mirrored ? -v.Bulge : v.Bulge)).ToArray() };
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) =>
        this with { Vertices = Vertices.Select(v => inside(v.P) ? v with { P = v.P + by } : v).ToArray() };
}

public sealed record CircleEntity(Pt Center, double Radius) : Entity
{
    public override IEnumerable<Curve> Curves(Drawing drawing) => [new ArcCurve(Center, Radius, 0, Math.Tau)];
    public override Entity Apply(Xf xf) => this with { Center = xf.Apply(Center), Radius = Radius * xf.Factor };
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => inside(Center) ? this with { Center = Center + by } : this;
    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing)
    {
        yield return ("center", Center);
        for (var i = 0; i < 4; i++) yield return ("quadrant", Center + Pt.Polar(i * Math.PI / 2, Radius));
    }
}

/// <summary>Counter-clockwise from <see cref="From"/> through <see cref="Sweep"/> radians.</summary>
public sealed record ArcEntity(Pt Center, double Radius, double From, double Sweep) : Entity
{
    public override IEnumerable<Curve> Curves(Drawing drawing) => [new ArcCurve(Center, Radius, From, Sweep)];
    public override Entity Apply(Xf xf)
    {
        var centre = xf.Apply(Center);
        var first = xf.Apply(Center + Pt.Polar(xf.Mirrored ? From + Sweep : From, Radius));
        return this with { Center = centre, Radius = Radius * xf.Factor, From = (first - centre).Angle };
    }
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => inside(Center) ? this with { Center = Center + by } : this;
}

/// <summary><see cref="Align"/> is 0 for left, 1 for centred.</summary>
public sealed record TextEntity(Pt At, double Height, double Rotation, string Text, int Align = 0) : Entity
{
    public double Width => Text.Length * Height * 0.7;
    public override IEnumerable<Curve> Curves(Drawing drawing)
    {
        var u = Pt.Polar(Rotation, 1);
        var a = At - u * (Align == 1 ? Width / 2 : 0);
        var b = a + u * Width;
        var up = u.Left * Height;
        return [new Seg(a, b), new Seg(b, b + up), new Seg(b + up, a + up), new Seg(a + up, a)];
    }
    public override Entity Apply(Xf xf)
    {
        var angle = xf.Vector(Pt.Polar(Rotation, 1)).Angle;
        // Mirrored text stays readable.
        if (xf.Mirrored && Math.Cos(angle) < -1e-9) angle += Math.PI;
        return this with { At = xf.Apply(At), Height = Height * xf.Factor, Rotation = angle };
    }
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => inside(At) ? this with { At = At + by } : this;
    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing) => [("insert", At)];
}

public sealed record InsertEntity(string Block, Pt At, double ScaleX = 1, double ScaleY = 1, double Rotation = 0) : Entity
{
    /// <summary>A door or window's code, shared by its size and design; empty for other blocks. See <see cref="Openings"/>.</summary>
    public string Code { get; init; } = "";
    /// <summary>Which door or window of its floor this is.</summary>
    public int Number { get; init; }
    /// <summary>The opening's own height and sill in millimetres, where it differs from its type; zero follows the type.</summary>
    public double Height { get; init; }
    public double Sill { get; init; }
    public Pt Map(Pt local, Pt basePoint)
    {
        var p = new Pt((local.X - basePoint.X) * ScaleX, (local.Y - basePoint.Y) * ScaleY);
        double cos = Math.Cos(Rotation), sin = Math.Sin(Rotation);
        return At + new Pt(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos);
    }

    /// <summary>The block's objects placed in the drawing. A circle in a block stretched unevenly keeps the X scale.</summary>
    public IEnumerable<Entity> Contents(Drawing drawing, int depth = 0)
    {
        if (depth > 8 || !drawing.Blocks.TryGetValue(Block, out var block)) yield break;
        var uniform = Math.Abs(Math.Abs(ScaleX) - Math.Abs(ScaleY)) < 1e-9;
        foreach (var child in block.Entities)
        {
            var layered = child.Layer == "0" ? child with { Layer = Layer } : child;
            Entity placed;
            if (child is InsertEntity nested)
            {
                var placedInsert = (InsertEntity)Place(layered with { }, block.Base, uniform);
                foreach (var inner in placedInsert.Contents(drawing, depth + 1)) yield return inner;
                continue;
            }
            placed = Place(layered, block.Base, uniform);
            yield return placed;
        }
    }

    private Entity Place(Entity child, Pt basePoint, bool uniform)
    {
        if (child is LineEntity line) return line with { A = Map(line.A, basePoint), B = Map(line.B, basePoint) };
        if (child is PolyEntity poly)
            return poly with { Vertices = poly.Vertices.Select(v => new Vertex(Map(v.P, basePoint), ScaleX * ScaleY < 0 ? -v.Bulge : v.Bulge)).ToArray() };
        var factor = Math.Abs(ScaleX);
        var xf = Xf.Move(At - basePoint);
        var placed = child.Apply(xf);
        if (factor != 1) placed = placed.Apply(Xf.Scale(At, factor));
        if (ScaleX < 0) placed = placed.Apply(Xf.Mirror(At, At + new Pt(0, 1)));
        if (ScaleY < 0) placed = placed.Apply(Xf.Mirror(At, At + new Pt(1, 0)));
        return Rotation != 0 ? placed.Apply(Xf.Rotate(At, Rotation)) : placed;
    }

    public override IEnumerable<Curve> Curves(Drawing drawing) => Contents(drawing).SelectMany(e => e.Curves(drawing));
    public override Entity Apply(Xf xf)
    {
        var x = xf.Vector(Pt.Polar(Rotation, ScaleX));
        var y = xf.Vector(Pt.Polar(Rotation, 1).Left * ScaleY);
        var sx = x.Length;
        var sy = Pt.Cross(x, y) / sx;
        return this with { At = xf.Apply(At), ScaleX = sx, ScaleY = sy, Rotation = x.Angle };
    }
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => inside(At) ? this with { At = At + by } : this;
    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing) =>
        Contents(drawing).SelectMany(e => e.Snaps(drawing)).Prepend(("insert", At));
}

/// <summary>A linear dimension. <see cref="Mode"/> is H, V or A (aligned); <see cref="Line"/> is a point on the dimension line.</summary>
public sealed record DimEntity(Pt A, Pt B, Pt Line, string Mode, double Height) : Entity, IAnnotation
{
    /// <summary>Words shown in place of the measured size, where &lt;&gt; stands for it; empty shows the size.</summary>
    public string Override { get; init; } = "";
    /// <summary>What ends the dimension line: Tick, Arrow or Dot.</summary>
    public string Ends { get; init; } = "Tick";
    public (Pt From, Pt To, Pt Along) Frame()
    {
        var along = Mode switch { "H" => new Pt(1, 0), "V" => new Pt(0, 1), _ => (B - A).Unit };
        Pt Foot(Pt p) => Line + along * Pt.Dot(p - Line, along);
        return (Foot(A), Foot(B), along);
    }

    public double Value { get { var (a, b, _) = Frame(); return a.DistanceTo(b); } }

    public IEnumerable<Entity> Parts(Drawing drawing)
    {
        var (a, b, along) = Frame();
        var tick = Pt.Polar(along.Angle + Math.PI / 4, Height / 2);
        foreach (var (point, foot) in new[] { (A, a), (B, b) })
        {
            var out_ = (foot - point).Unit;
            yield return new LineEntity(point + out_ * (Height / 2), foot + out_ * (Height / 2)) { Layer = Layer };
            if (Ends == "Tick") yield return new LineEntity(foot - tick, foot + tick) { Layer = Layer };
            else
            {
                // An arrow points out to its foot; a dot sits on it.
                var inward = ((foot == a ? b : a) - foot).Unit;
                Pt[] shape = Ends == "Arrow"
                    ? [foot, foot + inward * Height + inward.Left * (Height * 0.22), foot + inward * Height - inward.Left * (Height * 0.22)]
                    : Enumerable.Range(0, 12).Select(i => foot + Pt.Polar(i * Math.Tau / 12, Height * 0.22)).ToArray();
                yield return new HatchEntity(shape, "FILL", Height / 4, 0) { Layer = Layer };
            }
        }
        yield return new LineEntity(a, b) { Layer = Layer };
        var angle = along.Angle;
        if (Math.Cos(angle) < -1e-6 || Math.Abs(Math.Cos(angle)) <= 1e-6 && Math.Sin(angle) < 0) angle += Math.PI;
        yield return new TextEntity((a + b) * 0.5 + Pt.Polar(angle, 1).Left * (Height * 0.3), Height, angle,
            Override.Length > 0 ? Override.Replace("<>", drawing.Format(Value)) : drawing.Format(Value), 1) { Layer = Layer };
    }

    public override string Kind => "DIMENSION";
    public override IEnumerable<Curve> Curves(Drawing drawing) =>
        Parts(drawing).Where(p => p is LineEntity).SelectMany(p => p.Curves(drawing));
    public override Entity Apply(Xf xf)
    {
        var mode = Mode;
        if (mode != "A")
        {
            var axis = xf.Vector(mode == "H" ? new Pt(1, 0) : new Pt(0, 1)).Unit;
            mode = Math.Abs(axis.Y) < 1e-9 ? "H" : Math.Abs(axis.X) < 1e-9 ? "V" : "A";
        }
        var (a, b, _) = Frame();
        // A rotated horizontal or vertical dimension becomes aligned to the two dimension-line feet.
        var (first, second) = mode == "A" && Mode != "A" ? (a, b) : (A, B);
        return this with { A = xf.Apply(first), B = xf.Apply(second), Line = xf.Apply(Line), Mode = mode, Height = Height * xf.Factor };
    }
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) =>
        this with { A = inside(A) ? A + by : A, B = inside(B) ? B + by : B, Line = inside(Line) ? Line + by : Line };
    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing) => [("end", A), ("end", B)];
}

public sealed record HatchEntity(IReadOnlyList<Pt> Outline, string Pattern, double Spacing, double Angle) : Entity, IComposite
{
    public IEnumerable<Entity> Parts(Drawing drawing) =>
        Lines(drawing, Pattern is "SOLID" or "FILL" ? Spacing / 8 : Spacing).Select(l => (Entity)new LineEntity(l.A, l.B) { Layer = Layer });

    /// <summary>
    /// The strokes as they are shown: a floor's pattern stops at the furniture and fixtures standing on it, wherever
    /// they are moved to. A block is taken as the convex shape around its lines.
    /// </summary>
    public IEnumerable<Seg> Lines(Drawing drawing, double spacing)
    {
        if (Pattern is "SOLID" or "FILL" || Layer is not ("A-ANNO-PATT" or "A-FLOR")) return Lines(spacing);
        // Worked out once after each change: it is asked for at every redraw and every save.
        var cut = drawing.Cut;
        if (cut.Clipped.TryGetValue((this, spacing), out var done)) return done;
        var (min, max) = Box(Outline);
        // Only what stands on this floor, is shown and is near enough to reach into the hatch.
        var near = cut.Standing(drawing).Where(s => (s.Level == Level || s.Level == "" || s.Level == Drawing.EveryLevel)
            && s.Min.X <= max.X && s.Max.X >= min.X && s.Min.Y <= max.Y && s.Max.Y >= min.Y).ToList();
        var strokes = new List<Seg>();
        var pieces = new List<Seg>();
        foreach (var line in Lines(spacing))
        {
            pieces.Clear();
            pieces.Add(line);
            var (low, high) = Box([line.A, line.B]);
            foreach (var s in near)
            {
                if (s.Min.X > high.X || s.Max.X < low.X || s.Min.Y > high.Y || s.Max.Y < low.Y) continue;
                var left = pieces.SelectMany(p => Outside(p, s.Shape)).ToList();
                pieces.Clear();
                pieces.AddRange(left);
            }
            strokes.AddRange(pieces);
        }
        cut.Clipped[(this, spacing)] = strokes;
        return strokes;
    }

    private static (Pt Min, Pt Max) Box(IReadOnlyList<Pt> points)
    {
        var (x0, y0, x1, y1) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
        foreach (var p in points) (x0, y0, x1, y1) = (Math.Min(x0, p.X), Math.Min(y0, p.Y), Math.Max(x1, p.X), Math.Max(y1, p.Y));
        return (new(x0, y0), new(x1, y1));
    }

    /// <summary>The shapes of the furniture and fixtures shown, and the hatch strokes already cut round them.</summary>
    internal sealed class Cutting
    {
        private List<(string Level, List<Pt> Shape, Pt Min, Pt Max)>? standing;
        public Dictionary<(HatchEntity, double), IReadOnlyList<Seg>> Clipped { get; } = [];

        public List<(string Level, List<Pt> Shape, Pt Min, Pt Max)> Standing(Drawing drawing) => standing ??= drawing.Entities.OfType<InsertEntity>()
            .Where(i => i.Layer is "A-FURN" or "A-FLOR-CASE" or "P-FIXT" or "L-SITE" or "L-PLNT")
            // Nothing unseen leaves a gap.
            .Where(i => drawing.InTab(i.Layer) && drawing.LayerOf(i.Layer).Visible)
            .Select(i => (i.Level, Shape: Footprint(i, drawing))).Where(f => f.Shape.Count > 2)
            .Select(f => (f.Level, f.Shape, Box(f.Shape).Min, Box(f.Shape).Max)).ToList();
    }

    // Anticlockwise.
    private static List<Pt> Footprint(InsertEntity insert, Drawing drawing)
    {
        var points = insert.Contents(drawing).SelectMany(c => Geo.Flatten(c.Curves(drawing)))
            .OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        List<Pt> Half(IEnumerable<Pt> ordered)
        {
            var hull = new List<Pt>();
            foreach (var p in ordered)
            {
                while (hull.Count > 1 && Pt.Dot(p - hull[^2], (hull[^1] - hull[^2]).Left) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            hull.RemoveAt(hull.Count - 1);
            return hull;
        }
        return points.Count < 3 ? [] : [.. Half(points), .. Half(Enumerable.Reverse(points))];
    }

    // What is left of a stroke outside a convex shape: the part before it and the part after.
    private static IEnumerable<Seg> Outside(Seg stroke, List<Pt> shape)
    {
        double enter = 0, leave = 1;
        var way = stroke.B - stroke.A;
        for (var i = 0; i < shape.Count && enter < leave; i++)
        {
            var inward = (shape[(i + 1) % shape.Count] - shape[i]).Left;
            double from = Pt.Dot(stroke.A - shape[i], inward), along = Pt.Dot(way, inward);
            if (Math.Abs(along) < 1e-12) { if (from < 0) enter = leave; }
            else if (along > 0) enter = Math.Max(enter, -from / along);
            else leave = Math.Min(leave, -from / along);
        }
        if (leave - enter <= 1e-9) { yield return stroke; yield break; }
        if (enter > 1e-9) yield return new Seg(stroke.A, stroke.A + way * enter);
        if (leave < 1 - 1e-9) yield return new Seg(stroke.A + way * leave, stroke.B);
    }
    public static readonly string[] Patterns = ["ANSI31", "ANSI37", "NET", "BRICK", "SAND", "CONCRETE", "SOLID"];

    /// <summary>Pattern strokes clipped to the outline. A solid fill is painted; its strokes are used only when saved.</summary>
    public IEnumerable<Seg> Lines(double spacing)
    {
        double left = Outline.Min(p => p.X), right = Outline.Max(p => p.X), bottom = Outline.Min(p => p.Y), top = Outline.Max(p => p.Y);
        if (spacing <= 0) return [];
        // Far more strokes than can be seen are not made.
        spacing = Math.Max(spacing, Math.Max(right - left, top - bottom) / 2000);
        return Pattern switch
        {
            "ANSI37" => Ruled(spacing, Angle + Math.PI / 4).Concat(Ruled(spacing, Angle + 3 * Math.PI / 4)),
            "NET" => Ruled(spacing, Angle).Concat(Ruled(spacing, Angle + Math.PI / 2)),
            "SOLID" or "FILL" => Ruled(spacing, Angle + Math.PI / 4),
            "BRICK" => Ruled(spacing, Angle).Concat(Grid(Math.Max(spacing, Math.Sqrt((right - left) * (top - bottom) / 20000)))
                .SelectMany(c => Clip(c.Corner, c.Corner + new Pt(0, c.Size)))),
            "SAND" => Grid(Math.Max(spacing / 2, Math.Sqrt((right - left) * (top - bottom) / 8000)))
                .SelectMany(c => Clip(c.At, c.At + new Pt(c.Size * 0.08, 0))),
            "CONCRETE" => Grid(Math.Max(spacing, Math.Sqrt((right - left) * (top - bottom) / 2000))).SelectMany(Stone),
            _ => Ruled(spacing, Angle + Math.PI / 4)
        };

        IEnumerable<(Pt Corner, Pt At, double Size, double Turn)> Grid(double size)
        {
            var row = (long)Math.Floor(bottom / size);
            for (var y = row * size; y < top; y += size, row++)
            {
                // Alternate courses are shifted by one unit, which bonds the brickwork.
                var step = Pattern == "BRICK" ? size * 2 : size;
                for (var x = Math.Floor(left / step) * step + (Pattern == "BRICK" && (row & 1) != 0 ? size : 0); x < right; x += step)
                {
                    // A fixed scatter, so that a redraw shows the same stones.
                    var seed = Math.Abs(Math.Sin(x / size * 12.9898 + y / size * 78.233) * 43758.5453);
                    double a = seed - Math.Floor(seed), b = seed * 7 - Math.Floor(seed * 7);
                    yield return (new(x, y), new(x + a * size, y + b * size), size, a * Math.Tau);
                }
            }
        }

        IEnumerable<Seg> Stone((Pt Corner, Pt At, double Size, double Turn) cell)
        {
            var corners = Enumerable.Range(0, 3).Select(i => cell.At + Pt.Polar(cell.Turn + i * Math.Tau / 3, cell.Size * 0.18)).ToArray();
            return Enumerable.Range(0, 3).SelectMany(i => Clip(corners[i], corners[(i + 1) % 3]))
                .Concat(Clip(cell.Corner, cell.Corner + new Pt(cell.Size * 0.04, 0)));
        }
    }

    private IEnumerable<Seg> Ruled(double spacing, double angle)
    {
        var u = Pt.Polar(angle, 1);
        var n = u.Left;
        var across = Outline.Select(p => Pt.Dot(p, n)).ToArray();
        var count = 0;
        for (var d = Math.Ceiling(across.Min() / spacing) * spacing; d <= across.Max() && count < 2000; d += spacing, count++)
        {
            var cuts = new List<double>();
            for (int i = 0, j = Outline.Count - 1; i < Outline.Count; j = i++)
            {
                double a = Pt.Dot(Outline[j], n) - d, b = Pt.Dot(Outline[i], n) - d;
                if (a < 0 != b < 0) cuts.Add(Pt.Dot(Outline[j] + (Outline[i] - Outline[j]) * (a / (a - b)), u));
            }
            cuts.Sort();
            for (var i = 0; i + 1 < cuts.Count; i += 2) yield return new Seg(u * cuts[i] + n * d, u * cuts[i + 1] + n * d);
        }
    }

    private IEnumerable<Seg> Clip(Pt from, Pt to)
    {
        var line = new Seg(from, to);
        var cuts = new List<double> { 0, 1 };
        for (int i = 0, j = Outline.Count - 1; i < Outline.Count; j = i++)
            foreach (var p in Geo.Intersect(line, new Seg(Outline[j], Outline[i])))
                cuts.Add(line.Param(p));
        cuts.Sort();
        for (var i = 0; i + 1 < cuts.Count; i++)
            if (cuts[i + 1] - cuts[i] > 1e-9 && Geo.Inside(Outline, line.At((cuts[i] + cuts[i + 1]) / 2)))
                yield return new Seg(line.At(cuts[i]), line.At(cuts[i + 1]));
    }

    public override IEnumerable<Curve> Curves(Drawing drawing) =>
        Outline.Select((p, i) => (Curve)new Seg(p, Outline[(i + 1) % Outline.Count]));
    public override Entity Apply(Xf xf) => this with
    {
        Outline = Outline.Select(xf.Apply).ToArray(), Spacing = Spacing * xf.Factor,
        Angle = xf.Vector(Pt.Polar(Angle, 1)).Angle
    };
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) =>
        this with { Outline = Outline.Select(p => inside(p) ? p + by : p).ToArray() };
    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing) => [];
}

public sealed record Block(Pt Base, IReadOnlyList<Entity> Entities);

public sealed partial class Drawing
{
    public List<Entity> Entities { get; private set; } = [];
    public List<Layer> Layers { get; private set; } = [];
    public Dictionary<string, Block> Blocks { get; private set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The floors, if the drawing has any. All share the layers and the origin.</summary>
    public List<Storey> Levels { get; private set; } = [];
    /// <summary>What the title plate says, by the keys of <see cref="Project.Fields"/>.</summary>
    public Dictionary<string, string> Info { get; private set; } = new(StringComparer.Ordinal);
    public string CurrentLevel { get; set; } = "";
    /// <summary>A level shown faded under the current one, or empty.</summary>
    public string TraceLevel { get; set; } = "";
    /// <summary>The level of an object shown on all floors, such as a column grid.</summary>
    public const string EveryLevel = "*";
    public string CurrentLayer { get; set; } = "0";
    public string Units { get; set; } = "mm";
    public double TextHeight { get; set; } = 200;
    /// <summary>Makes every dash and gap longer or shorter.</summary>
    public double LineTypeScale { get; set; } = 1;
    /// <summary>Counts changes, so that undo and the unsaved mark know when something happened.</summary>
    public long Version { get; private set; }
    private int nextId = 1;

    public static readonly string[] UnitNames = ["mm", "cm", "m", "in", "ft"];

    /// <summary>Feet and inches, or metric. Set with the project; a drawing not yet given one goes by its units.</summary>
    public bool Imperial => Info.GetValueOrDefault(Project.System, "") is { Length: > 0 } chosen ? chosen == "imperial" : Units is "in" or "ft";
    /// <summary>The units that typed numbers may be given in.</summary>
    public string[] SystemUnits => Imperial ? ["in", "ft"] : ["mm", "cm", "m"];
    /// <summary>What a typed number means. The drawing itself stays in <see cref="Units"/>.</summary>
    public string DraftUnit => Info.GetValueOrDefault("draft.unit", "") is var unit && SystemUnits.Contains(unit) ? unit : Units;
    /// <summary>Drawing units in one typed unit.</summary>
    public double Typed => MetresOf(DraftUnit) / MetresPerUnit;
    private static double MetresOf(string unit) => unit switch { "cm" => 0.01, "m" => 1, "in" => 0.0254, "ft" => 0.3048, _ => 0.001 };

    public void SetDraftUnit(string unit)
    {
        if (!SystemUnits.Contains(unit))
            throw new InvalidOperationException($"This is {(Imperial ? "an imperial" : "a metric")} project; its units are {string.Join(", ", SystemUnits)}.");
        Info["draft.unit"] = unit;
        Changed();
    }

    /// <summary>A new drawing with the standard layers of every discipline.</summary>
    public static Drawing New()
    {
        var drawing = new Drawing();
        drawing.Layers.AddRange(LayerMap.Standard);
        drawing.CurrentLayer = "A-WALL";
        return drawing;
    }

    public double MetresPerUnit => MetresOf(Units);

    public string Format(double value) => Units switch
    {
        "mm" => value.ToString("0", CultureInfo.InvariantCulture),
        "cm" => value.ToString("0.#", CultureInfo.InvariantCulture),
        "m" => value.ToString("0.000", CultureInfo.InvariantCulture),
        "in" => FeetInches(value),
        "ft" => FeetInches(value * 12),
        _ => value.ToString("0.###", CultureInfo.InvariantCulture)
    };

    internal static string FeetInches(double inches)
    {
        var eighths = (long)Math.Round(Math.Abs(inches) * 8);
        var feet = eighths / 96;
        var rest = eighths % 96 / 8.0;
        return string.Create(CultureInfo.InvariantCulture, $"{(inches < 0 && eighths > 0 ? "-" : "")}{feet}'-{rest:0.###}\"");
    }

    public Layer LayerOf(string name) => Layers.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? new(name, 7);
    /// <summary>The discipline tab being looked at. It is not kept in the file, and undo leaves it alone.</summary>
    public string Tab { get; set; } = "All";
    public bool InTab(string layer) => Disciplines.Shows(Tab, layer);
    /// <summary>Another discipline shown faded under the tab being looked at, or empty. Not kept in the file.</summary>
    public string TraceTab { get; set; } = "";
    // What is on every level belongs to the floors, not to sections and elevations.
    private bool OnCurrent(Entity e) => e.Level == "" || e.Level == EveryLevel && !Arto.Cad.Levels.IsView(CurrentLevel)
        || e.Level.Equals(CurrentLevel, StringComparison.OrdinalIgnoreCase);
    private bool OnLevel(Entity e) => OnCurrent(e) && InTab(e.Layer);
    public bool Visible(Entity e) => OnLevel(e) && LayerOf(e.Layer).Visible;
    public bool Editable(Entity e) => OnLevel(e) && LayerOf(e.Layer) is { Visible: true, Locked: false };
    /// <summary>Shown faded from another level: it can be snapped to but not changed.</summary>
    public bool Traced(Entity e) => (TraceLevel.Length > 0 || TraceTab.Length > 0) && !OnLevel(e)
        && (OnCurrent(e) || e.Level.Equals(TraceLevel, StringComparison.OrdinalIgnoreCase))
        && (InTab(e.Layer) || TraceTab.Length > 0 && Disciplines.Shows(TraceTab, e.Layer)) && LayerOf(e.Layer).Visible;
    public Entity? Find(int id) => Entities.FirstOrDefault(e => e.Id == id);

    public void SetLayer(Layer layer)
    {
        var at = Layers.FindIndex(l => l.Name.Equals(layer.Name, StringComparison.OrdinalIgnoreCase));
        if (at < 0) Layers.Add(layer);
        else Layers[at] = layer;
        Changed();
    }

    public Entity Add(Entity entity)
    {
        var added = entity with
        {
            Id = nextId++, Layer = entity.Layer == "" ? CurrentLayer : entity.Layer, Level = entity.Level == "" ? CurrentLevel : entity.Level
        };
        // Drawn on the Concept tab, it is a sketch whatever command made it, and stays in sight there.
        if (Tab == "Concept" && !InTab(added.Layer))
        {
            if (!Layers.Any(l => l.Name == Disciplines.SketchLayer)) SetLayer(new(Disciplines.SketchLayer, 8));
            added = added with { Layer = Disciplines.SketchLayer };
        }
        if (added.Reinforcement is { Link.Length: > 0 } bars && Entities.Any(e=>e.Reinforcement?.Link==bars.Link))
            added=added with { Reinforcement=bars with { Link=Guid.NewGuid().ToString("N") } };
        if (added is InsertEntity insert) added = Openings.Marked(this, insert);
        Limits.Check(added);
        Entities.Add(added);
        Changed();
        return added;
    }

    public void Replace(Entity entity)
    {
        var at = Entities.FindIndex(e => e.Id == entity.Id);
        if (at < 0) return;
        if (entity is InsertEntity insert) entity = Openings.Marked(this, insert);
        Limits.Check(entity);
        if (entity.Reinforcement is {} bars)
        {
            entity=entity with { Reinforcement=bars.Identified() };
            Rebar.Refresh(this,Entities[at],entity);
            at=Entities.FindIndex(e=>e.Id==entity.Id);
        }
        Entities[at] = entity;
        Changed();
        if (entity.Reinforcement!=null) Schedules.Refresh(this,"Bars");
    }

    public void Remove(IEnumerable<int> ids)
    {
        var gone = ids.ToHashSet();
        bool barsRemoved=Entities.Any(e=>gone.Contains(e.Id) && e.Reinforcement!=null);
        var links=Entities.Where(e=>gone.Contains(e.Id) && e.Reinforcement is { Link.Length: > 0 })
            .Select(e=>"BSEC-"+e.Reinforcement!.Link).ToHashSet();
        if (Entities.RemoveAll(e => gone.Contains(e.Id) || e.Group.Length>=37 && links.Contains(e.Group[..37])) > 0) Changed();
        if(barsRemoved) Schedules.Refresh(this,"Bars");
    }

    public void Changed()
    {
        Version++;
        WallLines.Clear();
        standing = null;
    }

    private (long, int) standingFor;
    private WallSurroundings? standing;
    /// <summary>The walls and openings, gathered once after each change for the walls to be worked out against.</summary>
    internal WallSurroundings Surroundings
    {
        get
        {
            var now = (Version, Entities.Count);
            if (standing is null || standingFor != now) (standing, standingFor) = (new(this), now);
            return standing;
        }
    }

    // Worked out once after each change: a wall's lines depend on the walls and openings round it.
    internal Dictionary<WallEntity, IReadOnlyList<(Seg Line, bool Outer)>> WallLines { get; } = new(ReferenceEqualityComparer.Instance);

    private (long, string, int) cutFor;
    private HatchEntity.Cutting? cutting;
    // The tab decides what is shown, and is changed without a change to the drawing.
    internal HatchEntity.Cutting Cut
    {
        get
        {
            var now = (Version, Tab, Entities.Count);
            if (cutting is null || cutFor != now) (cutting, cutFor) = (new(), now);
            return cutting;
        }
    }

    public Drawing Snapshot() => new()
    {
        Entities = [.. Entities], Layers = [.. Layers], Blocks = new(Blocks, StringComparer.OrdinalIgnoreCase),
        CurrentLayer = CurrentLayer, Units = Units, TextHeight = TextHeight, LineTypeScale = LineTypeScale, Version = Version, nextId = nextId,
        Levels = [.. Levels], CurrentLevel = CurrentLevel, TraceLevel = TraceLevel, Info = new(Info, StringComparer.Ordinal),
        Editing = Editing, DimEnds = DimEnds
    };

    public void Restore(Drawing from)
    {
        Entities = [.. from.Entities];
        Layers = [.. from.Layers];
        Blocks = new(from.Blocks, StringComparer.OrdinalIgnoreCase);
        (CurrentLayer, Units, TextHeight, LineTypeScale) = (from.CurrentLayer, from.Units, from.TextHeight, from.LineTypeScale);
        Levels = [.. from.Levels];
        Info = new(from.Info, StringComparer.Ordinal);
        (CurrentLevel, TraceLevel) = (from.CurrentLevel, from.TraceLevel);
        (Editing, DimEnds) = (from.Editing, from.DimEnds);
        WallLines.Clear();
        // Ids are never reused, so that an agent's earlier ids cannot come to mean another object.
        nextId = Math.Max(nextId, from.nextId);
        Changed();
    }
}
