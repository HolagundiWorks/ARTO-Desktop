using Xunit;

namespace Arto.Cad.Tests;

public class JunctionTests
{
    private static Drawing Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, said) = session.Script(lines);
        Assert.True(ok, string.Join("\n", said));
        return session.Drawing;
    }

    [Fact]
    public void A_wall_stops_at_the_faces_of_a_column()
    {
        var d = Run("WALL T 230 0,0 6000,0 ", "COLUMN Size 300 450 3000,0 ");
        var wall = d.Entities.OfType<WallEntity>().Single();
        var faces = wall.Curves(d).Cast<Seg>().ToList();
        // Both faces are broken where the column stands, and nothing of them runs across it.
        Assert.DoesNotContain(faces, f => f.At(0.5).X is > 2851 and < 3149);
        Assert.Contains(faces, f => Math.Abs(Math.Max(f.A.X, f.B.X) - 2850) < 0.001);
        Assert.Contains(faces, f => Math.Abs(Math.Min(f.A.X, f.B.X) - 3150) < 0.001);
    }

    [Fact]
    public void Wall_quantity_leaves_out_what_a_column_takes()
    {
        var bare = Run("WALL T 230 0,0 6000,0 ");
        var with = Run("WALL T 230 0,0 6000,0 ", "COLUMN Size 300 450 3000,0 ");
        decimal Area(Drawing d) => Takeoff.Sheet(d, "T").Rows.Single(r => r.Mark.StartsWith("Wall")).Quantity;
        Assert.Equal(Area(bare) * 5700 / 6000, Area(with), 3);
    }

    [Fact]
    public void Wall_quantity_leaves_out_the_beam_over_it()
    {
        var bare = Run("WALL T 230 0,0 6000,0 ");
        var with = Run("WALL T 230 0,0 6000,0 ", "BEAM 0,0 6000,0 ");
        double Area(Drawing d) => (double)Takeoff.Sheet(d, "T").Rows.Single(r => r.Mark.StartsWith("Wall")).Quantity;
        Assert.Equal(6 * Standards.Height(with, "beam") / 1000, Area(bare) - Area(with), 3);
    }

    [Fact]
    public void A_section_box_is_trimmed_to_a_member_that_crosses_it()
    {
        var left = Junctions.Less((0, 10, 0, 3), (4, 6, 2, 3)).ToList();
        Assert.Equal(3, left.Count);
        Assert.Equal(30 - 2, left.Sum(r => (r.B - r.A) * (r.Y - r.Z)), 6);
    }
}
