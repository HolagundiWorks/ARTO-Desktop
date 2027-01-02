using System.Text;
using Xunit;

namespace Arto.Cad.Tests;

public class LineWeightTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    [Fact]
    public void A_layers_line_weight_is_set_to_a_standard_width_saved_and_read()
    {
        var session = Run("LAYER LWeight A-WALL 0.72", "LAYER LW A-DOOR 0.35", "LAYER LW A-DOOR Default", "LINE 0,0 100,0");
        Assert.Equal(0.70, session.Drawing.LayerOf("A-WALL").Weight);
        Assert.Equal(0, session.Drawing.LayerOf("A-DOOR").Weight);
        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing)));
        Assert.Equal(0, read.Skipped);
        Assert.Equal(0.70, read.Drawing.LayerOf("A-WALL").Weight);
        Assert.Equal(0, read.Drawing.LayerOf("A-DOOR").Weight);
    }

    [Fact]
    public void Weights_show_on_paper_and_on_screen_only_when_asked()
    {
        var wall = new LineEntity(default, new(1, 0)) { Layer = "A-WALL" };
        var thick = new Layer("A-WALL", 7, Weight: 1.0);
        Assert.Equal(1, RenderStyle.Screen.Width(wall, thick));
        Assert.True((RenderStyle.Screen with { Weights = true }).Width(wall, thick) > 3);
        Assert.Equal(72 / 25.4f, RenderStyle.Mono.Width(wall, thick), 3);
        Assert.Equal(0.5f * 72 / 25.4f, RenderStyle.Mono.Width(wall, new Layer("A-WALL", 7)), 3);
    }

    [Fact]
    public void A_weight_out_of_range_is_refused()
    {
        var session = new Session(Drawing.New());
        Assert.False(session.Script(["LAYER LWeight A-WALL 9"]).Ok);
        Assert.Equal(0, session.Drawing.LayerOf("A-WALL").Weight);
    }
}
