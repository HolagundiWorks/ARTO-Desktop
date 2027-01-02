namespace Arto.Cad;

/// <summary>
/// A copy of the drawing for building permit scrutiny programs, which read a plan by the names of its layers. The
/// drawing itself keeps the standard layers.
/// </summary>
public static class Permit
{
    /// <summary>The standard layers that have a permit layer, with the colour, line and weight it is given.</summary>
    public static readonly IReadOnlyDictionary<string, Layer> Layers = new Dictionary<string, Layer>(StringComparer.OrdinalIgnoreCase)
    {
        ["A-WALL"] = new("BP-BUILDING-CUT", 7, Weight: 0.5), ["A-WALL-FNSH"] = new("BP-BUILDING-CUT", 7, Weight: 0.5),
        ["A-DOOR"] = new("BP-DOOR", 252, Weight: 0.18), ["A-GLAZ"] = new("BP-WINDOW", 252, Weight: 0.13),
        ["A-COLS"] = new("BP-STRUC-REF", 9, Weight: 0.13), ["S-COLS"] = new("BP-STRUC-REF", 9, Weight: 0.13),
        ["A-AREA-IDEN"] = new("BP-ROOM", 153, Weight: 0.18), ["A-FLOR-EVTR"] = new("BP-LIFT", 141, Weight: 0.18),
        ["A-FLOR-STRS"] = new("BP-STAIR", 142, Weight: 0.25), ["A-FLOR-HRAL"] = new("BP-STAIR", 142, Weight: 0.25),
        ["A-FLOR-RAMP"] = new("BP-RAMP", 140, Weight: 0.18), ["A-SITE-PRKG"] = new("BP-PARKING", 151, Weight: 0.18),
        ["A-SECT"] = new("BP-SECTION", 30, Weight: 0.35), ["A-ANNO-SECT"] = new("BP-SECTION", 30, Weight: 0.35),
        ["A-ELEV"] = new("BP-ELEVATION", 30, Weight: 0.25), ["A-ANNO-LEVL"] = new("BP-LEVEL", 6, Weight: 0.13),
        ["A-SITE-PROP"] = new("BP-SITE-BOUNDARY", 1, Weight: 0.5), ["C-PROP"] = new("BP-SITE-BOUNDARY", 1, Weight: 0.5),
        ["A-AREA-PLTH"] = new("BP-FAR", 6, Weight: 0.13), ["L-SITE"] = new("BP-PLANTATION", 62, Weight: 0.13), ["L-PLNT"] = new("BP-PLANTATION", 62, Weight: 0.13)
    };

    /// <summary>The copy, and how many objects went to each permit layer.</summary>
    public static (Drawing Copy, IReadOnlyDictionary<string, int> Moved) Copy(Drawing drawing)
    {
        var copy = drawing.Snapshot();
        var moved = new SortedDictionary<string, int>(StringComparer.Ordinal);
        Entity On(Entity entity) => Layers.TryGetValue(entity.Layer, out var layer) ? entity with { Layer = layer.Name } : entity;
        foreach (var layer in Layers.Values.Distinct()) copy.SetLayer(layer);
        foreach (var entity in copy.Entities.ToArray())
        {
            var next = On(entity);
            if (ReferenceEquals(next, entity)) continue;
            moved[next.Layer] = moved.GetValueOrDefault(next.Layer) + 1;
            copy.Replace(next);
        }
        foreach (var (name, block) in copy.Blocks.ToArray()) copy.Blocks[name] = block with { Entities = block.Entities.Select(On).ToArray() };
        copy.Layers.RemoveAll(l => Layers.ContainsKey(l.Name));
        if (Layers.TryGetValue(copy.CurrentLayer, out var current)) copy.CurrentLayer = current.Name;
        return (copy, moved);
    }
}
