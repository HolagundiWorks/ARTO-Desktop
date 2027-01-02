using System.Globalization;

namespace Arto.Cad;

/// <summary>
/// A predefined component. Sizes are in millimetres: <see cref="Height"/> is the height of a door or window and the
/// depth of a column or beam.
/// </summary>
public sealed record ComponentType(string Code, string Kind, double Width, double Height, double Sill = 0, string Spec = "");

/// <summary>
/// The sizes and specifications a project is built to, shared with the other ARTO applications. A group that the project
/// has not defined offers the usual sizes.
/// </summary>
public static class Standards
{
    public const string Door = "door", Window = "window", Column = "column", Beam = "beam";
    public static readonly string[] Groups = [Door, Window, Column, Beam];
    public static readonly string[] DoorKinds = ["Swing", "Double", "Sliding", "Folding", "Pocket", "Garage"];
    public static readonly string[] WindowKinds = ["Fixed", "Sliding", "Casement", "Ventilator"];
    /// <summary>Heights and depths the project keeps, with their usual values.</summary>
    public static readonly (string Key, string Label, double Usual)[] Levels =
        [("lintel", "Lintel height", 2100), ("sill", "Sill height", 900), ("beam", "Beam depth", 450), ("slab", "Slab thickness", 150)];

    private static readonly Dictionary<string, ComponentType[]> Usual = new()
    {
        [Door] = [new("D1", "Swing", 900, 2100), new("D2", "Swing", 750, 2100), new("D3", "Double", 1500, 2100), new("D4", "Sliding", 1800, 2100)],
        [Window] = [new("W1", "Sliding", 1200, 1200, 900), new("W2", "Casement", 900, 1200, 900), new("V1", "Ventilator", 600, 450, 2100)],
        [Column] =
        [
            new("C1", "", 230, 230), new("C2", "", 230, 300), new("C3", "", 230, 450), new("C4", "", 300, 300), new("C5", "", 300, 450),
            new("C6", "", 300, 600), new("C7", "", 450, 450), new("C8", "", 450, 600), new("C9", "", 600, 600)
        ],
        [Beam] =
        [
            new("B1", "", 230, 450), new("B2", "", 230, 300), new("B3", "", 230, 380), new("B4", "", 230, 600), new("B5", "", 300, 450),
            new("B6", "", 300, 600), new("B7", "", 300, 750)
        ]
    };

    /// <summary>The slab thicknesses offered, in millimetres: whole millimetres, or whole inches in an imperial project.</summary>
    public static double[] Slabs(bool imperial) => imperial ? [4 * 25.4, 5 * 25.4, 6 * 25.4, 7 * 25.4, 8 * 25.4] : [100, 125, 150, 175, 200];

    /// <summary>
    /// What a column, beam or slab size rests on. The Indian Standards set least sizes; the sizes themselves are common
    /// practice. Sizes are in millimetres, and a trade inch counts as 25 mm, so that 12" meets a least size of 300 mm.
    /// </summary>
    public static string Basis(string group, double width, double depth = 0)
    {
        var least = Math.Min(width, depth);
        return group switch
        {
            Column when least >= 300 => "Meets the 300 mm least side of IS 13920:2016, 7.1.1. The size is common practice.",
            Column => "Common practice. Under the 300 mm least side of IS 13920:2016, 7.1.1, for frames that resist earthquakes.",
            Beam when width >= 200 && width >= 0.3 * depth => "Meets the 200 mm least width and 0.3 width to depth of IS 13920:2016, 6.1. The size is common practice.",
            Beam => "Outside the 200 mm least width or 0.3 width to depth of IS 13920:2016, 6.1.",
            "slab" => (width >= 170 ? "4 hours" : width >= 150 ? "3 hours" : width >= 125 ? "2 hours" : width >= 110 ? "1.5 hours" : width >= 95 ? "1 hour" : "less than 1 hour")
                + " of fire resistance by thickness, IS 456:2000, figure 1. The size is common practice; the span decides it.",
            _ => ""
        };
    }

    private static string Prefix(string group) => $"std.{group}.";

