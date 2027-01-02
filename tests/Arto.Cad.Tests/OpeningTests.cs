using Xunit;

namespace Arto.Cad.Tests;

public class OpeningTests
{
    private static InsertEntity Door(Drawing d, double width, double x = 0) =>
        (InsertEntity)d.Add(new InsertEntity(Walls.Door(d, width, 200), new(x, 0)));

    private static string Mark(Drawing d, InsertEntity door) =>
        d.Find(door.Id) is InsertEntity now ? $"{now.Code} {Openings.Number(now)}" : "";

    [Fact]
    public void Doors_of_a_size_share_a_code_and_each_has_its_own_number()
    {
        var d = Drawing.New();
        var first = Door(d, 900);
        var second = Door(d, 900, 2000);
        var wide = Door(d, 1200, 4000);
        var window = (InsertEntity)d.Add(new InsertEntity(Walls.Window(d, 1200, 200), new(6000, 0)));
        Assert.Equal("D1 GF-D01", Mark(d, first));
        Assert.Equal("D1 GF-D02", Mark(d, second));
        Assert.Equal("D2 GF-D03", Mark(d, wide));
        Assert.Equal("W1 GF-W01", Mark(d, window));

        // A copy is a new door of the same kind.
        var copy = (InsertEntity)d.Add((InsertEntity)d.Find(first.Id)! with { At = new(8000, 0) });
        Assert.Equal("D1 GF-D04", Mark(d, copy));

        // A change of size takes it to that size's code, and it stays the same door.
        d.Replace((InsertEntity)d.Find(second.Id)! with { Block = Walls.Door(d, 1200, 200) });
        Assert.Equal("D2 GF-D02", Mark(d, second));
    }

    [Fact]
    public void A_code_is_changed_for_the_whole_size_and_renumber_closes_gaps()
    {
        var d = Drawing.New();
        var first = Door(d, 900);
        var second = Door(d, 900, 2000);
        var wide = Door(d, 1200, 4000);
        Openings.Recode(d, first.Id, "md");
        Assert.Equal("MD GF-D02", Mark(d, second));
        Assert.Throws<InvalidOperationException>(() => Openings.Recode(d, wide.Id, "MD"));

        d.Remove([first.Id]);
        Assert.Equal(2, Openings.Renumber(d));
        Assert.Equal("D2 GF-D01", Mark(d, second));
        Assert.Equal("D1 GF-D02", Mark(d, wide));
    }

    [Fact]
    public void Numbers_run_by_floor_and_are_kept_in_the_file()
    {
        var d = Drawing.New();
        Levels.Add(d, "Ground", 0);
        Levels.Add(d, "First", 3000);
        Door(d, 900);
        d.CurrentLevel = "First";
        var upper = Door(d, 900);
        Assert.Equal("D1 FF-D01", Mark(d, upper));

        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(d))).Drawing;
        Assert.Equal(["D1 GF-D01", "D1 FF-D01"],
            read.Entities.OfType<InsertEntity>().Select(i => $"{i.Code} {Openings.Number(i)}"));
    }
}
