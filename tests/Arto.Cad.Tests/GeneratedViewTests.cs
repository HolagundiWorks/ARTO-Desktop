using Xunit;

namespace Arto.Cad.Tests;

public class GeneratedViewTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    [Fact]
    public void Two_point_views_use_project_heights_and_redraw_after_a_level_change()
    {
        var s = Run("LEVEL New Ground 0", "WALL 0,0 6000,0 6000,4000 0,4000 C",
            "STANDARDS Height slab 175", "STANDARDS Height beam 500", "BEAM Width 250 3000,0 3000,4000",
            "LEVEL New First 3200", "LEVEL Set Ground");
        foreach (var word in new[] { "SECTION", "-1000,2000", "7000,2000" }) Assert.True(s.Submit(word));
        Assert.False(s.Busy);
        Assert.Equal("Section-1", s.Drawing.CurrentLevel);
        var section = s.Drawing.Entities.Where(s.Drawing.Visible).ToList();
        Assert.Equal([0d, 3200d], section.OfType<LineEntity>().Where(l => l.Layer == Levels.Layer).Select(l => l.A.Y));
        var boxes = section.OfType<PolyEntity>().Where(p => p.Layer == "A-SECT").ToList();
        Assert.Contains(boxes, p => p.Vertices.Min(v => v.P.Y) == 2525 && p.Vertices.Max(v => v.P.Y) == 3025);
        Assert.Contains(boxes, p => p.Vertices.Min(v => v.P.Y) == -175 && p.Vertices.Max(v => v.P.Y) == 0);
        Assert.True(s.Script(["LEVEL Set Ground", "ELEVATION 0,7000 6000,7000", "LEVEL Height First 3500"]).Ok);
        Assert.Equal("Elevation-1", s.Drawing.CurrentLevel);
        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(s.Drawing))).Drawing;
        foreach (var view in new[] { "Section-1", "Elevation-1" })
        {
            var entities = read.Entities.Where(e => e.Level == view).ToList();
            Assert.Equal([0d, 3500d], entities.OfType<LineEntity>().Where(l => l.Layer == Levels.Layer).Select(l => l.A.Y));
            Assert.Contains(entities.OfType<PolyEntity>(), p => p.Vertices.Max(v => v.P.Y) == 3325);
        }
        Assert.Equal(2, read.Entities.Count(e => e.Key.StartsWith("view:", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_landing_only_level_keeps_its_slab_and_an_exterior_wall_hides_the_stair()
    {
        var s = Run("LEVEL New Ground 0", "LEVEL New First 3150", "LEVEL Set Ground",
            "WALL 0,0 12000,0 12000,9000 0,9000 C", "STAIR Dogleg Fit 9400,850 11400,3850",
            "SECTION -500,2000 12500,2000", "LEVEL Set Ground", "ELEVATION -500,-900 12500,-900");
        var slab = s.Drawing.Entities.OfType<PolyEntity>().Where(p => p.Level == "Section-1" && p.Layer == "A-SECT")
            .Where(p => p.Vertices.Min(v => v.P.Y) == 3000 && p.Vertices.Max(v => v.P.Y) == 3150).ToList();
        Assert.Equal(2, slab.Count);
        Assert.DoesNotContain(s.Drawing.Entities, e => e.Level == "Elevation-1" && e.Layer == "A-ELEV" && e is LineEntity);
        Assert.Contains(s.Drawing.Entities, e => e.Level == "Elevation-1" && e.Layer == "A-SECT" && e is PolyEntity p && p.Vertices.Max(v => v.P.Y) == 3150);
    }

    [Fact]
    public void A_section_and_an_elevation_are_drawn_from_the_walls_and_openings()
    {
        var s = Run("WALL 0,0 6000,0 6000,4000 0,4000 C", "DOOR D1 2000,0 1700,800", "WINDOW W1 6000,2000");
        var before = s.Drawing.Entities.Count;
        // Across the middle, looking north: both side walls are cut, the right one through its window.
        s.Script(["SECTION -1000,2000 7000,2000 3000,3000 0,10000"]);
        var cut = s.Drawing.Entities.Skip(before).OfType<PolyEntity>().Where(p => p.Layer == "A-SECT").ToList();
        double Bottom(PolyEntity p) => p.Vertices.Min(v => v.P.Y) - 10000;
        double Top(PolyEntity p) => p.Vertices.Max(v => v.P.Y) - 10000;
        Assert.Contains(cut, p => Bottom(p) == 0 && Top(p) == 3000);
        Assert.Contains(cut, p => Bottom(p) == 0 && Top(p) == 900);
        Assert.Contains(cut, p => Bottom(p) == 2100 && Top(p) == 3000);

        before = s.Drawing.Entities.Count;
        s.Script(["ELEVATION 0,-3000 6000,-3000 3000,0 0,20000"]);
        var seen = s.Drawing.Entities.Skip(before).OfType<PolyEntity>().Where(p => p.Layer == "A-ELEV").ToList();
        // The front wall and its door; the back wall is hidden behind it.
        Assert.Equal(2, seen.Count);
        Assert.Contains(seen, p => p.Vertices.Max(v => v.P.Y) == 22100);
    }

    [Fact]
    public void A_drawing_underneath_is_one_locked_block_that_can_be_read_again()
    {
        var other = Run("WALL 0,0 3000,0").Drawing;
        var s = Run("LINE 0,500 100,500 ");
        s.Change(d => References.Attach(d, other, References.Name("Survey.dxf"), "Survey.dxf"));
        var under = s.Drawing.Entities.OfType<InsertEntity>().Single();
        Assert.Equal(References.Layer, under.Layer);
        Assert.False(s.Drawing.Editable(under));
        var longer = Run("WALL 0,0 5000,0").Drawing;
        s.Change(d => References.Attach(d, longer, under.Block, "Survey.dxf"));
        Assert.Equal(5000, s.Drawing.Entities.OfType<InsertEntity>().Single().Curves(s.Drawing).Max(c => c.End.X), 6);
        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(s.Drawing))).Drawing;
        Assert.Equal([(under.Block, "Survey.dxf")], References.All(read));
        s.Script(["XREF Detach"]);
        Assert.Single(s.Drawing.Entities);
    }
}
