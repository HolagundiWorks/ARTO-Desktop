namespace Arto.Cad;

/// <summary>What is still missing or looks wrong on the current level, before a drawing is issued.</summary>
public static class Review
{
    public static IReadOnlyList<string> Of(Drawing drawing)
    {
        var found = new List<string>();
        var here = drawing.Entities.Where(drawing.Visible).ToList();
        var walls = here.OfType<WallEntity>().ToList();
        var rooms = here.OfType<RoomEntity>().ToList();
        var openings = here.OfType<InsertEntity>().Where(i => Openings.Letter(i.Block) is not null).ToList();

        // A wall end that touches no wall leaves a gap, or is a stub to check.
        foreach (var wall in walls.Where(w => !w.Closed && w.Path.Count > 1))
            foreach (var end in new[] { wall.Path[0], wall.Path[^1] })
            {
                var met = walls.Any(other => other.Stretches().Any(s =>
                    (other != wall || s.A.DistanceTo(end) > Geo.Eps && s.B.DistanceTo(end) > Geo.Eps)
                    && Distance(end, s) <= (other.Thickness + wall.Thickness) / 2 + Geo.Eps));
                if (!met) found.Add($"Wall #{wall.Id} has a free end at {end.X:0.#},{end.Y:0.#}.");
            }

        var held = walls.SelectMany(w => w.Openings(drawing)).Select(o => o.Opening.Id).ToHashSet();
        foreach (var opening in openings.Where(o => !held.Contains(o.Id)))
            found.Add($"Opening #{opening.Id} ({opening.Code}) stands in no wall.");

        if (walls.Count > 0 && rooms.Count == 0) found.Add("No rooms are marked: use ROOM and pick inside each one.");
        foreach (var room in rooms)
        {
            if (room.Name.Length == 0 || room.Name.Equals("Room", StringComparison.OrdinalIgnoreCase))
                found.Add($"Room #{room.Id} has no name.");
            var reach = walls.Count > 0 ? walls.Max(w => w.Thickness) : 0;
            var doors = walls.SelectMany(w => w.Openings(drawing))
                .Where(o => Openings.Letter(o.Opening.Block) == "D" && room.Sides().Any(s => Distance(o.Middle, s) <= reach));
            if (walls.Count > 0 && !doors.Any()) found.Add($"Room #{room.Id} {room.Name} has no door.");
        }

        foreach (var group in here.Where(e => e.Layer.Equals("A-WALL", StringComparison.OrdinalIgnoreCase)
            && e is TextEntity or MTextEntity or LeaderEntity or DimEntity or HatchEntity { Pattern: not ("SOLID" or "FILL") } or InsertEntity)
            .Where(e => e is not InsertEntity insert || Openings.Letter(insert.Block) is null)
            .GroupBy(e => e.Kind))
            found.Add($"{group.Count()} {group.Key} objects are on the wall layer: move them to their own layer with CHLAYER.");

        if (walls.Count > 0 && !here.OfType<DimEntity>().Any()) found.Add("There are no dimensions: AUTODIM adds the outer chains.");
        foreach (var (key, what) in new[] { ("project.name", "project name"), ("client.name", "client name") })
            if (Project.Get(drawing, key).Length == 0) found.Add($"The {what} is not filled in (PROJECT {key} value).");
        if (Project.Get(drawing, Project.System).Length == 0) found.Add("Metric or imperial is not set (PROJECT project.system).");
        if (walls.Count > 0 && Project.Get(drawing, North.Key).Length == 0) found.Add("North is not set (NORTH angle).");
        return found;
    }

    private static double Distance(Pt p, Seg s)
    {
        var along = s.B - s.A;
        var length = Pt.Dot(along, along);
        var t = length <= 0 ? 0 : Math.Clamp(Pt.Dot(p - s.A, along) / length, 0, 1);
        return p.DistanceTo(s.A + along * t);
    }
}
