namespace Arto.Cad;

public static partial class Commands
{
    public static IReadOnlyList<string> WandTypes { get; } =
        ["Wall", "Column", "Footing", "Beam", "Door", "Window", "Room", "Slab", "Stair", "Lift", "Grid",
            "Furniture", "Block", "Rectangle", "Hatch", "Text", "Dimension", "Object"];

    private static IEnumerable<Prompt> MagicWand(Session s)
    {
        var kind = "Wall";
        var picked = new HashSet<int>();
        while (true)
        {
            var pick = new Prompt(Ask.Object, $"Pick {kind.ToLowerInvariant()} · {picked.Count} selected · Enter to finish",
                [.. WandTypes, "All"]) { WandType = kind };
            yield return pick;
            if (pick.Entered) break;
            if (pick.Keyword == "All")
            {
                picked.UnionWith(s.Drawing.Entities.Where(e => s.Drawing.Editable(e) && s.WandMatches(e, kind, includeUnclassified: false)).Select(e => e.Id));
            }
            else if (pick.Keyword.Length > 0)
            {
                kind = pick.Keyword;
                continue;
            }
            else if (pick.Object is { } entity)
            {
                IReadOnlyList<int> ids = [entity.Id];
                if (kind == "Wall" && entity is LineEntity or PolyEntity)
                {
                    var joined = WallFinder.Joined(s.Drawing, entity, pick.Point).Ids;
                    if (joined.Count > 0) ids = joined;
                    else if (!s.WandMatches(entity, kind, includeUnclassified: false))
                    {
                        const string message = "Pick a wall or a pair of parallel wall faces.";
                        if (s.Scripting) throw new InvalidOperationException(message);
                        s.Say(message);
                        continue;
                    }
                }
                if (picked.Contains(entity.Id)) picked.ExceptWith(ids);
                else picked.UnionWith(ids);
            }
            s.Show(picked);
        }
        s.SelectAfter(picked);
        s.Say($"{picked.Count} objects selected.");
    }
}

public sealed partial class Session
{
    internal bool WandMatches(Entity entity, string kind, bool includeUnclassified = true)
    {
        var layer = entity.Layer.ToUpperInvariant();
        return kind switch
        {
            "Wall" => entity is WallEntity || entity is LineEntity or PolyEntity &&
                (layer == "A-WALL" || LayerMap.Suggest(layer) == "A-WALL" ||
                    includeUnclassified && (layer == "0" || Disciplines.Sketch(layer))),
            "Column" => Junctions.IsColumn(entity) || layer is "A-COLS" or "S-COLS" && entity is CircleEntity or InsertEntity,
            "Footing" => layer == "S-FNDN" && entity is PolyEntity { Closed: true },
            "Beam" => layer == "S-BEAM" && entity is PolyEntity or LineEntity or InsertEntity,
            "Door" => layer == "A-DOOR" || entity is InsertEntity door && Openings.Letter(door.Block) == "D",
            "Window" => layer == "A-GLAZ" || entity is InsertEntity window && Openings.Letter(window.Block) is "W" or "V",
            "Room" => entity is RoomEntity,
            "Slab" => entity is ElementEntity { Element: ElementEntity.Slab } || layer == "S-SLAB" && entity is PolyEntity,
            "Stair" => layer == "A-FLOR-STRS",
            "Lift" => layer == "A-FLOR-EVTR",
            "Grid" => layer is "A-GRID" or "A-GRID-IDEN",
            "Furniture" => layer == "A-FURN",
            "Block" => entity is InsertEntity,
            "Rectangle" => entity is PolyEntity poly && Properties.Rectangle(poly) is not null,
            "Hatch" => entity is HatchEntity,
            "Text" => entity is TextEntity or MTextEntity,
            "Dimension" => entity is DimEntity or AngleDimEntity or RadialDimEntity,
            "Object" => true,
            _ => false
        };
    }

    // Prefer the closest matching edge. A click inside a closed component also picks it.
    private Entity? WandHit(Pt point, double tolerance, string kind)
    {
        Entity? edge = null, interior = null;
        var distance = tolerance;
        foreach (var entity in Drawing.Entities.Where(e => Drawing.Editable(e) && WandMatches(e, kind)))
        {
            var near = entity.Curves(Drawing).Select(c => c.DistanceTo(point)).DefaultIfEmpty(double.MaxValue).Min();
            if (near <= distance) (edge, distance) = (entity, near);
            else if (Contains(entity, point)) interior = entity;
        }
        return edge ?? interior;
    }

    private bool Contains(Entity entity, Pt point) => entity switch
    {
        WallEntity wall => wall.Bodies().Any(body => Geo.Inside(body, point)),
        RoomEntity room => Geo.Inside(room.Outline, point),
        ElementEntity { Outline: true } part => Geo.Inside(part.Points, point),
        PolyEntity { Closed: true } poly => Geo.Inside(Junctions.Outline(Drawing, poly), point),
        CircleEntity circle => circle.Center.DistanceTo(point) <= circle.Radius,
        HatchEntity hatch => Geo.Inside(hatch.Outline, point),
        _ => false
    };
}
