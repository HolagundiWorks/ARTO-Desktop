using System.Globalization;

namespace Arto.Cad;

/// <summary>
/// A leader that gives the surface it points at a finish, and says how much of it there is. The quantity is worked from
/// the surface each time, so it follows every change. The finish of a room's floor, walls and ceiling is held by the room
/// itself, so its schedule, its tag and this leader cannot disagree; any other surface's is held here, in <see cref="Own"/>.
/// </summary>
public sealed record FinishEntity(string Target, IReadOnlyList<Pt> Points, double Height, string Surface, string Own) : Entity, IComposite, IAnnotation
{
    /// <summary>The height a wall finish goes to where the surface has none of its own; zero for the usual one.</summary>
    public double WallHeight { get; init; }
    public override string Kind => "FINISH";

    /// <summary>What it points at. A copied surface has the same key, so of several the one at the arrow is meant.</summary>
    public Entity? Found(Drawing drawing)
    {
        var all = drawing.Entities.Where(e => e.Key == Target).Take(20).ToList();
        return all.Count < 2 ? all.FirstOrDefault() : all.MinBy(e => Finishes.Away(drawing, e, Points[0]));
    }

    public string Name(Drawing drawing) => Found(drawing) is RoomEntity room && Finishes.Held(room, Surface) is { } held ? held : Own;

    public string QuantityText(Drawing drawing) => Found(drawing) is { } found
        ? Finishes.Measure(drawing, found, Surface, WallHeight) is var (value, unit, _) ? Finishes.Written(value, unit) : "?" : "?";

    public string Words(Drawing drawing)
    {
        if (Found(drawing) is null) return "?";
        var name = Name(drawing);
        return string.Join('\n', new[] { name.Length > 0 ? name : "No finish", Specifications.Words(drawing, name), $"{Surface} {QuantityText(drawing)}" }
            .Where(r => r.Length > 0));
    }

    public IEnumerable<Entity> Parts(Drawing drawing) => new LeaderEntity(Points, Words(drawing), Height) { Layer = Layer }.Parts(drawing);
    public override IEnumerable<Curve> Curves(Drawing drawing) => Parts(drawing).Where(p => p is LineEntity).SelectMany(p => p.Curves(drawing));
    public override Entity Apply(Xf xf) => this with
    {
        Points = Points.Select(xf.Apply).ToArray(), Height = Height * xf.Factor, WallHeight = WallHeight * xf.Factor
    };
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => this with { Points = Points.Select(p => inside(p) ? p + by : p).ToArray() };
    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing) => Points.Select(p => ("end", p));
}

/// <summary>One surface with its finish. The quantity is in square metres (m2) or metres (m).</summary>
public sealed record FinishRow(string Finish, string Surface, string Where, double Quantity, string Unit, string Basis, string Layer, IReadOnlyList<Pt> Points);

public static class Finishes
{
    /// <summary>The usual finishes, offered in every drawing.</summary>
    public static readonly string[] Usual =
    [
        "Vitrified tile", "Ceramic tile", "Anti-skid tile", "Granite", "Marble", "Kota stone", "IPS flooring", "Wooden flooring",
        "Glazed wall tile", "Stone cladding", "Plastic emulsion paint", "Acrylic distemper", "Enamel paint", "Exterior paint",
        "Texture paint", "Wallpaper", "Gypsum false ceiling", "POP punning"
    ];

