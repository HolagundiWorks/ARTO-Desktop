using System.Globalization;

namespace Arto.Cad;

/// <summary>A table counted from the drawing each time it is asked for.</summary>
public sealed record Schedule(string Title, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows);

public static class Schedules
{
    public static readonly string[] Names = ["BOQ", "Openings", "Finishes", "FinishQuantities", "Furniture", "Cabinets", "Walls", "Specifications", "Areas",
        "Columns", "Structure", "Stairs", "Bars", "Levels", "Layers", "Boards", "Points", "Load", "Circuits", "Cables", "Switches"];

    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    public static Schedule Of(Drawing drawing, string name) => name switch
    {
        "BOQ" => BillOfQuantities(drawing),
        "Openings" => Openings(drawing),
        "Finishes" => Finishes(drawing),
        "FinishQuantities" => FinishQuantities(drawing),
        "Furniture" => Furniture(drawing),
        "Cabinets" => Cabinets(drawing),
        "Walls" => Walls(drawing),
        "Specifications" => new("Specifications", ["Code", "Description", "Material", "Finish", "Make"],
            Specifications.All(drawing).Select(s => (IReadOnlyList<string>)[s.Code, s.Description, s.Material, s.Finish, s.Make]).ToList()),
        "Areas" => Areas(drawing),
        "Columns" => StructureSchedules.ColumnTable(drawing),
        "Structure" => StructureSchedules.Summary(drawing),
        "Stairs" => StructureSchedules.StairTable(drawing),
        "Bars" => StructureSchedules.Bars(drawing),
        "Levels" => StructureSchedules.LevelTable(drawing),
        "Layers" => StructureSchedules.LayerTable(drawing),
        "Boards" or "Points" or "Load" or "Circuits" or "Cables" or "Switches" => Electrical.Schedule(drawing, name),
        _ => throw new InvalidOperationException($"Schedules are {string.Join(", ", Names)}.")
    };

    private static Schedule BillOfQuantities(Drawing drawing)
    {
        var sheet = Takeoff.Sheet(drawing, "");
        var rows = sheet.Rows.Select(r => (IReadOnlyList<string>)[r.Mark, r.Unit, r.Quantity.ToString("0.00##", CultureInfo.InvariantCulture), r.Inputs.StartsWith("BBS1|",StringComparison.Ordinal) ? "Bar bending schedule" : r.Inputs]).ToList();
        foreach (var member in StructureSchedules.Summary(drawing).Rows.Where(r => r[0] is not ("Total" or "Stairs" or "Slabs")))
        {
            rows.Add([$"{member[0]} concrete", "m3", member[2], member[4]]);
            rows.Add([$"{member[0]} formwork", "m2", member[3], member[4]]);
        }
        foreach (var item in sheet.Left) rows.Add([item, "", "", "Excluded: mixed units or non-positive net quantity"]);
        return new("Bill of quantities", ["Item", "Unit", "Quantity", "Measurement basis"], rows);
    }

    /// <summary>A block as it is counted: a socket and a switch drawn from one dynamic block are told apart.</summary>
    internal static string Named(string block) => DynamicBlocks.Parse(block) is { } v
        ? v.State.Length > 0 ? $"{v.Block} - {v.State}" : v.Block
        : block;

    /// <summary>The width a door or window block was drawn to, from its name, written as the project writes sizes.</summary>
    internal static string DrawnWidth(Drawing drawing, string block) =>
        DrawnMillimetres(drawing, block) is { } width ? Standards.Show(drawing, width) : "";

    private static double? DrawnMillimetres(Drawing drawing, string block) =>
        block.Split('_') is [_, var drawn, ..] && double.TryParse(drawn.Replace('P', '.'), CultureInfo.InvariantCulture, out var width)
            ? width * drawing.MetresPerUnit * 1000 : null;

