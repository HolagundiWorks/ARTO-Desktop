using System.Globalization;

namespace Arto.Cad;

/// <summary>
/// A building part drawn from a few points: a slab, an opening in one, a shaft or duct, a roof, ramp, railing, kitchen
/// counter or cabinet, a parking bay, or the plot and built-up outlines the area statement is worked from.
/// <see cref="Size"/> is its thickness, width or depth, as its kind has it.
/// </summary>
public sealed record ElementEntity(string Element, IReadOnlyList<Pt> Points, double Size, double Height) : Entity, IComposite
{
    public const string Slab = "SLAB", Opening = "OPENING", Shaft = "SHAFT", Duct = "DUCT", Roof = "ROOF", Ramp = "RAMP",
        Railing = "RAILING", Counter = "COUNTER", Cabinet = "CABINET", Parking = "PARKING", Plot = "PLOT", BuiltUp = "BUILTUP",
        Exempt = "EXEMPT";

    /// <summary>A roof's fall, a ramp's rise, or a cabinet's or bay's name.</summary>
    public string Note { get; init; } = "";
    /// <summary>The direction a roof falls, in radians.</summary>
    public double Angle { get; init; }
    public override string Kind => Element;

    public bool Outline => Element is Slab or Opening or Shaft or Duct or Roof or Cabinet or Parking or Plot or BuiltUp or Exempt;
    /// <summary>In square drawing units; zero for a railing or counter.</summary>
    public double Area => Element == Ramp ? Points[0].DistanceTo(Points[1]) * Size : Outline ? Geo.Area(Sides(Points, true).Cast<Curve>().ToList()) : 0;
    public double Length => Sides(Points, false).Sum(s => s.Length);

    private static IEnumerable<Seg> Sides(IReadOnlyList<Pt> points, bool closed) =>
        Enumerable.Range(0, points.Count - (closed ? 0 : 1)).Select(i => new Seg(points[i], points[(i + 1) % points.Count]));

    private Pt Middle => new(Points.Average(p => p.X), Points.Average(p => p.Y));

    private string Label(Drawing drawing)
    {
        string SquareMetres() => (Area * drawing.MetresPerUnit * drawing.MetresPerUnit).ToString("0.00", CultureInfo.InvariantCulture) + " m²";
        return Element switch
        {
            Slab => $"SLAB {drawing.Format(Size)}\n{SquareMetres()}",
            Opening => "OPENING", Shaft => "SHAFT", Duct => "DUCT",
            Roof => Note.Length > 0 ? $"ROOF {Note}" : "ROOF",
            Ramp => $"UP {Note}".TrimEnd(),
            Cabinet or Parking => Note,
            Plot => $"PLOT {SquareMetres()}", BuiltUp => $"PLINTH AREA {SquareMetres()}", Exempt => $"FSI EXEMPT {SquareMetres()}",
            _ => ""
        };
    }

    public IEnumerable<Entity> Parts(Drawing drawing)
    {
        foreach (var line in Lines()) yield return new LineEntity(line.A, line.B) { Layer = Layer };
        var rows = Label(drawing).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        // A roof's words stand above its arrow, the others in the middle.
        var at = Element == Ramp ? (Points[0] + Points[1]) * 0.5 : Outline ? Middle : default;
        if (Element == Roof) at += new Pt(0, Height * 2);
        for (var i = 0; i < rows.Length; i++)
            yield return new TextEntity(at + new Pt(0, Height * (1.6 * (rows.Length / 2.0 - i) - 1.3)), Height, 0, rows[i], 1) { Layer = Layer };
    }

    internal IEnumerable<Seg> Lines()
    {
        switch (Element)
        {
            case Ramp:
            {
                var (a, b) = (Points[0], Points[1]);
                var side = (b - a).Unit.Left * (Size / 2);
                var outline = Sides([a + side, b + side, b - side, a - side], true);
                var tip = a + (b - a) * 0.9;
                return outline.Append(new Seg(a + (b - a) * 0.1, tip)).Concat(Arrow.At(tip, b - a, Height).Select(l => new Seg(l.A, l.B)));
            }
            case Railing:
            {
                var posts = new List<Seg>();
                foreach (var side in Sides(Points, false))
                {
                    var (along, across) = ((side.B - side.A).Unit, (side.B - side.A).Unit.Left);
                    var count = Math.Max(1, (int)Math.Ceiling(side.Length / Math.Max(Size, Geo.Eps)));
                    for (var i = 0; i <= count && count <= 500; i++)
                    {
                        var p = side.A + along * (side.Length * i / count);
                        posts.Add(new(p - across * (Height / 2), p + across * (Height / 2)));
                    }
                }
                var rail = Height / 5;
                return Walls.Lines(Points, false, rail, rail).Select(l => new Seg(l.A, l.B)).Concat(posts);
            }
            case Counter:
            {
                // The wall edge as picked, and the front edge the counter's depth to its left.
                var front = Walls.Beside(Points, false, Size);
                return Sides(Points, false).Concat(Sides(front, false)).Append(new(Points[0], front[0])).Append(new(Points[^1], front[^1]));
            }
            default:
            {
                var sides = Sides(Points, true).ToList();
                if (Points.Count == 4 && Element is Opening or Shaft) sides.AddRange([new(Points[0], Points[2]), new(Points[1], Points[3])]);
                if (Points.Count == 4 && Element is Duct) sides.Add(new(Points[0], Points[2]));
                if (Element == Roof)
                {
                    var reach = Pt.Polar(Angle, Math.Sqrt(Area) / 4);
                    sides.Add(new(Middle - reach, Middle + reach));
                    sides.AddRange(Arrow.At(Middle + reach, reach, Height).Select(l => new Seg(l.A, l.B)));
                }
                return sides;
            }
        }
    }

    public override IEnumerable<Curve> Curves(Drawing drawing) => Lines().Cast<Curve>();

    public override Entity Apply(Xf xf) => this with
    {
        // A mirrored counter keeps its depth on the mirrored side.
        Points = Element == Counter && xf.Mirrored ? Points.Reverse().Select(xf.Apply).ToArray() : Points.Select(xf.Apply).ToArray(),
        Size = Size * xf.Factor, Height = Height * xf.Factor, Angle = xf.Vector(Pt.Polar(Angle, 1)).Angle
    };

    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => this with { Points = Points.Select(p => inside(p) ? p + by : p).ToArray() };
}
