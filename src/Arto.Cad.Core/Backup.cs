using System.Globalization;

namespace Arto.Cad;

/// <summary>
/// Dated copies of a drawing as it was before each save, in a folder beside it. The newest five are kept, and of those none
/// older than 90 days except the newest. Only files this class named are ever removed.
/// </summary>
public static class Backup
{
    private const int Count = 5;
    private const string Stamp = "yyyyMMdd'T'HHmmssfff'Z'";

    public static string Folder(string drawing) => Path.ChangeExtension(Path.GetFullPath(drawing), null) + ".backups";

    /// <summary>Copies the file that is about to be saved over. Nothing is done when there is none.</summary>
    public static void Keep(string drawing, DateTime utcNow)
    {
        if (!File.Exists(drawing)) return;
        var folder = Folder(drawing);
        Directory.CreateDirectory(folder);
        var name = Path.GetFileNameWithoutExtension(drawing);
        var kept = Kept(folder, name);
        // Saving without a change must not push an older version out.
        if (kept.Count == 0 || !File.ReadAllBytes(kept[0].File).AsSpan().SequenceEqual(File.ReadAllBytes(drawing)))
            File.Copy(drawing, Path.Combine(folder, $"{name} {utcNow.ToString(Stamp, CultureInfo.InvariantCulture)}.dxf"), true);
        foreach (var (file, _) in Kept(folder, name).Where((b, index) => index >= Count || index > 0 && utcNow - b.At > TimeSpan.FromDays(90)))
            File.Delete(file);
    }

    private static List<(string File, DateTime At)> Kept(string folder, string name) => Directory.GetFiles(folder, "*.dxf")
        .Select(file => (File: file, Text: Path.GetFileNameWithoutExtension(file)))
        .Where(f => f.Text.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase))
        .Select(f => (f.File, Parsed: DateTime.TryParseExact(f.Text[(name.Length + 1)..], Stamp, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at), At: at))
        .Where(f => f.Parsed)
        .OrderByDescending(f => f.At)
        .Select(f => (f.File, f.At)).ToList();
}
