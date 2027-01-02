using System.Text;
using Xunit;

namespace Arto.Cad.Tests;

public class WallTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    private static IEnumerable<Curve> Curves(Session s, string layer) =>
        s.Drawing.Entities.Where(e => e.Layer == layer).SelectMany(e => e.Curves(s.Drawing));

    private static bool Drawn(IEnumerable<Curve> curves, Pt p) => curves.Any(c => c.DistanceTo(p) < 1e-6);

    [Fact]
    public void A_closed_wall_has_two_mitred_outlines()
    {
        var session = Run("WALL 0,0 4000,0 4000,3000 0,3000 C");
        Assert.IsType<WallEntity>(Assert.Single(session.Drawing.Entities));
        Assert.All(session.Drawing.Entities, e => Assert.Equal("A-WALL", e.Layer));
        var faces = Curves(session, "A-WALL").ToList();
        foreach (var corner in new Pt[] { new(115, 115), new(-115, -115), new(3885, 2885), new(4115, 3115) })
            Assert.Contains(faces, c => c.Start.DistanceTo(corner) < 1e-6 || c.End.DistanceTo(corner) < 1e-6);
    }

    [Fact]
    public void An_open_wall_is_capped_and_can_be_set_to_one_side()
    {
        var session = Run("WALL T 100 L 0,0 2000,0");
        var faces = Curves(session, "A-WALL").ToList();
        Assert.Equal(4, faces.Count);
        Assert.True(Drawn(faces, new(1000, 100)) && Drawn(faces, new(1000, 0)) && Drawn(faces, new(0, 50)) && Drawn(faces, new(2000, 50)));
    }

    [Theory]
    [InlineData("2000,0")]
    [InlineData("2000,115")]
    [InlineData("2000,50")]
    public void A_wall_that_ends_on_another_opens_into_it(string end)
    {
        var session = Run("WALL 0,0 4000,0", $"WALL T 100 2000,3000 {end}");
        var faces = Curves(session, "A-WALL").ToList();
        // The near face is open between the new wall's faces; the far face is whole.
        Assert.False(Drawn(faces, new(2000, 115)));
        Assert.True(Drawn(faces, new(2000, -115)) && Drawn(faces, new(1900, 115)) && Drawn(faces, new(2100, 115)));
        // Nothing of the new wall runs inside the old one.
        Assert.False(Drawn(faces, new(2050, 60)));
        Assert.False(Drawn(faces, new(2000, 0)));
        Assert.True(Drawn(faces, new(2050, 1000)) && Drawn(faces, new(1950, 1000)) && Drawn(faces, new(1950, 115)));
    }

    [Fact]
    public void Walls_that_cross_are_open_where_they_meet()
    {
        var session = Run("WALL 0,0 4000,0", "WALL 2000,-2000 2000,2000");
        var faces = Curves(session, "A-WALL").ToList();
        foreach (var gap in new Pt[] { new(2000, 115), new(2000, -115), new(1885, 0), new(2115, 0) })
            Assert.False(Drawn(faces, gap));
        foreach (var kept in new Pt[] { new(1000, 115), new(3000, -115), new(1885, 1000), new(2115, -1000) })
            Assert.True(Drawn(faces, kept));
    }

    [Fact]
    public void A_wall_meeting_a_room_drawn_as_polylines_opens_it()
    {
        var session = Run("-LAYER Set A-WALL", "RECTANG 0,0 4000,3000", "RECTANG 200,200 3800,2800", "WALL 2000,200 2000,2800");
        var faces = Curves(session, "A-WALL").ToList();
        Assert.False(Drawn(faces, new(2000, 200)) || Drawn(faces, new(2000, 2800)));
        Assert.True(Drawn(faces, new(2000, 0)) && Drawn(faces, new(2000, 3000)) && Drawn(faces, new(1000, 200)));
    }

    [Fact]
    public void A_door_cuts_both_faces_and_swings_to_the_picked_side()
    {
        var session = Run("WALL 0,0 4000,0", "DOOR W 900 2000,0 1700,800");
        var faces = Curves(session, "A-WALL").ToList();
        foreach (var y in new[] { 115.0, -115.0 })
        {
            Assert.False(Drawn(faces, new(2000, y)));
            Assert.True(Drawn(faces, new(1000, y)) && Drawn(faces, new(3000, y)));
        }
        // Jambs at both sides of the opening.
        Assert.True(Drawn(faces, new(1550, 0)) && Drawn(faces, new(2450, 0)));
        var door = Assert.IsType<InsertEntity>(session.Drawing.Entities[^1]);
        Assert.Equal(("DOOR_900_230", "A-DOOR"), (door.Block, door.Layer));
        // Hinged at the left jamb, the leaf stands out 900 from the upper face.
        Assert.True(Drawn(door.Curves(session.Drawing), new(1550, 1015)));
        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing)));
        Assert.Equal(0, read.Skipped);
        Assert.Contains(read.Drawing.Entities, e => e is InsertEntity { Block: "DOOR_900_230" });
    }

    [Theory]
    [InlineData("2300,800", 2450, 1015)]
    [InlineData("1700,-800", 1550, -1015)]
    [InlineData("2300,-800", 2450, -1015)]
    public void A_door_hinges_on_the_nearer_jamb(string side, double x, double y)
    {
        var session = Run("WALL 0,0 4000,0", "DOOR 2000,0 " + side);
        var door = Assert.IsType<InsertEntity>(session.Drawing.Entities[^1]);
        Assert.True(Drawn(door.Curves(session.Drawing), new(x, y)));
    }

    [Fact]
    public void A_window_fits_a_wall_drawn_as_a_rectangle_and_offset()
    {
        var session = Run("RECTANG 0,0 4000,3000");
        var outer = session.Drawing.Entities[0].Id;
        Assert.True(session.Script([$"OFFSET 200 #{outer} 100,100", "WINDOW 2000,0"]).Ok);
        var faces = Curves(session, "A-WALL").ToList();
        Assert.False(Drawn(faces, new(2000, 0)));
        Assert.False(Drawn(faces, new(2000, 200)));
        Assert.True(Drawn(faces, new(2000, 3000)) && Drawn(faces, new(0, 1500)));
        var window = Assert.IsType<InsertEntity>(session.Drawing.Entities[^1]);
        Assert.Equal(("WINDOW_1200_200", "A-GLAZ"), (window.Block, window.Layer));
    }

    [Fact]
    public void An_opening_that_does_not_fit_changes_nothing()
    {
        var session = Run("WALL 0,0 1000,0");
        Assert.False(session.Script(["WINDOW 500,0"]).Ok);
        Assert.False(session.Script(["DOOR 5000,5000 1,1"]).Ok);
        Assert.IsType<WallEntity>(Assert.Single(session.Drawing.Entities));
    }

    [Fact]
    public void A_wall_object_closes_behind_a_door_that_moves_and_is_kept_in_the_file()
    {
        var session = Run("WALL S WT3 0,0 4000,0", "DOOR W 900 2000,0 1700,800");
        var door = session.Drawing.Entities.OfType<InsertEntity>().Single();
        Assert.False(Drawn(Curves(session, "A-WALL"), new(2000, 115)));
        session.Change(d => d.Replace(door with { At = new(3000, 0) }));
        Assert.True(Drawn(Curves(session, "A-WALL"), new(2000, 115)));
        Assert.False(Drawn(Curves(session, "A-WALL"), new(3000, 115)));

        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing))).Drawing;
        var wall = read.Entities.OfType<WallEntity>().Single();
        Assert.Equal(("WT3", 230.0, 0.0), (wall.Type, wall.Core, wall.Finish));
        session.Script([$"ERASE #{session.Drawing.Entities.OfType<WallEntity>().Single().Id} "]);
        Assert.Empty(session.Drawing.Entities);
    }

    [Fact]
    public void A_room_is_found_across_its_doorway_and_kept_in_the_file()
    {
        var session = Run("WALL 0,0 4000,0 4000,3000 0,3000 C", "DOOR W 900 2000,0 1700,800", "ROOM 1000,1000 Bed room");
        var room = session.Drawing.Entities.OfType<RoomEntity>().Single();
        Assert.Equal(("BED ROOM", "GF-R01"), (room.Name, room.Label));
        Assert.Equal(3770.0 * 2770, room.Area, 3);
        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing))).Drawing;
        var back = read.Entities.OfType<RoomEntity>().Single();
        Assert.Equal((room.Name, room.Number, room.Outline.Count), (back.Name, back.Number, back.Outline.Count));
    }
}
