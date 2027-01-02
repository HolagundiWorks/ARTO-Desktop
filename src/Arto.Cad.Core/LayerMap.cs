namespace Arto.Cad;

/// <summary>
/// The standard layers, named by the fields of the AIA CAD Layer Guidelines of the US National CAD Standard: a discipline
/// and groups of four letters. Groups the guideline leaves to its user are RAMP, LEVL, PLTH, OPNG, GATE, SKCH and CNTR here.
/// Puts the layers of a drawing from elsewhere onto the standard set. Only an object's layer changes, the name it came
/// from is kept on it, and nothing moves until the user says so.
/// </summary>
public static class LayerMap
{
    public static readonly IReadOnlyList<Layer> Standard =
    [
        new("0", 7), new("A-WALL", 7), new("A-DOOR", 2), new("A-GLAZ", 4), new("A-COLS", 1), new("A-FLOR", 8),
        new("A-FURN", 6), new("A-ANNO-TEXT", 3), new("A-ANNO-DIMS", 5), new("A-ANNO-PATT", 9),
        new("A-GRID", 8, LineType: "CENTER"), new("A-GRID-IDEN", 8), new("A-FLOR-STRS", 2), new("A-ROOF", 1), new("A-CLNG", 3), new("A-AREA-IDEN", 3),
        new("A-ELEV", 4), new("A-SECT", 1), new("A-FLOR-EVTR", 2), new("A-DEMO", 1, LineType: "DASHED"), new("A-EXST", 8),
        new("A-ANNO-TTLB", 7), new("S-COLS", 1), new("S-BEAM", 30, LineType: "HIDDEN"), new("S-LNTL", 30, LineType: "DASHED"), new("S-FNDN", 30),
        new("E-LITE", 6), new("E-POWR", 2), new("P-FIXT", 6), new("P-PIPE", 4), new("M-HVAC", 140),
        new("A-ANNO-LEVL", 8, LineType: "CENTER"), new("L-SITE", 3), new("L-PLNT", 3), new("C-PROP", 1, LineType: "PHANTOM"),
        new("X-SKCH", 8), new("A-ANNO-SYMB", 7), new("A-ANNO-SECT", 7, LineType: "CENTER"), new("A-ANNO-NOTE", 1, LineType: "DASHED"),
        new("A-ANNO-IDEN", 7), new("A-ANNO-SCHD", 7), new("A-WALL-FNSH", 8), new("A-FLOR-OPNG", 8), new("A-FLOR-HRAL", 8), new("A-FLOR-CASE", 2),
        new("A-FLOR-RAMP", 2), new("A-SITE-PRKG", 8), new("A-SITE-PROP", 1, LineType: "CENTER"), new("A-SITE-GATE", 2), new("A-AREA-PLTH", 6, LineType: "DASHED"),
        new("S-SLAB", 30, LineType: "DASHED"), new("S-RBAR", 1), new("E-ANNO-IDEN", 3), new("M-HVAC-DUCT", 6),
        new(Levels.CentreLayer, 8, LineType: "CENTER")
    ];

    /// <summary>The standard layers by discipline, as they can be put into a drawing that lacks them.</summary>
    public static readonly IReadOnlyDictionary<string, Func<Layer, bool>> Sets = new Dictionary<string, Func<Layer, bool>>
    {
        ["All"] = _ => true,
        ["Architecture"] = l => l.Name.StartsWith("A-", StringComparison.Ordinal),
        ["Structural"] = l => l.Name.StartsWith("S-", StringComparison.Ordinal),
        ["Electrical"] = l => l.Name.StartsWith("E-", StringComparison.Ordinal) || l.Name.StartsWith("M-", StringComparison.Ordinal),
        ["Plumbing"] = l => l.Name.StartsWith("P-", StringComparison.Ordinal),
        ["Site"] = l => l.Name.StartsWith("L-", StringComparison.Ordinal) || l.Name.StartsWith("C-", StringComparison.Ordinal) || l.Name.StartsWith("A-SITE", StringComparison.Ordinal)
    };

