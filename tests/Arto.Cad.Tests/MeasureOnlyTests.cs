using System.Text.Json.Nodes;
using Xunit;

namespace Arto.Cad.Tests;

public class MeasureOnlyTests
{
    private static Session Plan()
    {
        var session = new Session(Drawing.New());
        Assert.True(session.Script(["RECTANG 0,0 4000,3000", "LINE 0,5000 4000,5000 "]).Ok);
        session.Measure(true);
        return session;
    }

    private static string Shape(Session session) => string.Join('|', session.Drawing.Entities.Select(e =>
        $"{e.Id}:{e.Layer}:{string.Join(';', Geo.Flatten(e.Curves(session.Drawing)))}"));

    [Fact]
    public void Every_command_is_refused_unless_it_measures_or_only_changes_the_view()
    {
        var session = Plan();
        var (version, shape) = (session.Drawing.Version, Shape(session));
        foreach (var command in Commands.All.Where(c => !Commands.Measuring.Contains(c.Name)))
            foreach (var word in command.Aliases.Prepend(command.Name))
            {
                Assert.False(session.Submit(word), word);
                Assert.False(session.Busy, word);
            }
        Assert.Equal((version, shape), (session.Drawing.Version, Shape(session)));
        Assert.All(Commands.Measuring, name => Assert.NotNull(Commands.Find(name)));
    }

    [Fact]
    public void Distance_and_area_are_measured_and_takeoff_marks_objects_without_moving_them()
    {
        var session = Plan();
        var shape = Shape(session);
        Assert.Contains(session.Script(["DIST 0,0 4000,0"]).Output, line => line.StartsWith("Distance = 4", StringComparison.Ordinal));
        Assert.Contains(session.Script(["AREA Object 2000,0"]).Output, line => line.StartsWith("Area = 12.00", StringComparison.Ordinal));
        Assert.True(session.Script(["TAKEOFF Area Flooring  2000,0"]).Ok);
        Assert.Equal(12m, Takeoff.Rows(session.Drawing).Single().Quantity);
        Assert.Equal(shape, Shape(session));
    }

    [Fact]
    public void Undo_goes_back_over_the_takeoff_but_not_over_the_drafting_before_it()
    {
        var session = Plan();
        Assert.False(session.Undo());
        Assert.True(session.Script(["TAKEOFF Area Flooring  2000,0"]).Ok);
        Assert.True(session.Undo());
        Assert.Empty(Takeoff.Rows(session.Drawing));
        Assert.False(session.Undo());
        Assert.True(session.Redo());
        Assert.False(session.Redo());
        Assert.Equal(2, session.Drawing.Entities.Count);
        session.Measure(false);
        Assert.True(session.Undo());
        Assert.True(session.Undo());
        Assert.Empty(session.Drawing.Entities);

        // An edit taken back while drafting cannot be put back while measuring, even after a script that failed.
        session.Measure(true);
        Assert.False(session.Script(["TAKEOFF Count Doors ALL", "LINE 0,0 1,1"]).Ok);
        Assert.False(session.Redo());
    }

    [Fact]
    public void Grips_and_panels_cannot_change_it_but_layers_can_be_shown_and_hidden()
    {
        var session = Plan();
        var shape = Shape(session);
        session.StartGrip(session.Drawing.Entities[0].Id, 0);
        Assert.False(session.Busy);
        session.Change(drawing => drawing.Remove([drawing.Entities[0].Id]));
        Assert.Equal(shape, Shape(session));
        Assert.Contains("Switch to Drafting", session.Log[^1]);
        var layer = session.Drawing.Entities[0].Layer;
        session.Apply(drawing => drawing.SetLayer(drawing.LayerOf(layer) with { Visible = false }));
        Assert.False(session.Drawing.LayerOf(layer).Visible);
    }

    [Fact]
    public void Floors_can_be_changed_to_but_not_made()
    {
        var session = new Session(Drawing.New());
        Assert.True(session.Script(["LEVEL New Ground 0", "LEVEL New First 3000"]).Ok);
        session.Measure(true);
        Assert.True(session.Script(["LEVEL Set Ground"]).Ok);
        Assert.Equal("Ground", session.Drawing.CurrentLevel);
        foreach (var line in new[] { "LEVEL New Second 6000", "LEVEL Delete First", "LEVEL Elevation First 3300", "LEVEL Copy First", "LEVEL Centre" })
            Assert.False(session.Script([line]).Ok, line);
        Assert.Equal(2, session.Drawing.Levels.Count);
    }

    [Fact]
    public void The_ai_agent_is_held_to_it_too()
    {
        var session = Plan();
        var mcp = new Mcp(() => session);
        string Call(string tool, JsonObject arguments) => mcp.Handle(new JsonObject
        {
            ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments }
        })!.ToJsonString();
        var shape = Shape(session);
        Assert.Contains("Switch to Drafting", Call("run_commands", new() { ["commands"] = new JsonArray("ERASE ALL ") }));
        Call("undo", []);
        Assert.Equal(shape, Shape(session));
        Assert.Contains("only be measured", Call("get_drawing", []));
        Assert.DoesNotContain("PLINE (", Call("get_drawing", []));
    }
}
