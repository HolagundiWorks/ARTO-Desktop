using System.Text;
using SkiaSharp;
using Xunit;

namespace Arto.Cad.Tests;

public class LineTypeTests
{
    private static Session Drawn()
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(["LAYER Ltype A-WALL hidden", "LTSCALE 4", "LINE 0,0 8000,0"]);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    [Fact]
    public void A_layers_line_type_and_the_scale_are_saved_and_read()
    {
        var session = Drawn();
        Assert.Equal("HIDDEN", session.Drawing.LayerOf("A-WALL").LineType);
        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing)));
        Assert.Equal(0, read.Skipped);
        Assert.Equal("HIDDEN", read.Drawing.LayerOf("A-WALL").LineType);
        Assert.Equal(LineTypes.Continuous, read.Drawing.LayerOf("A-DOOR").LineType);
        Assert.Equal(4, read.Drawing.LineTypeScale);
        Assert.True(session.Undo());
    }

    [Fact]
    public void A_dashed_line_is_drawn_with_gaps()
    {
        var session = Drawn();
        int Painted()
        {
            using var picture = SKBitmap.Decode(Renderer.Png(session.Drawing, 800, 400));
            var background = picture.GetPixel(0, 0);
            // The line runs across the middle of the picture.
            return Enumerable.Range(0, picture.Width).Count(x => Enumerable.Range(0, picture.Height).Any(y => picture.GetPixel(x, y) != background));
        }
        var dashed = Painted();
        Assert.True(session.Script(["LAYER Ltype A-WALL CONTINUOUS"]).Ok);
        var solid = Painted();
        Assert.InRange(dashed, 1, solid * 4 / 5);
    }
}
