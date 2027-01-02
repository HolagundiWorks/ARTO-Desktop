using Xunit;

namespace Arto.Cad.Tests;

public class UnitTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    [Fact]
    public void A_typed_number_is_read_in_the_chosen_unit_without_changing_the_drawing()
    {
        var s = Run("PROJECT project.system imperial", "UNITS ft", "LINE 0,0 2,0 ");
        Assert.Equal("in", s.Drawing.Units);
        Assert.Equal(24, ((LineEntity)s.Drawing.Entities.Single()).B.X, 9);
        s.Script(["UNITS in", "LINE 0,10 2'6\",10 "]);
        Assert.Equal(30, ((LineEntity)s.Drawing.Entities[1]).B.X, 9);

        var metric = Run("UNITS m", "LINE 0,0 2,0 ", "ARRAY ALL  Rectangular 2 1 1 1");
        Assert.Equal("mm", metric.Drawing.Units);
        Assert.Equal(2000, ((LineEntity)metric.Drawing.Entities[0]).B.X, 9);
        Assert.Equal(2, metric.Drawing.Entities.Count);
    }

    [Fact]
    public void The_system_is_fixed_and_imperial_sizes_are_true_inches()
    {
        var s = Run("PROJECT project.system imperial", "WALL 0,0 120,0 ");
        var wall = s.Drawing.Entities.OfType<WallEntity>().Single();
        Assert.Equal(9, wall.Core, 9);
        Assert.False(s.Script(["PROJECT project.system metric"]).Ok);
        Assert.False(s.Script(["UNITS mm"]).Ok);

        var metric = Run("WALL 0,0 3000,0 ");
        Assert.Equal(230, metric.Drawing.Entities.OfType<WallEntity>().Single().Core, 9);
        Assert.False(metric.Script(["PROJECT project.system imperial"]).Ok);
    }
}
