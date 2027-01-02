using Xunit;

namespace Arto.Cad.Tests;

public class StructureTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    [Fact]
    public void A_grid_has_numbered_and_lettered_axes()
    {
        var session = Run("GRID 0,0 2x4000 3000,5000");
        var lines = session.Drawing.Entities.OfType<LineEntity>().ToList();
        Assert.Equal(6, lines.Count);
        Assert.All(lines, e => Assert.Equal("A-GRID", e.Layer));
        Assert.All(session.Drawing.Entities.Except(lines), e => Assert.Equal("A-GRID-IDEN", e.Layer));
        Assert.Contains(lines, l => l.A == new Pt(8000, -1500) && l.B == new Pt(8000, 9500));
        Assert.Contains(lines, l => l.A == new Pt(-1500, 8000) && l.B == new Pt(9500, 8000));
        Assert.Equal(["1", "2", "3", "A", "B", "C"], session.Drawing.Entities.OfType<TextEntity>().Select(t => t.Text));
    }

    [Fact]
    public void Columns_fill_the_grid_or_go_where_picked()
    {
        var session = Run("GRID 0,0 2x4000 3000", "COLUMN G");
        var columns = session.Drawing.Entities.OfType<PolyEntity>().ToList();
        Assert.Equal(6, columns.Count);
        Assert.All(columns, c => Assert.Equal("A-COLS", c.Layer));
        Assert.True(session.Script(["COLUMN S 300 300 1000,1000 2000,1000"]).Ok);
        var last = session.Drawing.Entities.OfType<PolyEntity>().Last();
        Assert.Equal(new Pt(1850, 850), last.Vertices[0].P);
    }

    [Theory]
    [InlineData("GRID 0,0 abc 3000")]
    [InlineData("GRID 0,0 0x3000 3000")]
    [InlineData("GRID 0,0 -5 3000")]
    [InlineData("COLUMN G")]
    public void Bad_grid_input_changes_nothing(string line)
    {
        var session = new Session(Drawing.New());
        Assert.False(session.Script([line]).Ok);
        Assert.Empty(session.Drawing.Entities);
    }
}
