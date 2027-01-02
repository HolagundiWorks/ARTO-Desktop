using System.Text;
using Arto.Cad.Tests.Contract;
using System.Text.Json.Nodes;
using Arto.Cad;
using Xunit;

public class CadTests
{
    private static Session New() => new(Drawing.New());

    private static Session Run(params string[] lines)
    {
        var session = New();
        Ran(session, lines);
        return session;
    }

    private static void Ran(Session session, params string[] lines)
    {
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
    }

    private static int Id(Session s, int index) => s.Drawing.Entities[index].Id;
    private static void Near(Pt expected, Pt actual) => Assert.True(expected.DistanceTo(actual) < 1e-6, $"{actual} is not {expected}");
    private static double Length(Session s, Entity e) => e.Curves(s.Drawing).Sum(c => c.Length);

    [Fact]
    public void Typed_coordinates_follow_AutoCAD_forms()
    {
        var s = Run("LINE 0,0 @1000,0 @500<90 C");
        Assert.Equal(3, s.Drawing.Entities.Count);
        Near(new(1000, 500), ((LineEntity)s.Drawing.Entities[1]).B);
        Near(new(0, 0), ((LineEntity)s.Drawing.Entities[2]).B);
    }

    [Fact]
    public void Direct_distance_entry_goes_toward_the_cursor()
    {
        var s = New();
        s.Ortho = true;
        foreach (var token in new[] { "L", "0,0" }) s.Submit(token);
        s.Cursor = new(900, 40);
        s.Submit("3000");
        s.Submit("");
        Near(new(3000, 0), ((LineEntity)s.Drawing.Entities[0]).B);
    }

    [Fact]
    public void Enter_repeats_the_last_command_and_escape_cancels()
    {
        var s = New();
        s.Submit("CIRCLE");
        s.Cancel();
        s.Submit("");
        Assert.True(s.Busy);
        Assert.StartsWith("Specify centre", s.PromptText);
    }

    [Fact]
    public void A_failed_script_line_leaves_the_drawing_unchanged()
    {
        var s = Run("LINE 0,0 100,0");
        var (ok, _) = s.Script(["CIRCLE 0,0 50", "CIRCLE 0,0"]);
        Assert.False(ok);
        Assert.Single(s.Drawing.Entities);
        Assert.False(s.Script(["SAVE"]).Ok);
    }

    [Fact]
    public void A_script_is_one_undo_step()
    {
        var s = Run("CIRCLE 0,0 50", "CIRCLE 0,0 60");
        Assert.True(s.Undo());
        Assert.Empty(s.Drawing.Entities);
        Assert.True(s.Redo());
        Assert.Equal(2, s.Drawing.Entities.Count);
    }

    [Fact]
    public void Offset_of_a_rectangle_keeps_square_corners()
    {
        var s = Run("RECTANG 0,0 4000,3000");
        Ran(s, $"OFFSET 230 #{Id(s, 0)} 100,100");
        var inner = (PolyEntity)s.Drawing.Entities[1];
        Assert.True(inner.Closed);
        Assert.Equal((4000 - 460) * (3000 - 460), Geo.Area(inner.Edges().ToList()), 3);
    }

    [Fact]
    public void Trim_removes_the_picked_piece_between_crossings()
    {
        var s = Run("LINE 0,0 1000,0", "LINE 300,-100 300,100", "LINE 700,-100 700,100");
        Ran(s, $"TRIM #{Id(s, 0)}@500,0");
        var pieces = s.Drawing.Entities.OfType<LineEntity>().Where(l => l.A.Y == 0 && l.B.Y == 0).ToList();
        Assert.Equal(2, pieces.Count);
        Assert.All(pieces, p => Assert.Equal(300, Length(s, p), 6));
    }

    [Fact]
    public void Trim_of_a_circle_leaves_an_arc()
    {
        var s = Run("CIRCLE 0,0 100", "LINE -200,0 200,0");
        Ran(s, $"TRIM #{Id(s, 0)}@0,100");
        var arc = Assert.IsType<ArcEntity>(s.Drawing.Entities[0]);
        Near(new(-100, 0), arc.Curves(s.Drawing).First().Start);
        Assert.Equal(Math.PI, arc.Sweep, 6);
    }