    private static Schedule Openings(Drawing drawing)
    {
        var rows = drawing.Entities.OfType<InsertEntity>().Where(i => i.Code.Length > 0 && !Disciplines.Sketch(i.Layer))
            .GroupBy(i => (i.Code, i.Height, i.Sill)).OrderBy(g => g.Key.Code, StringComparer.OrdinalIgnoreCase).Select(group =>
            {
                var first = group.First();
                var window = first.Block.StartsWith("WINDOW", StringComparison.Ordinal);
                var type = Standards.Find(drawing, window ? Standards.Window : Standards.Door, first.Code);
                if (type is not null && !Placing.Fits(drawing, type, first)) type = null;
                var width = type is not null ? Standards.Show(drawing, type.Width) : DrawnWidth(drawing, first.Block);
                var height = Takeoff.OpeningHeight(drawing, first);
                var sill = !window ? 0 : first.Sill > 0 ? first.Sill : type?.Sill ?? Standards.Height(drawing, "sill");
                var kind = type?.Kind ?? Placing.OpeningKind(first.Block.Split('_'));
                return (IReadOnlyList<string>)[first.Code, kind, width, Standards.Show(drawing, height), window ? Standards.Show(drawing, sill) : "",
                    Number(group.Count()), string.Join(' ', group.Select(Arto.Cad.Openings.Number).Order()),
                    window ? "" : Arto.Cad.Openings.Designation(kind, type?.Width ?? DrawnMillimetres(drawing, first.Block) ?? 0, height * drawing.MetresPerUnit * 1000),
                    Specifications.Words(drawing, first.Code, type?.Spec ?? "")];
            }).ToList();
        return new("Schedule of doors and windows", ["Mark", "Kind", "Width", "Height", "Sill", "Nos", "Numbers", "IS 4021 size", "Specification"], rows);
    }

    private static Schedule Finishes(Drawing drawing) => new("Schedule of finishes",
        ["Room", "Name", "Area m²", "Floor", "Wall", "Ceiling", "Ceiling height"],
        drawing.Entities.OfType<RoomEntity>().OrderBy(r => r.Label, StringComparer.Ordinal).Select(r => (IReadOnlyList<string>)
            [r.Label, r.Name, Number(SquareMetres(drawing, r.Area)), r.FloorFinish, r.WallFinish, r.CeilingFinish, drawing.Format(r.CeilingHeight)]).ToList());

    // Each surface with its finish, then the total of the finish when it is on more than one.
    private static Schedule FinishQuantities(Drawing drawing)
    {
        var rows = new List<IReadOnlyList<string>>();
        static string Two(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);
        static string Written(string unit) => unit == "m2" ? "m²" : unit;
        foreach (var group in Arto.Cad.Finishes.Rows(drawing).GroupBy(r => (Name: r.Finish.ToUpperInvariant(), r.Unit)))
        {
            rows.AddRange(group.Select(r => (IReadOnlyList<string>)[r.Finish, r.Surface, r.Where, Two(r.Quantity), Written(r.Unit)]));
            if (group.Count() > 1) rows.Add(["Total " + group.First().Finish, "", "", Two(group.Sum(r => r.Quantity)), Written(group.Key.Unit)]);
        }
        return new("Schedule of finish quantities", ["Finish", "Surface", "Where", "Quantity", "Unit"], rows);
    }

    // Placed symbols other than openings and drawing annotations.
    private static Schedule Furniture(Drawing drawing) => new("Schedule of furniture and fixtures", ["Item", "Layer", "Nos", "Specification"],
        drawing.Entities.OfType<InsertEntity>()
            .Where(i => i.Code.Length == 0 && !Disciplines.Sketch(i.Layer) && !i.Block.StartsWith("ANNO-", StringComparison.Ordinal) && !i.Layer.Contains("ANNO", StringComparison.OrdinalIgnoreCase)
                && !i.Block.StartsWith("XREF", StringComparison.Ordinal))
            .GroupBy(i => (Name: Named(i.Block), i.Layer))
            .OrderBy(g => g.Key.Layer).ThenBy(g => g.Key.Name)
            .Select(g => (IReadOnlyList<string>)[g.Key.Name, g.Key.Layer, Number(g.Count()), Specifications.Words(drawing, g.Key.Name.Split(" - ")[0])]).ToList());

    private static Schedule Cabinets(Drawing drawing) => new("Schedule of cabinets", ["Unit", "Nos", "Specification"],
        drawing.Entities.OfType<ElementEntity>().Where(e => e.Element == ElementEntity.Cabinet).GroupBy(e => e.Note).OrderBy(g => g.Key)
            .Select(g => (IReadOnlyList<string>)[g.Key, Number(g.Count()), Specifications.Words(drawing, g.Key)]).ToList());

