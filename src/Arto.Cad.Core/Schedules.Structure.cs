using System.Globalization;

namespace Arto.Cad;

/// <summary>The frame, stairs, levels and layers as tables. Sizes are measured from the drawing; what is not drawn is said in the basis.</summary>
public static class StructureSchedules
{
    private static string N(double value, string form = "0.##") => value.ToString(form, CultureInfo.InvariantCulture);

    /// <summary>From one floor to the next in millimetres; the usual 3 m, or 10 feet, where there is none above.</summary>
    public static double Storey(Drawing drawing, string level)
    {
        var here = drawing.Levels.FirstOrDefault(l => l.Name.Equals(level, StringComparison.OrdinalIgnoreCase));
        var above = here is null ? null : drawing.Levels.Where(l => Levels.IsFloor(l.Name) && l.Elevation > here.Elevation).MinBy(l => l.Elevation);
        return above is null ? drawing.Imperial ? 3048 : 3000 : Math.Round((above.Elevation - here!.Elevation) * drawing.MetresPerUnit * 1000, 3);
    }

    public sealed record Column(string Mark, string Floor, double Width, double Depth, bool Round, double Height, int Count, string Numbers)
    {
        public double Concrete => (Round ? Math.PI * Width * Width / 4 : Width * Depth) * Height / 1e9 * Count;
        public double Shuttering => (Round ? Math.PI * Width : 2 * (Width + Depth)) * Height / 1e6 * Count;
    }

    private static IEnumerable<Entity> Standing(Drawing drawing) => drawing.Entities.Where(e => Levels.IsFloor(e.Level) && !Disciplines.Sketch(e.Layer));

    public static IReadOnlyList<Column> Columns(Drawing drawing)
    {
        var mm = drawing.MetresPerUnit * 1000;
        var slab = Standards.Height(drawing, "slab");
        var written = drawing.Entities.OfType<TextEntity>().Where(t => t.Key.StartsWith(Commands.NumberKey, StringComparison.Ordinal)).GroupBy(t => t.Key).ToDictionary(g => g.Key, g => g.First().Text);
        return Standing(drawing).Where(Junctions.IsColumn).Cast<PolyEntity>().Select(poly =>
        {
            var round = poly.Vertices.Any(v => v.Bulge != 0);
            var points = round ? [] : poly.Vertices.Select(v => v.P).ToList();
            // Measured along its own sides, so that a turned column keeps its size.
            var along = points.Count > 1 ? (points[1] - points[0]).Unit : new Pt(1, 0);
            var outline = round ? Geo.Flatten(poly.Edges()) : points;
            double Span(Pt way) => (outline.Max(p => Pt.Dot(p, way)) - outline.Min(p => Pt.Dot(p, way))) * mm;
            var (w, d) = (Math.Round(Span(along), 1), Math.Round(Span(along.Left), 1));
            var type = Standards.Find(drawing, Standards.Column, poly.TypeCode);
            if (type is not null && Math.Abs(type.Width - w) > 1) (w, d) = (d, w);
            return (Mark: poly.TypeCode, Floor: Openings.Floor(poly.Level), Width: type is null && !round ? Math.Min(w, d) : w, Depth: type is null && !round ? Math.Max(w, d) : d, Round: round, High: Storey(drawing, poly.Level) - slab, poly.Key);
        }).GroupBy(c => (c.Mark, c.Floor, c.Width, c.Depth, c.Round, c.High)).Select(g => new Column(g.Key.Mark, g.Key.Floor, g.Key.Width, g.Key.Depth, g.Key.Round, g.Key.High, g.Count(),
            // The numbers that AUTONUMBER wrote on them.
            string.Join(", ", g.Where(c => c.Key.Length > 0).Select(c => written.GetValueOrDefault(Commands.NumberKey + c.Key, "")).Where(t => t.Length > 0).Order(StringComparer.Ordinal))))
            .OrderBy(c => c.Floor, StringComparer.Ordinal).ThenBy(c => c.Mark, StringComparer.Ordinal).ThenBy(c => c.Width * c.Depth).ToList();
    }

