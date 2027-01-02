using Xunit;

namespace Arto.Cad.Tests;

public class ScheduleTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    [Theory]
    [InlineData("GF-R01 BEDROOM")]
    [InlineData("WWW MMM")]
    [InlineData("Plastic emulsion paint")]
    [InlineData("1234.56")]
    [InlineData("Quantity")]
    public void A_table_has_room_for_its_words_as_they_are_drawn(string words)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Esti.slnx"))) root = root.Parent!;
        using var face = SkiaSharp.SKTypeface.FromFile(Path.Combine(root.FullName, "src", "Esti.UI.Carbon", "Fonts", "NotoSans-Regular.ttf"));
        // Words are drawn 1.35 times their height in size.
        using var font = new SkiaSharp.SKFont(face, 1.35f);
        Assert.InRange(font.MeasureText(words), 0, Schedules.Wide(words) + 0.2);
    }

    [Fact]
    public void Fitting_a_drawing_takes_in_the_words_of_a_leader()
    {
        var s = Run("LINE 0,0 1000,0 ", "LEADER 0,0 -1000,1000  A long note beside the line");
        var words = s.Drawing.Entities.OfType<LeaderEntity>().Single().Parts(s.Drawing).OfType<TextEntity>().ToList();
        var view = Renderer.Fit(s.Drawing, 800, 600);
        Assert.NotEmpty(words);
        Assert.All(words, w => Assert.InRange(view.OffsetX + w.At.X * view.Scale, 0, 800));
    }

    [Fact]
    public void A_tag_reads_what_it_points_at_and_follows_it()
    {
        var s = Run("WALL 0,0 6000,0", "DOOR D1 2000,0 1700,800", "SPEC D1 Flush door");
        var door = s.Drawing.Entities.OfType<InsertEntity>().Single();
        // A click in the doorway itself, clear of the leaf.
        s.Script(["TAG 2100,0 3000,1500 "]);
        var tag = s.Drawing.Entities.OfType<TagEntity>().Single();
        Assert.Equal("GF-D01\nD1  900 × 2100\nFlush door", tag.Words(s.Drawing));
        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(s.Drawing))).Drawing;
        Assert.Equal(tag.Words(s.Drawing), read.Entities.OfType<TagEntity>().Single().Words(read));
        s.Script([$"ERASE #{door.Id} "]);
        Assert.Equal("?", tag.Words(s.Drawing));
    }

    [Fact]
    public void Schedules_and_areas_are_counted_from_the_drawing()
    {
        var s = Run("WALL 0,0 6000,0 6000,4000 0,4000 C", "DOOR D1 2000,0 1700,800", "DOOR D1 4000,0 4300,800", "WINDOW W1 3000,4000",
            "ROOM 3000,2000 Hall", "BUILTUP -115,-115 6115,4115", "PLOTLINE -3115,-4115 9115,6115");
        var openings = Schedules.Of(s.Drawing, "Openings");
        Assert.Equal(["D1", "Swing", "900", "2100", "", "2", "GF-D01 GF-D02", "9 DS 21", ""], openings.Rows[0]);
        var areas = Schedules.Of(s.Drawing, "Areas").Rows.ToDictionary(r => r[0], r => r[1]);
        Assert.Equal("21.75", areas["Total carpet area m²"]);
        Assert.Equal("4", areas["Setback on the south m"]);
        Assert.Equal("2", areas["Setback on the north m"]);
        s.Script(["SCHEDULE Openings Place 10000,10000"]);
        Assert.Contains(s.Drawing.Entities.OfType<TextEntity>(), t => t.Text == "Schedule of doors and windows");
    }
}
