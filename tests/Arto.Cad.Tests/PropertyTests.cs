using Xunit;

namespace Arto.Cad.Tests;

public sealed class PropertyTests
{
    private static Session Drawn(params string[] script)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(script);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    private static Property Find(Drawing drawing, int id, string label) =>
        Properties.Of(drawing, [id]).Items.Single(p => p.Label.StartsWith(label, StringComparison.Ordinal));

    private static void Set(Session session, int id, string label, string value) =>
        session.Change(d => Find(d, id, label).Set!(d, value));

    private static (double X, double Y) Box(Drawing drawing, Entity entity)
    {
        var points = Geo.Flatten(entity.Curves(drawing)).ToList();
        return (Math.Round(points.Max(p => p.X) - points.Min(p => p.X), 3), Math.Round(points.Max(p => p.Y) - points.Min(p => p.Y), 3));
    }

    [Fact]
    public void A_column_is_resized_about_its_centre()
    {
        var session = Drawn("COLUMN 1000,1000 ");
        var id = session.Drawing.Entities[0].Id;
        Assert.Equal("Column", Properties.Of(session.Drawing, [id]).Title);
        Set(session, id, "Width", "300");
        Set(session, id, "Depth", "600");
        var column = session.Drawing.Entities[0];
        Assert.Equal((300, 600), Box(session.Drawing, column));
        Assert.Contains(column.Snaps(session.Drawing), s => s.Point.DistanceTo(new Pt(850, 700)) < 1e-6);
        Assert.True(session.Undo());
    }

    [Fact]
    public void A_beam_keeps_its_start_when_its_length_changes()
    {
        var session = Drawn("BEAM 0,0 4000,0 ");
        var beam = session.Drawing.Entities.Single();
        Assert.Equal(("S-BEAM", "Beam"), (beam.Layer, Properties.Of(session.Drawing, [beam.Id]).Title));
        Set(session, beam.Id, "Length", "5000");
        Set(session, beam.Id, "Width", "300");
        Assert.Equal((5000, 300), Box(session.Drawing, session.Drawing.Entities.Single()));
        Assert.Contains(session.Drawing.Entities.Single().Snaps(session.Drawing), s => s.Point.DistanceTo(new Pt(0, -150)) < 1e-6);
    }

    // Walls of two face lines, as an imported plan has them.
    private static Session LineWall(bool closed, params Pt[] path)
    {
        var session = new Session(Drawing.New());
        session.Change(d => Walls.Build(d, path, closed, 100, 100, "A-WALL"));
        return session;
    }

    [Fact]
    public void A_wall_changes_length_and_thickness_with_its_caps_and_door()
    {
        var session = LineWall(false, new(0, 0), new(4000, 0));
        Assert.True(session.Script(["DOOR W 900 2000,0 2000,500"]).Ok);
        var face = session.Drawing.Entities.OfType<LineEntity>().First(l => Math.Abs(l.A.Y - 100) < 1e-6 && Math.Abs(l.B.Y - 100) < 1e-6);
        Assert.Equal("Wall", Properties.Of(session.Drawing, [face.Id]).Title);
        Assert.Equal("4000", Find(session.Drawing, face.Id, "Length").Value);
        Assert.Equal("200", Find(session.Drawing, face.Id, "Thickness").Value);

        Set(session, face.Id, "Length", "5000");
        var walls = session.Drawing.Entities.OfType<LineEntity>().Where(l => l.Layer == "A-WALL").ToList();
        Assert.Equal(5000, walls.Max(l => Math.Max(l.A.X, l.B.X)), 6);
        Assert.Equal(0, walls.Min(l => Math.Min(l.A.X, l.B.X)), 6);

        Set(session, face.Id, "Thickness", "300");
        walls = session.Drawing.Entities.OfType<LineEntity>().Where(l => l.Layer == "A-WALL").ToList();
        Assert.Equal(150, walls.Max(l => Math.Max(l.A.Y, l.B.Y)), 6);
        Assert.Equal(-150, walls.Min(l => Math.Min(l.A.Y, l.B.Y)), 6);
        Assert.Equal("DOOR_900_300", session.Drawing.Entities.OfType<InsertEntity>().Single().Block);
        Assert.Equal("5000", Find(session.Drawing, face.Id, "Length").Value);
    }

    [Fact]
    public void A_wall_shut_in_at_both_ends_keeps_its_length()
    {
        var session = LineWall(true, new(0, 0), new(4000, 0), new(4000, 3000), new(0, 3000));
        var face = session.Drawing.Entities.OfType<LineEntity>().First();
        Assert.Null(Find(session.Drawing, face.Id, "Length").Set);
        Assert.NotNull(Find(session.Drawing, face.Id, "Thickness").Set);
    }

    [Fact]
    public void Bad_sizes_and_locked_layers_are_refused_and_a_shared_value_is_shown()
    {
        var session = Drawn("COLUMN 0,0 3000,0 ");
        var ids = session.Drawing.Entities.Select(e => e.Id).ToList();
        var (title, items) = Properties.Of(session.Drawing, ids);
        Assert.Equal("2 × Column", title);
        var width = items.Single(p => p.Label.StartsWith("Width", StringComparison.Ordinal));
        Assert.Equal("230", width.Value);
        Assert.Throws<InvalidOperationException>(() => width.Set!(session.Drawing, "-1"));
        Assert.Throws<InvalidOperationException>(() => width.Set!(session.Drawing, "wide"));
        session.Change(d => d.SetLayer(d.LayerOf("A-COLS") with { Locked = true }));
        Assert.All(Properties.Of(session.Drawing, ids).Items, p => Assert.Null(p.Set));
    }
}
