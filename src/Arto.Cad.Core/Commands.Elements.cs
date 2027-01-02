using System.Globalization;

namespace Arto.Cad;

public static partial class Commands
{
    private static double Mm(Session s, double millimetres) => millimetres * 0.001 / s.Drawing.MetresPerUnit;
    // The usual size in the project's system: millimetres when metric, inches when imperial.
    private static double Usually(Session s, double metric, double imperial) => Mm(s, s.Drawing.Imperial ? imperial * 25.4 : metric);

    private static ElementEntity Make(Session s, string element, IReadOnlyList<Pt> points, double size, string layer, int color, string lineType = LineTypes.Continuous) =>
        new(element, points, size, s.Drawing.TextHeight) { Layer = EnsureLayer(s, layer, color, lineType) };

    /// <summary>Asks for the corners of a shape: a rectangle by two corners, or its corners one by one.</summary>
    private static IEnumerable<Prompt> Corners(Session s, List<Pt> corners, string what, params string[] more)
    {
        var first = new Prompt(Ask.Point, $"Specify first corner of the {what}", ["Polygon", .. more]);
        yield return first;
        if (first.Entered) yield break;
        if (first.Keyword == "Polygon")
        {
            while (true)
            {
                var next = new Prompt(Ask.Point, "Specify next corner <close>")
                {
                    From = corners.Count > 0 ? corners[^1] : null,
                    Preview = p => corners.Count > 0 ? [new PolyEntity([.. corners.Select(c => new Vertex(c)), new(p)], true)] : []
                };
                yield return next;
                if (next.Entered) break;
                corners.Add(next.Point);
            }
            if (corners.Count < 3) corners.Clear();
            yield break;
        }
        static Pt[] Box(Pt a, Pt c) => [new(Math.Min(a.X, c.X), Math.Min(a.Y, c.Y)), new(Math.Max(a.X, c.X), Math.Min(a.Y, c.Y)),
            new(Math.Max(a.X, c.X), Math.Max(a.Y, c.Y)), new(Math.Min(a.X, c.X), Math.Max(a.Y, c.Y))];
        var other = new Prompt(Ask.Point, "Specify opposite corner")
        {
            From = first.Point, Offsets = true, Preview = p => [new PolyEntity(Box(first.Point, p).Select(c => new Vertex(c)).ToArray(), true)]
        };
        yield return other;
        if (other.Entered) yield break;
        if (Math.Abs(other.Point.X - first.Point.X) <= Geo.Eps || Math.Abs(other.Point.Y - first.Point.Y) <= Geo.Eps)
            throw new InvalidOperationException("That has no size.");
        corners.AddRange(Box(first.Point, other.Point));
    }

    private static IEnumerable<Prompt> Outlined(Session s, string element, Func<double> size, string layer, int color, string lineType)
    {
        var corners = new List<Pt>();
        foreach (var prompt in Corners(s, corners, element.ToLowerInvariant())) yield return prompt;
        if (corners.Count > 2) Add(s, Make(s, element, corners, size(), layer, color, lineType));
    }

    private static IEnumerable<Prompt> Slab(Session s)
    {
        var thick = Standards.Height(s.Drawing, "slab");
        while (true)
        {
            var corners = new List<Pt>();
            var again = false;
            foreach (var prompt in Corners(s, corners, $"slab ({Standards.Show(s.Drawing, thick)} thick)", "Thickness"))
            {
                yield return prompt;
                if (prompt.Keyword == "Thickness") { again = true; break; }
            }
            if (!again)
            {
                if (corners.Count > 2) Add(s, Make(s, ElementEntity.Slab, corners, Mm(s, thick), "S-SLAB", 30, "DASHED"));
                yield break;
            }
            var wanted = new Prompt(Ask.Distance, $"Slab thickness, usually {string.Join(", ", Standards.Slabs(s.Drawing.Imperial).Select(t => Standards.Show(s.Drawing, t)))}");
            yield return wanted;
            if (wanted.Entered || wanted.Value <= 0) continue;
            thick = Millimetres(s, wanted.Value);
            s.Say(Standards.Basis("slab", thick));
        }
    }

    private static IEnumerable<Prompt> FloorOpening(Session s) => Outlined(s, ElementEntity.Opening, () => 0, "A-FLOR-OPNG", 8, LineTypes.Continuous);
    private static IEnumerable<Prompt> Shaft(Session s) => Outlined(s, ElementEntity.Shaft, () => 0, "A-FLOR-OPNG", 8, LineTypes.Continuous);
    private static IEnumerable<Prompt> Duct(Session s) => Outlined(s, ElementEntity.Duct, () => 0, "M-HVAC-DUCT", 6, LineTypes.Continuous);
    private static IEnumerable<Prompt> PlotOutline(Session s) => Outlined(s, ElementEntity.Plot, () => 0, "A-SITE-PROP", 1, "CENTER");
    private static IEnumerable<Prompt> BuiltUpOutline(Session s)
    {
        var corners = new List<Pt>();
        var exempt = false;
        do
        {
            var again = false;
            foreach (var prompt in Corners(s, corners, exempt ? "area exempt from FSI" : "plinth area", exempt ? [] : ["Exempt"]))
            {
                yield return prompt;
                if (prompt.Keyword == "Exempt") { exempt = again = true; break; }
            }
            if (!again) break;
        } while (true);
        if (corners.Count > 2) Add(s, Make(s, exempt ? ElementEntity.Exempt : ElementEntity.BuiltUp, corners, 0, "A-AREA-PLTH", 6, "DASHED"));
    }

