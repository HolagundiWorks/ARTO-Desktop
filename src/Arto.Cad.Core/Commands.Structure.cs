using System.Globalization;

namespace Arto.Cad;

public static partial class Commands
{
    /// <summary>Bay widths as typed: "3000,4500" or "3x4000".</summary>
    private static double[] Bays(Session s, string text)
    {
        var bays = new List<double>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pieces = part.Split(['x', 'X'], StringSplitOptions.TrimEntries);
            var count = 1;
            if (pieces.Length > 2 || pieces.Length == 2 && !int.TryParse(pieces[0], CultureInfo.InvariantCulture, out count)
                || s.ParseLength(pieces[^1]) is not { } width || width <= 0 || count < 1 || bays.Count + count > 100)
                throw new InvalidOperationException("Give the bay widths as 3000,4500 or 3x4000.");
            bays.AddRange(Enumerable.Repeat(width, count));
        }
        return [.. bays];
    }

    /// <summary>Where the lines of the grid layer cross.</summary>
    private static List<Pt> Intersections(Drawing drawing)
    {
        var lines = drawing.Entities.OfType<LineEntity>().Where(l => drawing.Visible(l) && l.Layer.Contains("GRID", StringComparison.OrdinalIgnoreCase))
            .Select(l => new Seg(l.A, l.B)).ToList();
        var points = new List<Pt>();
        for (var i = 0; i < lines.Count; i++)
            for (var j = i + 1; j < lines.Count; j++)
                foreach (var p in Geo.Intersect(lines[i], lines[j]))
                    if (lines[i].Param(p) is >= 0 and <= 1 && lines[j].Param(p) is >= 0 and <= 1 && !points.Any(q => q.DistanceTo(p) < 1e-6))
                        points.Add(p);
        return points;
    }

    private static IEnumerable<Prompt> Column(Session s)
    {
        var mm = 0.001 / s.Drawing.MetresPerUnit;
        while (true)
        {
            var type = Standards.Find(s.Drawing, Standards.Column, s.ColumnType);
            // A round column is held as a width without a depth.
            var round = type is null && s.ColumnSize is { X: > 0, Y: < 0 };
            var (w, d) = round ? (s.ColumnSize.X, s.ColumnSize.X) : type is not null ? (type.Width * mm, type.Height * mm)
                : s.ColumnSize is { X: > 0, Y: > 0 } kept ? (kept.X, kept.Y) : (230 * mm, 450 * mm);
            var what = type is null ? "" : type.Code + ", ";
            var pick = new Prompt(Ask.Point, $"Specify column centre ({what}{(round ? $"round {s.Drawing.Format(w)}" : $"size {s.Drawing.Format(w)} x {s.Drawing.Format(d)}")})",
                [.. Standards.All(s.Drawing, Standards.Column).Select(t => t.Code), "Size", "Round", "Grid"])
            {
                Preview = p => [Make(p)]
            };
            yield return pick;
            if (pick.Entered) yield break;
            if (pick.Keyword is not ("" or "Size" or "Round" or "Grid")) { s.ColumnType = pick.Keyword; continue; }
            if (pick.Keyword == "Round")
            {
                var across = new Prompt(Ask.Distance, "Specify the diameter");
                yield return across;
                if (!across.Entered && across.Value > 0) (s.ColumnType, s.ColumnSize) = ("", new(across.Value, -1));
                continue;
            }
            if (pick.Keyword == "Size")
            {
                s.ColumnType = "";
                var width = new Prompt(Ask.Distance, "Specify width along X");
                yield return width;
                var depth = new Prompt(Ask.Distance, "Specify depth along Y");
                yield return depth;
                if (!width.Entered && !depth.Entered && width.Value > 0 && depth.Value > 0) s.ColumnSize = new(width.Value, depth.Value);
                continue;
            }
            var layer = EnsureLayer(s, "A-COLS", 1);
            var code = type is null ? "" : Placing.Use(s.Drawing, Standards.Column, type.Code).Code;
            if (pick.Keyword == "Grid")
            {
                var points = Intersections(s.Drawing);
                if (points.Count == 0) throw new InvalidOperationException("There is no grid: draw one with GRID, or pick the centres.");
                foreach (var p in points) s.Drawing.Add(Make(p) with { Layer = layer, TypeCode = code });
                s.Say($"{points.Count} columns placed.");
                yield break;
            }
            s.Drawing.Add(Make(pick.Point) with { Layer = layer, TypeCode = code });

            // Two half circles make an outline that is a column like any other.
            PolyEntity Make(Pt c) => round ? new([new(c - new Pt(w / 2, 0), 1), new(c + new Pt(w / 2, 0), 1)], true) : new(
                [new(c + new Pt(-w / 2, -d / 2)), new(c + new Pt(w / 2, -d / 2)), new(c + new Pt(w / 2, d / 2)), new(c + new Pt(-w / 2, d / 2))], true);
        }
    }

    /// <summary>A beam in plan: a rectangle of its width along two points, on the beam layer.</summary>
    private static IEnumerable<Prompt> Beam(Session s)
    {
        var mm = 0.001 / s.Drawing.MetresPerUnit;
        while (true)
        {
            var type = Standards.Find(s.Drawing, Standards.Beam, s.BeamType);
            var width = type is not null ? type.Width * mm : s.BeamWidth > 0 ? s.BeamWidth : 230 * mm;
            var what = type is null ? "" : $"{type.Code} depth {Standards.Show(s.Drawing, type.Height)}, ";
            var start = new Prompt(Ask.Point, $"Specify beam start ({what}width {s.Drawing.Format(width)})",
                [.. Standards.All(s.Drawing, Standards.Beam).Select(t => t.Code), "Width"]);
            yield return start;
            if (start.Entered) yield break;
            if (start.Keyword is not ("" or "Width")) { s.BeamType = start.Keyword; continue; }
            if (start.Keyword == "Width")
            {
                s.BeamType = "";
                var wanted = new Prompt(Ask.Distance, "Specify beam width");
                yield return wanted;
                if (!wanted.Entered && wanted.Value > 0) s.BeamWidth = wanted.Value;
                continue;
            }
            var end = new Prompt(Ask.Point, "Specify beam end") { From = start.Point, Preview = p => p.DistanceTo(start.Point) > Geo.Eps ? [Make(p)] : [] };
            yield return end;
            if (end.Entered) yield break;
            if (end.Point.DistanceTo(start.Point) <= Geo.Eps) throw new InvalidOperationException("A beam needs two different points.");
            var code = type is null ? "" : Placing.Use(s.Drawing, Standards.Beam, type.Code).Code;
            s.Drawing.Add(Make(end.Point) with { Layer = EnsureLayer(s, "S-BEAM", 30, "HIDDEN"), TypeCode = code });

            PolyEntity Make(Pt to)
            {
                var side = (to - start.Point).Unit.Left * (width / 2);
                return new([new(start.Point - side), new(to - side), new(to + side), new(start.Point + side)], true);
            }
        }
    }

    /// <summary>A lintel over each door and window picked: the wall's thickness, bearing 150 mm on each side.</summary>
    private static IEnumerable<Prompt> Lintel(Session s)
    {
        var mm = 0.001 / s.Drawing.MetresPerUnit;
        var objects = Objects();
        yield return objects;
        var openings = Chosen(s, objects).OfType<InsertEntity>()
            .Where(i => i.Layer.Equals("A-DOOR", StringComparison.OrdinalIgnoreCase) || i.Layer.Equals("A-GLAZ", StringComparison.OrdinalIgnoreCase)).ToList();
        if (openings.Count == 0) throw new InvalidOperationException("Pick doors or windows, or ALL.");
        var placed = 0;
        foreach (var opening in openings)
        {
            var (width, thickness) = OpeningSize(s.Drawing, opening, 230 * mm);
            var half = Pt.Polar(opening.Rotation, width / 2 + 150 * mm);
            var side = half.Unit.Left * (thickness / 2);
            var at = opening.At;
            // One lintel to an opening.
            if (s.Drawing.Entities.OfType<PolyEntity>().Any(p => p.Level == opening.Level && p.Layer.Equals("S-LNTL", StringComparison.OrdinalIgnoreCase)
                && p.Vertices.Count == 4 && ((p.Vertices[0].P + p.Vertices[2].P) * 0.5).DistanceTo(at) < mm)) continue;
            s.Drawing.Add(new PolyEntity([new(at - half - side), new(at + half - side), new(at + half + side), new(at - half + side)], true)
                { Layer = EnsureLayer(s, "S-LNTL", 30, "DASHED"), Level = opening.Level });
            placed++;
        }
        s.Say($"{placed} lintels placed.");
    }

    // A wall opening's block is named for its width and thickness; any other is measured.
    private static (double Width, double Thickness) OpeningSize(Drawing drawing, InsertEntity opening, double usual)
    {
        var pieces = opening.Block.Split('_');
        double Size(string text) => double.Parse(text.Replace('P', '.'), CultureInfo.InvariantCulture);
        if (pieces is ["DOOR" or "WINDOW", var w, var t, ..]) return (Size(w), Size(t));
        var x = drawing.Blocks[opening.Block].Entities.SelectMany(e => Geo.Flatten(e.Curves(drawing))).Select(p => p.X).ToList();
        return ((x.Max() - x.Min()) * Math.Abs(opening.ScaleX), usual);
    }

    /// <summary>The standard layer, added to a drawing that does not have it.</summary>
    private static string EnsureLayer(Session s, string name, int color, string lineType = LineTypes.Continuous)
    {
        if (s.Drawing.Layers.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } existing) return existing.Name;
        s.Drawing.SetLayer(new(name, color, LineType: lineType));
        return name;
    }
}