    public static Schedule ColumnTable(Drawing drawing)
    {
        var columns = Columns(drawing);
        var rows = columns.Select(c => (IReadOnlyList<string>)[c.Mark, c.Numbers, c.Round ? $"{Standards.Show(drawing, c.Width)} round" : $"{Standards.Show(drawing, c.Width)} x {Standards.Show(drawing, c.Depth)}",
            Standards.Show(drawing, c.Height), c.Floor, N(c.Count), N(c.Concrete, "0.000"), N(c.Shuttering)]).ToList();
        if (rows.Count > 0) rows.Add(["Total", "", "", "", "", N(columns.Sum(c => c.Count)), N(columns.Sum(c => c.Concrete), "0.000"), N(columns.Sum(c => c.Shuttering))]);
        return new("Schedule of columns", ["Mark", "Numbers", "Size", "Height", "Floor", "Nos", "Concrete m³", "Formwork m²"], rows);
    }

    /// <summary>The marked stairs, one for each plan drawn; a section alone counts too, but never beside its plan.</summary>
    public static IReadOnlyList<(string Mark, Stair Stair, Answers Answers, int Count)> Stairs(Drawing drawing) => Design.In(drawing)
        .Where(p => p.Design is StairDesign && !Disciplines.Sketch(p.Anchor.Layer)).GroupBy(p => p.Mark, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.Ordinal)
        .Select(g => (g.Key, Stair.Of(g.First().Answers), g.First().Answers, Math.Max(1, g.Count(p => p.View == "Plan")))).ToList();

    public static Schedule StairTable(Drawing drawing) => new("Schedule of stairs",
        ["Mark", "Kind", "Width", "Risers", "Riser", "Tread", "Nos", "Waist m³", "Steps m³", "Landing m³", "Concrete m³", "Formwork m²", "Finish m²", "Skirting m"],
        Stairs(drawing).Select(x =>
        {
            var (s, n) = (x.Stair, x.Count);
            return (IReadOnlyList<string>)[x.Mark, s.Kind switch { "LShape" => "L-shaped", "UShape" => "U-shaped", "Dogleg" => "Dog-leg", _ => "Straight" } + (s.Winders > 0 ? ", winders" : "") + (s.Folded ? ", folded" : ""),
                Standards.Show(drawing, s.Width), N(s.Risers), Standards.Show(drawing, s.Riser), Standards.Show(drawing, s.Going), N(n), N(s.WaistConcrete * n, "0.000"), N(s.StepConcrete * n, "0.000"),
                N(s.LandingConcrete * n, "0.000"), N(s.Concrete * n, "0.000"), N(s.Shuttering * n), N(s.Finish * n), N(s.Skirting * n)];
        }).ToList());

    public static Schedule Bars(Drawing drawing)
    {
        var rows = new List<IReadOnlyList<string>>();
        var total = 0.0;
        foreach(var member in drawing.Entities.Where(e=>e.Reinforcement is { Layers.Length:>0 } && !Levels.IsView(e.Level) && !Disciplines.Sketch(e.Layer)))
        {
            var detail=member.Reinforcement!.Resolved(drawing,member);
            detail.Size(drawing,member);
            foreach(var bar in detail.Layers)
            {
                var length=bar.Cut/1000;
                var kg=bar.Mass*length*bar.Count;
                total+=(double)kg;
                rows.Add([member.Level+" "+detail.Member,detail.Kind+" "+bar.Face+" "+bar.Role+bar.Zone,
                    bar.Mark+" "+bar.Grade+" "+bar.Shape,N((double)bar.Dia),bar.Spacing>0?N((double)bar.Spacing)+" mm":"—",
                    N(bar.Count),N((double)length,"0.000"),N((double)(bar.Count*length)),N((double)kg)]);
            }
        }
        foreach (var (mark, stair, answers, count) in Stairs(drawing))
            foreach (var bar in StairDesign.Steel(answers, stair))
            {
                total += bar.Weight * count;
                rows.Add([mark, bar.Where, bar.What, N(bar.Diameter), Standards.Show(drawing, bar.Spacing), N(bar.Count * count), N(bar.Length, "0.000"), N(bar.Count * count * bar.Length), N(bar.Weight * count)]);
            }
        if (rows.Count > 0) rows.Add(["Total", "", "", "", "", "", "", "", N(total)]);
        return new("Bar bending schedule", ["Location", "Position", "Bar mark and shape", "Size mm", "Spacing", "Total number", "Length m", "Total length m", "Mass kg"], rows);
    }

