using System.Text;
using Xunit;

namespace Arto.Cad.Tests;

public class DimensionTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    private static string Words(Session session, IComposite dimension) =>
        Assert.Single(dimension.Parts(session.Drawing).OfType<TextEntity>()).Text;

    private static T Again<T>(Session session) where T : Entity
    {
        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing)));
        Assert.Equal(0, read.Skipped);
        return Assert.Single(read.Drawing.Entities.OfType<T>());
    }

    [Fact]
    public void Radius_and_diameter_are_measured_and_saved()
    {
        var session = Run("CIRCLE 0,0 500");
        var id = session.Drawing.Entities[0].Id;
        Assert.True(session.Script([$"DIMRADIUS #{id} 900,900", $"DDI #{id} -900,900"]).Ok);
        var (radius, diameter) = ((RadialDimEntity)session.Drawing.Entities[1], (RadialDimEntity)session.Drawing.Entities[2]);
        Assert.Equal("R500", Words(session, radius));
        Assert.Equal("Ø1000", Words(session, diameter));
        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing)));
        Assert.Equal(0, read.Skipped);
        Assert.Equal([radius.Line, diameter.Line], read.Drawing.Entities.OfType<RadialDimEntity>().Select(d => d.Line));
    }

    [Fact]
    public void The_arcs_place_chooses_which_angle_is_dimensioned()
    {
        var inner = Run("DIMANGULAR V 0,0 1000,0 0,1000 300,300");
        Assert.Equal("90°", Words(inner, (AngleDimEntity)inner.Drawing.Entities[0]));
        var outer = Run("DAN V 0,0 1000,0 0,1000 -300,-300");
        Assert.Equal("270°", Words(outer, (AngleDimEntity)outer.Drawing.Entities[0]));
        Assert.Equal(270, Again<AngleDimEntity>(outer).Degrees, 9);
    }

    [Fact]
    public void Two_lines_give_the_angle_on_the_picked_sides()
    {
        var session = Run("LINE -1000,0 1000,0", "LINE 0,0 1000,1000");
        var (a, b) = (session.Drawing.Entities[0].Id, session.Drawing.Entities[1].Id);
        Assert.True(session.Script([$"DIMANGULAR #{a}@500,0 #{b}@500,500 300,100"]).Ok);
        Assert.Equal(45, ((AngleDimEntity)session.Drawing.Entities[2]).Degrees, 9);
        Assert.False(session.Script([$"DIMRADIUS #{a} 0,500"]).Ok);
    }
}
