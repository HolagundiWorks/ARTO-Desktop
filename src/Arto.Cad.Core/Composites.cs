namespace Arto.Cad;

/// <summary>
/// An object drawn as simpler ones. The screen and the plot paint the parts, EXPLODE leaves them behind, and DXF holds
/// them as a block with the object's own description, so that it comes back as it was.
/// </summary>
public interface IComposite
{
    IEnumerable<Entity> Parts(Drawing drawing);
}

/// <summary>Writing and dimensions, which have no length or area to take off.</summary>
public interface IAnnotation : IComposite;

/// <summary>
/// An ellipse, or a piece of one. <see cref="Major"/> runs from the centre to one end of an axis, the other axis is
/// <see cref="Ratio"/> times as long, and <see cref="From"/> and <see cref="Sweep"/> are the ellipse's own angles.
/// </summary>
public sealed record EllipseEntity(Pt Center, Pt Major, double Ratio, double From = 0, double Sweep = Math.Tau) : Entity, IComposite
{
    public bool Full => Sweep >= Math.Tau - 1e-9;
    public Pt At(double angle) => Center + Major * Math.Cos(angle) + Major.Left * (Ratio * Math.Sin(angle));

    /// <summary>The area of the whole ellipse.</summary>
    public double Area => Math.PI * Major.Length * Major.Length * Math.Abs(Ratio);

    private Pt[] Points()
    {
        // One degree a stroke, so that lengths are good to a few thousandths of a percent.
        var steps = Math.Max(8, (int)Math.Ceiling(Sweep / (Math.PI / 180)));
        return Enumerable.Range(0, steps + 1).Select(i => At(From + Sweep * i / steps)).ToArray();
    }

    public IEnumerable<Entity> Parts(Drawing drawing)
    {
        var points = Points();
        yield return new PolyEntity([.. (Full ? points[..^1] : points).Select(p => new Vertex(p))], Full) { Layer = Layer };
    }

    public override IEnumerable<Curve> Curves(Drawing drawing)
    {
        var points = Points();
        for (var i = 1; i < points.Length; i++) yield return new Seg(points[i - 1], points[i]);
    }

    // Mirroring turns the ellipse's angles the other way round.
    public override Entity Apply(Xf xf) => this with
    {
        Center = xf.Apply(Center), Major = xf.Vector(Major), From = xf.Mirrored ? Geo.Positive(-From - Sweep) : From
    };

    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => inside(Center) ? this with { Center = Center + by } : this;

    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing)
    {
        yield return ("center", Center);
        for (var i = 0; i < 4; i++)
            if (Full || Geo.Positive(i * Math.PI / 2 - From) <= Sweep) yield return ("quadrant", At(i * Math.PI / 2));
        if (Full) yield break;
        yield return ("end", At(From));
        yield return ("end", At(From + Sweep));
    }

    public override string Kind => "ELLIPSE";
}

/// <summary>A radius or diameter dimension of a circle or arc; <see cref="Line"/> is where its value is written.</summary>
public sealed record RadialDimEntity(Pt Center, double Radius, Pt Line, bool Diameter, double Height) : Entity, IAnnotation
{
    public double Value => Diameter ? Radius * 2 : Radius;

    public IEnumerable<Entity> Parts(Drawing drawing)
    {
        var out_ = (Line - Center).Length > Geo.Eps ? (Line - Center).Unit : new Pt(1, 0);
        var on = Center + out_ * Radius;
        var start = Diameter ? Center - out_ * Radius : Center;
        yield return new LineEntity(start, Center.DistanceTo(Line) > Radius ? Line : on) { Layer = Layer };
        foreach (var line in Arrow.At(on, out_, Height)) yield return line with { Layer = Layer };
        if (Diameter)
            foreach (var line in Arrow.At(start, out_ * -1, Height)) yield return line with { Layer = Layer };
        var angle = Written.Upright(out_.Angle);
        yield return new TextEntity(Line + Pt.Polar(angle, 1).Left * (Height * 0.3), Height, angle,
            (Diameter ? "Ø" : "R") + drawing.Format(Value), 1) { Layer = Layer };
    }

    public override IEnumerable<Curve> Curves(Drawing drawing) =>
        Parts(drawing).Where(p => p is LineEntity).SelectMany(p => p.Curves(drawing));
    public override Entity Apply(Xf xf) =>
        this with { Center = xf.Apply(Center), Radius = Radius * xf.Factor, Line = xf.Apply(Line), Height = Height * xf.Factor };
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) =>
        this with { Center = inside(Center) ? Center + by : Center, Line = inside(Line) ? Line + by : Line };
    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing) => [("center", Center)];
    public override string Kind => "RADIAL";
}

