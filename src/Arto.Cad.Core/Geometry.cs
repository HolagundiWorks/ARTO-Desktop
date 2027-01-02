namespace Arto.Cad;

public readonly record struct Pt(double X, double Y)
{
    // The default record text would follow Unit and Left for ever.
    public override string ToString() => FormattableString.Invariant($"({X}, {Y})");
    public static Pt operator +(Pt a, Pt b) => new(a.X + b.X, a.Y + b.Y);
    public static Pt operator -(Pt a, Pt b) => new(a.X - b.X, a.Y - b.Y);
    public static Pt operator *(Pt a, double k) => new(a.X * k, a.Y * k);
    public double Length => Math.Sqrt(X * X + Y * Y);
    public double Angle => Math.Atan2(Y, X);
    public Pt Unit => Length is var l && l > 0 ? new(X / l, Y / l) : new(0, 0);
    public Pt Left => new(-Y, X);
    public double DistanceTo(Pt other) => (this - other).Length;
    public static double Dot(Pt a, Pt b) => a.X * b.X + a.Y * b.Y;
    public static double Cross(Pt a, Pt b) => a.X * b.Y - a.Y * b.X;
    public static Pt Polar(double angle, double length) => new(Math.Cos(angle) * length, Math.Sin(angle) * length);
}

/// <summary>A similarity transform: move, rotate, uniform scale and mirror.</summary>
public readonly record struct Xf(double A, double B, double C, double D, double Tx, double Ty)
{
    public static Xf Move(Pt by) => new(1, 0, 0, 1, by.X, by.Y);
    public static Xf Rotate(Pt about, double angle) => Around(about, Math.Cos(angle), -Math.Sin(angle), Math.Sin(angle), Math.Cos(angle));
    public static Xf Scale(Pt about, double k) => Around(about, k, 0, 0, k);
    public static Xf Mirror(Pt a, Pt b)
    {
        var u = (b - a).Unit;
        return Around(a, u.X * u.X - u.Y * u.Y, 2 * u.X * u.Y, 2 * u.X * u.Y, u.Y * u.Y - u.X * u.X);
    }
    private static Xf Around(Pt p, double a, double b, double c, double d) =>
        new(a, b, c, d, p.X - a * p.X - b * p.Y, p.Y - c * p.X - d * p.Y);
    public Pt Apply(Pt p) => new(A * p.X + B * p.Y + Tx, C * p.X + D * p.Y + Ty);
    public Pt Vector(Pt v) => new(A * v.X + B * v.Y, C * v.X + D * v.Y);
    public bool Mirrored => A * D - B * C < 0;
    public double Factor => Math.Sqrt(Math.Abs(A * D - B * C));
}

/// <summary>A straight or circular piece of a drawn path, run from parameter 0 to 1.</summary>
public abstract record Curve
{
    public abstract Pt At(double t);
    public abstract double Length { get; }
    /// <summary>The parameter of the point on the unbounded line or circle nearest to <paramref name="p"/>.</summary>
    public abstract double Param(Pt p);
    public abstract Curve Part(double from, double to);
    public abstract Curve? Offset(double left);
    public Pt Start => At(0);
    public Pt End => At(1);
    public Pt Nearest(Pt p) => At(Math.Clamp(Param(p), 0, 1));
    public double DistanceTo(Pt p) => Nearest(p).DistanceTo(p);
}

public sealed record Seg(Pt A, Pt B) : Curve
{
    public override Pt At(double t) => A + (B - A) * t;
    public override double Length => A.DistanceTo(B);
    public override double Param(Pt p) => Length == 0 ? 0 : Pt.Dot(p - A, B - A) / Pt.Dot(B - A, B - A);
    public override Curve Part(double from, double to) => new Seg(At(from), At(to));
    public override Curve Offset(double left) { var n = (B - A).Unit.Left * left; return new Seg(A + n, B + n); }
}

/// <summary>Sweep is signed, counter-clockwise positive, in radians.</summary>
public sealed record ArcCurve(Pt Center, double Radius, double From, double Sweep) : Curve
{
    public override Pt At(double t) => Center + Pt.Polar(From + Sweep * t, Radius);
    public override double Length => Math.Abs(Sweep) * Radius;
    public override double Param(Pt p)
    {
        if (Sweep == 0) return 0;
        var turn = Geo.Positive(((p - Center).Angle - From) * Math.Sign(Sweep));
        var span = Math.Abs(Sweep);
        // Past the end, report whichever side of the arc the point is nearer to.
        if (turn > span && turn - span > Math.Tau - turn) turn -= Math.Tau;
        return turn / span;
    }
    public override Curve Part(double from, double to) => this with { From = From + Sweep * from, Sweep = Sweep * (to - from) };
    public override Curve? Offset(double left)
    {
        var radius = Radius - left * Math.Sign(Sweep);
        return radius > Geo.Eps ? this with { Radius = radius } : null;
    }
}

public static class Geo
{
    public const double Eps = 1e-6;

    public static double Positive(double angle)
    {
        angle %= Math.Tau;
        if (angle < 0) angle += Math.Tau;
        return angle > Math.Tau - 1e-9 ? 0 : angle;
    }

