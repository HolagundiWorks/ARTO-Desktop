using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Arto.Cad;

/// <summary>One takeoff item worked from the objects marked with it, so it follows the drawing as it changes.</summary>
public sealed record TakeoffRow(string Item, string Unit, decimal Quantity, int Objects, string Inputs, string Layers, string Geometry);

/// <summary>One item of a drawing's quantities as it is shared.</summary>
public sealed record SheetRow(string Mark, string Unit, decimal Quantity, string Source, string Geometry, string Inputs, string Basis);

public static class Takeoff
{
    public static IReadOnlyList<TakeoffRow> Rows(Drawing drawing) => drawing.Entities
        .SelectMany(e => e.Tags.Select(t => (Entity: e, Tag: t)))
        .GroupBy(x => x.Tag.Item, StringComparer.OrdinalIgnoreCase)
        .Select(group => Row(drawing, group.Key, group.ToList()))
        .OrderBy(row => row.Item, StringComparer.OrdinalIgnoreCase).ToList();

    private static TakeoffRow Row(Drawing drawing, string item, List<(Entity Entity, TakeTag Tag)> marked)
    {
        var metres = drawing.MetresPerUnit;
        decimal total = 0;
        var dimensions = new HashSet<int>();
        var inputs = new List<string>();
        var geometry = new StringBuilder();
        foreach (var (entity, tag) in marked)
        {
            var (measured, dimension) = Measure(drawing, entity, tag.Mode);
            var value = measured * Math.Pow(metres, dimension);
            foreach (var factor in tag.Factors) value *= factor * metres;
            dimensions.Add(dimension + tag.Factors.Count);
            total += (decimal)Math.Round(value, 6) * (tag.Deduct ? -1 : 1);
            var sizes = string.Join(" x ", tag.Factors.Select(f => (f * metres).ToString("0.###", CultureInfo.InvariantCulture) + " m"));
            var input = $"{tag.Mode}{(sizes.Length > 0 ? " x " + sizes : "")}{(tag.Deduct ? " (deduct)" : "")}";
            if (!inputs.Contains(input)) inputs.Add(input);
            foreach (var p in Geo.Flatten(entity.Curves(drawing)))
                geometry.Append(CultureInfo.InvariantCulture, $"{p.X:0.####},{p.Y:0.####};");
            geometry.Append('|');
        }
        var unit = dimensions.Count != 1 ? "mixed" : dimensions.Single() switch { 0 => "nr", 1 => "m", 2 => "m2", 3 => "m3", _ => "mixed" };
        return new(item, unit, total, marked.Count, string.Join("; ", inputs),
            string.Join(", ", marked.Select(m => m.Entity.Layer).Distinct().Order()), Hash(geometry.ToString()));
    }

    /// <summary>The raw length, area or count of one object in drawing units, and its dimension.</summary>
    public static (double Value, int Dimension) Measure(Drawing drawing, Entity entity, string mode)
    {
        if (mode == "Count") return (1, 0);
        if (mode == "Length")
        {
            if (entity is WallEntity run) return (run.Length, 1);
            if (entity is RoomEntity around) return (around.Perimeter, 1);
            if (entity is ElementEntity line) return (line.Length, 1);
            if (entity is IAnnotation or HatchEntity or TextEntity or InsertEntity)
                throw new ArgumentException("Length takes lines, polylines, arcs and circles.");
            return (entity.Curves(drawing).Sum(c => c.Length), 1);
        }
        if (entity is EllipseEntity { Full: true } ellipse) return (ellipse.Area, 2);
        if (entity is RoomEntity room) return (room.Area, 2);
        if (entity is ElementEntity { Area: > 0 } part) return (part.Area, 2);
        if (entity is WallEntity wall) return (wall.Length * wall.Thickness, 2);
        if (entity is HatchEntity hatch)
            return (Geo.Area(hatch.Curves(drawing).ToList()), 2);
        if (Edit.PathOf(entity, drawing) is not (var curves, true))
            throw new ArgumentException("Area takes closed polylines, circles and hatches.");
        return (Geo.Area(curves), 2);
    }

