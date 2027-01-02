using Xunit;

namespace Arto.Cad.Tests;

public class SizingTests
{
    [Fact]
    public void A_construction_line_can_be_offset_and_saved_and_does_not_stretch_the_extents()
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(["XLINE 0,0 1000,0", "XLINE Ver 500,0", "OFFSET 200 #1 0,500"]);
        Assert.True(ok, string.Join('\n', output));
        var lines = session.Drawing.Entities.OfType<XLineEntity>().ToList();
        Assert.Equal(3, lines.Count);
        Assert.Equal(200, lines[^1].At.Y, 6);

        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing))).Drawing;
        Assert.Equal(3, read.Entities.OfType<XLineEntity>().Count());
        Assert.Equal(Renderer.Fit(Drawing.New(), 800, 600), Renderer.Fit(read, 800, 600));
    }

    [Fact]
    public void Sizing_makes_text_and_dimensions_legible_at_the_scale_the_area_prints_at()
    {
        var session = new Session(Drawing.New());
        session.Script(["TEXT 0,0 50 0 Room", "DIMLINEAR 0,0 3000,0 1500,-500", "ANNOTATE DoorTag 100,100"]);
        // 30 m across needs 1:100 on A3.
        var (ok, output) = session.Script(["SIZING 0,0 30000,20000 Regular"]);
        Assert.True(ok, string.Join('\n', output));
        Assert.Equal(350, session.Drawing.TextHeight, 6);
        Assert.Equal(350, session.Drawing.Entities.OfType<TextEntity>().Single().Height, 6);
        Assert.Equal(350, session.Drawing.Entities.OfType<DimEntity>().Single().Height, 6);
        // The tag was placed after TEXT had set the height to 50.
        Assert.Equal(7, session.Drawing.Entities.OfType<InsertEntity>().Single().ScaleX, 6);
    }
}
