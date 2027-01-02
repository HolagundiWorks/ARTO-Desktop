using System.Text;

namespace Arto.Cad;

public sealed partial class Session
{
    /// <summary>What was last cut or copied, as a small DXF, so that it pastes into any drawing.</summary>
    public string Clipboard { get; set; } = "";

    /// <summary>Raised when objects are cut or copied, for the window to hand them to Windows.</summary>
    public event Action<string>? Copied;

    internal void Keep(IReadOnlyCollection<Entity> objects)
    {
        var clip = new Drawing { Units = Drawing.Units, TextHeight = Drawing.TextHeight, LineTypeScale = Drawing.LineTypeScale };
        foreach (var layer in Drawing.Layers) clip.SetLayer(layer);
        foreach (var (name, block) in Drawing.Blocks) clip.Blocks[name] = block;
        foreach (var entity in objects) clip.Add(entity with { Level = "" });
        // Only the blocks that what was taken uses.
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Use(IEnumerable<Entity> entities)
        {
            foreach (var insert in entities.OfType<InsertEntity>())
                if (used.Add(insert.Block) && clip.Blocks.TryGetValue(insert.Block, out var block)) Use(block.Entities);
        }
        Use(clip.Entities);
        foreach (var name in clip.Blocks.Keys.Where(n => !used.Contains(n)).ToArray()) clip.Blocks.Remove(name);
        Clipboard = Dxf.Write(clip);
        Copied?.Invoke(Clipboard);
    }

    /// <summary>Selects everything that can be changed.</summary>
    public void SelectAll()
    {
        Cancel();
        Selection.AddRange(Drawing.Entities.Where(Drawing.Editable).Select(e => e.Id));
        Updated?.Invoke();
    }
}

public static partial class Commands
{
    private static IEnumerable<Prompt> CopyClip(Session s) => Take(s, false);
    private static IEnumerable<Prompt> CutClip(Session s) => Take(s, true);

    private static IEnumerable<Prompt> Take(Session s, bool cut)
    {
        var objects = new Prompt(Ask.Objects, "Select objects");
        yield return objects;
        var chosen = Chosen(s, objects).ToList();
        if (chosen.Count == 0) yield break;
        s.Keep(chosen);
        if (cut) s.Drawing.Remove(chosen.Select(e => e.Id));
        s.Say($"{chosen.Count} {(cut ? "cut" : "copied")}.");
    }

    private static Drawing Clipped(Session s) => s.Clipboard.Length > 0 ? Dxf.Read(Encoding.UTF8.GetBytes(s.Clipboard)).Drawing
        : throw new InvalidOperationException("There is nothing to paste.");

    private static IEnumerable<Prompt> PasteClip(Session s)
    {
        var clip = Clipped(s);
        // The lower left corner of what was copied follows the pointer.
        var factor = clip.MetresPerUnit / s.Drawing.MetresPerUnit;
        var corner = clip.Extent() is var (min, _) ? new Pt(min.X * factor, min.Y * factor) : default;
        var shown = new Drawing { Units = s.Drawing.Units };
        shown.Import(clip);
        var at = new Prompt(Ask.Point, "Specify insertion point")
        {
            Preview = p => shown.Entities.SelectMany(e => e is InsertEntity insert ? insert.Contents(shown) : [e])
                .Select(e => e.Apply(Xf.Move(p - corner)))
        };
        yield return at;
        if (at.Entered) yield break;
        s.Drawing.Paste(clip, at.Point - corner);
    }

    private static IEnumerable<Prompt> PasteOriginal(Session s)
    {
        s.Drawing.Paste(Clipped(s), default);
        yield break;
    }
}