    internal sealed record SlabMeasure(ElementEntity Slab, ElementEntity[] Openings, double Concrete, double Soffit);

    internal static IEnumerable<SlabMeasure> SlabQuantities(Drawing drawing)
    {
        var elements = Standing(drawing).OfType<ElementEntity>().ToList();
        return SlabQuantities(drawing, elements.Where(e => e.Element == ElementEntity.Slab),
            elements.Where(e => e.Element is ElementEntity.Opening or ElementEntity.Shaft).ToArray());
    }

    private static IEnumerable<SlabMeasure> SlabQuantities(Drawing drawing, IEnumerable<ElementEntity> slabs,
        IReadOnlyList<ElementEntity> holes)
    {
        var metres = drawing.MetresPerUnit;
        foreach (var slab in slabs)
        {
            var openings = holes.Where(h => h.Level == slab.Level && h.Points.All(p => Geo.Inside(slab.Points, p))).ToArray();
            var soffit = (slab.Area - openings.Sum(h => h.Area)) * metres * metres;
            yield return new(slab, openings, soffit * slab.Size * metres, soffit);
        }
    }

    /// <summary>Concrete and formwork of the frame by member.</summary>
    public static Schedule Summary(Drawing drawing)
    {
        var metres = drawing.MetresPerUnit;
        var rows = new List<IReadOnlyList<string>>();
        double allConcrete = 0, allShuttering = 0;
        void Row(string what, int count, double concrete, double shuttering, string basis)
        {
            if (count == 0) return;
            (allConcrete, allShuttering) = (allConcrete + concrete, allShuttering + shuttering);
            rows.Add([what, N(count), N(concrete, "0.000"), N(shuttering), basis]);
        }
        var columns = Columns(drawing);
        Row("Columns", columns.Sum(c => c.Count), columns.Sum(c => c.Concrete), columns.Sum(c => c.Shuttering), "Floor height less slab");

        var elements = Standing(drawing).OfType<ElementEntity>().ToList();
        var slabs = elements.Where(e => e.Element == ElementEntity.Slab).ToList();
        var holes = elements.Where(e => e.Element is ElementEntity.Opening or ElementEntity.Shaft).ToList();
        var bodies = Standing(drawing).Where(Junctions.IsColumn).Select(c => (c.Level, Body: Junctions.Outline(drawing, c))).ToList();
        double beamConcrete = 0, beamShuttering = 0;
        var beams = Standing(drawing).OfType<PolyEntity>().Where(p => p is { Closed: true, Vertices.Count: 4 } && p.Layer.Equals("S-BEAM", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var beam in beams)
        {
            var corners = beam.Vertices.Select(v => v.P).ToArray();
            var sides = (A: corners[0].DistanceTo(corners[1]), B: corners[1].DistanceTo(corners[2]));
            // Its middle line, along the longer side.
            var axis = sides.A >= sides.B ? new Seg((corners[0] + corners[3]) * 0.5, (corners[1] + corners[2]) * 0.5) : new Seg((corners[0] + corners[1]) * 0.5, (corners[3] + corners[2]) * 0.5);
            var width = Math.Min(sides.A, sides.B);
            var held = Junctions.Covered(bodies.Where(b => b.Level == beam.Level).Select(b => b.Body), axis, width / 2).Sum(c => c.To - c.From);
            var length = Math.Max(0, axis.Length - held) * metres;
            var deep = (Standards.Find(drawing, Standards.Beam, beam.TypeCode) is { Height: > 0 } type ? type.Height : Standards.Height(drawing, "beam")) / 1000;
            // The slab is counted whole, so a beam under one is only what hangs below it.
            var over = slabs.FirstOrDefault(s => s.Level == beam.Level && Geo.Inside(s.Points, axis.At(0.5)));
            var below = Math.Max(0, deep - (over is null ? 0 : over.Size * metres));
            beamConcrete += length * width * metres * below;
            beamShuttering += length * (2 * below + width * metres);
        }
        Row("Beams", beams.Count, beamConcrete, beamShuttering, "Between columns, depth below the slab");
        var slabMeasures = SlabQuantities(drawing, slabs, holes).ToArray();
        Row("Slabs", slabMeasures.Length, slabMeasures.Sum(s => s.Concrete), slabMeasures.Sum(s => s.Soffit), "Area less openings; soffit only");
        var lintel = (drawing.Imperial ? 6 * 25.4 : 150) / 1000;
        var lintels = Standing(drawing).OfType<PolyEntity>().Where(p => p is { Closed: true, Vertices.Count: 4 } && p.Layer.Equals("S-LNTL", StringComparison.OrdinalIgnoreCase)).ToList();
        double lintelConcrete = 0, lintelShuttering = 0;
        foreach (var one in lintels)
        {
            var (a, b) = (one.Vertices[0].P.DistanceTo(one.Vertices[1].P) * metres, one.Vertices[1].P.DistanceTo(one.Vertices[2].P) * metres);
            lintelConcrete += a * b * lintel;
            lintelShuttering += 2 * Math.Max(a, b) * lintel + a * b;
        }
        Row("Lintels", lintels.Count, lintelConcrete, lintelShuttering, $"{Standards.Show(drawing, lintel * 1000)} deep");
        var stairs = Stairs(drawing);
        Row("Stairs", stairs.Sum(s => s.Count), stairs.Sum(s => s.Stair.Concrete * s.Count), stairs.Sum(s => s.Stair.Shuttering * s.Count), "Flight slab, steps and landing");
        if (rows.Count > 0) rows.Add(["Total", "", N(allConcrete, "0.000"), N(allShuttering), ""]);
        return new("Schedule of structural members", ["Member", "Nos", "Concrete m³", "Formwork m²", "Basis"], rows);
    }

    public static Schedule LevelTable(Drawing drawing) => new("Schedule of levels", ["Level", "Cumulative elevation", "Floor to floor above", "Objects"],
        drawing.Levels.Where(l => Levels.IsFloor(l.Name)).OrderByDescending(l => l.Elevation).Select(l =>
        {
            var above = drawing.Levels.Where(o => Levels.IsFloor(o.Name) && o.Elevation > l.Elevation).MinBy(o => o.Elevation);
            return (IReadOnlyList<string>)[l.Name, drawing.Format(l.Elevation), above is null ? "" : drawing.Format(above.Elevation - l.Elevation),
                N(drawing.Entities.Count(e => e.Level.Equals(l.Name, StringComparison.OrdinalIgnoreCase)))];
        }).ToList());

    public static Schedule LayerTable(Drawing drawing) => new("Schedule of layers", ["Layer", "Use", "Colour", "Line", "Weight mm", "Objects"],
        drawing.Layers.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).Select(l => (IReadOnlyList<string>)[l.Name, Mcp.UseOf(l.Name), N(l.Color),
            char.ToUpperInvariant(l.LineType[0]) + l.LineType[1..].ToLowerInvariant(), l.Weight > 0 ? N(l.Weight) : "",
            N(drawing.Entities.Count(e => e.Layer.Equals(l.Name, StringComparison.OrdinalIgnoreCase)))]).ToList());
}
