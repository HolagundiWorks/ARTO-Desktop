namespace Arto.Cad;

/// <summary>One object of a dynamic block's definition.</summary>
/// <param name="Hidden">Marked invisible in the definition; it counts only for objects no visibility state controls.</param>
/// <param name="States">The visibility states that show it, or null when none of them controls it.</param>
public sealed record DynamicPart(Entity Entity, bool Hidden, IReadOnlySet<string>? States);

/// <summary>A flip: the line in the block to mirror about, and which of the parts it moves.</summary>
public sealed record DynamicFlip(string Label, Pt A, Pt B, IReadOnlySet<int> Parts);

/// <param name="State">The visibility state, or empty.</param>
/// <param name="Flips">Each flip's name and whether it is flipped.</param>
public sealed record BlockVariant(string Block, string State, IReadOnlyList<(string Label, bool Flipped)> Flips);

/// <summary>
/// AutoCAD's visibility states and flips, kept as one ordinary block for each combination, named
/// block~state~flip$0. Changing a state swaps the block, so the drawing file needs nothing new.
/// </summary>
public static class DynamicBlocks
{
    private const int MostVariants = 256, MostFlips = 3;

    public static string Clean(string name) =>
        new(name.Select(c => char.IsControl(c) || "~$<>/\\\":;?*|,=`^".Contains(c) ? '-' : c).ToArray());

    public static BlockVariant? Parse(string name)
    {
        var pieces = name.Split('~');
        if (pieces.Length < 2) return null;
        var flips = new List<(string, bool)>();
        foreach (var piece in pieces.Skip(2))
        {
            if (piece.Length < 3 || piece[^2] != '$' || piece[^1] is not ('0' or '1')) return null;
            flips.Add((piece[..^2], piece[^1] == '1'));
        }
        return pieces[1].Length == 0 && flips.Count == 0 ? null : new(pieces[0], pieces[1], flips);
    }

    public static string Compose(BlockVariant variant) =>
        $"{variant.Block}~{variant.State}" + string.Concat(variant.Flips.Select(f => $"~{f.Label}${(f.Flipped ? '1' : '0')}"));

    /// <summary>Every combination of state and flips as a block of its own, the first being unflipped.</summary>
    public static IReadOnlyList<(string Name, IReadOnlyList<Entity> Entities)> Build(string name,
        IReadOnlyList<DynamicPart> parts, IReadOnlyList<string> states, IReadOnlyList<DynamicFlip> flips)
    {
        var kept = flips.Take(MostFlips).ToList();
        var labels = kept.Select((f, i) =>
        {
            var label = Clean(f.Label.Length > 0 ? f.Label : "Flip");
            return kept.Take(i).Any(o => Clean(o.Label.Length > 0 ? o.Label : "Flip") == label) ? $"{label} {i + 1}" : label;
        }).ToList();
        var made = new List<(string, IReadOnlyList<Entity>)>();
        foreach (var state in states.Count > 0 ? states : [""])
            for (var bits = 0; bits < 1 << kept.Count && made.Count < MostVariants; bits++)
            {
                var entities = new List<Entity>();
                for (var i = 0; i < parts.Count; i++)
                {
                    var part = parts[i];
                    if (part.States is null ? part.Hidden : !part.States.Contains(state)) continue;
                    var entity = part.Entity;
                    for (var f = 0; f < kept.Count; f++)
                        if ((bits & 1 << f) != 0 && kept[f].Parts.Contains(i) && (kept[f].B - kept[f].A).Length > Geo.Eps)
                            entity = entity.Apply(Xf.Mirror(kept[f].A, kept[f].B));
                    entities.Add(entity with { Id = -entities.Count - 1 });
                }
                var variant = new BlockVariant(Clean(name), Clean(state), labels.Select((l, f) => (l, (bits & 1 << f) != 0)).ToList());
                made.Add((Compose(variant), entities));
            }
        return made;
    }

    /// <summary>The shape of some objects, to find which variant a copy of a block was drawn as.</summary>
    public static string Shape(Drawing drawing, IEnumerable<Entity> entities) => string.Join(';', entities
        .SelectMany(e => Geo.Flatten(e.Curves(drawing))).Select(p => FormattableString.Invariant($"{Math.Round(p.X, 1) + 0.0},{Math.Round(p.Y, 1) + 0.0}"))
        .Distinct().Order(StringComparer.Ordinal));

    /// <summary>The variants of the same block that the drawing holds.</summary>
    public static IEnumerable<BlockVariant> Family(Drawing drawing, string block) =>
        drawing.Blocks.Keys.Select(Parse).OfType<BlockVariant>().Where(v => v.Block.Equals(block, StringComparison.OrdinalIgnoreCase));

    /// <summary>Shows a placed block in another state, or flips it.</summary>
    public static void Choose(Drawing drawing, int id, string? state = null, string? flip = null, bool flipped = false)
    {
        if (drawing.Find(id) is not InsertEntity insert || Parse(insert.Block) is not { } now)
            throw new InvalidOperationException("That is not a dynamic block.");
        var wanted = now with
        {
            State = state ?? now.State,
            Flips = now.Flips.Select(f => f.Label.Equals(flip, StringComparison.OrdinalIgnoreCase) ? (f.Label, flipped) : f).ToList()
        };
        var name = Compose(wanted);
        var found = drawing.Blocks.Keys.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"{now.Block} has no such state.");
        drawing.Replace(insert with { Block = found });
    }
}

public static partial class Commands
{
    private static IEnumerable<Prompt> BlockState(Session s)
    {
        var objects = Objects();
        yield return objects;
        var blocks = Chosen(s, objects).OfType<InsertEntity>().Where(i => DynamicBlocks.Parse(i.Block) is not null).ToList();
        if (blocks.Count == 0) throw new InvalidOperationException("Pick a block that has visibility states or flips.");
        var choice = new Prompt(Ask.Text, "Visibility state or flip name, or ? to list them", "?") { Rest = true };
        yield return choice;
        if (choice.Entered) yield break;
        var changed = 0;
        foreach (var insert in blocks)
        {
            var now = DynamicBlocks.Parse(insert.Block)!;
            var states = DynamicBlocks.Family(s.Drawing, now.Block).Select(v => v.State).Where(x => x.Length > 0).Distinct().ToList();
            if (choice.Keyword == "?")
            {
                s.Say($"{now.Block}: {(states.Count > 0 ? "states " + string.Join(", ", states) : "no states")}" +
                    (now.Flips.Count > 0 ? "; flips " + string.Join(", ", now.Flips.Select(f => f.Label)) : ""));
                continue;
            }
            if (states.FirstOrDefault(x => x.Equals(choice.Text, StringComparison.OrdinalIgnoreCase)) is { } state)
                DynamicBlocks.Choose(s.Drawing, insert.Id, state: state);
            else if (now.Flips.FirstOrDefault(f => f.Label.Equals(choice.Text, StringComparison.OrdinalIgnoreCase)) is { Label: not null } flip)
                DynamicBlocks.Choose(s.Drawing, insert.Id, flip: flip.Label, flipped: !flip.Flipped);
            else continue;
            changed++;
        }
        if (choice.Keyword != "?" && changed == 0) throw new InvalidOperationException($"There is no state or flip {choice.Text}. BSTATE ? lists them.");
    }
}