public static partial class Commands
{
    private static IEnumerable<Prompt> LibraryBlock(Session s)
    {
        string name;
        while (true)
        {
            var which = new Prompt(Ask.Text, "Symbol name, or ? to list them", "?");
            yield return which;
            if (which.Entered) yield break;
            if (which.Keyword == "?")
            {
                foreach (var group in Library.Names.GroupBy(Library.Group))
                    s.Say($"{Library.Groups.GetValueOrDefault(group.Key, (Title: group.Key, Layer: "")).Title}: {string.Join(", ", group)}");
                continue;
            }
            if (Library.Find(which.Text) is { } found) { name = found; break; }
            if (s.Scripting) throw new InvalidOperationException($"There is no symbol {which.Text}. LIBRARY ? lists them.");
            s.Say($"There is no symbol {which.Text}. Type ? to list them.");
        }

        // The block and the others of its kind are made once, then put in the drawing when it is first placed.
        var made = s.Drawing.Snapshot();
        var placed = Library.Add(made, name);
        var standard = Library.Groups.GetValueOrDefault(Library.Group(name), (Title: name, Layer: "A-FURN")).Layer;
        var rotation = 0.0;
        InsertEntity Make(Pt at) => new(placed, at, 1, 1, rotation);
        void Keep() { foreach (var (key, block) in made.Blocks) s.Drawing.Blocks.TryAdd(key, block); }
        while (true)
        {
            var at = new Prompt(Ask.Point, $"Specify where to place {name}", "Rotate")
            {
                // The block is in the drawing while it is being placed, so that the ghost can be drawn.
                Preview = p => { Keep(); return [Make(p)]; }
            };
            yield return at;
            if (at.Entered) yield break;
            if (at.Keyword == "Rotate")
            {
                var angle = new Prompt(Ask.Number, "Specify rotation in degrees");
                yield return angle;
                if (!angle.Entered) rotation = angle.Value * Math.PI / 180;
                continue;
            }
            Keep();
            var layer = EnsureLayer(s, standard, LayerMap.Standard.FirstOrDefault(l => l.Name == standard)?.Color ?? 7);
            s.Drawing.Add(Make(at.Point) with { Layer = layer });
            if (!s.Drawing.InTab(layer)) s.Say($"Placed on {layer}, which the {s.Drawing.Tab} tab does not show.");
        }
    }
}
