using Xunit;

namespace Arto.Cad.Tests;

public class SnapTests
{
    private static Session Drawn(string modes)
    {
        var session = new Session(Drawing.New());
        Assert.True(session.Script(["LINE 0,0 1000,0", "CIRCLE 3000,0 500"]).Ok);
        Assert.True(session.Submit("-OSNAP"));
        Assert.True(session.Submit(modes));
        return session;
    }

    private static (Pt, string) Next(Session session, Pt from, Pt cursor)
    {
        session.Cancel();
        session.Submit("LINE");
        session.Submit(FormattableString.Invariant($"{from.X},{from.Y}"));
        return session.Resolve(cursor, 40);
    }

    [Fact]
    public void Only_the_chosen_points_are_caught()
    {
        var session = Drawn("end,mid");
        Assert.Equal((new Pt(500, 0), "mid"), Next(session, new(0, 900), new(510, 10)));
        Assert.Equal("", Next(session, new(0, 900), new(3010, 10)).Item2);
        session.Cancel();
        session.Submit("-OSNAP");
        session.Submit("centre");
        Assert.Equal((new Pt(3000, 0), "center"), Next(session, new(0, 900), new(3010, 10)));
        Assert.Equal("", Next(session, new(0, 900), new(510, 10)).Item2);
    }

    [Fact]
    public void Perpendicular_and_nearest_work_from_where_the_line_started()
    {
        var session = Drawn("per");
        Assert.Equal((new Pt(300, 0), "perpendicular"), Next(session, new(300, 900), new(320, 20)));
        session.Cancel();
        session.Submit("-OSNAP");
        session.Submit("nea");
        Assert.Equal((new Pt(320, 0), "nearest"), Next(session, new(300, 900), new(320, 20)));
    }

    [Fact]
    public void The_choice_is_kept_and_read_back()
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "snaps.txt");
        try
        {
            Assert.Equal(SnapModes.Usual, SnapModes.Load(file));
            SnapModes.Save(file, ["END", "PER"]);
            Assert.Equal(["END", "PER"], SnapModes.Load(file));
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, true); }
        Assert.Null(SnapModes.Parse("end,corner"));
    }
}
