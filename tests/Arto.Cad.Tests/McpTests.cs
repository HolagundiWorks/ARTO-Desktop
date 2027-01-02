using System.Text.Json.Nodes;
using Xunit;

namespace Arto.Cad.Tests;

public class McpTests
{
    private static (bool Error, string Text) Call(Mcp server, string tool, string arguments = "{}")
    {
        var reply = server.Handle(new JsonObject
        {
            ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = JsonNode.Parse(arguments) }
        })!["result"]!;
        var content = reply["content"]![0]!;
        return ((bool)reply["isError"]!, (string?)content["text"] ?? (string)content["data"]!);
    }

    private static Session House()
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script([
            "PROJECT project.system metric", "WALL T 230 0,0 6000,0 6000,4000 0,4000 C", "WINDOW W 1200 3000,0",
            "DOOR W 900 6000,2000 5500,1700"]);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    [Fact]
    public void A_width_only_window_uses_the_clear_height_in_the_schedule_and_takeoff()
    {
        var session = new Session(Drawing.New());
        var server = new Mcp(() => session);
        var batch = Call(server, "run_commands", """
            {"commands":["STANDARDS Height lintel 2250","STANDARDS Height sill 800",
            "WALL T 230 0,0 6000,0 6000,4000 0,4000 C","WINDOW W 1200 3000,4000"]}
            """);
        Assert.False(batch.Error, batch.Text);
        var schedule = JsonNode.Parse(Call(server, "get_schedules", """{"name":"Openings"}""").Text)!;
        var row = schedule["Rows"]![0]!;
        Assert.Equal("Fixed", row[1]!.GetValue<string>());
        Assert.Equal("1450", row[3]!.GetValue<string>());
        Assert.Equal("800", row[4]!.GetValue<string>());
        var window = session.Drawing.Entities.OfType<InsertEntity>().Single();
        Assert.Contains(Takeoff.Counted(session.Drawing), item => item.Mark.Contains("1200 x 1450 sill 800"));
        Assert.Equal("1450", Properties.Of(session.Drawing, [window.Id]).Items.Single(item => item.Label == "Height (mm)").Value);
    }

    [Fact]
    public void Auto_dimensions_run_from_openings_to_overall_on_each_side()
    {
        var s = House();
        Assert.True(s.Script(["AUTODIM Bottom"]).Ok);
        var dims = s.Drawing.Entities.OfType<DimEntity>().ToList();
        // Jambs: 3 parts; wall centres: 3; overall: 1.
        Assert.Equal(7, dims.Count);
        Assert.Contains(dims, d => Math.Abs(d.Value - 1200) < 0.01);
        Assert.Equal(6230, dims.Max(d => d.Value), 1);
        s.Script(["AUTODIM"]);
        Assert.True(s.Drawing.Entities.OfType<DimEntity>().Count(d => d.Mode == "V") >= 3);
    }

    [Fact]
    public void Work_lands_on_the_layer_of_its_discipline_and_the_users_view_stays()
    {
        var s = House();
        var server = new Mcp(() => s);
        var (error, said) = Call(server, "run_commands", """{"commands":["LINE 100,100 900,100 "],"tab":"Electrical"}""");
        Assert.False(error, said);
        Assert.Contains("E-LITE: 1 (tabs: Electrical)", said);
        Call(server, "run_commands", """{"commands":["CIRCLE 500,500 200"],"layer":"L-SITE"}""");
        Call(server, "run_commands", """{"commands":["ROOM 3000,2000 Bedroom","HATCH BRICK 75 3000,2000"]}""");
        Assert.Equal(["A-ANNO-PATT", "A-AREA-IDEN", "E-LITE", "L-SITE"], s.Drawing.Entities
            .Where(e => e is LineEntity or CircleEntity or RoomEntity or HatchEntity).Select(e => e.Layer).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal("All", s.Drawing.Tab);
        Assert.Equal("A-WALL", s.Drawing.CurrentLayer);
        Assert.Contains("on A-WALL", Call(server, "run_commands", """{"commands":["LINE 100,100 900,900 "]}""").Text);
        Assert.Contains("Electrical tab", Call(server, "get_guide", """{"topic":"layers"}""").Text);
        Assert.True(Call(server, "run_commands", """{"commands":["LINE 0,0 1,1 "],"tab":"Gas"}""").Error);
    }

    [Fact]
    public void The_lines_the_guides_give_as_examples_work()
    {
        var s = new Session(Drawing.New());
        var (ok, output) = s.Script(["PROJECT project.system metric", "WALL S WT1 0,0 9000,0 9000,6000 0,6000 C",
            "WALL S WT2 5400,0 5400,6000 ", "DOOR D1 5400,1500 5900,1200", "WINDOW W1 1200,6000", "ROOM 2500,3000 Living room",
            "SLAB 0,0 9000,6000", "SIZING  Compact", "AUTODIM All"]);
        Assert.True(ok, string.Join('\n', output));
        Assert.Equal("WT2", s.Drawing.Entities.OfType<WallEntity>().Last().Type);
        Assert.NotEqual(200, s.Drawing.TextHeight);
        Assert.Equal(s.Drawing.TextHeight, s.Drawing.Entities.OfType<RoomEntity>().Single().Height);
        Assert.All(s.Drawing.Entities.OfType<ElementEntity>(), e => Assert.Equal("S-SLAB", e.Layer));
    }

    [Fact]
    public void The_check_lists_what_is_missing()
    {
        var s = House();
        var server = new Mcp(() => s);
        var (_, before) = Call(server, "check_drawing");
        Assert.Contains("No rooms", before);
        Assert.Contains("no dimensions", before);
        Assert.DoesNotContain("free end", before);
        Assert.True(s.Script(["WALL T 115 2000,0 2000,2000", "ROOM 4000,2000 Bedroom"]).Ok);
        var (_, after) = Call(server, "check_drawing");
        Assert.Contains("free end", after);
        Assert.DoesNotContain("No rooms", after);
    }

    [Fact]
    public void Exports_go_beside_the_drawing_and_never_over_a_file()
    {
        var s = House();
        var folder = Directory.CreateTempSubdirectory("artocad");
        try
        {
            Assert.True(Call(new Mcp(() => s), "export_drawing", """{"name":"plan","format":"png"}""").Error);
            var server = new Mcp(() => s, drawingFile: () => Path.Combine(folder.FullName, "house.dxf"));
            for (var i = 0; i < 2; i++)
                Assert.False(Call(server, "export_drawing", """{"name":"..\\plan","format":"png","width":400}""").Error);
            Assert.False(Call(server, "export_drawing", """{"name":"sheet","format":"pdf","paper":"A4","scale":100,"roomColours":true}""").Error);
            Assert.Equal(["plan 2.png", "plan.png", "sheet.pdf"],
                Directory.GetFiles(Path.Combine(folder.FullName, "Presentation")).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal).ToArray());
            Assert.Single(Directory.GetFileSystemEntries(folder.FullName));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Looking_at_part_of_a_drawing_leaves_the_view_as_it_was()
    {
        var s = House();
        var server = new Mcp(() => s);
        var version = s.Drawing.Version;
        var (error, data) = Call(server, "view_drawing", """{"region":[0,0,3000,3000],"tab":"Electrical","width":300}""");
        Assert.False(error, data);
        Assert.Equal("All", s.Drawing.Tab);
        Assert.Equal(version, s.Drawing.Version);
        Assert.Contains("WT1", Call(server, "get_standards").Text);
        Assert.Contains("AUTODIM", Call(server, "get_guide", """{"topic":"detailing"}""").Text);
        var prompt = server.Handle(new JsonObject
        {
            ["jsonrpc"] = "2.0", ["id"] = 2, ["method"] = "prompts/get", ["params"] = new JsonObject { ["name"] = "drafting" }
        });
        Assert.NotNull(prompt!["result"]!["messages"]);
    }
}
