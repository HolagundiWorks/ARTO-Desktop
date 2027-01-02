using System.Globalization;

namespace Arto.Cad;

/// <summary>One line of the properties pane. Without <see cref="Set"/> it can only be read.</summary>
public sealed record Property(string Label, string Value, Action<Drawing, string>? Set = null, IReadOnlyList<string>? Choices = null);

/// <summary>
/// What can be read and changed about the selected objects, from their own geometry: a column or beam is a rectangle and a
/// wall is its two face lines, so editing a size moves the points that make it.
/// </summary>
public static class Properties
{
    public static (string Title, IReadOnlyList<Property> Items) Of(Drawing drawing, IReadOnlyList<int> selection)
    {
        var chosen = selection.Select(drawing.Find).OfType<Entity>().ToList();
        if (chosen.Count == 0) return ("Nothing selected", []);
        if(chosen[0].Group.StartsWith("BSEC-",StringComparison.Ordinal) && chosen.All(e=>e.Group==chosen[0].Group) &&
            drawing.Entities.FirstOrDefault(e=>e.Reinforcement is { Link.Length:>0 } r &&
                chosen[0].Group.StartsWith("BSEC-"+r.Link+"-",StringComparison.Ordinal)) is {} member)
            return Of(drawing,[member.Id]);
        if (chosen[0].Group.Length > 0 && Commands.DesignAt(drawing, chosen[0]) is { Design: StairDesign } stair &&
            chosen.All(e => e.Id == stair.Anchor.Id || e.Group.Length > 0 && e.Group == stair.Anchor.Group && e.Level == stair.Anchor.Level))
            return StairProperties(drawing, stair);
        var each = chosen.Select(e => One(drawing, e)).ToList();
        var same = each.All(x => x.Title == each[0].Title);
        var title = chosen.Count == 1 ? each[0].Title : same ? $"{chosen.Count} × {each[0].Title}" : $"{chosen.Count} objects";
        // Of several objects, only what all of them have; a value they do not share is shown empty.
        var items = each[0].Items
            .Where(p => each.All(x => x.Items.Any(q => q.Label == p.Label)))
            .Select(p =>
            {
                var all = each.Select(x => x.Items.First(q => q.Label == p.Label)).ToList();
                Action<Drawing, string>? set = all.Any(q => q.Set is null) ? null
                    : (d, text) => { foreach (var q in all) q.Set!(d, text); };
                return p with { Value = all.All(q => q.Value == p.Value) ? p.Value : "", Set = set };
            }).ToList();
        return (title, items);
    }

    private static (string Title, IReadOnlyList<Property> Items) StairProperties(Drawing drawing, Design.Placed stair)
    {
        var items = new List<Property>();
        var editable = drawing.Editable(stair.Anchor);
        foreach (var input in stair.Design.Inputs.Where(i => !i.Text && stair.Design.Uses(stair.Answers, i.Key)))
        {
            var value = input.Length ? Standards.Show(drawing, stair.Answers.Number(input.Key)) : stair.Answers[input.Key];
            void Change(Drawing d, string text)
            {
                var current = d.Find(stair.Anchor.Id) is { } anchor ? Design.Read(anchor) : null;
                if (current is null) throw new InvalidOperationException("That stair has gone.");
                var answers = current.Answers.Copy();
                if (input.Choices is not null) answers.Set(input.Key, text);
                else if (input.Plain) answers.Set(input.Key, Number(text, input.Label));
                else
                {
                    if (text.TrimStart().StartsWith('-')) throw new InvalidOperationException("Enter a positive size.");
                    answers.Set(input.Key, Standards.Read(d, text) ?? throw new InvalidOperationException($"Enter a size for {input.Label}."));
                }
                current.Design.Summary(answers);
                Design.Redraw(d, current, answers);
            }
            items.Add(new(input.Label, value, editable ? Change : null, input.Choices));
        }
        return ($"Stair {stair.Mark} · {stair.View}", items);
    }

