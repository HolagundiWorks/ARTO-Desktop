namespace Arto.Cad;

public sealed partial class Drawing
{
    /// <summary>Whether what was last imported is a metric or imperial drawing, which decides how thick its walls are.</summary>
    public const string ImportSystem = "import.system";

    /// <summary>Makes everything larger by a factor about 0,0, as a plotted sheet is by its scale.</summary>
    public void Enlarge(double factor)
    {
        if (!(factor > 0) || !double.IsFinite(factor)) throw new ArgumentException("Give a scale such as 100, for 1:100.");
        var scale = Xf.Scale(default, factor);
        for (var i = 0; i < Entities.Count; i++) Entities[i] = Entities[i].Apply(scale);
        TextHeight *= factor;
        Changed();
    }

    /// <summary>Brings another drawing's objects in, at the same places, scaled to this drawing's units.</summary>
    public int Import(Drawing other)
    {
        // What comes in goes onto the current level.
        foreach (var entity in Incoming(other)) Add(entity);
        return other.Entities.Count;
    }

    /// <summary>
    /// Brings another drawing in as a concept: its objects onto the sketch layer, each keeping the name of the layer it
    /// came on, for TOLEVEL to map to the standard layers.
    /// </summary>
    /// <param name="map">Layers of the other drawing the user has put on standard ones. Their objects go straight there.</param>
    public int ImportAsConcept(Drawing other, IReadOnlyDictionary<string, string>? map = null)
    {
        var to = new Dictionary<string, string>(map ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
        foreach (var name in to.Values.Distinct(StringComparer.OrdinalIgnoreCase))
            if (!Layers.Any(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                SetLayer(LayerMap.Standard.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"{name} is not a standard layer."));
        // The Concept tab would keep everything on the sketch layer.
        if (to.Count > 0 && Tab == "Concept") Tab = "All";
        if (!Layers.Any(l => l.Name == Disciplines.SketchLayer)) SetLayer(new(Disciplines.SketchLayer, 8));
        foreach (var entity in Incoming(other))
            Add(entity with { Layer = to.GetValueOrDefault(entity.Layer, Disciplines.SketchLayer), Source = entity.Source.Length > 0 ? entity.Source : entity.Layer });
        return other.Entities.Count;
    }

    /// <summary>
    /// Brings another drawing in as one block, placed where it was drawn, with its lower left corner as the grip.
    /// Returns the name the block was given.
    /// </summary>
    public string ImportAsBlock(Drawing other, string name)
    {
        if (other.Entities.Count == 0) throw new InvalidOperationException("The file has no objects to make a block of.");
        var stem = new string(name.Trim().ToUpperInvariant().Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray());
        if (stem.Length == 0) throw new InvalidOperationException("Give the block a name.");
        var parts = Incoming(other).ToArray();
        var free = stem;
        for (var i = 2; Blocks.ContainsKey(free); i++) free = $"{stem}_{i}";
        var factor = other.MetresPerUnit / MetresPerUnit;
        var corner = other.Extent() is var (min, _) ? new Pt(min.X * factor, min.Y * factor) : default;
        Blocks[free] = new(corner, parts);
        Add(new InsertEntity(free, corner));
        return free;
    }

    /// <summary>Brings copied objects in, moved by <paramref name="by"/>, onto the current level.</summary>
    public int Paste(Drawing clip, Pt by)
    {
        var move = Xf.Move(by);
        Commands.AddCopies(this, Incoming(clip).Select(e => e.Apply(move)));
        return clip.Entities.Count;
    }

    /// <summary>The corners around everything, or null when there is nothing with a size. Lines without end do not count.</summary>
    public (Pt Min, Pt Max)? Extent()
    {
        var points = Entities.Where(e => e is not XLineEntity).SelectMany(e => Geo.Flatten(e.Curves(this))).ToList();
        return points.Count == 0 ? null
            : (new(points.Min(p => p.X), points.Min(p => p.Y)), new(points.Max(p => p.X), points.Max(p => p.Y)));
    }

    // What a block shows: its grip, its lines and its writing.
    private string Look(Pt basePoint, IEnumerable<Entity> entities)
    {
        var parts = entities.ToList();
        return FormattableString.Invariant($"{basePoint.X:0.#},{basePoint.Y:0.#}|{DynamicBlocks.Shape(this, parts)}|")
            + string.Join('|', parts.OfType<TextEntity>().Select(t => t.Text).Order(StringComparer.Ordinal));
    }

    // Brings over the other drawing's layers and blocks, and gives its objects in this drawing's units.
    private IEnumerable<Entity> Incoming(Drawing other)
    {
        var scale = Xf.Scale(default, other.MetresPerUnit / MetresPerUnit);
        // A block's own objects are converted, so a placed block only moves: its scale is as the file has it.
        Entity Converted(Entity e) => e is InsertEntity insert ? insert with { At = scale.Apply(insert.At) } : e.Apply(scale);
        foreach (var layer in other.Layers)
            if (!Layers.Any(l => l.Name.Equals(layer.Name, StringComparison.OrdinalIgnoreCase))) SetLayer(layer);
        // A block whose name is taken keeps this drawing's definition under its own name; the incoming one is renamed.
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var same = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, block) in other.Blocks)
        {
            // A block that is the same as this drawing's own is that block, as when something copied is pasted back.
            if (Blocks.TryGetValue(name, out var mine) && Look(mine.Base, mine.Entities) == Look(scale.Apply(block.Base), block.Entities.Select(Converted)))
            {
                same.Add(name);
                continue;
            }
            var free = name;
            for (var i = 2; Blocks.ContainsKey(free) || names.ContainsValue(free); i++) free = $"{name}_{i}";
            names[name] = free;
        }
        Entity Renamed(Entity e) => e is InsertEntity insert && names.TryGetValue(insert.Block, out var to) ? insert with { Block = to } : e;
        foreach (var (name, block) in other.Blocks.Where(b => !same.Contains(b.Key)))
            Blocks[names[name]] = new(scale.Apply(block.Base), block.Entities.Select(e => Converted(Renamed(e))).ToArray());
        return other.Entities.Select(e => Converted(Renamed(e)) with { Level = "" }).ToList();
    }
}
