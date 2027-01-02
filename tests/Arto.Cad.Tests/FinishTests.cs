using System.Text;
using Xunit;

namespace Arto.Cad.Tests;

public class FinishTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    private static Drawing Again(Session s) => Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(s.Drawing))).Drawing;
    private static RoomEntity Room(Session s) => s.Drawing.Entities.OfType<RoomEntity>().Single();
    private static string Words(Session s) => s.Drawing.Entities.OfType<FinishEntity>().Single().Words(s.Drawing);

    [Fact]
    public void A_rectangle_room_has_its_sides_and_keeps_its_name_in_the_file()
    {
        var s = Run("ROOM Rectangle 1000,1000 5000,4000 Store room");
        var room = Room(s);
        Assert.Equal(("STORE ROOM", "4000 × 3000", "12.00 m²", true), (room.Name, room.SizeText(s.Drawing), room.AreaText(s.Drawing), room.Outlined));
        Assert.Single(room.Parts(s.Drawing).OfType<PolyEntity>());
        var read = Again(s);
        var back = read.Entities.OfType<RoomEntity>().Single();
        Assert.Equal((room.Name, true, true, "4000 × 3000"), (back.Name, back.Outlined, back.Sized, back.SizeText(read)));
    }

    [Theory]
    // An L: 6 x 5 less 3 x 2 is 24, over 5 and over 6.
    [InlineData("0,0 6000,0 6000,3000 3000,3000 3000,5000 0,5000", "Avg 4800 × 4000", "24.00 m²")]
    // Opposite sides 6 and 4, and 3 and 3.606.
    [InlineData("0,0 6000,0 4000,3000 0,3000", "Avg 5000 × 3303", "15.00 m²")]
    // A corner given part way along a side changes nothing, nor does the way it is turned.
    [InlineData("0,0 2000,0 4000,0 4000,3000 0,3000", "4000 × 3000", "12.00 m²")]
    [InlineData("0,0 4000,3000 2200,5400 -1800,2400", "5000 × 3000", "15.00 m²")]
    public void A_polyline_room_has_average_sides_and_its_true_area(string corners, string size, string area)
    {
        var s = Run($"ROOM Polyline {corners}  Hall");
        Assert.Equal((size, area), (Room(s).SizeText(s.Drawing), Room(s).AreaText(s.Drawing)));
        Assert.True(Geo.Inside(Room(s).Outline, Room(s).At));
    }

    [Fact]
    public void A_u_shaped_room_is_written_inside_itself()
    {
        var s = Run("ROOM Polyline 0,0 6000,0 6000,6000 5000,6000 5000,1000 1000,1000 1000,6000 0,6000  Court");
        Assert.True(Geo.Inside(Room(s).Outline, Room(s).At));
    }

    [Fact]
    public void A_drawn_polyline_becomes_a_room_and_a_crossed_one_does_not()
    {
        var s = Run("PLINE 0,0 6000,0 6000,3000 0,3000 C", "ROOM Object 3000,0 Shop");
        Assert.Equal(("18.00 m²", 4, false), (Room(s).AreaText(s.Drawing), Room(s).Outline.Count, Room(s).Outlined));
        var bad = new Session(Drawing.New());
        Assert.False(bad.Script(["ROOM Polyline 0,0 4000,3000 4000,0 0,3000  X"]).Ok);
        Assert.False(bad.Script(["ROOM Polyline 0,0 4000,0 8000,0  X"]).Ok);
        Assert.Empty(bad.Drawing.Entities);
    }

    [Fact]
    public void Furniture_does_not_reduce_a_room_and_a_column_does()
    {
        // Clear inside: 3770 x 2770. A bed standing free, a wardrobe against the wall, and a column.
        var s = Run("WALL T 230 0,0 4000,0 4000,3000 0,3000 C");
        s.Drawing.Add(Shape("A-FURN", 1000, 1000, 2000, 2500));
        s.Drawing.Add(Shape("0", 115, 115, 600, 1500));
        Assert.True(s.Script(["ROOM 3000,1500 Bed"]).Ok);
        Assert.Equal("10.44 m²", Room(s).AreaText(s.Drawing));
        // Also when the point is on the bed.
        Assert.True(s.Script([$"ERASE #{Room(s).Id} ", "ROOM 1500,1500 Bed"]).Ok);
        Assert.Equal("10.44 m²", Room(s).AreaText(s.Drawing));
        Assert.True(s.Script([$"ERASE #{Room(s).Id} ", "COLUMN Size 300 300 3000,1000 ", "ROOM 3000,2000 Bed"]).Ok);
        Assert.Equal("10.35 m²", Room(s).AreaText(s.Drawing));

        static PolyEntity Shape(string layer, double left, double foot, double right, double top) =>
            new([new(new(left, foot)), new(new(right, foot)), new(new(right, top)), new(new(left, top))], true) { Layer = layer };
    }

    [Fact]
    public void A_floor_finish_is_the_rooms_and_follows_it()
    {
        var s = Run("ROOM Rectangle 0,0 4000,3000 Hall", "FINISH 500,500 Floor 5000,4000 Vitrified tile");
        Assert.Equal("Vitrified tile\nFloor 12.00 m²", Words(s));
        Assert.Equal("Vitrified tile", Room(s).FloorFinish);
        var read = Again(s);
        Assert.Equal("Vitrified tile\nFloor 12.00 m²", read.Entities.OfType<FinishEntity>().Single().Words(read));
        s.Drawing.Replace(Room(s) with { Outline = [new(0, 0), new(5000, 0), new(5000, 3000), new(0, 3000)], FloorFinish = "Granite" });
        Assert.Equal("Granite\nFloor 15.00 m²", Words(s));
        // Given again, it takes the place of the first.
        Assert.True(s.Script(["FINISH 500,500 Floor 5000,4000 Marble"]).Ok);
        Assert.Equal("Marble\nFloor 15.00 m²", Words(s));
        s.Script([$"ERASE #{Room(s).Id} "]);
        Assert.Equal("?", Words(s));
    }

    [Fact]
    public void Walls_lose_their_openings_and_a_skirting_its_doors()
    {
        // Clear inside: 3770 x 2770, so 13.08 around; ceiling 3 m; one door 0.9 x 2.1 and one window 1.2 x 1.2.
        var s = Run("WALL T 230 0,0 4000,0 4000,3000 0,3000 C", "DOOR W 900 2000,0 1700,800", "WINDOW W 1200 2000,3000", "ROOM 1000,1000 Bed",
            "FINISH 1000,1000 Wall 6000,1000 Plastic emulsion paint", "FINISH 1000,1000 Skirting 6000,2000 Granite");
        var rows = Finishes.Rows(s.Drawing);
        Assert.Equal(13.08 * 3 - 0.9 * 2.1 - 1.2 * 1.2, rows.Single(r => r.Surface == "Wall").Quantity, 2);
        Assert.Equal((12.18, "m"), (Math.Round(rows.Single(r => r.Surface == "Skirting").Quantity, 2), rows.Single(r => r.Surface == "Skirting").Unit));
    }

    [Fact]
    public void Lines_shapes_and_walls_take_a_finish_by_length_or_area()
    {
        var s = Run("LINE 0,0 5000,0 ", "RECTANG 0,1000 2000,3000", "WALL T 230 0,8000 4000,8000 ",
            "FINISH Object 2500,0 Length 3000,-1000 Granite", "FINISH 1000,2000 Area 3000,4000 Stone cladding", "FINISH 2000,8000 Length 3000,9000 Granite");
        var rows = Finishes.Rows(s.Drawing).ToDictionary(r => (r.Finish, r.Quantity), r => r.Unit);
        Assert.Equal("m", rows[("Granite", 5)]);
        Assert.Equal("m", rows[("Granite", 4)]);
        Assert.Equal("m2", rows[("Stone cladding", 4)]);
        var table = Schedules.Of(s.Drawing, "FinishQuantities");
        Assert.Contains(table.Rows, r => r[0] == "Total Granite" && r[3] == "9.00" && r[4] == "m");
        Assert.Contains(Takeoff.Counted(s.Drawing), r => r.Mark == "Finish Granite, length" && r.Unit == "m" && r.Quantity == 9);
    }

    [Fact]
    public void A_copied_line_and_its_leader_count_twice_and_two_leaders_on_one_surface_once()
    {
        var s = Run("LINE 0,0 5000,0 ", "FINISH Object 2500,0 Length 3000,1000 Granite", "COPY ALL  0,0 0,-9000 ");
        Assert.Equal(10, Finishes.Rows(s.Drawing).Sum(r => r.Quantity), 6);
        s.Drawing.Add(s.Drawing.Entities.OfType<FinishEntity>().First() with { });
        Assert.Equal(10, Finishes.Rows(s.Drawing).Sum(r => r.Quantity), 6);
    }

    [Fact]
    public void The_window_is_offered_a_list_and_asks_for_the_place_last()
    {
        var s = Run("SPEC FL1 Vitrified tile 600 x 600", "ROOM Rectangle 0,0 4000,3000 Hall");
        s.Submit("FINISH");
        s.Submit("1000,1000");
        Assert.Equal(Ask.Text, s.Current!.Kind);
        Assert.Equal("FL1", s.Current.Offers[0].Value);
        Assert.Contains(s.Current.Offers, o => o.Value == "Granite");
        s.Submit("FL1");
        Assert.Equal(["Floor", "Wall", "Ceiling", "Skirting"], s.Current!.Keywords);
        s.Submit("");
        Assert.NotEmpty(s.Current!.Preview!(new(5000, 5000)));
        s.Submit("5000,5000");
        s.Submit("");
        Assert.False(s.Busy);
        Assert.Equal("FL1\nVitrified tile 600 x 600\nFloor 12.00 m²", Words(s));
        s.Undo();
        Assert.Equal(("", 0), (Room(s).FloorFinish, s.Drawing.Entities.OfType<FinishEntity>().Count()));
    }

    [Fact]
    public void A_place_with_no_surface_is_refused()
    {
        var s = Run("ROOM Rectangle 0,0 4000,3000 Hall");
        var (ok, lines) = s.Script(["FINISH 9000,9000 Floor 9500,9500 Granite"]);
        Assert.False(ok);
        Assert.Contains("No surface there", string.Join('\n', lines));
    }
}
