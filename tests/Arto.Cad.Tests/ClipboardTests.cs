using Xunit;

namespace Arto.Cad.Tests;

public class ClipboardTests
{
    [Fact]
    public void Copied_objects_paste_where_picked_with_the_same_blocks_and_a_new_door_number()
    {
        var session = new Session(Drawing.New());
        var drawing = () => session.Drawing;
        var door = drawing().Add(new InsertEntity(Walls.Door(drawing(), 900, 200), new(1000, 1000)));
        drawing().Add(new LineEntity(new(1000, 1000), new(3000, 1000)));
        var blocks = drawing().Blocks.Count;
        session.SelectAll();
        Assert.True(session.Submit("COPYCLIP"));
        Assert.False(session.Busy);

        var (min, _) = drawing().Extent()!.Value;
        session.Submit("PASTECLIP");
        session.Submit(FormattableString.Invariant($"{min.X + 10000},{min.Y}"));
        Assert.Equal(4, drawing().Entities.Count);
        Assert.Equal(blocks, drawing().Blocks.Count);
        var doors = drawing().Entities.OfType<InsertEntity>().ToList();
        Assert.Equal(new Pt(11000, 1000), doors[1].At);
        Assert.Equal(["D1 1", "D1 2"], doors.Select(d => $"{d.Code} {d.Number}"));

        session.Submit("PASTEORIG");
        Assert.Equal(door.Curves(drawing()).Count(), drawing().Entities.OfType<InsertEntity>().Last().Curves(drawing()).Count());
        Assert.Equal(6, drawing().Entities.Count);
    }

    [Fact]
    public void Cut_takes_the_objects_and_another_drawing_in_other_units_gets_them_at_their_size()
    {
        var from = new Session(Drawing.New());
        from.Script(["LINE 0,0 2000,0 "]);
        from.SelectAll();
        from.Submit("CUTCLIP");
        Assert.Empty(from.Drawing.Entities);

        var other = Drawing.New();
        other.Units = "m";
        var to = new Session(other) { Clipboard = from.Clipboard };
        to.Submit("PASTEORIG");
        Assert.Equal(new Pt(2, 0), to.Drawing.Extent()!.Value.Max);
    }
}
