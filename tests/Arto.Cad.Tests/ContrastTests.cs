using SkiaSharp;
using Xunit;

namespace Arto.Cad.Tests;

public sealed class ContrastTests
{
    [Fact]
    public void Every_colour_index_reads_on_the_white_canvas()
    {
        Assert.Equal(SKColors.White, Renderer.Background);
        for (var index = 1; index <= 255; index++)
        {
            var ratio = Renderer.Contrast(Renderer.Color(index), Renderer.Background);
            Assert.True(ratio >= 4.5, $"Colour {index} is {ratio:0.00}:1");
        }
    }

    [Fact]
    public void Built_in_layers_read_on_screen_and_on_paper()
    {
        foreach (var layer in LayerMap.Standard)
            foreach (var style in new[] { RenderStyle.Screen, RenderStyle.Colour, RenderStyle.Mono })
                Assert.True(Renderer.Contrast(style.Ink(layer), SKColors.White) >= 4.5, $"{layer.Name} is too faint");
    }

    [Fact]
    public void A_locked_layer_is_dimmed_but_still_visible()
    {
        static byte Over(byte v) => (byte)Math.Round((v * Renderer.LockedAlpha + 255.0 * (255 - Renderer.LockedAlpha)) / 255);
        for (var index = 1; index <= 255; index++)
        {
            var ink = Renderer.Color(index);
            var ratio = Renderer.Contrast(new(Over(ink.Red), Over(ink.Green), Over(ink.Blue)), SKColors.White);
            Assert.True(ratio >= 3, $"Locked colour {index} is {ratio:0.00}:1");
        }
    }
}
