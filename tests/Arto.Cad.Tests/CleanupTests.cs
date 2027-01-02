using Xunit;

namespace Arto.Cad.Tests;

public class CleanupTests
{
    private static Session Run(Drawing drawing, params string[] lines)
    {
        var session = new Session(drawing);
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join("\n", output));
        return session;
    }

    [Fact]
    public void Overkill_removes_copies_and_merges_overlapping_lines()
    {
        var drawing = Drawing.New();
        drawing.Add(new LineEntity(new(0, 0), new(100, 0)));
        drawing.Add(new LineEntity(new(100, 0), new(0, 0)));
        drawing.Add(new LineEntity(new(50, 0), new(200, 0)));
        drawing.Add(new LineEntity(new(200, 0), new(300, 0)));
        drawing.Add(new CircleEntity(new(0, 0), 5));
        drawing.Add(new CircleEntity(new(0, 0), 5));
        Run(drawing, "OVERKILL ALL ");
        var lines = drawing.Entities.OfType<LineEntity>().OrderBy(l => Math.Min(l.A.X, l.B.X)).ToList();
        Assert.Equal(2, lines.Count);
        Assert.Equal((0, 200), (lines[0].A.X, lines[0].B.X));
        Assert.Single(drawing.Entities.OfType<CircleEntity>());
    }

    [Fact]
    public void Room_dimensions_give_the_clear_width_and_depth()
    {
        var drawing = Drawing.New();
        drawing.Add(new PolyEntity([new(new(0, 0)), new(new(4000, 0)), new(new(4000, 3000)), new(new(0, 3000))], true));
        Run(drawing, "ROOMDIM 1000,1000 ");
        Assert.Equal([4000, 3000], drawing.Entities.OfType<DimEntity>().Select(d => d.Value));
    }

    [Fact]
    public void A_wipeout_is_still_one_after_saving()
    {
        var drawing = Drawing.New();
        Run(drawing, "WIPEOUT 0,0 100,0 100,100 ");
        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(drawing))).Drawing;
        Assert.Equal(3, Assert.Single(read.Entities.OfType<WipeoutEntity>()).Outline.Count);
    }
}

public class StandingQuantityTests
{
    [Fact]
    public void Fixtures_and_rooms_are_counted_without_marking_and_a_legend_is_not()
    {
        var drawing = Drawing.New();
        drawing.Blocks["WC"] = new(new(0, 0), [new LineEntity(new(0, 0), new(1, 1))]);
        drawing.Add(new InsertEntity("WC", new(0, 0)) { Layer = "P-FIXT" });
        drawing.Add(new InsertEntity("WC", new(9, 0)) { Layer = "P-FIXT" });
        drawing.Add(new InsertEntity("WC", new(20, 0)) { Layer = "P-ANNO-LGND" });
        var row = Assert.Single(Takeoff.Sheet(drawing, "plan.dxf").Rows);
        Assert.Equal(("Plumbing: WC", "nr", 2m), (row.Mark, row.Unit, row.Quantity));
        Assert.Equal(64, row.Geometry.Length);
    }
}