    [Fact]
    public void Extend_reaches_the_boundary()
    {
        var s = Run("LINE 0,0 500,0", "LINE 1000,-100 1000,100");
        Ran(s, $"EXTEND #{Id(s, 0)}@450,0");
        Near(new(1000, 0), ((LineEntity)s.Drawing.Entities[0]).B);
    }

    [Fact]
    public void Fillet_with_zero_radius_makes_a_corner_and_with_a_radius_adds_an_arc()
    {
        var s = Run("LINE 100,0 1000,0", "LINE 0,100 0,1000");
        Ran(s, $"FILLET #{Id(s, 0)}@500,0 #{Id(s, 1)}@0,500");
        Near(new(0, 0), ((LineEntity)s.Drawing.Entities[0]).A);
        Ran(s, $"FILLET R 100 #{Id(s, 0)}@500,0 #{Id(s, 1)}@0,500");
        var arc = Assert.IsType<ArcEntity>(s.Drawing.Entities[2]);
        Near(new(100, 100), arc.Center);
        Assert.Equal(Math.PI / 2, arc.Sweep, 6);
    }

    [Fact]
    public void Join_mirror_array_and_stretch()
    {
        var s = Run("LINE 0,0 1000,0", "LINE 1000,0 1000,1000", "LINE 1000,1000 0,1000", "LINE 0,1000 0,0", "JOIN ALL");
        var room = Assert.IsType<PolyEntity>(Assert.Single(s.Drawing.Entities));
        Assert.True(room.Closed);
        Ran(s, "STRETCH 900,-100 1100,1100 0,0 500,0");
        Assert.Equal(1_500_000, Geo.Area(((PolyEntity)s.Drawing.Entities[0]).Edges().ToList()), 3);
        Ran(s, "MIRROR ALL  0,0 0,10 N", "ARRAY ALL  R 2 1 5000 0");
        Assert.Equal(4, s.Drawing.Entities.Count);
    }

    [Fact]
    public void Layers_lock_and_hide_objects_from_editing()
    {
        var s = Run("LINE 0,0 10,0", "LAYER LOck A-WALL");
        Ran(s, "ERASE ALL");
        Assert.Single(s.Drawing.Entities);
    }

    [Fact]
    public void Walls_reach_ARTO_without_being_marked()
    {
        // 14 m of 230 brick, a standard wall 3 m high, and one 1.2 m window from sill to lintel.
        var s = Run("WALL T 230 0,0 4000,0 4000,3000 0,3000 C", "WINDOW W 1200 2000,0");

        var rows = Takeoff.Sheet(s.Drawing, "plan.dxf").Rows.Where(r => r.Mark.StartsWith("Wall ", StringComparison.Ordinal)).ToList();

        // One line for each wall type, so a wall cannot be priced by length and again by area.
        var wall = Assert.Single(rows);
        Assert.Equal("m2", wall.Unit);
        Assert.Equal(14m * 3.0m - 1.2m * 1.2m, wall.Quantity);
    }

    [Fact]
    public void Takeoff_follows_the_drawing_and_exports_what_ARTO_reads()
    {
        var s = Run("RECTANG 0,0 4000,3000", "LINE 1000,0 1900,0");
        Ran(s, $"TAKEOFF Length Brickwork 3000 230 #{Id(s, 0)}", $"TAKEOFF Length Brickwork Deduct 2100 230 #{Id(s, 1)}",
            $"TAKEOFF Area Flooring  #{Id(s, 0)}");
        var rows = Takeoff.Rows(s.Drawing);
        var brick = rows.Single(r => r.Item == "Brickwork");
        Assert.Equal("m3", brick.Unit);
        Assert.Equal(14m * 3m * 0.23m - 0.9m * 2.1m * 0.23m, brick.Quantity);
        Assert.Equal(12m, rows.Single(r => r.Item == "Flooring").Quantity);

        Assert.Equal(2, Takeoff.Sheet(s.Drawing, "plan.dxf").Rows.Count);

        Ran(s, "SCALE ALL  0,0 2");
        Assert.Equal(48m, Takeoff.Rows(s.Drawing).Single(r => r.Item == "Flooring").Quantity);
        Assert.False(s.Script([$"TAKEOFF Count Flooring #{Id(s, 0)}"]).Ok);
    }

