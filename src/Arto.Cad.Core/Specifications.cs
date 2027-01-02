namespace Arto.Cad;

/// <summary>What a code stands for: a door, a tile, a paint, a fitting.</summary>
public sealed record Specification(string Code, string Description, string Material = "", string Finish = "", string Make = "")
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Line => string.Join(", ", new[] { Description, Material, Finish, Make }.Where(t => t.Length > 0));
}

public static class Specifications
{
    private const string Key = "spec.";

    public static IReadOnlyList<Specification> All(Drawing drawing) => drawing.Info
        .Where(i => i.Key.StartsWith(Key, StringComparison.Ordinal) && i.Value.Split('|').Length == 4)
        .Select(i => i.Value.Split('|') is var v ? new Specification(i.Key[Key.Length..], v[0], v[1], v[2], v[3]) : null!)
        .OrderBy(s => s.Code, StringComparer.OrdinalIgnoreCase).ToList();

    public static Specification? Find(Drawing drawing, string code) =>
        All(drawing).FirstOrDefault(s => s.Code.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Adds or changes one; one with nothing written is taken out.</summary>
    public static void Set(Drawing drawing, Specification spec)
    {
        var code = spec.Code.Trim().ToUpperInvariant();
        if (code.Length is 0 or > 16 || code.Any(c => char.IsControl(c) || c is '|' or '=')) throw new InvalidOperationException("Give a code, such as FL1.");
        static string Plain(string? text) => new((text ?? "").Select(c => char.IsControl(c) || c == '|' ? ' ' : c).Take(200).ToArray());
        if (spec.Line.Length == 0) drawing.Info.Remove(Key + code);
        else drawing.Info[Key + code] = $"{Plain(spec.Description)}|{Plain(spec.Material)}|{Plain(spec.Finish)}|{Plain(spec.Make)}";
        drawing.Changed();
    }

    /// <summary>The words for a code: its specification, or else what its type says.</summary>
    public static string Words(Drawing drawing, string code, string typed = "") => Find(drawing, code)?.Line is { Length: > 0 } line ? line : typed;
}
