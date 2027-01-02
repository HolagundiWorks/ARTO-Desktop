using System.Text.Json;

namespace Arto.Cad;

/// <summary>A note or a legend kept with the drawing. It is not drawn beside the plan.</summary>
/// <param name="Body">One line to a row. A row beginning with [BLOCK] shows that block's symbol before its words.</param>
public sealed record Note(string Title, string Body);

public static class Notes
{
    // With the drawing's other details, so that it is saved in the DXF, undone and kept in versions.
    private const string Key = "draft.notes";
    public const int TitleLength = 60, BodyLength = 4000, Most = 100;

    public static IReadOnlyList<Note> All(Drawing drawing)
    {
        if (!drawing.Info.TryGetValue(Key, out var text)) return [];
        try { return JsonSerializer.Deserialize<List<Note>>(text)?.Where(n => n is { Title: not null, Body: not null }).ToList() ?? []; }
        catch (JsonException) { return []; }
    }

    public static Note? Find(Drawing drawing, string title) => All(drawing).FirstOrDefault(n => n.Title.Equals(title, StringComparison.OrdinalIgnoreCase));

    /// <summary>Adds a note, or changes the one called <paramref name="was"/> or by the same title.</summary>
    public static void Keep(Drawing drawing, Note note, string? was = null)
    {
        note = new(note.Title.Trim(), note.Body.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd());
        if (note.Title.Length is 0 or > TitleLength) throw new ArgumentException($"Give the note a title of up to {TitleLength} characters.");
        if (note.Body.Length > BodyLength) throw new ArgumentException($"A note holds up to {BodyLength} characters.");
        var notes = All(drawing).ToList();
        var at = notes.FindIndex(n => n.Title.Equals(was ?? note.Title, StringComparison.OrdinalIgnoreCase));
        if (notes.Where((_, i) => i != at).Any(n => n.Title.Equals(note.Title, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"There is a note called {note.Title} already.");
        if (at >= 0) notes[at] = note;
        else if (notes.Count < Most) notes.Add(note);
        else throw new ArgumentException($"A drawing holds up to {Most} notes.");
        Write(drawing, notes);
    }

    public static bool Delete(Drawing drawing, string title)
    {
        var notes = All(drawing).ToList();
        if (notes.RemoveAll(n => n.Title.Equals(title, StringComparison.OrdinalIgnoreCase)) == 0) return false;
        Write(drawing, notes);
        return true;
    }

    private static void Write(Drawing drawing, List<Note> notes)
    {
        if (notes.Count == 0) drawing.Info.Remove(Key);
        else drawing.Info[Key] = JsonSerializer.Serialize(notes);
        drawing.Changed();
    }

    /// <summary>The block a row shows and its words.</summary>
    public static (string Block, string Words) Row(string row) =>
        row.StartsWith('[') && row.IndexOf(']') is var end and > 1 ? (row[1..end], row[(end + 1)..].Trim()) : ("", row);

    /// <summary>A row for each kind of symbol placed on layers beginning with <paramref name="prefix"/>.</summary>
    public static string Legend(Drawing drawing, string prefix) => string.Join('\n', drawing.Entities.OfType<InsertEntity>()
        .Where(i => i.Layer.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        .Select(i => i.Block).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)
        .Select(b => $"[{b}] {Words(b)}"));

    // "ELEC-CeilingFan" reads "Ceiling fan"; where a name has its group before a ~, the words after it say which one.
    private static string Words(string block)
    {
        var name = block[(block.IndexOf('~') + 1)..];
        var parts = name.Split(['_', '-', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w is not ("ELEC" or "PLMB" or "FURN" or "HVAC" or "INTR"));
        var spaced = System.Text.RegularExpressions.Regex.Replace(string.Join(' ', parts), "(?<=[a-z])(?=[A-Z])", " ");
        var words = string.Join(' ', spaced.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Equals("wc", StringComparison.OrdinalIgnoreCase) ? "WC" : w.ToLowerInvariant()));
        return words.Length == 0 ? block : char.ToUpperInvariant(words[0]) + words[1..];
    }
}