    [Fact]
    public void Dxf_round_trip_keeps_objects_layers_blocks_and_takeoff()
    {
        var s = Run("RECTANG 0,0 4000,3000", "CIRCLE 100,100 50", "ARC 0,0 50,50 100,0", "TEXT 10,10 200 0 Hall é",
            "LINE 0,0 900,0", "BLOCK DOOR 0,0 L", "INSERT DOOR 2000,0 1 90", "DIMLINEAR 0,0 4000,0 2000,-600",
            "PLINE 0,0 1000,0 A 1000,1000");
        Ran(s, $"HATCH ANSI31 200 Select #{Id(s, 0)}", $"TAKEOFF Area Floor  #{Id(s, 0)}", "LAYER Color A-DOOR 30 LOck A-FURN");
        var loaded = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(s.Drawing)));
        Assert.Equal(0, loaded.Skipped);
        var d = loaded.Drawing;
        Assert.Equal(s.Drawing.Entities.Select(e => e.Kind), d.Entities.Select(e => e.Kind));
        Assert.True(d.Blocks.ContainsKey("DOOR"));
        Assert.Equal(30, d.LayerOf("A-DOOR").Color);
        Assert.True(d.LayerOf("A-FURN").Locked);
        Assert.Equal("Hall é", d.Entities.OfType<TextEntity>().Single().Text);
        Assert.Equal(Takeoff.Rows(s.Drawing).Single().Quantity, Takeoff.Rows(d).Single().Quantity);
        for (var i = 0; i < d.Entities.Count; i++)
            Assert.Equal(Length(s, s.Drawing.Entities[i]), d.Entities[i].Curves(d).Sum(c => c.Length), 3);
        // ARTO's own takeoff screen reads the same file.
        var seen = DxfTakeoff.Read(Encoding.UTF8.GetBytes(Dxf.Write(s.Drawing))).Paths;
        // The rectangle is an R12 polyline and must arrive as one closed outline.
        Assert.Contains(seen, p => p.Closed && p.Points.Count == 5 && p.Points.Any(q => q.X == 4000 && q.Y == 3000));
    }

    [Fact]
    public void Dxf_counts_what_it_cannot_read()
    {
        var text = "0\nSECTION\n2\nENTITIES\n0\nELLIPSE\n8\n0\n0\nLWPOLYLINE\n8\nW\n90\n2\n10\n0\n20\n0\n10\n5\n20\n0\n0\nENDSEC\n0\nEOF\n";
        var loaded = Dxf.Read(Encoding.ASCII.GetBytes(text));
        Assert.Equal(1, loaded.Skipped);
        Assert.Single(loaded.Drawing.Entities);
        Assert.Throws<InvalidDataException>(() => Dxf.Read(Encoding.ASCII.GetBytes("not a drawing\n")));
    }

    [Fact]
    public void Mcp_draws_through_the_command_line()
    {
        var s = New();
        var server = new Mcp(() => s);
        JsonObject Call(string tool, string arguments) => (JsonObject)server.Handle((JsonObject)JsonNode.Parse(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"" + tool + "\",\"arguments\":" + arguments + "}}")!)!["result"]!;

        Assert.False(Call("run_commands", """{"commands":["RECTANG 0,0 @5000,4000"]}""")["isError"]!.GetValue<bool>());
        Assert.Single(s.Drawing.Entities);
        Assert.Contains("A-WALL", Call("get_drawing", "{}")["content"]![0]!["text"]!.GetValue<string>());
        Assert.Equal("image/png", Call("view_drawing", "{}")["content"]![0]!["mimeType"]!.GetValue<string>());
        Assert.True(Call("run_commands", """{"commands":["OPEN"]}""")["isError"]!.GetValue<bool>());
        Call("undo", "{}");
        Assert.Empty(s.Drawing.Entities);
        Assert.Null(server.Handle((JsonObject)JsonNode.Parse("""{"jsonrpc":"2.0","method":"notifications/initialized"}""")!));
    }

    [Fact]
    public void Hatch_finds_the_room_made_of_separate_lines()
    {
        // Two rooms: four outer lines that overshoot, and a partition that only touches them.
        var s = Run("LINE -100,0 6100,0", "LINE 6000,-100 6000,4100", "LINE 6100,4000 -100,4000", "LINE 0,4100 0,-100",
            "LINE 2000,0 2000,4000", "LINE 5000,1000 5500,1000");
        Ran(s, "HATCH NET 500 4000,2000");
        var hatch = Assert.IsType<HatchEntity>(s.Drawing.Entities[^1]);
        Assert.Equal(16_000_000, Geo.Area(hatch.Curves(s.Drawing).ToList()), 1);
        var before = s.Drawing.Entities.Count;
        Ran(s, "HATCH ANSI31 100 9000,9000");
        Assert.Equal(before, s.Drawing.Entities.Count);
    }

    [Fact]
    public void A_pick_on_a_hatched_outline_takes_the_outline()
    {
        var s = Run("RECTANG 0,0 3000,2000", "HATCH BRICK 75 1000,1000");
        foreach (var point in new Pt[] { new(0, 500), new(1500, 0), new(3000, 1000), new(0, 0) })
            Assert.IsType<PolyEntity>(s.HitTest(point, double.MaxValue));
        Ran(s, "ROOMTAG 0,500 Store room");
    }

    [Fact]
    public void Hatching_a_wall_leaves_the_rooms_inside_it_empty()
    {
        var s = Run("RECTANG 0,0 8000,5000", "RECTANG 230,230 7770,4770", "CIRCLE 4000,2500 300", "HATCH BRICK 75 100,100");
        var wall = Assert.IsType<HatchEntity>(s.Drawing.Entities[^1]);
        Assert.Equal(8000 * 5000 - 7540 * 4540, Geo.Area(wall.Curves(s.Drawing).ToList()), 1);
        Assert.All(wall.Lines(wall.Spacing), l => Assert.False(l.At(0.5) is { X: > 231 and < 7769, Y: > 231 and < 4769 }));
        Ran(s, "HATCH NET 500 1000,1000");
        var room = Assert.IsType<HatchEntity>(s.Drawing.Entities[^1]);
        Assert.InRange(Geo.Area(room.Curves(s.Drawing).ToList()), 7540 * 4540 - Math.PI * 300 * 300 - 1, 7540 * 4540 - Math.PI * 300 * 300 + 5000);
    }

    [Theory]
    [InlineData("ANSI31"), InlineData("ANSI37"), InlineData("NET"), InlineData("BRICK"), InlineData("SAND"), InlineData("CONCRETE"), InlineData("SOLID")]
    public void Every_hatch_pattern_stays_inside_its_outline(string pattern)
    {
        Pt[] corner = [new(0, 0), new(3000, 0), new(3000, 1000), new(1000, 1000), new(1000, 2000), new(0, 2000)];
        var strokes = new HatchEntity(corner, pattern, 150, 0).Lines(150).ToList();
        Assert.NotEmpty(strokes);
        Assert.All(strokes, l => Assert.True(l.At(0.5).X is >= -1e-6 and <= 3000 + 1e-6 && (l.At(0.5).X <= 1000 + 1e-6 || l.At(0.5).Y <= 1000 + 1e-6)));
    }

    [Fact]
    public void Plot_writes_a_pdf_and_says_when_the_sheet_is_too_small()
    {
        var s = Run("RECTANG 0,0 40000,30000", "DIMLINEAR 0,0 40000,0 20000,-800");
        using var pdf = new MemoryStream();
        Assert.Contains("cut off", Plot.Pdf(s.Drawing, pdf, new("A4", 100, true), null, "plan"));
        Assert.Equal("%PDF"u8.ToArray(), pdf.ToArray()[..4]);
        pdf.SetLength(0);
        Assert.DoesNotContain("cut off", Plot.Pdf(s.Drawing, pdf, new("A1", 0, false), null, "plan"));
    }
}