/// <summary>
/// The angle at <see cref="Center"/> between the directions of <see cref="A"/> and <see cref="B"/>; <see cref="Line"/> is a
/// point on the dimension arc and chooses which of the two angles is measured.
/// </summary>
public sealed record AngleDimEntity(Pt Center, Pt A, Pt B, Pt Line, double Height) : Entity, IAnnotation
{
    /// <summary>The dimension arc, counter-clockwise, in radians.</summary>
    public (double From, double Sweep) Arc()
    {
        var (a, b) = ((A - Center).Angle, (B - Center).Angle);
        var sweep = Geo.Positive(b - a);
        return Geo.Positive((Line - Center).Angle - a) <= sweep ? (a, sweep) : (b, Math.Tau - sweep);
    }

    public double Degrees => Arc().Sweep * 180 / Math.PI;

    public IEnumerable<Entity> Parts(Drawing drawing)
    {
        var (from, sweep) = Arc();
        var radius = Center.DistanceTo(Line);
        // Extension lines only where the arc stands beyond the object.
        foreach (var point in new[] { A, B })
            if (Center.DistanceTo(point) < radius)
                yield return new LineEntity(point, Center + (point - Center).Unit * (radius + Height / 2)) { Layer = Layer };
        yield return new ArcEntity(Center, radius, from, sweep) { Layer = Layer };
        var (first, last) = (Center + Pt.Polar(from, radius), Center + Pt.Polar(from + sweep, radius));
        foreach (var line in Arrow.At(first, Pt.Polar(from - Math.PI / 2, 1), Height)) yield return line with { Layer = Layer };
        foreach (var line in Arrow.At(last, Pt.Polar(from + sweep + Math.PI / 2, 1), Height)) yield return line with { Layer = Layer };
        var middle = from + sweep / 2;
        var angle = Written.Upright(middle - Math.PI / 2);
        // Above the arc as the words are read.
        var outward = Pt.Dot(Pt.Polar(angle, 1).Left, Pt.Polar(middle, 1)) > 0;
        yield return new TextEntity(Center + Pt.Polar(middle, radius + Height * (outward ? 0.3 : 1.3)), Height, angle,
            FormattableString.Invariant($"{Degrees:0.##}°"), 1) { Layer = Layer };
    }

    public override IEnumerable<Curve> Curves(Drawing drawing) =>
        Parts(drawing).Where(p => p is LineEntity or ArcEntity).SelectMany(p => p.Curves(drawing));
    public override Entity Apply(Xf xf) =>
        this with { Center = xf.Apply(Center), A = xf.Apply(A), B = xf.Apply(B), Line = xf.Apply(Line), Height = Height * xf.Factor };
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => this with
    {
        Center = inside(Center) ? Center + by : Center, A = inside(A) ? A + by : A, B = inside(B) ? B + by : B,
        Line = inside(Line) ? Line + by : Line
    };
    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing) => [("end", A), ("end", B)];
    public override string Kind => "ANGLE";
}

internal static class Written
{
    /// <summary>The same direction, turned if need be so that writing along it reads from the bottom or the right.</summary>
    public static double Upright(double angle) =>
        Math.Cos(angle) < -1e-6 || Math.Abs(Math.Cos(angle)) <= 1e-6 && Math.Sin(angle) < 0 ? angle + Math.PI : angle;
}

/// <summary>A note with an arrow: <see cref="Points"/> run from the arrow's tip to where the note starts.</summary>
public sealed record LeaderEntity(IReadOnlyList<Pt> Points, string Text, double Height) : Entity, IAnnotation
{
    public IEnumerable<Entity> Parts(Drawing drawing)
    {
        for (var i = 0; i + 1 < Points.Count; i++) yield return new LineEntity(Points[i], Points[i + 1]) { Layer = Layer };
        foreach (var line in Arrow.At(Points[0], Points[0] - Points[1], Height)) yield return line with { Layer = Layer };
        if (Text.Length == 0) yield break;
        // A short level stroke runs into the note, which reads away from the arrow.
        var last = Points[^1];
        var side = last.X >= Points[^2].X ? 1 : -1;
        var land = last + new Pt(side * Height, 0);
        yield return new LineEntity(last, land) { Layer = Layer };
        var note = new MTextEntity(default, Height, 0, 0, Text) { Layer = Layer };
        var x = side > 0 ? land.X + Height * 0.3 : land.X - Height * 0.3 - note.Size().Width;
        foreach (var row in (note with { At = new(x, land.Y + Height * 0.5) }).Parts(drawing)) yield return row;
    }

