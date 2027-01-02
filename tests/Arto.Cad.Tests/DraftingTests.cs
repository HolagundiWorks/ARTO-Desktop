using Xunit;

namespace Arto.Cad.Tests;

public class DraftingTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        session.Script(lines);
        return session;
    }

    [Fact]
    public void Shapes_are_drawn_and_reshaped()
    {
        var s = Run("POLYGON 6 0,0 Inscribed 1000", "SPLINE 0,0 500,500 1000,0 ", "DONUT 100 200 5000,0 ", "REVCLOUD 0,0 3000,2000");
        Assert.Equal(6, ((PolyEntity)s.Drawing.Entities[0]).Vertices.Count);
        Assert.Contains(((PolyEntity)s.Drawing.Entities[1]).Vertices, v => v.P.DistanceTo(new(500, 500)) < 1e-6);
        Assert.Equal("FILL", ((HatchEntity)s.Drawing.Entities[2]).Pattern);
        Assert.True(((PolyEntity)s.Drawing.Entities[3]).Vertices.Count > 4);

        s = Run("LINE 0,0 1000,0 ", "BREAK #1@300,0 700,0");
        Assert.Equal([300, 300], s.Drawing.Entities.Cast<LineEntity>().Select(l => Math.Round(l.A.DistanceTo(l.B))));
        s = Run("LINE 0,0 1000,0 ", "LENGTHEN 500 #1@900,0 ");
        Assert.Equal(1500, ((LineEntity)s.Drawing.Entities[0]).B.X);
        s = Run("LINE 0,0 1000,0 ", "ALIGN #1  0,0 100,100 1000,0 100,2100 Yes");
        Assert.True(((LineEntity)s.Drawing.Entities[0]).B.DistanceTo(new(100, 2100)) < 1e-6);
        s = Run("LINE 0,0 900,0 ", "DIVIDE #1@1,0 3");
        Assert.Equal(3, s.Drawing.Entities.Count);
    }

    [Fact]
    public void Groups_find_dimensions_and_blocks()
    {
        var s = Run("LINE 0,0 100,0 ", "LINE 0,100 100,100 ", "GROUP #1 #2 ", "TEXT 0,500 100 0 STORE ROOM");
        s.Pick(new(50, 0), 5);
        Assert.Equal(2, s.Selection.Count);
        s.Selection.Clear();
        s.Script(["FIND store PANTRY"]);
        Assert.Contains(s.Drawing.Entities.OfType<TextEntity>(), t => t.Text == "PANTRY ROOM");

        s = Run("DIMLINEAR 0,0 1000,0 500,300", "DIMCONTINUE 1600,0 ", "DIMSTYLE Arrow 50");
        Assert.Equal([1000, 600], s.Drawing.Entities.OfType<DimEntity>().Select(d => Math.Round(d.Value)));
        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(s.Drawing))).Drawing;
        Assert.All(read.Entities.OfType<DimEntity>(), d => Assert.Equal(("Arrow", 50.0), (d.Ends, d.Height)));

        s = Run("LINE 0,0 100,0 ", "BLOCK mark 0,0 #1 ", "INSERT mark 500,0 1 0");
        var placed = s.Drawing.Entities.OfType<InsertEntity>().Last();
        s.Script([$"BEDIT #{placed.Id}@500,0", "LINE 500,0 500,100 ", "BCLOSE Save"]);
        Assert.Equal(2, s.Drawing.Blocks["MARK"].Entities.Count);
        Assert.Equal(2, s.Drawing.Entities.Count);
        s.Script(["ERASE #99 ", "PURGE"]);
        Assert.Contains("MARK", s.Drawing.Blocks.Keys);
    }
}
