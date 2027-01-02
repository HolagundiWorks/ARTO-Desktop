namespace Arto.Cad;

/// <summary>The writing of an object that can be changed: text, paragraphs, leaders, annotation symbols and dimensions.</summary>
public static class TextEdit
{
    public static IReadOnlyList<Property> Fields(Drawing drawing, int id)
    {
        if (drawing.Find(id) is not { } entity || !drawing.Editable(entity)) return [];
        T Now<T>(Drawing d) where T : Entity => d.Find(id) as T ?? throw new InvalidOperationException("That object has gone.");
        static string Full(string text) =>
            string.IsNullOrWhiteSpace(text) ? throw new InvalidOperationException("The text cannot be empty.") : text.Trim();
        return entity switch
        {
            RoomEntity r => [new("Room name", r.Name, (d, v) => d.Replace(Now<RoomEntity>(d) with { Name = Full(v).ToUpperInvariant() }))],
            FinishEntity f => [new("Finish", f.Name(drawing), (d, v) => Finishes.Rename(d, Now<FinishEntity>(d), v))],
            TextEntity t => [new("Text", t.Text, (d, v) => d.Replace(Now<TextEntity>(d) with { Text = Full(v) }))],
            MTextEntity m => [new("Text", m.Text, (d, v) => d.Replace(Now<MTextEntity>(d) with { Text = Full(v) }))],
            LeaderEntity l => [new("Text", l.Text, (d, v) => d.Replace(Now<LeaderEntity>(d) with { Text = Full(v) }))],
            // Empty shows the measured size again; <> stands for it inside other words.
            DimEntity m => [new("Dimension text", m.Override.Length > 0 ? m.Override : "<>",
                (d, v) => d.Replace(Now<DimEntity>(d) with { Override = v.Trim() is "<>" ? "" : v.Trim() }))],
            InsertEntity => Properties.Of(drawing, [id]).Items.Where(p => p.Label.StartsWith("Text", StringComparison.Ordinal) && p.Set is not null).ToList(),
            _ => []
        };
    }
}

public static partial class Commands
{
    private static IEnumerable<Prompt> TextEditCommand(Session s)
    {
        var pick = new Prompt(Ask.Object, "Pick text or a dimension");
        yield return pick;
        if (pick.Entered || pick.Object is null) yield break;
        var field = TextEdit.Fields(s.Drawing, pick.Object.Id).FirstOrDefault()
            ?? throw new InvalidOperationException("That object has no text to change.");
        var text = new Prompt(Ask.Text, $"{field.Label} <{field.Value}>") { Rest = true };
        yield return text;
        if (!text.Entered) field.Set!(s.Drawing, text.Text);
    }
}
