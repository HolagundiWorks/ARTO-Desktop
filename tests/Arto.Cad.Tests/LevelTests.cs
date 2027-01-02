using System.Text;
using Xunit;

namespace Arto.Cad.Tests;

public class LevelTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    private static int Shown(Session s) => s.Drawing.Entities.Count(s.Drawing.Visible);

    [Fact]
    public void Floor_heights_move_the_upper_floors_and_update_each_view_from_the_datum()
    {
        var session = Run("LEVEL New Basement -2400", "LEVEL New Ground 0", "LEVEL New First 3000",
            "LEVEL New Section-A 0", "LEVEL New North-Elevation 0", "LEVEL Height Ground 2700", "LEVEL Height First 3300");
        var drawing = session.Drawing;
        Assert.Equal([-2400d, 300d, 3600d], drawing.Levels.Where(l => Levels.IsFloor(l.Name)).Select(l => l.Elevation));
        Assert.False(session.Script(["LEVEL Height First 0"]).Ok);
        foreach (var view in new[] { "Section-A", "North-Elevation" })
        {
            var marks = drawing.Entities.Where(e => e.Level == view && e.Layer == Levels.Layer).ToList();
            Assert.Equal([-2400d, 300d, 3600d], marks.OfType<LineEntity>().Select(l => l.A.Y));
            Assert.Equal(["Basement -2.400", "Ground +0.300", "F to F 2700 mm", "First +3.600", "F to F 3300 mm"], marks.OfType<TextEntity>().Select(t => t.Text));
        }
    }

    [Fact]
    public void Centre_lines_and_footings_round_trip_without_adding_a_storey()
    {
        var session = Run("LINE 0,0 4000,0", "LEVEL Centre", "LINE 0,0 5000,0", "FOOTING 1500 1800 1000,0 4000,0");
        var drawing = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing))).Drawing;
        Assert.Equal(Levels.Centre, drawing.CurrentLevel);
        Assert.Equal("Ground", Assert.Single(drawing.Levels, l => Levels.IsFloor(l.Name)).Name);
        Assert.Single(drawing.Entities, e => e.Level == "Ground");
        Assert.Single(drawing.Entities, e => e.Layer == Levels.CentreLayer && drawing.Visible(e));
        var footings = drawing.Entities.OfType<PolyEntity>().Where(e => e.Layer == "S-FOOT").ToList();
        Assert.Equal(2, footings.Count);
        Assert.All(footings, p =>
        {
            Assert.True(p.Closed);
            Assert.Equal(1500, p.Vertices.Max(v => v.P.X) - p.Vertices.Min(v => v.P.X));
            Assert.Equal(1800, p.Vertices.Max(v => v.P.Y) - p.Vertices.Min(v => v.P.Y));
        });
        Assert.DoesNotContain(ProjectFile.Read(ProjectFile.Write(drawing)).Levels, l => Levels.IsCentre(l.Name));
        Assert.True(session.Script(["LEVEL Set Ground"]).Ok);
        Assert.Single(session.Drawing.Entities, session.Drawing.Visible);
    }

    [Fact]
    public void The_first_level_takes_the_drawing_and_the_grid_stays_on_every_level()
    {
        var session = Run("GRID 0,0 4000 3000", "LINE 0,0 1000,0", "", "LEVEL New Ground 0", "LEVEL New First 3000");
        var grid = session.Drawing.Entities.Count(e => e.Layer.StartsWith("A-GRID", StringComparison.Ordinal));
        Assert.Equal("First", session.Drawing.CurrentLevel);
        Assert.Equal(grid, Shown(session));
        Assert.True(session.Script(["CIRCLE 0,0 100"]).Ok);
        Assert.Equal("First", session.Drawing.Entities[^1].Level);
        Assert.True(session.Script(["LEVEL Set ground"]).Ok);
        Assert.Equal(grid + 1, Shown(session));
    }

    [Fact]
    public void Objects_are_copied_to_a_level_and_a_traced_level_cannot_be_edited()
    {
        var session = Run("LINE 0,0 1000,0", "", "LEVEL New Ground 0", "LEVEL New First 3000", "LEVEL Set Ground", "LEVEL Copy First",
            "LEVEL Set First", "LEVEL Trace Ground");
        Assert.Equal(2, session.Drawing.Entities.Count);
        Assert.Equal(1, Shown(session));
        var below = session.Drawing.Entities[0];
        Assert.True(session.Drawing.Traced(below));
        Assert.False(session.Drawing.Editable(below));
        Assert.True(session.Script(["ERASE ALL"]).Ok);
        Assert.Equal("Ground", Assert.Single(session.Drawing.Entities).Level);
    }

    [Fact]
    public void Levels_are_kept_in_the_drawing_file()
    {
        var session = Run("LINE 0,0 1000,0", "", "CIRCLE 0,0 100", "LEVEL New Ground 0", "LEVEL New Basement -2400", "RECTANG 0,0 100,100",
            "LEVEL Trace Ground");
        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing))).Drawing;
        Assert.Equal(session.Drawing.Levels, read.Levels);
        Assert.Equal(("Basement", "Ground"), (read.CurrentLevel, read.TraceLevel));
        Assert.Equal(["Ground", "Ground", "Basement"], read.Entities.Select(e => e.Level));
    }

    [Theory]
    [InlineData("LEVEL Set Roof")]
    [InlineData("LEVEL New Ground 3000")]
    [InlineData("LEVEL New Roof high")]
    [InlineData("LEVEL Delete Ground")]
    public void Wrong_level_input_changes_nothing(string line)
    {
        var session = Run("LEVEL New Ground 0");
        Assert.False(session.Script([line]).Ok);
        Assert.Equal("Ground", Assert.Single(session.Drawing.Levels).Name);
    }

    [Fact]
    public void A_level_mark_reads_the_current_level_in_metres()
    {
        var session = Run("LEVEL New First 3000", "LEVELMARK 0,0");
        Assert.Contains(session.Drawing.Entities, e => e is TextEntity { Text: "+3.000" });
    }
}