    /// <summary>What to choose from: the project's specifications, what this drawing already uses, then the usual ones.</summary>
    public static IReadOnlyList<(string Value, string Text)> Offers(Drawing drawing)
    {
        var used = drawing.Entities.OfType<RoomEntity>().SelectMany(r => new[] { r.FloorFinish, r.WallFinish, r.CeilingFinish })
            .Concat(drawing.Entities.OfType<FinishEntity>().Select(f => f.Own)).Where(n => n.Length > 0).Order(StringComparer.OrdinalIgnoreCase);
        return Specifications.All(drawing).Select(s => (s.Code, $"{s.Code}  {s.Line}")).Concat(used.Concat(Usual).Select(n => (n, n)))
            .DistinctBy(o => o.Item1, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The surfaces an object has; the first is the usual one. None for what cannot be finished.</summary>
    public static string[] Surfaces(Drawing drawing, Entity entity) => entity switch
    {
        RoomEntity => ["Floor", "Wall", "Ceiling", "Skirting"],
        WallEntity => ["Wall", "Length"],
        ElementEntity { Element: ElementEntity.Plot or ElementEntity.BuiltUp } => [],
        ElementEntity part => part.Area > 0 ? ["Area", "Length", "Wall"] : ["Length", "Wall"],
        HatchEntity => ["Area", "Length", "Wall"],
        _ => Edit.PathOf(entity, drawing) is var (_, closed) ? closed ? ["Area", "Length", "Wall"] : ["Length", "Wall"] : []
    };

    /// <summary>The finish a room holds for one of its surfaces, or null for a surface it does not hold.</summary>
    internal static string? Held(RoomEntity room, string surface) => surface switch
    {
        "Floor" => room.FloorFinish, "Wall" => room.WallFinish, "Ceiling" => room.CeilingFinish, _ => null
    };

    internal static RoomEntity With(RoomEntity room, string surface, string name) => surface switch
    {
        "Floor" => room with { FloorFinish = name }, "Wall" => room with { WallFinish = name }, "Ceiling" => room with { CeilingFinish = name }, _ => room
    };

    public static string Clean(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > 80 || name.Any(c => char.IsControl(c) || c == '|'))
            throw new InvalidOperationException("Give a finish of up to 80 characters, without |.");
        return name;
    }

    public static void Rename(Drawing drawing, FinishEntity finish, string name)
    {
        name = Clean(name);
        if (finish.Found(drawing) is RoomEntity room && Held(room, finish.Surface) is not null)
        {
            if (!drawing.Editable(room)) throw new InvalidOperationException("The room is on a locked or hidden layer.");
            drawing.Replace(With(room, finish.Surface, name));
        }
        else drawing.Replace(finish with { Own = name });
    }

    /// <summary>The height of a wall's type, or else the lintel with the beam over it, in drawing units.</summary>
    public static double UsualHeight(Drawing drawing, Entity surface)
    {
        var type = surface is WallEntity wall ? WallTypes.All(drawing).FirstOrDefault(t => t.Code.Equals(wall.Type, StringComparison.OrdinalIgnoreCase)) : null;
        return (type is { Height: > 0 } ? type.Height : Standards.Height(drawing, "lintel") + Standards.Height(drawing, "beam")) * 0.001 / drawing.MetresPerUnit;
    }

    /// <summary>How much finish a surface takes, in m2 or m, and how that was worked. Openings come off walls, and doors off a skirting.</summary>
    public static (double Value, string Unit, string Basis)? Measure(Drawing drawing, Entity entity, string surface, double wallHeight = 0)
    {
        if (!Surfaces(drawing, entity).Contains(surface)) return null;
        var metres = drawing.MetresPerUnit;
        (double, string, string) Face(double run, double height, IEnumerable<(InsertEntity Opening, double Width)> openings)
        {
            var off = openings.Sum(o => o.Width * Math.Min(height, Takeoff.OpeningHeight(drawing, o.Opening) * 0.001 / metres));
            return (Math.Max(0, run * height - off) * metres * metres, "m2", $"Length x {(height * metres).ToString("0.00", CultureInfo.InvariantCulture)} m high" + (off > 0 ? " - openings" : ""));
        }
        switch (entity)
        {
            case RoomEntity room when surface is "Floor" or "Ceiling":
                return (room.Area * metres * metres, "m2", "Area");
            case RoomEntity room when surface == "Wall":
                return Face(room.Perimeter, room.CeilingHeight, Openings(drawing, room));
            case RoomEntity room:
                var doors = Openings(drawing, room).Where(o => Arto.Cad.Openings.Letter(o.Opening.Block) is "D" or "G").Sum(o => o.Width);
                return (Math.Max(0, room.Perimeter - doors) * metres, "m", doors > 0 ? "Perimeter - doors" : "Perimeter");
            case WallEntity wall when surface == "Wall":
                return Face(wall.Length, wallHeight > 0 ? wallHeight : UsualHeight(drawing, wall), wall.Openings(drawing).Select(o => (o.Opening, o.Width)));
        }
        if (surface == "Area") return (Takeoff.Measure(drawing, entity, "Area").Value * metres * metres, "m2", "Area");
        var length = entity switch
        {
            WallEntity wall => wall.Length,
            ElementEntity { Area: > 0 } part => Around(part.Points),
            ElementEntity part => part.Length,
            _ => entity.Curves(drawing).Sum(c => c.Length)
        };
        return surface == "Length" ? (length * metres, "m", "Length") : Face(length, wallHeight > 0 ? wallHeight : UsualHeight(drawing, entity), []);
    }

    private static double Around(IReadOnlyList<Pt> points) => points.Select((p, i) => p.DistanceTo(points[(i + 1) % points.Count])).Sum();

    // The doors and windows in the walls a room's outline runs along.
    private static IEnumerable<(InsertEntity Opening, double Width)> Openings(Drawing drawing, RoomEntity room)
    {
        var sides = room.Sides().ToList();
        var around = Reach.Around(room.Outline, 0);
        return drawing.Entities.OfType<WallEntity>()
            .Where(w => w.Level == room.Level && Reach.Around(w.Path, w.Thickness).Touches(around))
            .SelectMany(w => w.Openings(drawing).Where(o => sides.Exists(s => s.DistanceTo(o.Middle) <= w.Thickness * 0.75)))
            .DistinctBy(o => o.Opening.Id).Select(o => (o.Opening, o.Width));
    }

    public static string Written(double value, string unit) =>
        value.ToString("0.00", CultureInfo.InvariantCulture) + (unit == "m2" ? " m²" : " " + unit);

    // The outline of what has an area, to know whether a point is on it.
    private static IReadOnlyList<Pt>? Outline(Drawing drawing, Entity entity) => entity switch
    {
        RoomEntity room => room.Outline,
        ElementEntity { Element: not ElementEntity.Ramp, Area: > 0 } part => part.Points,
        HatchEntity hatch => hatch.Outline,
        _ => Edit.PathOf(entity, drawing) is (var curves, true) ? Geo.Flatten(curves) : null
    };

    internal static double Away(Drawing drawing, Entity entity, Pt at) =>
        Outline(drawing, entity) is { } outline && Geo.Inside(outline, at) ? 0
            : entity.Curves(drawing).Select(c => c.DistanceTo(at)).DefaultIfEmpty(double.MaxValue).Min();

    /// <summary>The surface at a point: the wall it is in, or else the smallest closed shape around it, a room before a shape as large.</summary>
    public static Entity? At(Drawing drawing, Pt at)
    {
        var seen = drawing.Entities.Where(drawing.Visible).ToList();
        if (seen.OfType<WallEntity>().FirstOrDefault(w => w.Stretches().Any(s => s.DistanceTo(at) <= w.Thickness / 2 + Geo.Eps)) is { } wall) return wall;
        return seen.Where(e => e.Key != Materials.Mark && Surfaces(drawing, e).Length > 0 && Outline(drawing, e) is { Count: > 2 } outline && Geo.Inside(outline, at))
            .MinBy(e => Takeoff.Measure(drawing, e, "Area").Value * (e is RoomEntity ? 0.99 : 1));
    }

    /// <summary>Every surface with a finish: what the rooms hold, then what the leaders give to anything else, each surface once.</summary>
    public static IReadOnlyList<FinishRow> Rows(Drawing drawing)
    {
        // As in the takeoff, views show the floors again and sketches are not work.
        var entities = drawing.Entities.Where(e => !Levels.IsView(e.Level) && !Disciplines.Sketch(e.Layer)).ToList();
        var rows = new List<FinishRow>();
        void Add(string name, Entity entity, string surface, double height)
        {
            if (name.Length == 0 || Measure(drawing, entity, surface, height) is not var (value, unit, basis)) return;
            var where = entity switch
            {
                RoomEntity r => $"{r.Label} {r.Name}".Trim(), WallEntity w => $"Wall {w.Type}".Trim(), ElementEntity e => e.Element[..1] + e.Element[1..].ToLowerInvariant(),
                _ => entity.Layer
            };
            rows.Add(new(name, surface, where, value, unit, basis, entity.Layer, Outline(drawing, entity) ?? Geo.Flatten(entity.Curves(drawing))));
        }
        foreach (var room in entities.OfType<RoomEntity>())
            foreach (var surface in new[] { "Floor", "Wall", "Ceiling" }) Add(Held(room, surface)!, room, surface, 0);
        foreach (var (leader, target) in entities.OfType<FinishEntity>().Reverse().Select(f => (f, Target: f.Found(drawing)))
            .Where(x => x.Target is not null && entities.Contains(x.Target) && !(x.Target is RoomEntity room && Held(room, x.f.Surface) is not null))
            .DistinctBy(x => (x.Target!.Id, x.f.Surface)))
            Add(leader.Own, target!, leader.Surface, leader.WallHeight);
        return rows.OrderBy(r => r.Finish, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Unit, StringComparer.Ordinal)
            .ThenBy(r => r.Where, StringComparer.Ordinal).ToList();
    }
}

public sealed partial class Session
{
    /// <summary>The finish last given with FINISH.</summary>
    public string FinishName { get; set; } = "";
}

public static partial class Commands
{
    private static IEnumerable<Prompt> FinishCommand(Session s)
    {
        while (true)
        {
            var pick = new Prompt(Ask.Point, "Point at the surface to finish", "Object");
            yield return pick;
            if (pick.Entered) yield break;
            var (target, tip) = (Finishes.At(s.Drawing, pick.Point), pick.Point);
            if (pick.Keyword == "Object")
            {
                var line = new Prompt(Ask.Object, "Select a line, a wall or a closed shape");
                yield return line;
                if (line.Entered) continue;
                (target, tip) = (line.Object, line.Point);
                // The hatch a wall is given by its material is remade with it, so the wall is meant.
                if (target?.Key == Materials.Mark) target = Finishes.At(s.Drawing, tip);
            }
            var surfaces = target is null ? [] : Finishes.Surfaces(s.Drawing, target);
            var wrong = target is null ? "No surface there. Make the room with ROOM first, or choose Object to pick a line."
                : surfaces.Length == 0 ? "That cannot take a finish. Point at a room, a wall, a line or a closed shape."
                : !s.Drawing.Editable(target) ? "That surface is on a locked or hidden layer." : "";
            if (wrong.Length > 0)
            {
                if (s.Scripting) throw new InvalidOperationException(wrong);
                s.Say(wrong);
                continue;
            }

            var key = target!.Key.Length > 0 ? target.Key : Guid.NewGuid().ToString("N")[..10];
            var name = new Prompt(Ask.Text, s.FinishName.Length > 0 ? $"Finish: choose or type one <{s.FinishName}>" : "Finish: choose or type one")
            {
                Rest = true, Offers = Finishes.Offers(s.Drawing)
            };
            var surface = new Prompt(Ask.Word, $"Surface <{surfaces[0]}>", surfaces);
            Pt Beside() => tip + new Pt(s.Drawing.TextHeight * 5, s.Drawing.TextHeight * 5);
            string Finish() => name.Entered ? s.FinishName : name.Text;
            string Which() => surface.Entered || surface.Keyword.Length == 0 ? surfaces[0] : surface.Keyword;
            FinishEntity Make(Pt at) => new(key, [tip, at], s.Drawing.TextHeight, Which(), Finish());
            // Until it is placed the surface has no key to be found by, so the words are worked out here.
            var place = new Prompt(Ask.Point, "Specify where the text goes <beside it>")
            {
                From = tip,
                Preview = p => [new LeaderEntity([tip, p], $"{Finish()}\n{Which()} {(Finishes.Measure(s.Drawing, target, Which()) is var (v, u, _) ? Finishes.Written(v, u) : "")}", s.Drawing.TextHeight)]
            };
            // In a script the finish comes last, as its name may have spaces.
            foreach (var prompt in s.Scripting ? new[] { surface, place, name } : [name, surface, place])
            {
                yield return prompt;
                if (prompt == name && name.Entered && s.FinishName.Length == 0) throw new InvalidOperationException("No finish was given.");
                if (prompt == name) s.FinishName = Finishes.Clean(Finish());
            }

            var made = Make(place.Entered ? Beside() : place.Point) with { Own = s.FinishName, Layer = EnsureLayer(s, "A-ANNO-IDEN", 7) };
            // A surface has one finish: a new one takes the place of the old one and its leader.
            foreach (var old in s.Drawing.Entities.OfType<FinishEntity>().Where(f => f.Surface == made.Surface && f.Found(s.Drawing)?.Id == target.Id).ToList())
                s.Drawing.Remove([old.Id]);
            var held = target is RoomEntity room ? Finishes.With(room, made.Surface, made.Own) : target;
            s.Drawing.Replace(held with { Key = key });
            var added = (FinishEntity)s.Drawing.Add(made);
            var like = Finishes.Rows(s.Drawing).Where(r => r.Finish.Equals(made.Own, StringComparison.OrdinalIgnoreCase)).ToList();
            s.Say($"{made.Own}: {made.Surface.ToLowerInvariant()} {added.QuantityText(s.Drawing)}."
                + (like.Count > 1 ? $" In all {string.Join(" and ", like.GroupBy(r => r.Unit).Select(g => Finishes.Written(g.Sum(r => r.Quantity), g.Key)))}." : ""));
        }
    }
}
