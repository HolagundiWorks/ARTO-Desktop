using Xunit;

namespace Arto.Cad.Tests;

public class HatchFurnitureTests
{
    private static Drawing Room(string layer)
    {
        var drawing = Drawing.New();
        drawing.Blocks["SQUARE"] = new(new(0, 0),
        [
            new LineEntity(new(0, 0), new(1000, 0)), new LineEntity(new(1000, 0), new(1000, 1000)),
            new LineEntity(new(1000, 1000), new(0, 1000)), new LineEntity(new(0, 1000), new(0, 0))
        ]);
        drawing.Add(new InsertEntity("SQUARE", new(1000, 1000)) { Layer = layer });
        drawing.Add(new HatchEntity([new(0, 0), new(3000, 0), new(3000, 3000), new(0, 3000)], "NET", 250, 0) { Layer = "A-ANNO-PATT" });
        return drawing;
    }

    private static int Covered(Drawing drawing) => drawing.Entities.OfType<HatchEntity>().Single().Parts(drawing).Cast<LineEntity>()
        .Count(l => (l.A + l.B) * 0.5 is var m && m.X > 1001 && m.X < 1999 && m.Y > 1001 && m.Y < 1999);

    [Fact]
    public void A_floor_hatch_stops_at_furniture()
    {
        var drawing = Room("A-FURN");
        Assert.Equal(0, Covered(drawing));
        // Still hatched on both sides of it.
        Assert.Contains(drawing.Entities.OfType<HatchEntity>().Single().Parts(drawing).Cast<LineEntity>(), l => l.A.Y == 1500 && l.B.X <= 1000.001);
        Assert.Contains(drawing.Entities.OfType<HatchEntity>().Single().Parts(drawing).Cast<LineEntity>(), l => l.A.Y == 1500 && l.A.X >= 1999.999);
    }

    [Fact]
    public void Furniture_on_another_floor_or_hidden_leaves_no_gap()
    {
        var drawing = Room("A-FURN");
        drawing.Entities[0] = drawing.Entities[0] with { Level = "Ground" };
        drawing.Entities[1] = drawing.Entities[1] with { Level = "First" };
        Assert.NotEqual(0, Covered(drawing));
        var hidden = Room("L-SITE");
        hidden.Tab = "Electrical";
        Assert.NotEqual(0, Covered(hidden));
    }

    [Fact]
    public void A_fan_or_a_door_does_not_cut_the_floor() => Assert.NotEqual(0, Covered(Room("E-LITE")));

    [Fact]
    public void The_gap_follows_the_furniture_and_its_layer()
    {
        var drawing = Room("A-FURN");
        Assert.Equal(0, Covered(drawing));
        var block = drawing.Entities.OfType<InsertEntity>().Single();
        drawing.Replace(block with { At = new(9000, 9000) });
        Assert.NotEqual(0, Covered(drawing));
        drawing.Replace(block);
        Assert.Equal(0, Covered(drawing));
        drawing.SetLayer(drawing.LayerOf("A-FURN") with { Visible = false });
        Assert.NotEqual(0, Covered(drawing));
    }
}