    private static IEnumerable<Prompt> Roof(Session s)
    {
        var corners = new List<Pt>();
        foreach (var prompt in Corners(s, corners, "roof")) yield return prompt;
        if (corners.Count < 3) yield break;
        var fall = new Prompt(Ask.Text, "Slope <1:100>");
        yield return fall;
        var middle = new Pt(corners.Average(p => p.X), corners.Average(p => p.Y));
        var towards = new Prompt(Ask.Point, "Pick the way it drains") { From = middle };
        yield return towards;
        Add(s, Make(s, ElementEntity.Roof, corners, 0, "A-ROOF", 2) with
        {
            Note = fall.Entered ? "1:100" : fall.Text, Angle = towards.Entered ? -Math.PI / 2 : (towards.Point - middle).Angle
        });
    }

    private static IEnumerable<Prompt> Ramp(Session s)
    {
        var rise = new Prompt(Ask.Distance, $"Rise of the ramp <{s.Drawing.Format(Usually(s, 450, 18))}>");
        yield return rise;
        var height = rise.Entered ? Usually(s, 450, 18) : rise.Value;
        var fall = new Prompt(Ask.Number, "Slope, one in <12>");
        yield return fall;
        var one = fall.Entered ? 12 : fall.Value;
        if (height <= 0 || one <= 0) throw new ArgumentException("A ramp needs a rise and a slope.");
        var width = Usually(s, 1200, 48);
        var foot = new Prompt(Ask.Point, "Specify the middle of the foot of the ramp");
        yield return foot;
        if (foot.Entered) yield break;
        var note = string.Create(CultureInfo.InvariantCulture, $"1:{one:0.##}");
        // The length follows from the rise and slope; the pick gives the way up.
        ElementEntity At(Pt towards) => Make(s, ElementEntity.Ramp, [foot.Point, foot.Point + (towards - foot.Point).Unit * (height * one)], width, "A-FLOR-RAMP", 2)
            with { Note = note };
        var way = new Prompt(Ask.Point, "Pick the way up") { From = foot.Point, Preview = p => p.DistanceTo(foot.Point) > Geo.Eps ? [At(p)] : [] };
        yield return way;
        if (way.Entered || way.Point.DistanceTo(foot.Point) <= Geo.Eps) yield break;
        Add(s, At(way.Point));
        s.Say($"{s.Drawing.Format(height * one)} long for a rise of {s.Drawing.Format(height)}.");
    }

    private static IEnumerable<Prompt> Path(Session s, List<Pt> points)
    {
        while (true)
        {
            var next = new Prompt(Ask.Point, points.Count == 0 ? "Specify start point" : "Specify next point")
            {
                From = points.Count > 0 ? points[^1] : null,
                Preview = p => points.Count > 0 ? [new PolyEntity([.. points.Select(c => new Vertex(c)), new(p)], false)] : []
            };
            yield return next;
            if (next.Entered) break;
            if (points.Count == 0 || next.Point.DistanceTo(points[^1]) > Geo.Eps) points.Add(next.Point);
        }
    }

    private static IEnumerable<Prompt> Railing(Session s)
    {
        var points = new List<Pt>();
        foreach (var prompt in Path(s, points)) yield return prompt;
        if (points.Count > 1) Add(s, Make(s, ElementEntity.Railing, points, Usually(s, 1000, 36), "A-FLOR-HRAL", 8));
    }

    private static IEnumerable<Prompt> Counter(Session s)
    {
        var depth = new Prompt(Ask.Distance, $"Counter depth <{s.Drawing.Format(Usually(s, 600, 24))}>");
        yield return depth;
        var size = depth.Entered ? Usually(s, 600, 24) : depth.Value;
        if (size <= 0) throw new ArgumentException("A counter needs a depth.");
        s.Say("Pick along the wall with the room on your left.");
        var points = new List<Pt>();
        foreach (var prompt in Path(s, points)) yield return prompt;
        if (points.Count > 1) Add(s, Make(s, ElementEntity.Counter, points, size, "A-FLOR-CASE", 2));
    }

    private static readonly (string Kind, string Letter, double Depth, double Inches)[] CabinetKinds =
        [("Base", "BU", 600, 24), ("Wall", "WU", 350, 12), ("Tall", "TU", 600, 24)];

