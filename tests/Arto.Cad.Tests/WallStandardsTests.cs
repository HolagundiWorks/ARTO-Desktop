using System.Text;
using Xunit;

namespace Arto.Cad.Tests;

public class WallStandardsTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, said) = session.Script(lines);
        Assert.True(ok, string.Join("\n", said));
        return session;
    }

    private static WallEntity Last(Session s) => s.Drawing.Entities.OfType<WallEntity>().Last();

    [Fact]
    public void Thickness_is_a_standard_size_of_the_chosen_material()
    {
        var s = Run("WALL M AAC 0,0 4000,0 ");
        Assert.Equal(("AA200", 200d, 0d), (Last(s).Type, Last(s).Core, Last(s).Finish));
        Assert.True(s.Script(["WALL T 150 0,1000 4000,1000 "]).Ok);
        Assert.Equal("AA150", Last(s).Type);
        Assert.False(s.Script(["WALL T 175 0,2000 4000,2000 "]).Ok);
        Assert.Equal(2, s.Drawing.Entities.OfType<WallEntity>().Count());
    }

    [Fact]
    public void Plaster_is_counted_on_each_face_kept_in_the_file_and_not_drawn()
    {
        var s = Run("WALL P Mixed 0,0 4000,0 ");
        var wall = Last(s);
        Assert.Equal((21, 230d), (wall.Plaster, wall.Thickness));
        var rows = Takeoff.Sheet(s.Drawing, "T").Rows.Where(r => r.Mark.StartsWith("Plaster")).ToList();
        Assert.Equal([12m, 12m], rows.Select(r => r.Quantity));
        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(s.Drawing))).Drawing;
        Assert.Equal(21, read.Entities.OfType<WallEntity>().Single().Plaster);
    }

    [Fact]
    public void Walls_of_different_thickness_merge_at_a_corner_and_a_junction()
    {
        var s = Run("WALL T 230 0,0 4000,0 ", "WALL T 100 4000,0 4000,3000 ", "WALL T 115 2000,0 2000,2000 ");
        var lines = s.Drawing.Entities.OfType<WallEntity>().SelectMany(w => w.Curves(s.Drawing)).Cast<Seg>().ToList();
        // The outer faces of the corner reach one another, and no face crosses the thicker wall.
        bool Touches(Pt p) => lines.Count(l => l.A.DistanceTo(p) < 0.001 || l.B.DistanceTo(p) < 0.001) >= 2;
        Assert.True(Touches(new(4050, -115)));
        Assert.DoesNotContain(lines, l => Math.Abs(l.At(0.5).Y) < 100 && Math.Abs(l.At(0.5).X - 2000) < 70 && l.Length > 1);
        // The thinner walls are measured to the face of the thicker.
        var areas = Takeoff.Sheet(s.Drawing, "T").Rows.Where(r => r.Mark.StartsWith("Wall ")).Sum(r => r.Quantity);
        Assert.Equal((4000m + (3000 - 115) + (2000 - 115)) / 1000 * 3, areas, 3);
        Assert.True(s.Script(["WALLJOIN Off"]).Ok);
        areas = Takeoff.Sheet(s.Drawing, "T").Rows.Where(r => r.Mark.StartsWith("Wall ")).Sum(r => r.Quantity);
        Assert.Equal(27m, areas, 3);
    }

    [Fact]
    public void Imperial_walls_come_in_quarter_inches()
    {
        var s = Run("PROJECT project.system imperial", "WALLTYPE W9 Stone 230.0 0 3000");
        var type = WallTypes.All(s.Drawing).Single(t => t.Code == "W9");
        Assert.Equal(0, type.Core % 6.35, 6);
        Assert.All(WallStandards.Types(true), t => Assert.Equal(0, Math.Round(t.Core / 6.35, 6) % 1));
    }
}
