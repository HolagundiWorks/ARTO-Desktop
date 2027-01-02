namespace Arto.Cad;

public static partial class Commands
{
    /// <summary>Puts a standard set of layers into the drawing, or back to its standard look.</summary>
    private static IEnumerable<Prompt> LayerSet(Session s)
    {
        var which = new Prompt(Ask.Word, "Standard layers <All>", [.. LayerMap.Sets.Keys]);
        yield return which;
        var (added, changed) = LayerMap.Put(s.Drawing, which.Entered ? "All" : which.Keyword);
        s.Say($"{added} standard layers added, {changed} put back to their standard colour and line.");
    }

    private static IEnumerable<Prompt> LayerState(Session s)
    {
        var action = new Prompt(Ask.Word, "Layer settings", "Save", "Restore", "Delete", "?");
        yield return action;
        if (action.Entered) yield break;
        var states = LayerMap.States(s.Drawing);
        var all = states.Count > 0 ? string.Join(", ", states) : "none yet";
        if (action.Keyword == "?")
        {
            s.Say($"Saved layer settings: {all}.");
            yield break;
        }
        var name = new Prompt(Ask.Text, $"Name ({all})");
        yield return name;
        if (name.Entered) yield break;
        if (action.Keyword == "Save")
        {
            LayerMap.SaveState(s.Drawing, name.Text.Trim());
            s.Say($"Layer settings saved as {name.Text.Trim()}.");
            yield break;
        }
        var found = LayerMap.StateNamed(s.Drawing, name.Text.Trim()) ?? throw new InvalidOperationException($"No layer settings named {name.Text.Trim()}. Saved: {all}.");
        if (action.Keyword == "Delete") LayerMap.RemoveState(s.Drawing, found);
        else s.Say($"{LayerMap.RestoreState(s.Drawing, found)} layers put back as in {found}.");
    }
}
