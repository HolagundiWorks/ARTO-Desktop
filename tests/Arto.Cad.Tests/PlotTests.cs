using Arto.Cad;
using Xunit;

namespace Arto.Cad.Tests;

public sealed class PlotTests
{
    private static Drawing Outline(double width, double height)
    {
        var session = new Session(Drawing.New());
        Assert.True(session.Script([FormattableString.Invariant($"RECTANG 0,0 {width},{height}")]).Ok);
        return session.Drawing;
    }

    private static string Plotted(Drawing drawing, PlotSettings settings)
    {
        using var pdf = new MemoryStream();
        return Plot.Pdf(drawing, pdf, settings, null, "plan");
    }

    [Theory]
    [InlineData(20000, 8000, "landscape")]
    [InlineData(8000, 20000, "portrait")]
    public void The_paper_turns_to_suit_what_is_plotted(double width, double height, string expected) =>
        Assert.EndsWith(expected, Plotted(Outline(width, height), new("A3", -1, true)));

    [Fact]
    public void The_room_the_block_leaves_decides_the_orientation()
    {
        // Slightly taller than wide stands upright on bare paper; a wide strip at the side leaves lying paper the larger room.
        var block = PlateTemplate.Standard("Wide") with { Layout = PlateTemplate.Right, Width = 150 };
        Assert.EndsWith("portrait", Plotted(Outline(10000, 10500), new("A4", -1, true)));
        Assert.EndsWith("landscape", Plotted(Outline(10000, 10500), new("A4", -1, true, Block: block)));
    }

    [Fact]
    public void Auto_takes_the_largest_standard_scale_that_fits()
    {
        // 20 m across A3 lying, less the margins, is a little under 1:50 and fits at 1:100.
        Assert.StartsWith("1:100 on A3", Plotted(Outline(20000, 8000), new("A3", -1, true)));
        Assert.StartsWith("1:25 on A3", Plotted(Outline(20000, 8000), new("A3", -1, true, new Pt(0, 0), new Pt(9000, 6000))));
    }

    [Fact]
    public void Plot_asks_for_the_area_and_remembers_paper_and_scale()
    {
        var session = new Session(Drawing.New());
        var asked = "";
        session.HostRequested += (command, argument) => asked = $"{command} {argument}";
        foreach (var line in new[] { "PLOT", "Paper", "A2", "Scale", "100", "0,0", "5000,4000" }) session.Submit(line);
        Assert.Equal("PLOT A2 100 Mono 0 0 5000 4000", asked);
        session.Submit("PLOT");
        session.Submit("");
        Assert.Equal("PLOT A2 100 Mono", asked);
    }

    [Fact]
    public void A_title_block_is_kept_and_read_again()
    {
        var file = Path.Combine(Path.GetTempPath(), $"blocks-{Guid.NewGuid():N}.json");
        try
        {
            new PlateLibrary(file).Save(PlateTemplate.Standard("Office"));
            Assert.Equal("Office", Assert.Single(new PlateLibrary(file).All()).Name);
        }
        finally { File.Delete(file); }
    }
}
