namespace Arto.Cad;

/// <param name="Key">The name kept in the file and typed in PROJECT, such as client.name.</param>
public sealed record ProjectField(string Key, string Group, string Label);

/// <summary>
/// What goes on a drawing's title plate: the project, the client, the sheet and the architecture or engineering firm.
/// It is kept with the drawing; the firm's details are also kept on this PC for new drawings.
/// </summary>
public static class Project
{
    public const int MaxLength = 200;

    /// <summary>Metric or imperial. Once chosen, or once anything is drawn, it does not change.</summary>
    public const string System = "project.system";

    public static bool SystemLocked(Drawing drawing) => Get(drawing, System).Length > 0 || drawing.Entities.Count > 0;

    public static readonly IReadOnlyList<ProjectField> Fields =
    [
        new("project.name", "Project", "Project name"), new("project.number", "Project", "Project no."),
        new("project.location", "Project", "Site location"), new("client.name", "Project", "Client name"),
        new("client.address", "Project", "Client address"), new(System, "Project", "Units (metric or imperial)"),
        new("sheet.title", "Drawing", "Drawing title"), new("sheet.number", "Drawing", "Drawing no."),
        new("sheet.revision", "Drawing", "Revision"), new("sheet.stage", "Drawing", "Stage"), new("sheet.date", "Drawing", "Date"),
        new("sheet.drawn", "Drawing", "Drawn by"), new("sheet.checked", "Drawing", "Checked by"),
        new("sheet.approved", "Drawing", "Approved by"), new(North.Key, "Drawing", "North (° from up)"),
        new("firm.name", "Firm", "Firm name"), new("firm.address", "Firm", "Address"), new("firm.phone", "Firm", "Phone"),
        new("firm.email", "Firm", "Email"), new("firm.website", "Firm", "Website"),
        new("firm.registration", "Firm", "Registration no.")
    ];

    public static ProjectField? Field(string key) => Fields.FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    public static string Get(Drawing drawing, string key) => drawing.Info.GetValueOrDefault(key, "");

    /// <summary>Sets one field; an empty value removes it.</summary>
    public static void Set(Drawing drawing, string key, string value)
    {
        var field = Field(key) ?? throw new InvalidOperationException($"There is no field {key}.");
        var clean = field.Key == North.Key ? North.Written(Clean(value)) : Clean(value);
        if (field.Key == System)
        {
            clean = clean.ToLowerInvariant();
            if (clean.Length == 0 || clean == Get(drawing, System)) return;
            if (clean is not ("metric" or "imperial")) throw new InvalidOperationException("The units are metric or imperial.");
            if (SystemLocked(drawing) && (clean == "imperial") != drawing.Imperial)
                throw new InvalidOperationException($"This project is {(drawing.Imperial ? "imperial" : "metric")}; that is fixed once it is set or drawn.");
            // An empty drawing starts in the system's own units, with text of a matching size.
            if (drawing.Entities.Count == 0 && (clean == "imperial") != (drawing.Units is "in" or "ft"))
            {
                drawing.Units = clean == "imperial" ? "in" : "mm";
                drawing.TextHeight = clean == "imperial" ? 8 : 200;
            }
        }
        if (clean == Get(drawing, field.Key)) return;
        if (clean.Length == 0) drawing.Info.Remove(field.Key);
        else drawing.Info[field.Key] = clean;
        drawing.Changed();
    }

    // One line, without the mark that divides a key from its value in the file.
    private static string Clean(string value)
    {
        var text = new string(value.Select(c => char.IsControl(c) || c == '|' ? ' ' : c).ToArray()).Trim();
        return text.Length <= MaxLength ? text : text[..MaxLength].TrimEnd();
    }

    private static bool IsFirm(string key) => key.StartsWith("firm.", StringComparison.Ordinal);

    /// <summary>Fills a new drawing's firm details from those kept on this PC. It is not a change to be saved.</summary>
    public static void LoadFirm(string path, Drawing drawing)
    {
        if (!File.Exists(path)) return;
        foreach (var line in File.ReadAllLines(path))
        {
            var at = line.IndexOf('=');
            if (at > 0 && Field(line[..at]) is { } field && IsFirm(field.Key) && Clean(line[(at + 1)..]) is { Length: > 0 } value)
                drawing.Info[field.Key] = value;
        }
    }

    /// <summary>Reads a picture for the title plate and returns it as a PNG no more than 600 pixels on a side.</summary>
    public static byte[] Logo(string path)
    {
        const int Side = 600;
        if (new FileInfo(path).Length > 10_000_000) throw new InvalidDataException("Choose a picture under 10 MB.");
        using var codec = SkiaSharp.SKCodec.Create(new MemoryStream(File.ReadAllBytes(path)));
        using var source = (codec is null ? null : SkiaSharp.SKBitmap.Decode(codec))
            ?? throw new InvalidDataException("That file is not a PNG or JPEG picture.");
        var shrink = Math.Min(1f, (float)Side / Math.Max(source.Width, source.Height));
        using var sized = source.Resize(new SkiaSharp.SKImageInfo(Math.Max(1, (int)(source.Width * shrink)), Math.Max(1, (int)(source.Height * shrink))),
            new SkiaSharp.SKSamplingOptions(SkiaSharp.SKCubicResampler.Mitchell))
            ?? throw new InvalidDataException("The picture could not be resized.");
        using var data = sized.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public static void SaveFirm(string path, Drawing drawing)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, Fields.Where(f => IsFirm(f.Key) && Get(drawing, f.Key).Length > 0).Select(f => $"{f.Key}={Get(drawing, f.Key)}"));
    }
}

public static partial class Commands
{
    private static IEnumerable<Prompt> ProjectDetails(Session s)
    {
        var field = new Prompt(Ask.Text, "Field name, or ? to list them", "?");
        yield return field;
        if (field.Entered) yield break;
        if (field.Keyword == "?")
        {
            foreach (var f in Project.Fields) s.Say($"{f.Key}  {f.Label}: {Project.Get(s.Drawing, f.Key)}");
            yield break;
        }
        var found = Project.Field(field.Text) ?? throw new InvalidOperationException($"There is no field {field.Text}. PROJECT ? lists them.");
        var value = new Prompt(Ask.Text, $"{found.Label} <{Project.Get(s.Drawing, found.Key)}>") { Rest = true };
        yield return value;
        if (!value.Entered) Project.Set(s.Drawing, found.Key, value.Text);
    }
}