    /// <summary>Adds the layers of a set the drawing does not have, and gives those it has their standard colour, line and weight.</summary>
    public static (int Added, int Changed) Put(Drawing drawing, string set)
    {
        var (added, changed) = (0, 0);
        foreach (var layer in Standard.Where(Sets[set]))
        {
            var had = drawing.Layers.FirstOrDefault(l => l.Name.Equals(layer.Name, StringComparison.OrdinalIgnoreCase));
            var wanted = had is null ? layer : had with { Color = layer.Color, LineType = layer.LineType, Weight = layer.Weight };
            if (had == wanted) continue;
            if (had is null) added++;
            else changed++;
            drawing.SetLayer(wanted);
        }
        return (added, changed);
    }

    // The names these layers had before they were put to the guideline's fields: a discipline, then groups of four letters.
    private static readonly Dictionary<string, string> Earlier = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A-STRS"] = "A-FLOR-STRS",
        ["A-LIFT"] = "A-FLOR-EVTR",
        ["A-HRAL"] = "A-FLOR-HRAL",
        ["A-CASE"] = "A-FLOR-CASE",
        ["A-RAMP"] = "A-FLOR-RAMP",
        ["A-ROOM"] = "A-AREA-IDEN",
        ["A-AREA-BLTP"] = "A-AREA-PLTH",
        ["A-PRKG"] = "A-SITE-PRKG",
        ["A-ANNO-TAG"] = "A-ANNO-IDEN",
        ["A-EXIST"] = "A-EXST",
        ["A-LEVL"] = "A-ANNO-LEVL",
        ["S-LINT"] = "S-LNTL",
        ["S-FOOT"] = "S-FNDN",
        ["S-REBR"] = "S-RBAR",
        ["S-CENTRE"] = "S-GRID-CNTR",
        ["SK-CONC"] = "X-SKCH",
        ["M-DUCT"] = "M-HVAC-DUCT"
    };

    /// <summary>
    /// Gives the standard layers of an older ARTO drawing their present names, in its objects, blocks and saved layer
    /// settings. Two that now share a name become one.
    /// </summary>
    internal static void Modernise(Drawing drawing)
    {
        if (!drawing.Layers.Any(l => Earlier.ContainsKey(l.Name))) return;
        string Now(string name) => Earlier.GetValueOrDefault(name, name);
        var layers = drawing.Layers.ToList();
        drawing.Layers.Clear();
        foreach (var layer in layers.OrderBy(l => Earlier.ContainsKey(l.Name)))
            if (!drawing.Layers.Any(l => l.Name.Equals(Now(layer.Name), StringComparison.OrdinalIgnoreCase))) drawing.SetLayer(layer with { Name = Now(layer.Name) });
        foreach (var entity in drawing.Entities.Where(e => Earlier.ContainsKey(e.Layer)).ToArray()) drawing.Replace(entity with { Layer = Now(entity.Layer) });
        foreach (var (name, block) in drawing.Blocks.ToArray())
            if (block.Entities.Any(e => Earlier.ContainsKey(e.Layer)))
                drawing.Blocks[name] = block with { Entities = block.Entities.Select(e => e with { Layer = Now(e.Layer) }).ToArray() };
        foreach (var key in drawing.Info.Keys.Where(k => k.StartsWith(StateKey, StringComparison.Ordinal)).ToArray())
            drawing.Info[key] = string.Join(';', drawing.Info[key].Split(';').Select(part => part.Split('=') is [var layer, var values] ? $"{Now(layer)}={values}" : part));
        drawing.CurrentLayer = Now(drawing.CurrentLayer);
    }

    private const string StateKey = "arto.layerstate.";

    /// <summary>The names of the saved layer settings.</summary>
    public static IReadOnlyList<string> States(Drawing drawing) =>
        drawing.Info.Keys.Where(k => k.StartsWith(StateKey, StringComparison.Ordinal)).Select(k => k[StateKey.Length..]).Order(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Keeps which layers are shown and locked, and how they look, under a name.</summary>
    public static void SaveState(Drawing drawing, string name)
    {
        if (name.Length is 0 or > 30 || !name.All(c => char.IsLetterOrDigit(c) || c is '-' or '_')) throw new InvalidOperationException("Name it with up to 30 letters, digits, - or _.");
        drawing.Info[StateKey + (StateNamed(drawing, name) ?? name)] = string.Join(';', drawing.Layers.Select(l =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{l.Name}={l.Color},{(l.Visible ? 1 : 0)},{(l.Locked ? 1 : 0)},{l.LineType},{l.Weight}")));
        drawing.Changed();
    }

    public static string? StateNamed(Drawing drawing, string name) => States(drawing).FirstOrDefault(s => s.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static void RemoveState(Drawing drawing, string name)
    {
        if (drawing.Info.Remove(StateKey + name)) drawing.Changed();
    }

    /// <summary>Puts the layers back as they were saved. Layers made since are left as they are.</summary>
    public static int RestoreState(Drawing drawing, string name)
    {
        var count = 0;
        foreach (var part in drawing.Info[StateKey + name].Split(';').Select(p => p.Split('=')))
        {
            if (part is not [var layer, var values] || values.Split(',') is not [var color, var shown, var locked, var type, var weight]) continue;
            if (drawing.Layers.FirstOrDefault(l => l.Name.Equals(layer, StringComparison.OrdinalIgnoreCase)) is not { } had) continue;
            drawing.SetLayer(had with
            {
                Color = int.TryParse(color, out var c) ? Math.Clamp(c, 1, 255) : had.Color, Visible = shown == "1", Locked = locked == "1",
                LineType = LineTypes.Known(type), Weight = double.TryParse(weight, System.Globalization.CultureInfo.InvariantCulture, out var w) ? LineWeights.Known(w) : 0
            });
            count++;
        }
        return count;
    }

    // The first rule that fits wins, so writing and hatching are known before what they are written on.
    private static readonly (string[] Words, string Layer)[] Rules =
    [
        (["HATCH", "PATT"], "A-ANNO-PATT"), (["DIM"], "A-ANNO-DIMS"), (["TEXT", "TXT", "NOTE", "LABEL"], "A-ANNO-TEXT"),
        (["TITLE", "BORDER", "TTLB", "TBLK"], "A-ANNO-TTLB"), (["ELEV"], "A-ELEV"), (["SECT"], "A-SECT"),
        (["GRID", "CENTRE", "CENTER", "AXIS"], "A-GRID"), (["STAIR", "STRS"], "A-FLOR-STRS"), (["LIFT", "ELEVATOR"], "A-FLOR-EVTR"),
        (["DEMO"], "A-DEMO"), (["EXIST"], "A-EXST"), (["BEAM"], "S-BEAM"), (["LINTEL", "LINT"], "S-LNTL"), (["FOOT", "FOUND", "PLINTH"], "S-FNDN"),
        (["COLUMN", "COLS"], "A-COLS"), (["DOOR"], "A-DOOR"), (["WINDOW", "GLAZ", "WIN"], "A-GLAZ"), (["WALL"], "A-WALL"),
        (["ROOF"], "A-ROOF"), (["CEIL", "CLNG"], "A-CLNG"), (["ROOM", "AREA"], "A-AREA-IDEN"), (["FURN"], "A-FURN"),
        (["FLOOR", "FLOR", "SLAB", "TILE"], "A-FLOR"), (["LIGHT", "LITE"], "E-LITE"), (["ELEC", "POWER", "SWITCH", "SOCKET"], "E-POWR"),
        (["SANIT", "FIXT", "WC", "BASIN"], "P-FIXT"), (["PLUMB", "PIPE", "DRAIN", "WATER"], "P-PIPE"), (["HVAC", "DUCT"], "M-HVAC"),
        (["TREE", "PLANT", "PLNT", "SHRUB", "LAWN"], "L-PLNT"), (["SITE", "LAND", "ROAD"], "L-SITE"), (["PROPERTY", "BOUNDARY", "SETBACK"], "C-PROP")
    ];

    public static bool IsStandard(string name) => Standard.Any(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The standard layer the words in a name point to, or null.</summary>
    public static string? Suggest(string name)
    {
        var words = name.ToUpperInvariant().Split(['-', '_', ' ', '.', '$', '|'], StringSplitOptions.RemoveEmptyEntries);
        // A word starts with the keyword, so that WALLS and FURNITURE fit and a short one inside another word does not.
        return Rules.FirstOrDefault(r => r.Words.Any(k => words.Any(w => k.Length <= 3 ? w == k || w == k + "S" : w.StartsWith(k, StringComparison.Ordinal)))).Layer;
    }

    /// <summary>Layers with objects that are not in the standard set, with how many objects and where they would go.</summary>
    public static IReadOnlyList<(string Name, int Objects, string? Suggested)> Foreign(Drawing drawing) => drawing.Entities
        .GroupBy(e => e.Layer, StringComparer.OrdinalIgnoreCase)
        .Where(g => !IsStandard(g.Key) && !g.Key.Equals(References.Layer, StringComparison.OrdinalIgnoreCase))
        .Select(g => (g.Key, g.Count(), Suggest(g.Key)))
        .OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// Moves layers onto standard ones. Every source is read before anything moves, so two layers can change places.
    /// Objects on locked layers stay. A source left empty is removed.
    /// </summary>
    public static (int Moved, int Locked) Apply(Drawing drawing, IReadOnlyDictionary<string, string> map)
    {
        var to = new Dictionary<string, Layer>(StringComparer.OrdinalIgnoreCase);
        foreach (var (source, target) in map)
        {
            if (source == "0" || source.Equals("Defpoints", StringComparison.OrdinalIgnoreCase) || source.Contains('|'))
                throw new ArgumentException($"Layer {source} cannot be mapped.");
            if (!drawing.Layers.Any(l => l.Name.Equals(source, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException($"No layer named {source}.");
            to[source] = Standard.FirstOrDefault(l => l.Name.Equals(target, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"{target} is not a standard layer. LAYMAP ? lists them.");
        }
        var locked = drawing.Layers.Where(l => l.Locked).Select(l => l.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (moved, held) = (0, 0);
        Entity Move(Entity e, bool count)
        {
            if (!to.TryGetValue(e.Layer, out var target) || target.Name.Equals(e.Layer, StringComparison.OrdinalIgnoreCase)) return e;
            if (locked.Contains(e.Layer)) { if (count) held++; return e; }
            if (count) moved++;
            return e with { Layer = target.Name, Source = e.Source.Length > 0 ? e.Source : e.Layer };
        }
        foreach (var target in to.Values)
            if (!drawing.Layers.Any(l => l.Name.Equals(target.Name, StringComparison.OrdinalIgnoreCase))) drawing.SetLayer(target);
        foreach (var entity in drawing.Entities.ToArray()) drawing.Replace(Move(entity, true));
        foreach (var (name, block) in drawing.Blocks.ToArray()) drawing.Blocks[name] = block with { Entities = block.Entities.Select(e => Move(e, false)).ToArray() };
        var used = drawing.Entities.Concat(drawing.Blocks.Values.SelectMany(b => b.Entities)).Select(e => e.Layer).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var source in to.Keys)
            if (!used.Contains(source) && !source.Equals(drawing.CurrentLayer, StringComparison.OrdinalIgnoreCase) && !locked.Contains(source) && !IsStandard(source))
                drawing.Layers.RemoveAll(l => l.Name.Equals(source, StringComparison.OrdinalIgnoreCase));
        drawing.Changed();
        return (moved, held);
    }
}