    private static void Rewrite(Drawing drawing, int id, int index, string text)
    {
        var insert = drawing.Find(id) as InsertEntity ?? throw new InvalidOperationException("That object has gone.");
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("The text cannot be empty.");
        var name = insert.Block;
        var block = drawing.Blocks[name];
        // A copy of the symbol shares its block, and keeps its own writing.
        if (drawing.Entities.OfType<InsertEntity>().Any(i => i.Id != id && i.Block == name))
        {
            var stem = name[..name.LastIndexOf('-')];
            var n = 1;
            while (drawing.Blocks.ContainsKey($"{stem}-{n}")) n++;
            name = $"{stem}-{n}";
        }
        var seen = 0;
        drawing.Blocks[name] = block with
        {
            Entities = block.Entities.Select(e => e is TextEntity t && seen++ == index ? t with { Text = text.Trim() } : e).ToArray()
        };
        drawing.Replace(insert with { Block = name });
        drawing.Changed();
    }

    private static (string Title, List<Property> Items) One(Drawing drawing, Entity entity)
    {
        var id = entity.Id;
        var editable = drawing.Editable(entity);
        var unit = drawing.Units;
        var items = new List<Property>
        {
            new("Layer", entity.Layer,
                editable ? (d, name) => d.Replace(d.Find(id)! with { Layer = d.LayerOf(name).Name }) : null,
                drawing.Layers.Select(l => l.Name).ToArray())
        };
        void Size(string label, double value, Action<Drawing, double>? set) => items.Add(new($"{label} ({unit})", Text(value),
            editable && set is not null ? (d, text) => set(d, Positive(text, label)) : null));
        void Angle(double radians, Action<Drawing, double>? set) => items.Add(new("Angle (°)", Text(radians * 180 / Math.PI),
            editable && set is not null ? (d, text) => set(d, Number(text, "Angle") * Math.PI / 180) : null));
        T Now<T>(Drawing d) where T : Entity => d.Find(id) as T ?? throw new InvalidOperationException("That object has gone.");

        var title = entity.Kind;
        switch (entity)
        {
            case PolyEntity poly when Rectangle(poly) is var (centre, along, length, width):
                var layer = poly.Layer.ToUpperInvariant();
                var column = layer.Contains("COL", StringComparison.Ordinal);
                var beam = layer.Contains("BEAM", StringComparison.Ordinal);
                title = column ? "Column" : beam ? "Beam" : "Rectangle";
                if (column || beam)
                {
                    var group = column ? Standards.Column : Standards.Beam;
                    items.Add(new("Type", poly.TypeCode, editable ? (d, code) =>
                    {
                        var wanted = Placing.Use(d, group, code);
                        var mm = 0.001 / d.MetresPerUnit;
                        var now = Now<PolyEntity>(d);
                        var (c, u, l, _) = Rectangle(now)!.Value;
                        // A beam keeps its length; only its width follows the type.
                        d.Replace(now with { TypeCode = wanted.Code,
                            Reinforcement = beam && now.Reinforcement is {} bars && wanted.Height>0 ? bars with { Depth=(decimal)wanted.Height } : now.Reinforcement,
                            Vertices = Corners(c, u, column ? wanted.Width * mm : l, (column ? wanted.Height : wanted.Width) * mm) });
                    } : null, [.. Standards.All(drawing, group).Select(t => t.Code)]));
                }
                Size(column ? "Width" : "Length", length, (d, v) =>
                {
                    var (c, u, l, w) = Rectangle(Now<PolyEntity>(d))!.Value;
                    // A column grows about its centre; a beam or rectangle keeps the end it was started from.
                    var middle = column ? c : c + u * ((v - l) / 2);
                    d.Replace(Now<PolyEntity>(d) with { Vertices = Corners(middle, u, v, w) });
                });
                Size(column ? "Depth" : "Width", width, (d, v) =>
                {
                    var (c, u, l, _) = Rectangle(Now<PolyEntity>(d))!.Value;
                    d.Replace(Now<PolyEntity>(d) with { Vertices = Corners(c, u, l, v) });
                });
                if (column || beam || layer.Contains("FOOT",StringComparison.Ordinal))
                    Rebar.PropertiesFor(drawing,items,poly,editable,column ? "Column" : beam ? "Beam" : "Isolated",
                        beam ? (decimal)(Standards.Find(drawing, Standards.Beam, poly.TypeCode)?.Height ?? Standards.Height(drawing,"beam")) : 0);
                Angle(along.Angle, (d, v) =>
                {
                    var (c, _, l, w) = Rectangle(Now<PolyEntity>(d))!.Value;
                    d.Replace(Now<PolyEntity>(d) with { Vertices = Corners(c, Pt.Polar(v, 1), l, w) });
                });
                break;
            case WallEntity run:
                title = "Wall";
                items.Add(new("Type", run.Type.Length > 0 ? run.Type : "Plain", editable ? (d, v) =>
                {
                    var type = WallTypes.All(d).FirstOrDefault(t => t.Code.Equals(v.Trim(), StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidOperationException($"No wall type {v}. WALLTYPE makes one.");
                    var mm = 0.001 / d.MetresPerUnit;
                    Now<WallEntity>(d).Remake(d, type.Core * mm, type.Finish * mm, type.Code);
                } : null));
                if (run.Path.Count != 2) items.Add(new("Length", drawing.Format(run.Length), null));
                if (run.Path.Count == 2)
                    Size("Length", run.Length, (d, v) =>
                    {
                        var now = Now<WallEntity>(d);
                        d.Replace(now with { Path = [now.Path[0], now.Path[0] + (now.Path[1] - now.Path[0]).Unit * v] });
                    });
                Size("Thickness", run.Core, (d, v) =>
                {
                    // Only the sizes walling is made in.
                    var mm = 0.001 / d.MetresPerUnit;
                    var was = WallTypes.All(d).FirstOrDefault(t => t.Code == run.Type)?.Material ?? "";
                    var standard = WallStandards.Matching(d, v / mm, was) ?? throw new InvalidOperationException("Not a standard wall thickness.");
                    Now<WallEntity>(d).Remake(d, standard.Core * mm, run.Finish, standard.Code);
                });
                items.Add(new("Plaster", Commands.PlasterWord(run.Plaster), editable
                    ? (d, v) => d.Replace(Now<WallEntity>(d) with { Plaster = Commands.PlasterOf(v.Trim()) }) : null));
                if (run.Finish > 0) items.Add(new("With finish", drawing.Format(run.Thickness), null));
                break;
            case ElementEntity part:
                if(part.Element==ElementEntity.Slab) Rebar.PropertiesFor(drawing,items,part,editable,"Slab",0);
                title = part.Element[..1] + part.Element[1..].ToLowerInvariant();
                if (part.Area > 0)
                    items.Add(new("Area", (part.Area * drawing.MetresPerUnit * drawing.MetresPerUnit).ToString("0.00", CultureInfo.InvariantCulture) + " m²", null));
                else items.Add(new("Length", drawing.Format(part.Length), null));
                if (part.Element is ElementEntity.Slab or ElementEntity.Ramp or ElementEntity.Counter or ElementEntity.Railing)
                    Size(part.Element == ElementEntity.Slab ? "Thickness" : part.Element == ElementEntity.Ramp ? "Width"
                        : part.Element == ElementEntity.Counter ? "Depth" : "Post spacing", part.Size, (d, v) => d.Replace(Now<ElementEntity>(d) with { Size = v }));
                if (part.Element is ElementEntity.Roof or ElementEntity.Ramp or ElementEntity.Cabinet or ElementEntity.Parking)
                    items.Add(new(part.Element == ElementEntity.Roof ? "Slope" : part.Element == ElementEntity.Ramp ? "Gradient" : "Name", part.Note,
                        editable ? (d, v) => d.Replace(Now<ElementEntity>(d) with { Note = v.Trim() }) : null));
                Size("Text height", part.Height, (d, v) => d.Replace(Now<ElementEntity>(d) with { Height = v }));
                break;
            case RoomEntity space:
                title = "Room";
                items.Add(new("Number", space.Label, null));
                Words("Name", space.Name, (r, v) => r with { Name = v.ToUpperInvariant() });
                items.Add(new(RoomSize.Of(space.Outline).Exact ? "Length × breadth" : "Average length × breadth", space.SizeText(drawing).Replace("Avg ", ""), null));
                items.Add(new("Area", space.AreaText(drawing), null));
                items.Add(new("Perimeter", drawing.Format(space.Perimeter), null));
                Words("Floor finish", space.FloorFinish, (r, v) => r with { FloorFinish = v });
                Words("Wall finish", space.WallFinish, (r, v) => r with { WallFinish = v });
                Words("Ceiling finish", space.CeilingFinish, (r, v) => r with { CeilingFinish = v });
                Size("Ceiling height", space.CeilingHeight, (d, v) => d.Replace(Now<RoomEntity>(d) with { CeilingHeight = v }));
                Size("Text height", space.Height, (d, v) => d.Replace(Now<RoomEntity>(d) with { Height = v }));
                Shown("Show size", space.Sized, (r, v) => r with { Sized = v });
                Shown("Show outline", space.Outlined, (r, v) => r with { Outlined = v });
                void Shown(string label, bool value, Func<RoomEntity, bool, RoomEntity> with) =>
                    items.Add(new(label, value ? "Yes" : "No", editable ? (d, v) => d.Replace(with(Now<RoomEntity>(d), v == "Yes")) : null, ["Yes", "No"]));
                void Words(string label, string value, Func<RoomEntity, string, RoomEntity> with) =>
                    items.Add(new(label, value, editable ? (d, v) => d.Replace(with(Now<RoomEntity>(d), v.Trim())) : null));
                break;
            case FinishEntity finish:
                title = "Finish";
                items.Add(new("Finish", finish.Name(drawing), editable ? (d, v) => Finishes.Rename(d, Now<FinishEntity>(d), v) : null));
                items.Add(new("Surface", finish.Surface, null));
                items.Add(new("Quantity", finish.QuantityText(drawing), null));
                if (finish.Surface == "Wall" && finish.Found(drawing) is { } surface and not RoomEntity)
                    Size("Wall height", finish.WallHeight > 0 ? finish.WallHeight : Finishes.UsualHeight(drawing, surface),
                        (d, v) => d.Replace(Now<FinishEntity>(d) with { WallHeight = v }));
                Size("Text height", finish.Height, (d, v) => d.Replace(Now<FinishEntity>(d) with { Height = v }));
                break;
            case LineEntity line when line.Layer.Contains("WALL", StringComparison.OrdinalIgnoreCase) && Wall.Of(drawing, line) is { } wall:
                title = "Wall";
                Size("Length", wall.Length, wall.FreeEnd is null ? null : (d, v) => Wall.Of(d, Now<LineEntity>(d))!.SetLength(d, v));
                Size("Thickness", wall.Thickness, (d, v) => Wall.Of(d, Now<LineEntity>(d))!.SetThickness(d, v));
                break;
            case LineEntity line:
                Size("Length", line.A.DistanceTo(line.B), (d, v) =>
                {
                    var now = Now<LineEntity>(d);
                    d.Replace(now with { B = now.A + (now.B - now.A).Unit * v });
                });
                Angle((line.B - line.A).Angle, (d, v) =>
                {
                    var now = Now<LineEntity>(d);
                    d.Replace(now with { B = now.A + Pt.Polar(v, now.A.DistanceTo(now.B)) });
                });
                break;
            case CircleEntity circle:
                if(circle.Layer.Contains("COL",StringComparison.OrdinalIgnoreCase) || circle.Reinforcement is not null)
                {
                    title="Circular column";
                    Rebar.PropertiesFor(drawing,items,circle,editable,"Column",0);
                }
                Size("Radius", circle.Radius, (d, v) => d.Replace(Now<CircleEntity>(d) with { Radius = v }));
                Size("Diameter", circle.Radius * 2, (d, v) => d.Replace(Now<CircleEntity>(d) with { Radius = v / 2 }));
                break;
            case ArcEntity arc:
                Size("Radius", arc.Radius, (d, v) => d.Replace(Now<ArcEntity>(d) with { Radius = v }));
                break;
            case TextEntity text:
                items.Add(new("Text", text.Text, editable ? (d, v) =>
                {
                    if (string.IsNullOrWhiteSpace(v)) throw new InvalidOperationException("Text cannot be empty.");
                    d.Replace(Now<TextEntity>(d) with { Text = v.Trim() });
                } : null));
                Size("Height", text.Height, (d, v) => d.Replace(Now<TextEntity>(d) with { Height = v }));
                Angle(text.Rotation, (d, v) => d.Replace(Now<TextEntity>(d) with { Rotation = v }));
                break;
            case InsertEntity insert:
                title = "Block";
                // The writing of an annotation symbol is its own to change.
                if (insert.Block.StartsWith("ANNO-", StringComparison.Ordinal) && drawing.Blocks.TryGetValue(insert.Block, out var symbol))
                {
                    title = "Annotation";
                    var words = symbol.Entities.OfType<TextEntity>().ToList();
                    for (var i = 0; i < words.Count; i++)
                    {
                        var index = i;
                        items.Add(new(words.Count == 1 ? "Text" : $"Text {i + 1}", words[i].Text,
                            editable ? (d, text) => Rewrite(d, insert.Id, index, text) : null));
                    }
                }
                var variant = DynamicBlocks.Parse(insert.Block);
                items.Add(new("Name", variant?.Block ?? insert.Block));
                if (variant is not null)
                {
                    var states = DynamicBlocks.Family(drawing, variant.Block).Select(v => v.State).Where(v => v.Length > 0).Distinct().ToArray();
                    if (states.Length > 0)
                        items.Add(new("Visibility", variant.State,
                            editable ? (d, v) => DynamicBlocks.Choose(d, insert.Id, state: v) : null, states));
                    foreach (var (label, flipped) in variant.Flips)
                        items.Add(new(label, flipped ? "Flipped" : "Not flipped",
                            editable ? (d, v) => DynamicBlocks.Choose(d, insert.Id, flip: label, flipped: v == "Flipped") : null,
                            ["Not flipped", "Flipped"]));
                }
                if (Openings.Letter(insert.Block) is not null)
                {
                    items.Add(new("Code", insert.Code, editable ? (d, code) => Openings.Recode(d, insert.Id, code) : null));
                    items.Add(new("Number", Openings.Number(insert)));
                    var group = insert.Block.StartsWith("DOOR", StringComparison.Ordinal) ? Standards.Door : Standards.Window;
                    var parts = insert.Block.Split('_');
                    if (parts is ["DOOR" or "WINDOW", _, var thick, ..] && double.TryParse(thick.Replace('P', '.'), CultureInfo.InvariantCulture, out var thickness))
                    {
                        var type = Standards.Find(drawing, group, insert.Code) is { } held && Placing.Fits(drawing, held, insert) ? held : null;
                        items.Add(new("Type", type?.Code ?? "", editable ? (d, code) =>
                        {
                            var wanted = Placing.Use(d, group, code);
                            d.Replace(Now<InsertEntity>(d) with { Block = Placing.Block(d, group, wanted, thickness), Code = wanted.Code });
                        } : null, [.. Standards.All(drawing, group).Select(t => t.Code)]));
                        void Own(string label, double own, double usual, Func<InsertEntity, double, InsertEntity> with) =>
                            items.Add(new(label, Text(own > 0 ? own : usual), editable ? (d, v) => d.Replace(with(Now<InsertEntity>(d), Positive(v, label))) : null));
                        Own("Height (mm)", insert.Height, Takeoff.OpeningHeight(drawing, insert), (i, v) => i with { Height = v });
                        if (group == Standards.Window)
                            Own("Sill (mm)", insert.Sill, type?.Sill ?? Standards.Height(drawing, "sill"), (i, v) => i with { Sill = v });
                    }
                }
                // A door or window fits the cut in its wall, so its size is not changed here.
                var opening = insert.Block.StartsWith("DOOR_", StringComparison.Ordinal) || insert.Block.StartsWith("WINDOW_", StringComparison.Ordinal);
                var (x, y) = Extent(drawing, insert.Block);
                if (!opening && x > Geo.Eps)
                    Size("Width", x * Math.Abs(insert.ScaleX), (d, v) =>
                    {
                        var now = Now<InsertEntity>(d);
                        d.Replace(now with { ScaleX = Math.CopySign(v / x, now.ScaleX) });
                    });
                if (!opening && y > Geo.Eps)
                    Size("Depth", y * Math.Abs(insert.ScaleY), (d, v) =>
                    {
                        var now = Now<InsertEntity>(d);
                        d.Replace(now with { ScaleY = Math.CopySign(v / y, now.ScaleY) });
                    });
                Angle(insert.Rotation, opening ? null : (d, v) => d.Replace(Now<InsertEntity>(d) with { Rotation = v }));
                break;
            case HatchEntity hatch:
                title = "Hatch";
                items.Add(new("Pattern", hatch.Pattern,
                    editable ? (d, v) => d.Replace(Now<HatchEntity>(d) with { Pattern = v }) : null, HatchEntity.Patterns));
                Size("Spacing", hatch.Spacing, (d, v) => d.Replace(Now<HatchEntity>(d) with { Spacing = v }));
                Angle(hatch.Angle, (d, v) => d.Replace(Now<HatchEntity>(d) with { Angle = v }));
                break;
            case DimEntity dim:
                title = "Dimension";
                items.Add(new($"Measures ({unit})", Text(dim.Value)));
                Size("Text height", dim.Height, (d, v) => d.Replace(Now<DimEntity>(d) with { Height = v }));
                break;
        }
        return (title, items);
    }

    private static string Text(double value) => Math.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture);

    private static double Number(string text, string label) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
            ? value : throw new InvalidOperationException($"{label} must be a number.");

    private static double Positive(string text, string label) =>
        Number(text, label) is > 0 and var value ? value : throw new InvalidOperationException($"{label} must be above zero.");

    /// <summary>A closed four-cornered outline with square corners: its middle, first side and the two side lengths.</summary>
    internal static (Pt Centre, Pt Along, double Length, double Width)? Rectangle(PolyEntity poly)
    {
        if (!poly.Closed || poly.Vertices.Count != 4 || poly.Vertices.Any(v => Math.Abs(v.Bulge) > 1e-9)) return null;
        var p = poly.Vertices.Select(v => v.P).ToArray();
        var (a, b) = (p[1] - p[0], p[2] - p[1]);
        if (a.Length < Geo.Eps || b.Length < Geo.Eps || Math.Abs(Pt.Dot(a.Unit, b.Unit)) > 1e-6
            || (p[0] + p[2]).DistanceTo(p[1] + p[3]) > 1e-6) return null;
        return ((p[0] + p[2]) * 0.5, a.Unit, a.Length, b.Length);
    }

    private static Vertex[] Corners(Pt centre, Pt along, double length, double width)
    {
        var (u, v) = (along * (length / 2), along.Left * (width / 2));
        return [new(centre - u - v), new(centre + u - v), new(centre + u + v), new(centre - u + v)];
    }

    private static (double X, double Y) Extent(Drawing drawing, string block)
    {
        if (!drawing.Blocks.TryGetValue(block, out var found)) return (0, 0);
        var points = found.Entities.SelectMany(e => Geo.Flatten(e.Curves(drawing))).ToList();
        return points.Count == 0 ? (0, 0) : (points.Max(p => p.X) - points.Min(p => p.X), points.Max(p => p.Y) - points.Min(p => p.Y));
    }

    /// <summary>
    /// A straight stretch of wall found from one of its face lines: both faces, through openings and walls that join one
    /// side, in stations along it. The first face is at offset zero and the second at <see cref="Gap"/> to its left.
    /// </summary>
    private sealed record Wall(Pt Origin, Pt Along, double Gap, string Layer, double Near1, double Far1, double Near2, double Far2)
    {
        public double Thickness => Math.Abs(Gap);
        public double Length => (Far1 - Near1 + Far2 - Near2) / 2;
        private Drawing? source;
        /// <summary>1 when the far end is capped and can move, -1 for the near end, null when both meet other walls.</summary>
        public int? FreeEnd => Capped(source!, Far1, Far2) ? 1 : Capped(source!, Near1, Near2) ? -1 : null;

        private Pt At(double station, double offset) => Origin + Along * station + Along.Left * offset;
        private double Station(Pt p) => Pt.Dot(p - Origin, Along);
        private double Offset(Pt p) => Pt.Dot(p - Origin, Along.Left);

        private static IEnumerable<Seg> Segments(Drawing d, string layer) => d.Entities
            .Where(e => e is LineEntity or PolyEntity && d.Editable(e) && e.Layer.Equals(layer, StringComparison.OrdinalIgnoreCase))
            .SelectMany(e => e.Curves(d).OfType<Seg>());

        private static bool Joins(IEnumerable<Seg> segments, Pt a, Pt b) =>
            segments.Any(s => s.A.DistanceTo(a) < 1e-6 && s.B.DistanceTo(b) < 1e-6 || s.A.DistanceTo(b) < 1e-6 && s.B.DistanceTo(a) < 1e-6);

        private bool Capped(Drawing d, double one, double two) => Math.Abs(one - two) < 1e-6 && Joins(Segments(d, Layer), At(one, 0), At(two, Gap));

        public static Wall? Of(Drawing d, LineEntity line)
        {
            if (Walls.Find(d, (line.A + line.B) * 0.5) is not { } place) return null;
            var along = (line.B - line.A).Unit;
            if (place.First.Id != line.Id && place.Second.Id != line.Id) return null;
            var other = place.First.Id == line.Id ? place.SecondFace : place.FirstFace;
            var gap = Pt.Dot(other.A - line.A, along.Left);
            var wall = new Wall(line.A, along, gap, line.Layer, 0, 0, 0, 0) { source = d };
            var segments = Segments(d, line.Layer).ToList();
            List<(double From, double To)> Pieces(double offset) => segments
                .Where(s => Math.Abs(wall.Offset(s.A) - offset) < 1e-6 && Math.Abs(wall.Offset(s.B) - offset) < 1e-6)
                .Select(s => (Math.Min(wall.Station(s.A), wall.Station(s.B)), Math.Max(wall.Station(s.A), wall.Station(s.B))))
                .OrderBy(x => x.Item1).ToList();
            var (first, second) = (Pieces(0), Pieces(gap));
            // A gap belongs to the wall when it is an opening with jambs, or when the other face runs past it.
            (double, double) Run(List<(double From, double To)> mine, List<(double From, double To)> theirs, double station)
            {
                var joined = new List<(double From, double To)>();
                foreach (var piece in mine)
                {
                    if (joined.Count > 0 && (theirs.Any(t => t.From <= joined[^1].To + 1e-6 && t.To >= piece.From - 1e-6)
                        || Joins(segments, wall.At(joined[^1].To, 0), wall.At(joined[^1].To, gap))
                        && Joins(segments, wall.At(piece.From, 0), wall.At(piece.From, gap))))
                        joined[^1] = (joined[^1].From, Math.Max(joined[^1].To, piece.To));
                    else joined.Add(piece);
                }
                return joined.MinBy(r => Math.Max(0, Math.Max(r.From - station, station - r.To)));
            }
            var middle = line.A.DistanceTo(line.B) / 2;
            var (near1, far1) = Run(first, second, middle);
            var (near2, far2) = Run(second, first, middle);
            return wall with { Near1 = near1, Far1 = far1, Near2 = near2, Far2 = far2 };
        }

        public void SetLength(Drawing d, double length)
        {
            var end = FreeEnd ?? throw new InvalidOperationException("Both ends join other walls. Use STRETCH.");
            var shift = length - Length;
            if (Math.Abs(shift) < 1e-9) return;
            var (one, two) = end > 0 ? (Far1, Far2) : (Near1, Near2);
            Pt[] corners = [At(one, 0), At(two, Gap)];
            // The last piece of each face cannot be shortened past where it begins.
            foreach (var segment in Segments(d, Layer))
                foreach (var corner in corners)
                {
                    var tail = segment.A.DistanceTo(corner) < 1e-6 ? segment.B : segment.B.DistanceTo(corner) < 1e-6 ? segment.A : (Pt?)null;
                    if (tail is { } t && end * (Station(corner) - Station(t)) > 1e-6 && end * (Station(corner) - Station(t)) + shift <= 1e-6)
                        throw new InvalidOperationException("That is shorter than the last opening or junction allows.");
                }
            if (Length + shift <= 0) throw new InvalidOperationException("Length must be above zero.");
            Move(d, p => corners.Any(c => c.DistanceTo(p) < 1e-6) ? p + Along * (end * shift) : p);
        }

        public void SetThickness(Drawing d, double thickness)
        {
            var mm = 0.001 / d.MetresPerUnit;
            if (thickness < 50 * mm - 1e-9 || thickness > 600 * mm + 1e-9) throw new InvalidOperationException("A wall is 50 to 600 mm thick.");
            var change = thickness - Thickness;
            if (Math.Abs(change) < 1e-9) return;
            var (from, to) = (Math.Min(Near1, Near2) - 1e-6, Math.Max(Far1, Far2) + 1e-6);
            var side = Math.Sign(Gap);
            Pt Widen(Pt p)
            {
                var (station, offset) = (Station(p), Offset(p));
                if (station < from || station > to) return p;
                if (Math.Abs(offset) < 1e-6) return p - Along.Left * (side * change / 2);
                return Math.Abs(offset - Gap) < 1e-6 ? p + Along.Left * (side * change / 2) : p;
            }
            // A wall meeting at a slant would be bent by this.
            if (Segments(d, Layer).Any(s => (Widen(s.A) != s.A) != (Widen(s.B) != s.B)
                    && Math.Abs(Pt.Dot((s.B - s.A).Unit, Along)) > 1e-6 && Math.Abs(Pt.Cross((s.B - s.A).Unit, Along)) > 1e-6))
                throw new InvalidOperationException("A wall joins this one at a slant. Redraw it to change the thickness.");

            var centre = Gap / 2;
            var openings = d.Entities.OfType<InsertEntity>().Where(i => d.Editable(i) && Math.Abs(Offset(i.At) - centre) < 1e-6
                && Station(i.At) > from && Station(i.At) < to).ToList();
            Move(d, Widen);
            foreach (var insert in openings)
            {
                var parts = insert.Block.Split('_');
                if (parts.Length < 3 || !double.TryParse(parts[1].Replace('P', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var width)) continue;
                var kind = parts.Length > 3 ? parts[3][..1] + parts[3][1..].ToLowerInvariant() : "";
                var block = parts[0] == "DOOR" ? Walls.Door(d, width, thickness, kind) : parts[0] == "WINDOW" ? Walls.Window(d, width, thickness, kind) : insert.Block;
                d.Replace(insert with { Block = block });
            }
        }

        private void Move(Drawing d, Func<Pt, Pt> move)
        {
            foreach (var entity in d.Entities.Where(e => d.Editable(e) && e.Layer.Equals(Layer, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                Entity moved = entity switch
                {
                    LineEntity l => l with { A = move(l.A), B = move(l.B) },
                    PolyEntity p => p with { Vertices = p.Vertices.Select(v => v with { P = move(v.P) }).ToArray() },
                    _ => entity
                };
                var changed = moved switch
                {
                    LineEntity l => l != entity,
                    PolyEntity p => !p.Vertices.SequenceEqual(((PolyEntity)entity).Vertices),
                    _ => false
                };
                if (changed) d.Replace(moved);
            }
        }
    }
}
