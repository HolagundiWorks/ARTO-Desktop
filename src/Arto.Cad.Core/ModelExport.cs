using System.Text.Json;

namespace Arto.Cad;

/// <summary>
/// The building the plans describe, written for ARTO Model to raise in three dimensions: walls, doors, windows, columns
/// and beams with their heights, in metres. It is written beside the drawings each time a plan is saved.
/// </summary>
public static class ModelExport
{
    public const string Suffix = "-Model.json";

    /// <summary>Writes the model file for a saved plan, and returns its path, or null when nothing needed writing.</summary>
    public static string? Write(Drawing drawing, string path)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var set = DrawingSet.Is(drawing);
        var name = set ? DrawingSet.Get(drawing, DrawingSet.NameKey) : Path.GetFileNameWithoutExtension(path);
        var target = Path.Combine(folder, name + Suffix);
        var plans = set ? DrawingSet.Compose(folder, drawing) : drawing;
        // A drawing that never had walls gets no file; one that has lost them is told so.
        if (!plans.Entities.OfType<WallEntity>().Any() && !File.Exists(target)) return null;
        var text = Json(plans, name);
        if (File.Exists(target) && File.ReadAllText(target) == text) return null;
        File.WriteAllText(target + ".tmp", text);
        File.Move(target + ".tmp", target, true);
        return target;
    }

    public static string Json(Drawing plans, string name)
    {
        var metres = plans.MetresPerUnit;
        double M(double units) => Math.Round(units * metres, 5);
        double[] At(Pt p) => [M(p.X), M(p.Y)];
        double Units(double mm) => mm * 0.001 / metres;

        var floors = plans.Levels.Where(l => Levels.IsFloor(l.Name)).OrderBy(l => l.Elevation).ToList();
        var storeys = floors.Count == 0 ? [("", 0.0)] : floors.Select(f => (f.Name, f.Elevation)).ToList();
        var slab = Units(Standards.Height(plans, "slab"));
        var levels = new List<object>();
        for (var i = 0; i < storeys.Count; i++)
        {
            var (level, floor) = storeys[i];
            bool Here(Entity e) => level.Length == 0 || e.Level.Equals(level, StringComparison.OrdinalIgnoreCase);

            var walls = new List<object>();
            var openings = new List<object>();
            var seen = new HashSet<int>();
            var storey = 0.0;
            foreach (var wall in plans.Entities.OfType<WallEntity>().Where(Here))
            {
                var tall = Elevator.Tall(plans, wall, storeys, i, floor, slab);
                var low = WallTypes.All(plans).FirstOrDefault(t => t.Code == wall.Type) is { Height: > 0 and < 2000 };
                if (!low) storey = Math.Max(storey, tall);
                var lines = Walls.Lines(plans.Surroundings.Paths.GetValueOrDefault(wall.Id, wall.Path), wall.Closed, wall.Thickness / 2, wall.Thickness / 2).ToList();
                var count = wall.Path.Count - (wall.Closed ? 0 : 1);
                // Each stretch as its four corners: along one face and back along the other.
                var stretches = Enumerable.Range(0, count).Select(s => (double[][])
                    [At(lines[2 * s].A), At(lines[2 * s].B), At(lines[2 * s + 1].B), At(lines[2 * s + 1].A)]).ToList();
                var type = WallTypes.All(plans).FirstOrDefault(t => t.Code == wall.Type);
                walls.Add(new { type = wall.Type, material = type?.Material ?? "", closed = wall.Closed, low, height = M(tall), stretches });

                foreach (var (insert, middle, along, width) in wall.Openings(plans))
                {
                    if (!seen.Add(insert.Id)) continue;
                    var window = insert.Block.StartsWith("WINDOW", StringComparison.Ordinal);
                    var (sill, height) = Elevator.Heights(plans, insert, window);
                    openings.Add(new
                    {
                        code = insert.Code, number = Openings.Number(insert), window, at = At(middle), along = new[] { Math.Round(along.X, 6), Math.Round(along.Y, 6) },
                        width = M(width), thickness = M(wall.Thickness), sill = M(sill), height = M(Math.Min(height, tall - sill))
                    });
                }
            }

            var members = new List<object>();
            foreach (var poly in plans.Entities.OfType<PolyEntity>().Where(p => p.Closed && Here(p)))
            {
                var column = poly.Layer.EndsWith("-COLS", StringComparison.OrdinalIgnoreCase);
                if (!column && !poly.Layer.Equals("S-BEAM", StringComparison.OrdinalIgnoreCase)) continue;
                var tall = storey > 0 ? storey : Units(3000) - slab;
                var deep = Standards.Find(plans, Standards.Beam, poly.TypeCode) is { Height: > 0 } type ? Units(type.Height) : Units(Standards.Height(plans, "beam"));
                members.Add(new
                {
                    column, bottom = M(column ? 0 : Math.Max(0, tall - deep)), top = M(tall),
                    ring = Geo.Flatten(poly.Curves(plans).ToList()).Select(At).ToList()
                });
            }
            levels.Add(new { name = level, elevation = M(floor), height = M(storey), walls, openings, members });
        }
        return JsonSerializer.Serialize(new { format = "arto-model", version = 1, name, slab = M(slab), levels });
    }
}