    /// <summary>The types the project has defined itself.</summary>
    public static IReadOnlyList<ComponentType> Defined(Drawing drawing, string group)
    {
        var made = new List<ComponentType>();
        foreach (var (key, value) in drawing.Info)
            if (key.StartsWith(Prefix(group), StringComparison.Ordinal) && value.Split('|') is [var kind, var width, var height, var sill, var spec])
                made.Add(new(key[Prefix(group).Length..], kind, Number(width), Number(height), Number(sill), spec));
        return made.OrderBy(t => t.Code, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static IReadOnlyList<ComponentType> All(Drawing drawing, string group) =>
        Defined(drawing, group) is { Count: > 0 } own ? own : drawing.Imperial ? ImperialUsual[group] : Usual[group];

    // True inch sizes, not the metric ones converted.
    private static ComponentType Inches(string code, string kind, double width, double height, double sill = 0) =>
        new(code, kind, width * 25.4, height * 25.4, sill * 25.4);

    private static readonly Dictionary<string, ComponentType[]> ImperialUsual = new()
    {
        [Door] = [Inches("D1", "Swing", 36, 84), Inches("D2", "Swing", 30, 84), Inches("D3", "Double", 60, 84), Inches("D4", "Sliding", 72, 84)],
        [Window] = [Inches("W1", "Sliding", 48, 48, 36), Inches("W2", "Casement", 36, 48, 36), Inches("V1", "Ventilator", 24, 18, 84)],
        [Column] =
        [
            Inches("C1", "", 9, 9), Inches("C2", "", 9, 12), Inches("C3", "", 9, 18), Inches("C4", "", 12, 12), Inches("C5", "", 12, 18),
            Inches("C6", "", 12, 24), Inches("C7", "", 18, 18), Inches("C8", "", 18, 24), Inches("C9", "", 24, 24)
        ],
        [Beam] =
        [
            Inches("B1", "", 9, 18), Inches("B2", "", 9, 12), Inches("B3", "", 9, 15), Inches("B4", "", 9, 24), Inches("B5", "", 12, 18),
            Inches("B6", "", 12, 24), Inches("B7", "", 12, 30)
        ]
    };

    public static ComponentType? Find(Drawing drawing, string group, string code) =>
        All(drawing, group).FirstOrDefault(t => t.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    /// <summary>Makes the types of a group the project's own, so that their codes are kept for them.</summary>
    public static void Define(Drawing drawing, string group, IReadOnlyList<ComponentType> types)
    {
        var first = Defined(drawing, group).Count == 0;
        foreach (var type in types) Check(group, type);
        if (types.GroupBy(t => t.Code, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new InvalidOperationException($"Two {group} types have the code {twice.Key}.");
        foreach (var key in drawing.Info.Keys.Where(k => k.StartsWith(Prefix(group), StringComparison.Ordinal)).ToArray()) drawing.Info.Remove(key);
        foreach (var t in types)
            drawing.Info[Prefix(group) + t.Code.ToUpperInvariant()] =
                string.Create(CultureInfo.InvariantCulture, $"{t.Kind}|{t.Width}|{t.Height}|{t.Sill}|{Plain(t.Spec)}");
        drawing.Changed();
        if (!first || group is not (Door or Window)) return;
        // Openings coded before the types were the project's own give up a code that now means another size.
        var prefix = group == Door ? "DOOR" : "WINDOW";
        foreach (var insert in drawing.Entities.OfType<InsertEntity>().Where(i => i.Block.StartsWith(prefix, StringComparison.Ordinal)).ToArray())
            if (types.FirstOrDefault(t => t.Code == insert.Code) is { } type && !Placing.Fits(drawing, type, insert))
                drawing.Replace(insert with { Code = "" });
    }

    /// <summary>Adds one type, or changes the one of its code.</summary>
    public static void Set(Drawing drawing, string group, ComponentType type) =>
        Define(drawing, group, [.. All(drawing, group).Where(t => !t.Code.Equals(type.Code, StringComparison.OrdinalIgnoreCase)), type]);

    private static void Check(string group, ComponentType type)
    {
        if (type.Code.Length is 0 or > 8 || !type.Code.All(c => char.IsLetterOrDigit(c) || c == '-'))
            throw new InvalidOperationException("A code is up to 8 letters and digits, such as D1.");
        if (!(type.Width > 0 && type.Height > 0 && type.Width <= 20000 && type.Height <= 20000 && type.Sill is >= 0 and <= 20000))
            throw new InvalidOperationException($"Give {type.Code} a width and height in millimetres.");
        var kinds = group == Door ? DoorKinds : group == Window ? WindowKinds : [""];
        if (!kinds.Contains(type.Kind)) throw new InvalidOperationException($"{type.Code} is one of {string.Join(", ", kinds)}.");
    }

    /// <summary>A height or depth in millimetres.</summary>
    public static double Height(Drawing drawing, string key) =>
        drawing.Info.TryGetValue("std.height." + key, out var value) ? Number(value)
        : drawing.Imperial && ImperialHeights.TryGetValue(key, out var inches) ? inches * 25.4 : Levels.First(l => l.Key == key).Usual;

    // Lintel at 7', sill at 3', an 18" beam and a 6" slab, in inches.
    private static readonly Dictionary<string, double> ImperialHeights = new() { ["lintel"] = 84, ["sill"] = 36, ["beam"] = 18, ["slab"] = 6 };

    /// <summary>A size held in millimetres, as the project writes it: millimetres, or feet and inches.</summary>
    public static string Show(Drawing drawing, double millimetres) =>
        drawing.Imperial ? Drawing.FeetInches(millimetres / 25.4) : millimetres.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>A size as written back: millimetres, or in an imperial project 9, 9", 3' or 3'6".</summary>
    public static double? Read(Drawing drawing, string text)
    {
        text = text.Trim().Replace("-", "", StringComparison.Ordinal);
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var plain))
            return double.IsFinite(plain) && plain >= 0 ? drawing.Imperial ? plain * 25.4 : plain : null;
        var match = System.Text.RegularExpressions.Regex.Match(text, @"^(?:(\d+(?:\.\d+)?)')?(?:(\d+(?:\.\d+)?)"")?$");
        if (!drawing.Imperial || !match.Success || !match.Groups[1].Success && !match.Groups[2].Success) return null;
        double Part(int i) => match.Groups[i].Success ? double.Parse(match.Groups[i].Value, CultureInfo.InvariantCulture) : 0;
        return (Part(1) * 12 + Part(2)) * 25.4;
    }

    public static void SetHeight(Drawing drawing, string key, double value)
    {
        if (!Levels.Any(l => l.Key == key)) throw new InvalidOperationException($"Heights are {string.Join(", ", Levels.Select(l => l.Key))}.");
        if (!(value >= 0 && value <= 20000)) throw new InvalidOperationException("Give the size in millimetres.");
        drawing.Info["std.height." + key] = value.ToString(CultureInfo.InvariantCulture);
        drawing.Changed();
    }

    private static string Plain(string text) => new(text.Select(c => char.IsControl(c) || c == '|' ? ' ' : c).Take(120).ToArray());
    private static double Number(string text) => double.TryParse(text, CultureInfo.InvariantCulture, out var value) ? value : 0;
}