    public override IEnumerable<Curve> Curves(Drawing drawing) =>
        Parts(drawing).Where(p => p is LineEntity).SelectMany(p => p.Curves(drawing));
    public override Entity Apply(Xf xf) => this with { Points = Points.Select(xf.Apply).ToArray(), Height = Height * xf.Factor };
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => this with { Points = Points.Select(p => inside(p) ? p + by : p).ToArray() };
    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing) => Points.Select(p => ("end", p));
    public override string Kind => "LEADER";
}

/// <summary>An arrow head as three strokes.</summary>
internal static class Arrow
{
    public static IEnumerable<LineEntity> At(Pt tip, Pt direction, double size)
    {
        var along = direction.Unit;
        var back = tip - along * size;
        var wing = along.Left * (size * 0.18);
        return [new(tip, back + wing), new(back + wing, back - wing), new(back - wing, tip)];
    }
}

/// <summary>A paragraph. <see cref="At"/> is its top left corner; a <see cref="Width"/> of zero does not wrap.</summary>
public sealed record MTextEntity(Pt At, double Height, double Rotation, double Width, string Text) : Entity, IAnnotation
{
    private const double Spacing = 1.6;

    /// <summary>The lines as drawn: the typed ones, wrapped to the width.</summary>
    public IReadOnlyList<string> Rows()
    {
        var most = Width > 0 ? Math.Max(1, (int)(Width / (Height * 0.7))) : int.MaxValue;
        var rows = new List<string>();
        foreach (var typed in Text.Split('\n'))
        {
            var row = "";
            foreach (var word in typed.Split(' '))
            {
                if (row.Length == 0) row = word;
                else if (row.Length + 1 + word.Length <= most) row += " " + word;
                else { rows.Add(row); row = word; }
            }
            rows.Add(row);
        }
        return rows;
    }

    public (double Width, double Height) Size()
    {
        var rows = Rows();
        return (Width > 0 ? Width : rows.Max(r => r.Length) * Height * 0.7, Height * (1.3 + (rows.Count - 1) * Spacing));
    }

    private Pt[] Corners()
    {
        var (width, height) = Size();
        var u = Pt.Polar(Rotation, 1);
        var down = u.Left * -height;
        return [At, At + u * width, At + u * width + down, At + down];
    }

    public IEnumerable<Entity> Parts(Drawing drawing)
    {
        var down = Pt.Polar(Rotation, 1).Left * -Height;
        return Rows().Select((row, i) => (row, i)).Where(x => x.row.Length > 0)
            .Select(x => (Entity)new TextEntity(At + down * (1 + x.i * Spacing), Height, Rotation, x.row) { Layer = Layer });
    }

    public override IEnumerable<Curve> Curves(Drawing drawing)
    {
        var corners = Corners();
        return corners.Select((p, i) => (Curve)new Seg(p, corners[(i + 1) % 4]));
    }

    public override Entity Apply(Xf xf)
    {
        var angle = xf.Vector(Pt.Polar(Rotation, 1)).Angle;
        // Mirrored writing stays readable, so another corner becomes the top left one.
        if (xf.Mirrored && Math.Cos(angle) < -1e-9) angle += Math.PI;
        var along = Pt.Polar(angle, 1);
        var at = Corners().Select(xf.Apply).MinBy(p => Pt.Dot(p, along) - Pt.Dot(p, along.Left));
        return this with { At = at, Height = Height * xf.Factor, Width = Width * xf.Factor, Rotation = Geo.Positive(angle) };
    }

    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => inside(At) ? this with { At = At + by } : this;
    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing) => [("insert", At)];
    public override string Kind => "MTEXT";
}

/// <summary>A blank patch that hides whatever was drawn before it.</summary>
public sealed record WipeoutEntity(IReadOnlyList<Pt> Outline) : Entity
{
    public override string Kind => "WIPEOUT";
    public override IEnumerable<Curve> Curves(Drawing drawing) => Outline.Select((p, i) => (Curve)new Seg(p, Outline[(i + 1) % Outline.Count]));
    public override Entity Apply(Xf xf) => this with { Outline = Outline.Select(xf.Apply).ToArray() };
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => this with { Outline = Outline.Select(p => inside(p) ? p + by : p).ToArray() };
}
