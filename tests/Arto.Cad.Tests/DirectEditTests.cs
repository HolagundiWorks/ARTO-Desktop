using Xunit;

namespace Arto.Cad.Tests;

public class DirectEditTests
{
    [Fact]
    public void A_grip_moves_an_end_and_leaves_the_object_selected()
    {
        var session = new Session(Drawing.New());
        session.Script(["LINE 0,0 1000,0 "]);
        var id = session.Drawing.Entities[0].Id;
        session.Selection.Add(id);
        session.StartGrip(id, 2);
        session.Submit("1000,500");
        Assert.Equal(new Pt(1000, 500), ((LineEntity)session.Drawing.Find(id)!).B);
        Assert.Equal([id], session.Selection);
        Assert.True(session.Undo());

        var arc = new ArcEntity(new(0, 0), 100, 0, Math.PI);
        var moved = (ArcEntity)Grips.Move(arc, 1, new(0, -100));
        Assert.Equal(Math.PI, moved.Sweep, 6);
        Assert.True(moved.Center.DistanceTo(new(0, 0)) < 1e-6);
        Assert.Equal(Math.PI, moved.From, 6);

        var square = new PolyEntity([new(new(0, 0)), new(new(10, 0)), new(new(10, 10)), new(new(0, 10))], true);
        var wider = (PolyEntity)Grips.Move(square, 5, new(20, 5));
        Assert.Equal([new Pt(0, 0), new Pt(20, 0), new Pt(20, 10), new Pt(0, 10)], wider.Vertices.Select(v => v.P));
    }

    [Fact]
    public void The_pointer_lines_up_with_angles_and_with_points_passed_over()
    {
        var session = new Session(Drawing.New()) { Snaps = ["END"] };
        session.Script(["LINE 3000,2000 3000,5000 "]);
        session.Submit("LINE");
        session.Submit("0,0");
        Assert.Equal((new Pt(1000, 0), "polar"), session.Resolve(new(1000, 20), 50));
        Assert.Equal("end", session.Resolve(new(3010, 2010), 50).Snap);
        // Level with the end just passed over, on the line at 45 degrees.
        var (point, kind) = session.Resolve(new(1990, 2015), 50);
        Assert.Equal("track", kind);
        Assert.Equal(2000, point.Y, 6);
        Assert.Equal(2000, point.X, 6);
        session.Cancel();

        session.Submit("LINE");
        session.Submit("1000,1000");
        session.Submit("500<90");
        Assert.Equal(1500, ((LineEntity)session.Drawing.Entities[^1]).B.Y, 6);
    }

    [Fact]
    public void Text_and_dimension_words_are_changed_and_kept_in_the_file()
    {
        var session = new Session(Drawing.New());
        session.Script(["DIMLINEAR 0,0 1000,0 500,300"]);
        var dim = session.Drawing.Entities[0];
        TextEdit.Fields(session.Drawing, dim.Id)[0].Set!(session.Drawing, "<> CLEAR");
        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing))).Drawing;
        var words = ((DimEntity)read.Entities[0]).Parts(read).OfType<TextEntity>().Single().Text;
        Assert.Equal("1000 CLEAR", words);
    }
}