    /// <summary>A run of kitchen units along a wall, one after another by their widths.</summary>
    private static IEnumerable<Prompt> Cabinets(Session s)
    {
        var kind = new Prompt(Ask.Word, "Units <Base>", "Base", "Wall", "Tall");
        yield return kind;
        var unit = CabinetKinds.First(k => k.Kind == (kind.Entered ? "Base" : kind.Keyword));
        var start = new Prompt(Ask.Point, "Specify the wall corner where the run starts");
        yield return start;
        if (start.Entered) yield break;
        var along = new Prompt(Ask.Point, "Pick along the wall, with the room on your left") { From = start.Point };
        yield return along;
        if (along.Entered || along.Point.DistanceTo(start.Point) <= Geo.Eps) yield break;
        var widths = new Prompt(Ask.Text, $"Unit widths in {s.Drawing.DraftUnit}, such as {(s.Drawing.Imperial ? "24,24,18 or 3x24" : "600,600,450 or 3x600")}");
        yield return widths;
        if (widths.Entered) yield break;
        var (u, depth) = ((along.Point - start.Point).Unit, Usually(s, unit.Depth, unit.Inches));
        var at = start.Point;
        foreach (var width in Bays(s, widths.Text))
        {
            var next = at + u * width;
            // A unit is named by its width in millimetres, or in inches.
            var named = width * s.Drawing.MetresPerUnit / (s.Drawing.Imperial ? 0.0254 : 0.001);
            var name = string.Create(CultureInfo.InvariantCulture, $"{unit.Letter} {named:0.#}");
            Add(s, Make(s, ElementEntity.Cabinet, [at, next, next + u.Left * depth, at + u.Left * depth], depth, "A-FLOR-CASE", 2) with { Note = name });
            at = next;
        }
    }

    private static IEnumerable<Prompt> ParkingBays(Session s)
    {
        var count = new Prompt(Ask.Number, "Number of bays <1>");
        yield return count;
        var n = count.Entered ? 1 : (int)count.Value;
        if (n is < 1 or > 200) throw new ArgumentException("From 1 to 200 bays.");
        var (width, length) = (Usually(s, 2500, 102), Usually(s, 5000, 216));
        var corner = new Prompt(Ask.Point, "Specify the first corner of the row");
        yield return corner;
        if (corner.Entered) yield break;
        var had = s.Drawing.Entities.OfType<ElementEntity>().Count(e => e.Element == ElementEntity.Parking);
        ElementEntity Bay(Pt along, int i)
        {
            var u = (along - corner.Point).Unit;
            var at = corner.Point + u * (width * i);
            return Make(s, ElementEntity.Parking, [at, at + u * width, at + u * width + u.Left * length, at + u.Left * length], width, "A-SITE-PRKG", 8)
                with { Note = $"P{had + i + 1}" };
        }
        var way = new Prompt(Ask.Point, "Pick the way the row runs; bays lie to its left")
        {
            From = corner.Point, Preview = p => p.DistanceTo(corner.Point) > Geo.Eps ? Enumerable.Range(0, n).Select(i => (Entity)Bay(p, i)) : []
        };
        yield return way;
        if (way.Entered || way.Point.DistanceTo(corner.Point) <= Geo.Eps) yield break;
        foreach (var bay in Enumerable.Range(0, n).Select(i => Bay(way.Point, i)).ToList()) Add(s, bay);
    }

    // Parapets and compound walls are walls of their own types.
    private static IEnumerable<Prompt> WallOf(Session s, string code)
    {
        var type = s.WallType;
        s.WallType = code;
        try
        {
            foreach (var prompt in Wall(s)) yield return prompt;
        }
        finally { s.WallType = type; }
    }

    private static IEnumerable<Prompt> Parapet(Session s) => WallOf(s, "PW");
    private static IEnumerable<Prompt> CompoundWall(Session s) => WallOf(s, "CW");

    /// <summary>A two-leaf gate standing in a wall.</summary>
    private static IEnumerable<Prompt> Gate(Session s)
    {
        var width = Usually(s, 3000, 120);
        while (true)
        {
            var pick = new Prompt(Ask.Point, $"Pick the middle of the gate on a wall (width {s.Drawing.Format(width)})", "Width");
            yield return pick;
            if (pick.Entered) yield break;
            if (pick.Keyword == "Width")
            {
                var wanted = new Prompt(Ask.Distance, "Specify gate width");
                yield return wanted;
                if (!wanted.Entered && wanted.Value > 0) width = wanted.Value;
                continue;
            }
            if (Walls.Find(s.Drawing, pick.Point) is not { } place)
            {
                if (s.Scripting) throw new InvalidOperationException("No wall there.");
                s.Say("No wall there.");
                continue;
            }
            if (place.First is not WallEntity) Walls.Cut(s.Drawing, place, width);
            var name = Walls.Gate(s.Drawing, width, place.Thickness);
            s.Drawing.Add(new InsertEntity(name, place.Middle, 1, 1, place.Angle) { Layer = EnsureLayer(s, "A-SITE-GATE", 2) });
        }
    }
}
