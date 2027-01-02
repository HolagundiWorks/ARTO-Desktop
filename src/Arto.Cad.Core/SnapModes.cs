namespace Arto.Cad;

/// <summary>The points object snap can catch, under AutoCAD's three-letter names.</summary>
public static class SnapModes
{
    private static readonly (string Short, string Full)[] Known =
    [
        ("END", "ENDPOINT"), ("MID", "MIDPOINT"), ("CEN", "CENTER"), ("QUA", "QUADRANT"), ("INT", "INTERSECTION"),
        ("INS", "INSERTION"), ("PER", "PERPENDICULAR"), ("NEA", "NEAREST")
    ];

    public static readonly IReadOnlyList<string> All = Known.Select(m => m.Short).ToArray();
    public static readonly IReadOnlyList<string> Usual = ["END", "MID", "CEN", "QUA", "INT", "INS"];

    /// <summary>A list such as "end,mid,per", in the usual order, or null when a name is not known.</summary>
    public static IReadOnlyList<string>? Parse(string list)
    {
        var chosen = new HashSet<string>();
        foreach (var word in list.ToUpperInvariant().Split([',', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            var mode = Known.FirstOrDefault(m => word.Length >= 3 && (m.Full.StartsWith(word, StringComparison.Ordinal) || word == "CENTRE" && m.Short == "CEN"));
            if (mode.Short is null) return null;
            chosen.Add(mode.Short);
        }
        return All.Where(chosen.Contains).ToArray();
    }

    /// <summary>The modes kept from last time, or the usual ones.</summary>
    public static IReadOnlyList<string> Load(string path)
    {
        try { return File.Exists(path) ? Parse(File.ReadAllText(path)) ?? Usual : Usual; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return Usual; }
    }

    public static void Save(string path, IReadOnlyList<string> modes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Join(',', modes));
    }
}
