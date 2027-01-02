namespace Arto.Cad;

public static partial class Commands
{
    /// <summary>
    /// RECTANG as AutoCAD takes it: two corners, where the second may be typed as length,width; or Dimensions or Area,
    /// then a point for the side it goes to; Rotation turns it.
    /// </summary>
    private static IEnumerable<Prompt> Rectangle(Session s)
    {
        var first = new Prompt(Ask.Point, "Specify first corner");
        yield return first;
        if (first.Entered) yield break;
        var corner = first.Point;
        var turn = 0.0;

        // The opposite corner as it lies along the rectangle's own sides.
        Pt Local(Pt p) => Turned(p - corner, -turn);
        PolyEntity Shape(Pt size) => new(new[] { default, new Pt(size.X, 0), size, new Pt(0, size.Y) }
            .Select(v => new Vertex(corner + Turned(v, turn))).ToArray(), true);

        while (true)
        {
            var other = new Prompt(Ask.Point, "Specify other corner or length,width", "Area", "Dimensions", "Rotation")
            {
                From = corner, Offsets = true, Preview = p => [Shape(Local(p))]
            };
            yield return other;
            if (other.Entered) yield break;
            if (other.Keyword == "Rotation")
            {
                var angle = new Prompt(Ask.Number, "Specify rotation angle (degrees)");
                yield return angle;
                if (!angle.Entered) turn = angle.Value * Math.PI / 180;
                continue;
            }

            Pt size;
            if (other.Keyword == "Dimensions")
            {
                var usual = s.RectangleSize != default ? s.RectangleSize : new(1 / s.Drawing.MetresPerUnit, 1 / s.Drawing.MetresPerUnit);
                var length = new Prompt(Ask.Distance, $"Specify length <{s.Drawing.Format(usual.X)}>");
                yield return length;
                var width = new Prompt(Ask.Distance, $"Specify width <{s.Drawing.Format(usual.Y)}>");
                yield return width;
                size = new(Math.Abs(length.Entered ? usual.X : length.Value), Math.Abs(width.Entered ? usual.Y : width.Value));
            }
            else if (other.Keyword == "Area")
            {
                var area = new Prompt(Ask.Number, "Enter area of the rectangle in drawing units");
                yield return area;
                if (area.Entered) yield break;
                var side = new Prompt(Ask.Word, "Calculate from", "Length", "Width");
                yield return side;
                var given = new Prompt(Ask.Distance, $"Enter the {(side.Keyword == "Width" ? "width" : "length")}");
                yield return given;
                if (given.Entered || given.Value <= 0 || area.Value <= 0) throw new ArgumentException("A rectangle needs a width and a height.");
                size = side.Keyword == "Width" ? new(area.Value / given.Value, given.Value) : new(given.Value, area.Value / given.Value);
            }
            else
            {
                Draw(Local(other.Point));
                yield break;
            }
            if (size.X <= Geo.Eps || size.Y <= Geo.Eps) throw new ArgumentException("A rectangle needs a width and a height.");
            s.RectangleSize = size;

            Pt Toward(Pt p) => new(Local(p).X < 0 ? -size.X : size.X, Local(p).Y < 0 ? -size.Y : size.Y);
            var way = new Prompt(Ask.Point, "Pick the side it goes to <up and right>") { From = corner, Preview = p => [Shape(Toward(p))] };
            yield return way;
            Draw(way.Entered ? size : Toward(way.Point));
            yield break;
        }

        void Draw(Pt size)
        {
            if (Math.Abs(size.X) <= Geo.Eps || Math.Abs(size.Y) <= Geo.Eps) throw new ArgumentException("A rectangle needs a width and a height.");
            Add(s, Shape(size));
        }

        static Pt Turned(Pt v, double angle) =>
            angle == 0 ? v : new(v.X * Math.Cos(angle) - v.Y * Math.Sin(angle), v.X * Math.Sin(angle) + v.Y * Math.Cos(angle));
    }
}
