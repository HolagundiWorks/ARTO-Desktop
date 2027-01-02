using System.Text.Json;

namespace Arto.Cad;

/// <summary>
/// A project's details, levels, standard sizes and specifications apart from any drawing, as they are read from and
/// put into one. Sizes are in millimetres and level elevations in metres.
/// </summary>
public sealed record ProjectFile(
    string Format, int Version, Dictionary<string, string> Project, List<Storey> Levels, Dictionary<string, double> Heights,
    List<WallType> Walls, Dictionary<string, List<ComponentType>> Types, List<Specification>? Specifications = null)
{
    public const string Kind = "arto-project";
    public const string Extension = SharedDatabase.Extension;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>
    /// A project is a folder: its project file and its drawings side by side. The project file of a drawing is the one
    /// it last read, or else the only one beside it, or the one of the drawing's own name. Null when there is none to take.
    /// </summary>
    public static string? Beside(string? drawingPath, string remembered)
    {
        var folder = drawingPath is null ? null : Path.GetDirectoryName(Path.GetFullPath(drawingPath));
        if (remembered.Length > 0)
        {
            var kept = Path.IsPathRooted(remembered) ? remembered : folder is null ? null : Path.Combine(folder, remembered);
            if (File.Exists(kept)) return kept;
        }
        if (folder is null || !Directory.Exists(folder)) return null;
        var found = Directory.GetFiles(folder, "*" + Extension);
        return found.Length == 1 ? found[0]
            : found.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals(Path.GetFileNameWithoutExtension(drawingPath), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What a drawing keeps to find the file again: its name alone when it is beside, so that the folder can be moved.</summary>
    public static string Remember(string? drawingPath, string file) =>
        drawingPath is not null && Path.GetDirectoryName(Path.GetFullPath(drawingPath))!.Equals(Path.GetDirectoryName(Path.GetFullPath(file)), StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileName(file) : Path.GetFullPath(file);

    public static string Write(Drawing drawing)
    {
        var mm = drawing.MetresPerUnit;
        return JsonSerializer.Serialize(new ProjectFile(Kind, 1,
            Arto.Cad.Project.Fields.Where(f => Arto.Cad.Project.Get(drawing, f.Key).Length > 0 && !f.Key.StartsWith("sheet.", StringComparison.Ordinal))
                .ToDictionary(f => f.Key, f => Arto.Cad.Project.Get(drawing, f.Key)),
            drawing.Levels.Where(l => Arto.Cad.Levels.IsFloor(l.Name)).Select(l => l with { Elevation = Math.Round(l.Elevation * mm, 4) }).ToList(),
            Standards.Levels.ToDictionary(l => l.Key, l => Standards.Height(drawing, l.Key)),
            [.. WallTypes.All(drawing)],
            Standards.Groups.ToDictionary(g => g, g => Standards.All(drawing, g).ToList()), [.. Arto.Cad.Specifications.All(drawing)]), Options);
    }

    public static ProjectFile Read(string text)
    {
        ProjectFile? file;
        try { file = JsonSerializer.Deserialize<ProjectFile>(text, Options); }
        catch (JsonException) { file = null; }
        if (file is not { Format: Kind }) throw new InvalidDataException("That is not an ARTO project file.");
        if (file.Version > 1) throw new InvalidDataException("That project file was made by a newer version of ARTO.");
        return file;
    }

    /// <summary>Takes the file's project into the drawing. What is drawn to a standard follows its new size.</summary>
    public static string Apply(Drawing drawing, ProjectFile file)
    {
        // Everything is read before anything is changed, so that a bad file changes nothing.
        var trial = drawing.Snapshot();
        var said = Put(trial, file);
        drawing.Restore(trial);
        drawing.Changed();
        return said;
    }

    private static string Put(Drawing drawing, ProjectFile file)
    {
        foreach (var (key, value) in file.Project ?? [])
            if (Arto.Cad.Project.Field(key) is { } field) Arto.Cad.Project.Set(drawing, field.Key, value);
        foreach (var (key, value) in file.Heights ?? [])
            if (Standards.Levels.Any(l => l.Key == key)) Standards.SetHeight(drawing, key, value);
        var mm = 0.001 / drawing.MetresPerUnit;
        foreach (var type in file.Walls ?? [])
        {
            if (!(type.Core > 0 && type.Finish >= 0) || type.Code.Length is 0 or > 8) throw new InvalidDataException($"Wall type {type.Code} has no size.");
            WallTypes.Set(drawing, type);
        }
        foreach (var (group, types) in file.Types ?? [])
            if (Standards.Groups.Contains(group) && types.Count > 0)
                Standards.Define(drawing, group, types.Select(t => t with { Kind = t.Kind ?? "", Spec = t.Spec ?? "" }).ToList());

        foreach (var spec in file.Specifications ?? [])
            Arto.Cad.Specifications.Set(drawing, spec with { Description = spec.Description ?? "", Material = spec.Material ?? "", Finish = spec.Finish ?? "", Make = spec.Make ?? "" });
        var changed = 0;
        foreach (var wall in drawing.Entities.OfType<WallEntity>().ToArray())
            if (WallTypes.All(drawing).FirstOrDefault(t => t.Code.Equals(wall.Type, StringComparison.OrdinalIgnoreCase)) is { } type
                && (Math.Abs(wall.Core - type.Core * mm) > 1e-9 || Math.Abs(wall.Finish - type.Finish * mm) > 1e-9))
            {
                wall.Remake(drawing, type.Core * mm, type.Finish * mm, type.Code);
                changed++;
            }
        changed += Placing.Refresh(drawing);
        var entries = drawing.Levels.Select(l => new LevelEntry(l.Name, l.Name, l.Elevation)).ToList();
        foreach (var level in file.Levels ?? [])
        {
            var at = entries.FindIndex(l => l.Name.Equals(level.Name, StringComparison.OrdinalIgnoreCase));
            var entry = new LevelEntry(at < 0 ? null : entries[at].Was, level.Name, Math.Round(level.Elevation / drawing.MetresPerUnit, 6));
            if (at < 0) entries.Add(entry);
            else entries[at] = entry;
        }
        if (entries.Count > 0) Arto.Cad.Levels.Define(drawing, entries);
        return $"{WallTypes.All(drawing).Count} wall types, {Standards.Groups.Sum(g => Standards.All(drawing, g).Count)} component types; {changed} objects brought up to date.";
    }
}
