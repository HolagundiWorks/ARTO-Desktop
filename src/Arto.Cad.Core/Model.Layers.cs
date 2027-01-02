namespace Arto.Cad;

public sealed partial class Drawing
{
    /// <summary>Adds a layer, or makes the one of that name current. The name is stored in capitals.</summary>
    public Layer AddLayer(string name)
    {
        var wanted = LayerName(name);
        var layer = Layers.FirstOrDefault(l => l.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase));
        if (layer is null) SetLayer(layer = new(wanted, 7));
        CurrentLayer = layer.Name;
        Changed();
        return layer;
    }

    /// <summary>Renames a layer, with everything on it.</summary>
    public void RenameLayer(string from, string to)
    {
        var (layer, wanted) = (LayerOf(from), LayerName(to));
        if (layer.Name == wanted) return;
        if (layer.Name == "0") throw new InvalidOperationException("Layer 0 keeps its name.");
        if (Layers.Any(l => l != layer && l.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"There is already a layer {wanted}.");
        Entity Moved(Entity e) => e.Layer.Equals(layer.Name, StringComparison.OrdinalIgnoreCase) ? e with { Layer = wanted } : e;
        foreach (var entity in Entities.ToArray())
            if (Moved(entity) is var moved && !ReferenceEquals(moved, entity)) Replace(moved);
        foreach (var (name, block) in Blocks.ToArray()) Blocks[name] = block with { Entities = block.Entities.Select(Moved).ToArray() };
        if (CurrentLayer.Equals(layer.Name, StringComparison.OrdinalIgnoreCase)) CurrentLayer = wanted;
        Layers[Layers.IndexOf(layer)] = layer with { Name = wanted };
        Changed();
    }

    /// <summary>Takes away a layer that nothing is on.</summary>
    public void RemoveLayer(string name)
    {
        var layer = LayerOf(name);
        if (layer.Name == "0") throw new InvalidOperationException("Layer 0 cannot be deleted.");
        if (layer.Name == CurrentLayer) throw new InvalidOperationException("Make another layer current first.");
        bool On(Entity e) => e.Layer.Equals(layer.Name, StringComparison.OrdinalIgnoreCase);
        if (Entities.Any(On) || Blocks.Values.Any(b => b.Entities.Any(On)))
            throw new InvalidOperationException($"{layer.Name} has objects on it. Move or erase them first.");
        Layers.Remove(layer);
        Changed();
    }

    private static string LayerName(string name)
    {
        var wanted = name.Trim().ToUpperInvariant();
        if (wanted.Length is 0 or > 100 || wanted.Any(c => char.IsControl(c) || "<>/\\\":;?*|,=`".Contains(c)))
            throw new InvalidOperationException("Use a layer name without punctuation such as / : ; or ,.");
        return wanted;
    }
}
