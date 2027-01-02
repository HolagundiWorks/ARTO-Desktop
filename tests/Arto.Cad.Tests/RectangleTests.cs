using Xunit;

namespace Arto.Cad.Tests;

public class RectangleTests
{
    private static (Pt Min, Pt Max) Typed(params string[] words)
    {
        var session = new Session(Drawing.New());
        foreach (var word in words) Assert.True(session.Submit(word), word);
        Assert.False(session.Busy);
        return session.Drawing.Extent()!.Value;
    }

    [Fact]
    public void A_size_typed_for_the_second_corner_is_measured_from_the_first()
    {
        Assert.Equal((new Pt(1000, 1000), new Pt(4000, 3000)), Typed("REC", "1000,1000", "3000,2000"));
        Assert.Equal((new Pt(1000, 1000), new Pt(4000, 3000)), Typed("REC", "1000,1000", "@3000,2000"));
        Assert.Equal((new Pt(1000, 1000), new Pt(3000, 2000)), Typed("REC", "1000,1000", "#3000,2000"));
    }

    [Fact]
    public void A_rectangle_is_made_by_dimensions_area_or_rotation()
    {
        Assert.Equal((new Pt(-2000, 0), new Pt(1000, 2000)), Typed("REC", "1000,0", "D", "3000", "2000", "0,500"));
        Assert.Equal((new Pt(0, 0), new Pt(3000, 2000)), Typed("REC", "0,0", "A", "6000000", "L", "3000", ""));
        var (min, max) = Typed("REC", "0,0", "R", "90", "D", "3000", "2000", "");
        Assert.Equal((-2000, 0, 0, 3000), (Math.Round(min.X), Math.Round(min.Y), Math.Round(max.X), Math.Round(max.Y)));
    }

    [Fact]
    public void A_script_still_gives_places()
    {
        var session = new Session(Drawing.New());
        session.Script(["RECTANG 1000,1000 3000,2000"]);
        Assert.Equal((new Pt(1000, 1000), new Pt(3000, 2000)), session.Drawing.Extent()!.Value);
    }
}
