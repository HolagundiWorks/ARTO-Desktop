namespace Arto.Cad;

/// <summary>The symbols that come with ARTO Draft, kept as DXF files and loaded into a drawing as blocks.</summary>
public static class Library
{
    private const string Prefix = "library/";

    /// <summary>Names such as FURN-Sofa3, grouped by what comes before the hyphen.</summary>
    public static IReadOnlyList<string> Names { get; } = typeof(Library).Assembly.GetManifestResourceNames()
        .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal))
        .Select(n => n[Prefix.Length..^4]).Order(StringComparer.OrdinalIgnoreCase).ToArray();

    public static readonly IReadOnlyDictionary<string, (string Title, string Layer)> Groups = new Dictionary<string, (string, string)>
    {
        ["FURN"] = ("Furniture", "A-FURN"), ["INTR"] = ("Interior", "A-FURN"), ["PLMB"] = ("Sanitary and plumbing fittings", "P-FIXT"),
        ["ELEC"] = ("Electrical", "E-LITE"), ["HVAC"] = ("Air conditioning and ventilation", "M-HVAC"),
        ["VEHC"] = ("Vehicles", "L-SITE"), ["LAND"] = ("Landscape", "L-PLNT"),
        ["DOOR"] = ("Doors", "A-DOOR"), ["WIND"] = ("Windows", "A-GLAZ"),
        ["TREE"] = ("Trees", "L-PLNT"), ["PALM"] = ("Conifers and palms", "L-PLNT"),
        ["SHRB"] = ("Shrubs and hedges", "L-PLNT"), ["PERN"] = ("Perennials and groundcover", "L-PLNT"),
        ["PEOP"] = ("People", "A-FURN"), ["ELVN"] = ("Elevations", "A-ELEV")
    };

    public static string Group(string name) => name.Split('-')[0];

    // Words in a symbol's name that put it with others of its kind. The first that fits wins.
    private static readonly (string Group, string Words, string Family)[] Kinds =
    [
        ("FURN", "Rug", "Rug"), ("FURN", "Stool", "Stool"), ("FURN", "Chair|Recliner", "Chair"), ("FURN", "Sofa|Ottoman", "Sofa"),
        ("FURN", "Bed|Crib", "Bed"), ("FURN", "Table(?!s)|Desk", "Table"),
        ("FURN", "Wardrobe|Cupboard|Sideboard|Cabinet|Bookshelf|TvUnit|ShoeRack|Nightstand", "Storage"),
        ("VEHC", "Bicycle|Motorcycle", "TwoWheeler"), ("VEHC", "", "Car"),
        ("PLMB", "Wc|Toilet|Urinal", "WC"), ("PLMB", "Sink", "Sink"), ("PLMB", "Basin|Vanity", "Basin"),
        ("PLMB", "Bath", "Bath"), ("PLMB", "Shower", "Shower"), ("PLMB", "Valve|Strainer", "Valve"), ("PLMB", "Pipe", "PipeFitting"),
        ("PLMB", "Hob|Fridge|Washing|Dishwasher", "Appliance"),
        ("ELEC", "Switch|Receptacle", "Switch"), ("ELEC", "Light|Lamp", "Light"),
        ("HVAC", "Diffuser|Grille", "AirTerminal"),
        ("LAND", "Tree", "Tree"), ("TREE", "", "Tree"), ("PALM", "^Palm", "Palm"), ("PALM", "", "Conifer"),
        ("SHRB", "Hedge", "Hedge"), ("SHRB", "", "Shrub"), ("PERN", "", "Groundcover"),
        ("PEOP", "^Elevation", "Elevation"), ("PEOP", "", "Plan"),
        ("ELVN", "Sofa|Armchair|Chair|Stool", "Seating"), ("ELVN", "Table|Dining", "Table"), ("ELVN", "Bed", "Bed"),
        ("ELVN", "Nightstand|Wardrobe|Bookshelf", "Storage"), ("ELVN", "Door", "Door"), ("ELVN", "Lamp", "Lamp"),
        ("ELVN", "Wc|Basin|Vanity|Bathtub|Shower|Towel|Mirror", "Sanitary"), ("ELVN", "Plant|Tree", "Plant")
    ];

    /// <summary>The kind a symbol belongs to, such as FURN-Chair; symbols of one kind make one dynamic block.</summary>
    public static string Family(string name)
    {
        var group = Group(name);
        var rest = name[(group.Length + 1)..];
        // Doors and windows differ in size: the kind is the name up to the size.
        if (group is "DOOR" or "WIND")
        {
            var digit = rest.AsSpan().IndexOfAnyInRange('0', '9');
            return digit > 0 ? $"{group}-{rest[..digit]}" : name;
        }
        var kind = Kinds.FirstOrDefault(k => k.Group == group && System.Text.RegularExpressions.Regex.IsMatch(rest, k.Words)).Family;
        return kind is null ? name : $"{group}-{kind}";
    }

    public static IReadOnlyList<string> Members(string family) => Names.Where(n => Family(n).Equals(family, StringComparison.OrdinalIgnoreCase)).ToArray();

    /// <summary>What tells a symbol from the others of its kind, shown as its visibility state.</summary>
    public static string State(string name)
    {
        var group = Group(name);
        var rest = name[(group.Length + 1)..];
        var family = Family(name)[(group.Length + 1)..];
        if (group is "DOOR" or "WIND") return rest.StartsWith(family, StringComparison.Ordinal) && rest.Length > family.Length ? rest[family.Length..] : rest;
        return System.Text.RegularExpressions.Regex.Replace(rest, "(?<=[a-z])(?=[A-Z0-9])", " ");
    }

    /// <summary>Whether a symbol was drawn to inch sizes; the others are metric.</summary>
    internal static bool InInches(string name) =>
        Group(name) is "DOOR" or "WIND" || System.Text.RegularExpressions.Regex.IsMatch(name, @"\d(in|ft)$|(?-i:US(?![a-z]))");

    // Names of the symbols that are not the usual ones here. The blocks keep the names drawings already hold.
    private static readonly (string Word, string Usual)[] Usual =
    [
        ("Close Coupled Wc", "Close-coupled WC"), ("Toilet US", "WC, US pattern"), ("Vanity Basin US", "Vanity basin, US pattern"), ("Wc", "WC"),
        ("Switched Receptacle", "Switched socket outlet"), ("Electric Meter", "Energy meter"), ("Two Way Switch", "Two-way switch"),
        ("Single Pole Switch", "Single-pole switch"), ("Double Pole Switch", "Double-pole switch"), ("Push Button Switch", "Push-button switch"),
        ("Fridge", "Refrigerator"), ("Hob2", "Hob, 2 burners"), ("Hob4", "Hob, 4 burners"), ("Hob 2", "Hob, 2 burners"), ("Hob 4", "Hob, 4 burners"),
        ("Tv Unit", "TV unit"), ("TvUnit", "TV unit"), ("Suv", "SUV"), ("Wall Extractor Fan", "Wall exhaust fan"), ("WallExtractorFan", "Wall exhaust fan")
    ];

    private static string Worded(string state)
    {
        foreach (var (word, usual) in Usual)
            state = System.Text.RegularExpressions.Regex.Replace(state, $@"(?-i:\b{word}\b)", usual);
        return state;
    }

    /// <summary>What a symbol is called in the list, with any size in its name in the project's own units.</summary>
    public static string Label(string name, bool imperial)
    {
        var state = Worded(State(name));
        if (imperial || !InInches(name)) return state;
        return System.Text.RegularExpressions.Regex.Replace(state, @"\s*(\d+)(?:x(\d+))?\s*(in|ft)$", m =>
        {
            string Size(System.Text.RegularExpressions.Group g) => (int.Parse(g.Value, System.Globalization.CultureInfo.InvariantCulture) * (m.Groups[3].Value == "ft" ? 300 : 25)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return $" {Size(m.Groups[1])}{(m.Groups[2].Success ? " × " + Size(m.Groups[2]) : "")}";
        }).Trim();
    }

    /// <summary>The name of the block a symbol is placed as.</summary>
    public static string BlockName(string name) =>
        Members(Family(name)).Count < 2 ? name : $"{Family(name)}~{DynamicBlocks.Clean(State(name))}";

    /// <summary>Puts the symbol's block in the drawing, with the others of its kind, and returns its name.</summary>
    public static string Add(Drawing drawing, string name)
    {
        var members = Members(Family(name));
        foreach (var member in members.Count < 2 ? [name] : members)
            if (!drawing.Blocks.ContainsKey(BlockName(member))) drawing.Blocks[BlockName(member)] = Load(drawing, member);
        return BlockName(name);
    }

    /// <summary>A full name, or the part after the hyphen when only one symbol has it.</summary>
    public static string? Find(string wanted) =>
        Names.FirstOrDefault(n => n.Equals(wanted, StringComparison.OrdinalIgnoreCase))
        ?? (Names.Where(n => n[(n.IndexOf('-') + 1)..].Equals(wanted, StringComparison.OrdinalIgnoreCase)).Take(2).ToList() is [var only] ? only : null);

    /// <summary>A small black-on-white picture of the symbol, as a PNG.</summary>
    public static byte[] Preview(string name, int side)
    {
        var drawing = Drawing.New();
        foreach (var part in Load(drawing, name).Entities) drawing.Add(part with { Id = 0 });
        return Picture(drawing, side);
    }

    /// <summary>Everything in a drawing, fitted to a square, as a PNG.</summary>
    internal static byte[] Picture(Drawing drawing, int side)
    {
        var points = drawing.Entities.SelectMany(e => Geo.Flatten(e.Curves(drawing))).ToList();
        double left = points.Min(p => p.X), right = points.Max(p => p.X), bottom = points.Min(p => p.Y), top = points.Max(p => p.Y);
        var scale = (side - 4) / Math.Max(Math.Max(right - left, top - bottom), 1e-9);
        var view = new DrawingView(scale, side / 2.0 - (left + right) / 2 * scale, side / 2.0 + (bottom + top) / 2 * scale);
        using var bitmap = new SkiaSharp.SKBitmap(side, side);
        using (var canvas = new SkiaSharp.SKCanvas(bitmap))
            Renderer.Draw(canvas, drawing, view, null, [], [], new RenderStyle(true, true));
        using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>The symbol as a block in the drawing's units, with its base at its middle.</summary>
    public static Block Load(Drawing drawing, string name)
    {
        using var stream = typeof(Library).Assembly.GetManifestResourceStream($"{Prefix}{name}.dxf")
            ?? throw new InvalidOperationException($"There is no symbol {name}.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var source = Dxf.Read(bytes.ToArray()).Drawing;
        var parts = source.Entities.SelectMany(e => e is InsertEntity insert ? insert.Contents(source) : [e]).ToList();
        var points = parts.SelectMany(e => Geo.Flatten(e.Curves(source))).ToList();
        if (points.Count == 0) throw new InvalidOperationException($"The symbol {name} is empty.");
        // Drawn at the sizes of the project's own system: 12" for 300 mm, and 300 mm for 12".
        var factor = source.MetresPerUnit / drawing.MetresPerUnit * (InInches(name) == drawing.Imperial ? 1 : drawing.Imperial ? 25.4 / 25 : 25 / 25.4);
        var middle = new Pt((points.Min(p => p.X) + points.Max(p => p.X)) / 2, (points.Min(p => p.Y) + points.Max(p => p.Y)) / 2);
        var scale = Xf.Scale(default, factor);
        // Everything goes on layer 0, so that it takes the layer of where it is placed.
        return new(default, parts.Select((e, i) => e.Apply(Xf.Move(default(Pt) - middle)).Apply(scale) with { Id = -i - 1, Layer = "0" }).ToArray());
    }
}