    /// <summary>Where two curves cross. With <paramref name="unbounded"/>, where their lines and circles cross.</summary>
    public static IEnumerable<Pt> Intersect(Curve a, Curve b, bool unbounded = false)
    {
        var points = (a, b) switch
        {
            (Seg x, Seg y) => Lines(x, y),
            (Seg x, ArcCurve y) => LineCircle(x, y),
            (ArcCurve x, Seg y) => LineCircle(y, x),
            (ArcCurve x, ArcCurve y) => Circles(x, y),
            _ => []
        };
        return unbounded ? points : points.Where(p => On(a, p) && On(b, p));
    }

    public static bool On(Curve c, Pt p) => c.Nearest(p).DistanceTo(p) <= Eps * Math.Max(1, c.Length);

    private static IEnumerable<Pt> Lines(Seg a, Seg b)
    {
        var u = a.B - a.A;
        var v = b.B - b.A;
        var d = Pt.Cross(u, v);
        if (Math.Abs(d) <= 1e-9 * u.Length * v.Length) yield break;
        yield return a.A + u * (Pt.Cross(b.A - a.A, v) / d);
    }

    private static IEnumerable<Pt> LineCircle(Seg s, ArcCurve c)
    {
        if (s.Length == 0) yield break;
        var foot = s.At(s.Param(c.Center));
        var gap = foot.DistanceTo(c.Center);
        if (gap > c.Radius * (1 + 1e-9)) yield break;
        var half = Math.Sqrt(Math.Max(0, c.Radius * c.Radius - gap * gap));
        var u = (s.B - s.A).Unit;
        yield return foot + u * half;
        if (half > Eps) yield return foot - u * half;
    }

    private static IEnumerable<Pt> Circles(ArcCurve a, ArcCurve b)
    {
        var line = b.Center - a.Center;
        var d = line.Length;
        if (d < Eps || d > a.Radius + b.Radius + Eps || d < Math.Abs(a.Radius - b.Radius) - Eps) yield break;
        var along = (a.Radius * a.Radius - b.Radius * b.Radius + d * d) / (2 * d);
        var half = Math.Sqrt(Math.Max(0, a.Radius * a.Radius - along * along));
        var foot = a.Center + line.Unit * along;
        yield return foot + line.Unit.Left * half;
        if (half > Eps) yield return foot - line.Unit.Left * half;
    }

    /// <summary>The arc through three points, or null when they are in line.</summary>
    public static (Pt Center, double Radius, double From, double Sweep)? Circle3(Pt a, Pt b, Pt c)
    {
        var d = 2 * (a.X * (b.Y - c.Y) + b.X * (c.Y - a.Y) + c.X * (a.Y - b.Y));
        if (Math.Abs(d) <= 1e-9 * a.DistanceTo(b) * a.DistanceTo(c)) return null;
        double aa = Pt.Dot(a, a), bb = Pt.Dot(b, b), cc = Pt.Dot(c, c);
        var o = new Pt((aa * (b.Y - c.Y) + bb * (c.Y - a.Y) + cc * (a.Y - b.Y)) / d,
            (aa * (c.X - b.X) + bb * (a.X - c.X) + cc * (b.X - a.X)) / d);
        var from = (a - o).Angle;
        var toMid = Positive((b - o).Angle - from);
        var toEnd = Positive((c - o).Angle - from);
        return (o, o.DistanceTo(a), from, toMid <= toEnd ? toEnd : toEnd - Math.Tau);
    }

    /// <summary>The area enclosed by a closed run of curves, arcs included.</summary>
    public static double Area(IReadOnlyList<Curve> curves)
    {
        double twice = 0;
        foreach (var curve in curves)
        {
            twice += Pt.Cross(curve.Start, curve.End);
            // The circular segment between the chord and the arc.
            if (curve is ArcCurve arc) twice += arc.Radius * arc.Radius * (arc.Sweep - Math.Sin(arc.Sweep));
        }
        return Math.Abs(twice) / 2;
    }

    /// <summary>Points along the curves, arcs as chords of at most 3 degrees.</summary>
    public static List<Pt> Flatten(IEnumerable<Curve> curves)
    {
        var points = new List<Pt>();
        foreach (var curve in curves)
        {
            var steps = curve is ArcCurve arc ? Math.Max(2, (int)Math.Ceiling(Math.Abs(arc.Sweep) / (Math.PI / 60))) : 1;
            if (points.Count == 0 || points[^1].DistanceTo(curve.Start) > Eps) points.Add(curve.Start);
            for (var i = 1; i <= steps; i++) points.Add(curve.At((double)i / steps));
        }
        return points;
    }

    public static bool Inside(IReadOnlyList<Pt> outline, Pt p)
    {
        var inside = false;
        for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
            if (outline[i].Y > p.Y != outline[j].Y > p.Y &&
                p.X < (outline[j].X - outline[i].X) * (p.Y - outline[i].Y) / (outline[j].Y - outline[i].Y) + outline[i].X)
                inside = !inside;
        return inside;
    }
}
