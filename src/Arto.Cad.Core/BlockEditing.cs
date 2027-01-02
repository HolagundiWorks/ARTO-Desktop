namespace Arto.Cad;

/// <summary>A block laid out as loose objects to be changed, and what is needed to put it back.</summary>
public sealed record OpenBlock(InsertEntity Placed, Pt Base, IReadOnlySet<int> Others);

public sealed partial class Drawing
{
    /// <summary>The block being edited, or null. It goes with undo, and is not kept in the file.</summary>
    public OpenBlock? Editing { get; set; }
    /// <summary>The ends of new dimensions: Tick, Arrow or Dot.</summary>
    public string DimEnds { get; set; } = "Tick";

    public string FreeGroup()
    {
        var used = Entities.Select(e => e.Group).ToHashSet();
        var n = 1;
        while (used.Contains($"G{n}")) n++;
        return $"G{n}";
    }
}

public sealed partial class Session
{
    public string? EditingBlock => Drawing.Editing?.Placed.Block;

    /// <summary>Leaves these selected when the command that is running ends.</summary>
    internal void SelectAfter(IEnumerable<int> ids) => keptSelection = [.. ids];

    internal void OpenBlock(InsertEntity placed)
    {
        if (!Drawing.Blocks.TryGetValue(placed.Block, out var block)) throw new InvalidOperationException("That block has no definition.");
        Drawing.Remove([placed.Id]);
        Drawing.Editing = new(placed, block.Base, Drawing.Entities.Select(e => e.Id).ToHashSet());
        var move = Xf.Move(placed.At - block.Base);
        foreach (var entity in block.Entities) Drawing.Add(entity.Apply(move) with { Id = 0 });
        Say($"Editing block {placed.Block}. Change its objects, then BCLOSE.");
    }

    internal void CloseBlock(bool save)
    {
        var open = Drawing.Editing!;
        var mine = Drawing.Entities.Where(e => !open.Others.Contains(e.Id)).ToList();
        if (save && mine.Count == 0) throw new InvalidOperationException("A block needs at least one object. BCLOSE Discard leaves it as it was.");
        if (save)
        {
            var back = Xf.Move(open.Base - open.Placed.At);
            Drawing.Blocks[open.Placed.Block] = new(open.Base, mine.Select((e, i) => e.Apply(back) with { Id = -i - 1, Level = "" }).ToArray());
        }
        Drawing.Remove(mine.Select(e => e.Id));
        Drawing.Editing = null;
        Drawing.Add(open.Placed);
    }
}