    /// <summary>Marks objects with an item, replacing any mark of that item they had.</summary>
    public static int Mark(Drawing drawing, IEnumerable<int> ids, TakeTag tag)
    {
        var entities = ids.Select(drawing.Find).OfType<Entity>().ToList();
        // Every object is checked before any is marked.
        foreach (var entity in entities) Measure(drawing, entity, tag.Mode);
        var units = Rows(drawing).FirstOrDefault(r => r.Item.Equals(tag.Item, StringComparison.OrdinalIgnoreCase))?.Unit;
        var dimension = tag.Factors.Count + tag.Mode switch { "Length" => 1, "Area" => 2, _ => 0 };
        var unit = dimension switch { 0 => "nr", 1 => "m", 2 => "m2", 3 => "m3", _ => throw new ArgumentException("Too many sizes.") };
        if (units is not null && units != unit)
            throw new ArgumentException($"Item {tag.Item} is in {units}; this would add {unit}. Use another item name.");
        foreach (var entity in entities)
            drawing.Replace(entity with
            {
                Tags = [.. entity.Tags.Where(t => !t.Item.Equals(tag.Item, StringComparison.OrdinalIgnoreCase)), tag]
            });
        return entities.Count;
    }

    public static int Remove(Drawing drawing, string item)
    {
        var count = 0;
        foreach (var entity in drawing.Entities.ToArray())
        {
            var kept = entity.Tags.Where(t => !t.Item.Equals(item, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (kept.Length == entity.Tags.Count) continue;
            drawing.Replace(entity with { Tags = kept });
            count++;
        }
        return count;
    }

    /// <summary>The items as ARTO takes them into an estimate; those not above zero or in mixed units are left out.</summary>
    public static (IReadOnlyList<SheetRow> Rows, IReadOnlyList<string> Left) Sheet(Drawing drawing, string drawingName)
    {
        var rows = new List<SheetRow>();
        var left = new List<string>();
        foreach (var row in Rows(drawing))
        {
            var quantity = Math.Round(row.Quantity, row.Unit == "nr" ? 0 : 4);
            if (row.Unit == "mixed" || quantity <= 0) left.Add(row.Item);
            else rows.Add(new(row.Item, row.Unit, quantity, $"{drawingName} · {row.Objects} objects on {row.Layers}", row.Geometry,
                row.Inputs, $"Drawing units {drawing.Units}; net of deductions"));
        }
        // What is counted from the drawing without being marked: openings, fixtures and room floor areas.
        var taken = rows.Select(r => r.Mark).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var group in Standing(drawing, drawingName).Where(r => !taken.Contains(r.Mark))
            .GroupBy(r => (r.Mark, r.Unit)))
        {
            var first = group.First();
            rows.Add(group.Count() == 1 ? first : first with
            {
                Quantity = group.Sum(r => r.Quantity),
                Geometry = Hash(string.Join("|", group.Select(r => r.Geometry))),
                Source = string.Join("; ", group.Select(r => r.Source).Distinct()),
                Inputs = string.Join("; ", group.Select(r => r.Inputs).Distinct())
            });
        }
        return (rows, left);
    }

    /// <summary>What is counted from the drawing by itself: walls less their openings, doors, windows, fixtures and floors.</summary>
    public static IReadOnlyList<SheetRow> Counted(Drawing drawing) => Standing(drawing, "").ToList();

    public static string Line(SheetRow row) =>
        $"{row.Mark}: {row.Quantity.ToString(row.Unit == "nr" ? "0" : "0.00", CultureInfo.InvariantCulture)} {row.Unit}";

    private static IEnumerable<SheetRow> Standing(Drawing drawing, string drawingName)
    {
        // Sections and elevations show the floors again, so nothing is counted there.
        var entities = drawing.Entities.Where(e => !Levels.IsView(e.Level) && !Disciplines.Sketch(e.Layer)).ToList();
        SheetRow Row(string mark, string unit, decimal quantity, IEnumerable<Pt> where, string layers, string inputs) =>
            new(mark, unit, quantity, $"{drawingName} · {layers}",
                Hash(string.Join(';', where.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.X:0.####},{p.Y:0.####}")))),
                inputs, $"Drawing units {drawing.Units}; counted from the drawing");

        var inserts = entities.OfType<InsertEntity>().ToList();
        foreach (var group in inserts.Where(i => i.Code.Length > 0).GroupBy(i => (i.Code, i.Block, i.Height, i.Sill)))
        {
            var first = group.First();
            var window = first.Block.StartsWith("WINDOW", StringComparison.Ordinal);
            var type = Standards.Find(drawing, window ? Standards.Window : Standards.Door, first.Code);
            if (type is not null && !Placing.Fits(drawing, type, first)) type = null;
            var width = type is not null ? Standards.Show(drawing, type.Width) : Schedules.DrawnWidth(drawing, first.Block);
            var height = OpeningHeight(drawing, first);
            var sill = !window ? 0 : first.Sill > 0 ? first.Sill : type?.Sill ?? Standards.Height(drawing, "sill");
            var mark = $"{(window ? "Window" : "Door")} {first.Code} {width} x {Standards.Show(drawing, height)}"
                + (window ? $" sill {Standards.Show(drawing, sill)}" : "");
            yield return Row(mark, "nr", group.Count(), group.Select(i => i.At), first.Layer, "Count");
        }
        // Symbols that only annotate, a legend's among them, are on a layer named ANNO.
        foreach (var group in inserts.Where(i => i.Code.Length == 0 && !i.Block.StartsWith("ANNO-", StringComparison.Ordinal)
                && !i.Block.StartsWith("XREF", StringComparison.Ordinal) && !i.Layer.Contains("ANNO", StringComparison.OrdinalIgnoreCase))
            .GroupBy(i => (Name: Schedules.Named(i.Block),
                Trade: i.Layer.StartsWith("E-", StringComparison.OrdinalIgnoreCase) ? "Electrical"
                    : i.Layer.StartsWith("P-", StringComparison.OrdinalIgnoreCase) ? "Plumbing" : "Fixture")))
            yield return Row($"{group.Key.Trade}: {group.Key.Name}", "nr", group.Count(), group.Select(i => i.At),
                string.Join(", ", group.Select(i => i.Layer).Distinct().Order()), "Count");
        var metres = drawing.MetresPerUnit;
        // Walls by type: the area of one face with its openings taken out. A length line for the same wall would be priced twice.
        var types = WallTypes.All(drawing);
        foreach (var group in entities.OfType<WallEntity>().GroupBy(w => (w.Type, w.Thickness)).OrderBy(g => g.Key.Type, StringComparer.Ordinal))
        {
            var type = types.FirstOrDefault(t => t.Code.Equals(group.Key.Type, StringComparison.OrdinalIgnoreCase));
            var name = string.Join(' ', new[] { "Wall", group.Key.Type, type?.Material ?? "", drawing.Format(group.Key.Thickness), "thick" }
                .Where(word => word.Length > 0));
            var path = group.SelectMany(w => w.Path).ToList();
            var layers = string.Join(", ", group.Select(w => w.Layer).Distinct().Order());
            // What a column takes of a wall is concrete, not walling.
            var taken = group.Sum(w => w.Stretches().Sum(stretch => Junctions.Covered(
                drawing.Surroundings.Columns.Where(c => c.Level == w.Level).Select(c => c.Body).Concat(WallJoins.Stronger(drawing, w)), stretch, w.Thickness / 2)
                .Sum(c => c.To - c.From)));
            var length = (group.Sum(w => w.Length) - taken) * metres;
            if (length <= 0) continue;
            var height = type is { Height: > 0 } ? type.Height : Standards.Height(drawing, "lintel") + Standards.Height(drawing, "beam");
            var area = length * height / 1000;
            // Nor is there walling where a beam runs along the top of the wall.
            var beamed = group.Sum(w => UnderBeams(drawing, w)) * metres / 1000;
            area -= beamed;
            foreach (var opening in group.SelectMany(w => w.Openings(drawing)))
                area -= opening.Width * metres * OpeningHeight(drawing, opening.Opening) / 1000;
            if (area > 0)
                yield return Row($"{name} x {Standards.Show(drawing, height)} high, area less openings", "m2",
                    (decimal)Math.Round(area, 4), path, layers, (taken > 0 ? "Length less columns and junctions x height - openings" : "Length x height - openings") + (beamed > 0 ? " - beams" : ""));
        }
        // Plaster is a treatment on the faces: counted by area, each face on its own, and never drawn.
        foreach (var coats in new[] { 1, 2 })
        {
            var (area, path, layers) = (0.0, new List<Pt>(), new HashSet<string>());
            foreach (var wall in entities.OfType<WallEntity>())
            {
                var faces = (wall.Plaster / 10 == coats ? 1 : 0) + (wall.Plaster % 10 == coats ? 1 : 0);
                if (faces == 0) continue;
                var type = types.FirstOrDefault(t => t.Code.Equals(wall.Type, StringComparison.OrdinalIgnoreCase));
                var height = type is { Height: > 0 } ? type.Height : Standards.Height(drawing, "lintel") + Standards.Height(drawing, "beam");
                var one = wall.Length * metres * height / 1000
                    - wall.Openings(drawing).Sum(o => o.Width * metres * OpeningHeight(drawing, o.Opening) / 1000);
                area += faces * Math.Max(0, one);
                path.AddRange(wall.Path);
                layers.Add(wall.Layer);
            }
            if (area <= 0) continue;
            var (name, metric, imperial) = WallStandards.Coat(coats);
            yield return Row($"Plaster, {name} ({Standards.Show(drawing, drawing.Imperial ? imperial : metric)} thick)", "m2",
                (decimal)Math.Round(area, 4), path, string.Join(", ", layers.Order()), "Length x height - openings, each face");
        }
        var instances=new Dictionary<(string Level,string Member),int>();
        foreach (var member in entities.Where(p=>p.Reinforcement is { Layers.Length: > 0 } && p is PolyEntity or CircleEntity or ElementEntity { Element:ElementEntity.Slab }))
        {
            var detail=member.Reinforcement!.Resolved(drawing,member);
            var key=(member.Level,detail.Member);
            var instance=instances[key]=instances.GetValueOrDefault(key)+1;
            var (width,height,section)=detail.Size(drawing,member);
            var diagram=detail.Diagram(width,height);
            foreach (var bar in detail.Layers)
                yield return Row($"Steel {bar.Grade} D{bar.Dia} {member.Level} {detail.Member} {bar.Mark} #{instance}",
                    "kg",bar.Count*bar.Cut*bar.Mass/1000,Geo.Flatten(member.Curves(drawing)),member.Layer,
                    bar.Token(member.Level+" / "+detail.Member+" #"+instance,section)+"|"+diagram+"|"+detail.Link+"/"+bar.Key);
        }
        var slabs = StructureSchedules.SlabQuantities(drawing).ToList();
        if (slabs.Count > 0)
        {
            var outline = slabs.SelectMany(s => s.Slab.Points.Concat(s.Openings.SelectMany(h => h.Points))).ToList();
            var layers = string.Join(", ", slabs.Select(s => s.Slab.Layer).Distinct().Order());
            var concrete = (decimal)Math.Round(slabs.Sum(s => s.Concrete), 4);
            var soffit = (decimal)Math.Round(slabs.Sum(s => s.Soffit), 4);
            if (concrete > 0) yield return Row("Slabs concrete", "m3", concrete, outline, layers, "Net slab area less openings × slab thickness");
            if (soffit > 0) yield return Row("Slabs formwork", "m2", soffit, outline, layers, "Slab soffit area less openings");
        }
        foreach (var (mark, stair, answers, count) in StructureSchedules.Stairs(drawing))
        {
            var where = Design.In(drawing).Where(p => p.Design is StairDesign && p.Mark == mark).SelectMany(p => Geo.Flatten(p.Anchor.Curves(drawing))).ToList();
            var steel = (decimal)Math.Round(StairDesign.Steel(answers, stair).Sum(bar => bar.Weight * count), 2);
            var layers = StairDesign.Steel(answers, stair).Select((b,i) =>
                new BarLayer(b.Where,mark+"-"+(i+1),answers["SteelGrade"],(decimal)b.Diameter,b.Count*count,
                    (decimal)b.Length*1000,(decimal)b.Spacing,Shape:b.What).Token(mark,"Stair"));
            if (steel > 0) yield return Row($"Stair {mark} reinforcement", "kg", steel, where, "A-FLOR-STRS", string.Join(';',layers));
            yield return Row($"Stair {mark} concrete", "m3", (decimal)Math.Round(stair.Concrete * count, 4), where, "A-FLOR-STRS", stair.Folded ? "Folded slab + landing" : "Waist + steps + landing");
            yield return Row($"Stair {mark} formwork", "m2", (decimal)Math.Round(stair.Shuttering * count, 4), where, "A-FLOR-STRS", "Soffit + risers + edges");
        }
        foreach (var room in entities.OfType<RoomEntity>())
        {
            var area = (decimal)Math.Round(room.Area * metres * metres, 4);
            if (area > 0) yield return Row($"Floor area {room.Label} {room.Name}", "m2", area, room.Outline, room.Layer, "Area");
        }
        foreach (var group in Finishes.Rows(drawing).GroupBy(f => (Name: f.Finish.ToUpperInvariant(), f.Surface)))
        {
            var quantity = (decimal)Math.Round(group.Sum(f => f.Quantity), 4);
            if (quantity > 0)
                yield return Row($"Finish {group.First().Finish}, {group.Key.Surface.ToLowerInvariant()}", group.First().Unit, quantity,
                    group.SelectMany(f => f.Points), string.Join(", ", group.Select(f => f.Layer).Distinct().Order()),
                    string.Join("; ", group.Select(f => f.Basis).Distinct()));
        }
    }

    /// <summary>The face a wall gives up to beams over it: run in drawing units by depth in millimetres. What stands
    /// on a column has already been left out with the column.</summary>
    private static double UnderBeams(Drawing drawing, WallEntity wall)
    {
        var columns = drawing.Surroundings.Columns.Where(c => c.Level == wall.Level).Select(c => c.Body)
            .Concat(WallJoins.Stronger(drawing, wall)).ToList();
        var total = 0.0;
        foreach (var beam in drawing.Entities.OfType<PolyEntity>().Where(p => p.Closed && p.Level == wall.Level
            && p.Layer.Equals("S-BEAM", StringComparison.OrdinalIgnoreCase)))
        {
            var deep = Standards.Find(drawing, Standards.Beam, beam.TypeCode) is { Height: > 0 } type ? type.Height : Standards.Height(drawing, "beam");
            Pt[][] outline = [Junctions.Outline(drawing, beam)];
            foreach (var stretch in wall.Stretches())
                foreach (var (from, to) in Junctions.Covered(outline, stretch, wall.Thickness / 2))
                {
                    var held = Junctions.Covered(columns, stretch, wall.Thickness / 2)
                        .Sum(c => Math.Max(0, Math.Min(to, c.To) - Math.Max(from, c.From)));
                    total += (to - from - held) * deep;
                }
        }
        return total;
    }

    /// <summary>An opening's height in millimetres: its own, its type's, else from the floor or the sill up to the lintel.</summary>
    internal static double OpeningHeight(Drawing drawing, InsertEntity opening)
    {
        if (opening.Height > 0) return opening.Height;
        var window = opening.Block.StartsWith("WINDOW", StringComparison.Ordinal);
        var type = opening.Code.Length == 0 ? null
            : Standards.Find(drawing, window ? Standards.Window : Standards.Door, opening.Code);
        if (type is not null && Placing.Fits(drawing, type, opening)) return type.Height;
        var sill = !window ? 0 : opening.Sill > 0 ? opening.Sill : Standards.Height(drawing, "sill");
        return Math.Max(0, Standards.Height(drawing, "lintel") - sill);
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}

public static partial class Commands
{
    private static IEnumerable<Prompt> TakeoffCommand(Session s)
    {
        var option = new Prompt(Ask.Word, "Takeoff <List>", "Length", "Area", "Count", "List", "Remove");
        yield return option;
        var choice = option.Entered ? "List" : option.Keyword;
        if (choice == "List")
        {
            var rows = Takeoff.Rows(s.Drawing);
            var counted = Takeoff.Counted(s.Drawing);
            if (counted.Count > 0) s.Say("Counted from the drawing:");
            foreach (var row in counted) s.Say("  " + Takeoff.Line(row));
            if (rows.Count == 0 && counted.Count == 0) s.Say("No takeoff yet. Use TAKEOFF Length, Area or Count.");
            foreach (var row in rows) s.Say($"{row.Item}: {row.Quantity:0.00} {row.Unit}  ({row.Objects} objects; {row.Inputs})");
            s.Request("HISTORY", "show");
            yield break;
        }
        var name = new Prompt(Ask.Text, "Item name");
        yield return name;
        if (name.Entered) yield break;
        var item = name.Text.Trim();
        if (item.Length is 0 or > 80 || item.Any(c => char.IsControl(c) || c is '|' or ';'))
            throw new ArgumentException("Use an item name of up to 80 characters, without | or ;.");
        if (choice == "Remove") { s.Say($"{Takeoff.Remove(s.Drawing, item)} marks removed"); yield break; }
        var factors = new List<double>();
        var deduct = false;
        // Length can become an area (height) then a volume (thickness); area can become a volume (depth).
        string[] sizes = choice switch { "Length" => ["Height", "Thickness"], "Area" => ["Depth"], _ => [] };
        foreach (var size in sizes)
        {
            Prompt value;
            while (true)
            {
                value = new Prompt(Ask.Distance, $"{size} in {s.Drawing.DraftUnit} (Enter to skip)", deduct ? [] : ["Deduct"]);
                yield return value;
                if (value.Keyword != "Deduct") break;
                deduct = true;
            }
            if (value.Entered) break;
            if (value.Value <= 0) throw new ArgumentException("Sizes must be greater than zero.");
            factors.Add(value.Value);
        }
        var objects = new Prompt(Ask.Objects, deduct ? "Select objects to deduct" : "Select objects");
        yield return objects;
        var count = Takeoff.Mark(s.Drawing, objects.Ids, new(item, choice, factors, deduct));
        var total = Takeoff.Rows(s.Drawing).FirstOrDefault(r => r.Item.Equals(item, StringComparison.OrdinalIgnoreCase));
        if (total is not null) s.Say($"{count} marked. {total.Item}: {total.Quantity:0.00} {total.Unit}");
    }
}