    private static Schedule Walls(Drawing drawing) => new("Schedule of walls", ["Type", "Material", "Thickness", "Length m"],
        drawing.Entities.OfType<WallEntity>().GroupBy(w => (w.Type, w.Thickness)).OrderBy(g => g.Key.Type)
            .Select(g => (IReadOnlyList<string>)[g.Key.Type, WallTypes.All(drawing).FirstOrDefault(t => t.Code == g.Key.Type)?.Material ?? "",
                drawing.Format(g.Key.Thickness), Number(g.Sum(w => w.Length) * drawing.MetresPerUnit)]).ToList());

    private static double SquareMetres(Drawing drawing, double area) => area * drawing.MetresPerUnit * drawing.MetresPerUnit;

    /// <summary>Carpet area by rooms, plinth area (IS 3861) by the BUILTUP outlines, and against the plot: coverage, FSI and setbacks.</summary>
    private static Schedule Areas(Drawing drawing)
    {
        var rows = new List<IReadOnlyList<string>>();
        void Row(string what, string value) => rows.Add([what, value]);
        var rooms = drawing.Entities.OfType<RoomEntity>().ToList();
        var elements = drawing.Entities.OfType<ElementEntity>().ToList();
        var built = elements.Where(e => e.Element == ElementEntity.BuiltUp).ToList();
        foreach (var floor in rooms.Select(r => Arto.Cad.Openings.Floor(r.Level)).Concat(built.Select(b => Arto.Cad.Openings.Floor(b.Level))).Distinct())
        {
            var carpet = rooms.Where(r => Arto.Cad.Openings.Floor(r.Level) == floor).Sum(r => SquareMetres(drawing, r.Area));
            var covered = built.Where(b => Arto.Cad.Openings.Floor(b.Level) == floor).Sum(b => SquareMetres(drawing, b.Area));
            Row($"{floor} carpet area m²", Number(carpet));
            if (covered > 0) Row($"{floor} plinth area m²", Number(covered));
        }
        Row("Total carpet area m²", Number(rooms.Sum(r => SquareMetres(drawing, r.Area))));
        var total = built.Sum(b => SquareMetres(drawing, b.Area));
        Row("Total plinth area m²", built.Count > 0 ? Number(total) : "Draw it with BUILTUP");
        // What the bye-laws leave out of the floor space index, drawn with BUILTUP Exempt inside the plinth area outline.
        var exempt = elements.Where(e => e.Element == ElementEntity.Exempt).Sum(e => SquareMetres(drawing, e.Area));
        if (exempt > 0)
        {
            Row("Exempt from FSI m²", Number(exempt));
            Row("Area counted in FSI m²", Number(Math.Max(0, total - exempt)));
        }
        var plot = elements.FirstOrDefault(e => e.Element == ElementEntity.Plot);
        if (plot is null)
        {
            Row("Plot area m²", "Draw it with PLOTLINE");
            return new("Area statement", ["Item", "Value"], rows);
        }
        var site = SquareMetres(drawing, plot.Area);
        Row("Plot area m²", Number(site));
        var ground = built.Count == 0 ? [] : built.GroupBy(b => Arto.Cad.Openings.Floor(b.Level))
            .OrderBy(g => g.Key == "GF" ? 0 : 1).First().ToList();
        if (site > 0 && ground.Count > 0)
        {
            Row("Ground coverage %", Number(ground.Sum(b => SquareMetres(drawing, b.Area)) / site * 100));
            Row("FSI", Number(Math.Max(0, total - exempt) / site));
            var north = North.Angle(drawing);
            var middle = new Pt(plot.Points.Average(p => p.X), plot.Points.Average(p => p.Y));
            for (var i = 0; i < plot.Points.Count; i++)
            {
                var edge = new Seg(plot.Points[i], plot.Points[(i + 1) % plot.Points.Count]);
                var away = (edge.B - edge.A).Unit.Left;
                if (Pt.Dot(away, edge.A - middle) < 0) away *= -1;
                // The side of the plot the edge is on, by compass bearing.
                var bearing = (90 - away.Angle * 180 / Math.PI - north + 720) % 360;
                var side = new[] { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" }[(int)Math.Round(bearing / 45) % 8];
                Row($"Setback on the {side} m", Number(ground.SelectMany(b => b.Points).Min(edge.DistanceTo) * drawing.MetresPerUnit));
            }
        }
        return new("Area statement", ["Item", "Value"], rows);
    }

    /// <summary>The most room words take on the drawing, in text heights. Capitals are wider than small letters.</summary>
    public static double Wide(string text) => text.Sum(c => c switch
    {
        'M' or 'W' or 'm' or 'w' => 1.3,
        ' ' or 'i' or 'l' or 'j' or '.' or ',' or ':' or ';' or '\'' => 0.5,
        _ => char.IsUpper(c) ? 1.1 : 0.9
    });

    /// <summary>The table as ruled writing with its top left corner at a point, in one group.</summary>
    /// <param name="name">The schedule it is, so that it can be brought up to date; empty for a table that only stands.</param>
    public static IEnumerable<Entity> Table(Drawing drawing, Schedule schedule, Pt at, string layer, string name = "")
    {
        var h = drawing.TextHeight;
        var widths = schedule.Columns.Select((c, i) => (schedule.Rows.Select(r => Wide(r[i])).Append(Wide(c)).Max() + 1.4) * h).ToArray();
        var (total, step) = (widths.Sum(), h * 2);
        var rows = schedule.Rows.Prepend(schedule.Columns).ToList();
        var group = drawing.FreeGroup();
        var made = new List<Entity> { new TextEntity(at + new Pt(0, h * 0.8), h * 1.2, 0, schedule.Title) { TypeCode = name.Length > 0 ? TableMark + name : "" } };
        for (var r = 0; r <= rows.Count; r++) made.Add(new LineEntity(at - new Pt(0, step * r), at + new Pt(total, -step * r)));
        for (var (c, x) = (0, 0.0); c <= widths.Length; x += c < widths.Length ? widths[c] : 0, c++)
            made.Add(new LineEntity(at + new Pt(x, 0), at + new Pt(x, -step * rows.Count)));
        for (var r = 0; r < rows.Count; r++)
            for (var (c, x) = (0, 0.0); c < widths.Length; x += widths[c], c++)
                if (rows[r][c].Length > 0) made.Add(new TextEntity(at + new Pt(x + h * 0.6, -step * r - h * 1.5), h, 0, rows[r][c]));
        return made.Select(e => e with { Layer = layer, Group = group });
    }

    private const string TableMark = "@TABLE|";

    /// <summary>Counts every table placed on the drawing again, each where it stands. Returns how many changed.</summary>
    public static int Refresh(Drawing drawing, string? only = null)
    {
        var changed = 0;
        foreach (var title in drawing.Entities.OfType<TextEntity>().Where(t => t.TypeCode.StartsWith(TableMark, StringComparison.Ordinal)).ToList())
        {
            var name = title.TypeCode[TableMark.Length..];
            if (!Names.Contains(name) || only is not null && name!=only) continue;
            var was = drawing.Entities.Where(e => e.Id == title.Id || title.Group.Length > 0 && e.Group == title.Group && e.Level == title.Level).ToList();
            var height = title.Height / 1.2;
            Schedule data;
            try { data=Of(drawing,name); }
            catch(InvalidOperationException ex) when(only=="Bars")
            {
                data=new("Bar bending schedule",["Review incomplete bar inputs"],[[ex.Message]]);
            }
            var made = Table(drawing, data, default, title.Layer, name).ToList();
            // Its own size of writing and its place are kept.
            var fit = Xf.Scale(default, height / drawing.TextHeight);
            var move = Xf.Move(title.At - new Pt(0, height * 0.8));
            made = made.Select(e => e.Apply(fit).Apply(move)).ToList();
            static string Words(IEnumerable<Entity> table) => string.Join('\n', table.OfType<TextEntity>().Select(t => t.Text).Order(StringComparer.Ordinal));
            if (Words(was) == Words(made)) continue;
            drawing.Remove(was.Select(e => e.Id).ToList());
            foreach (var entity in made) drawing.Add(entity with { Level = title.Level });
            changed++;
        }
        return changed;
    }
}
