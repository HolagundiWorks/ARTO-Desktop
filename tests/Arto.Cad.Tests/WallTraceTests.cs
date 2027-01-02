using Xunit;

namespace Arto.Cad.Tests;

public class WallTraceTests
{
    private static void Lines(Drawing drawing, params double[] ends)
    {
        for (var i = 0; i < ends.Length; i += 4)
            drawing.Add(new LineEntity(new(ends[i], ends[i + 1]), new(ends[i + 2], ends[i + 3])) { Layer = "A-WALL" });
    }

    private static void Rectangle(Drawing drawing, double x, double y, double w, double h) =>
        drawing.Add(new PolyEntity([new(new(x, y)), new(new(x + w, y)), new(new(x + w, y + h)), new(new(x, y + h))], true) { Layer = "A-WALL" });

    private static Session Traced(Drawing drawing)
    {
        var session = new Session(drawing) { MaterialHatch = true };
        var (ok, output) = session.Script(["TRACEWALLS ALL "]);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    [Fact]
    public void The_two_outlines_of_a_room_become_one_closed_wall()
    {
        var drawing = Drawing.New();
        Rectangle(drawing, -115, -115, 6230, 4230);
        Rectangle(drawing, 115, 115, 5770, 3770);
        var session = Traced(drawing);
        var wall = Assert.Single(session.Drawing.Entities.OfType<WallEntity>());
        Assert.True(wall.Closed);
        Assert.Equal(4, wall.Path.Count);
        Assert.Equal((230d, "WT1"), (wall.Thickness, wall.Type));
        Assert.Contains(new Pt(0, 0), wall.Path);
        Assert.Empty(session.Drawing.Entities.OfType<LineEntity>());
        Assert.Equal(4, session.Drawing.Entities.OfType<HatchEntity>().Count());
    }

    [Fact]
    public void A_partition_joins_the_wall_it_meets_and_a_door_gap_stays()
    {
        var drawing = Drawing.New();
        // A 230 wall along the bottom, and a 115 partition standing on it whose face breaks the inner line.
        Lines(drawing, 0, 0, 6000, 0, 0, 230, 3000, 230, 3115, 230, 6000, 230,
            3000, 230, 3000, 3000, 3115, 230, 3115, 3000);
        // A wall with a door 900 wide in it, closed by jambs.
        Lines(drawing, 0, 5000, 2000, 5000, 0, 5230, 2000, 5230, 2900, 5000, 6000, 5000, 2900, 5230, 6000, 5230,
            2000, 5000, 2000, 5230, 2900, 5000, 2900, 5230);
        var session = Traced(drawing);
        var walls = session.Drawing.Entities.OfType<WallEntity>().ToList();
        Assert.Equal(4, walls.Count);
        Assert.Empty(session.Drawing.Entities.OfType<LineEntity>());
        var partition = walls.Single(w => w.Thickness == 115);
        // Down to the centre line of the wall it stands on.
        Assert.Contains(partition.Path, p => Math.Abs(p.Y - 115) < 0.01);
        var split = walls.Where(w => w.Path.All(p => Math.Abs(p.Y - 5115) < 0.01)).ToList();
        Assert.Equal(2, split.Count);
    }

    [Fact]
    public void Lines_that_are_not_a_wall_stay()
    {
        var drawing = Drawing.New();
        Lines(drawing, 0, 0, 5000, 0, 0, 2000, 5000, 2000);
        var session = new Session(drawing);
        Assert.False(session.Script(["TRACEWALLS ALL "]).Ok);
        Assert.Equal(2, session.Drawing.Entities.Count);
    }
}
