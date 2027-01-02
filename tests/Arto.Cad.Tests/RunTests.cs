using Xunit;

namespace Arto.Cad.Tests;

/// <summary>RUN, the button that makes walls of what the user drew, and the quantities that follow from it.</summary>
public class RunTests
{
    private static void Type(Session session, params string[] entries)
    {
        foreach (var entry in entries) Assert.True(session.Submit(entry), $"{entry}: {string.Join('\n', session.Log.TakeLast(3))}");
    }

    private static decimal Wall(Session session, string thick) =>
        Takeoff.Counted(session.Drawing).Single(r => r.Mark.StartsWith("Wall", StringComparison.Ordinal) && r.Mark.Contains($" {thick} ")).Quantity;

    // A room of 5 by 4 m outside, drawn with a rectangle for each face.
    private static Session Room()
    {
        var session = new Session(Drawing.New());
        Type(session, "RECTANG", "0,0", "5000,4000", "RECTANG", "230,230", "#4770,3770");
        return session;
    }

    [Fact]
    public void Run_makes_walls_of_what_was_drawn_and_works_out_the_quantities()
    {
        var session = Room();
        Assert.Empty(Takeoff.Counted(session.Drawing));
        Type(session, "RUN");
        Assert.Equal("RUN", session.Active);
        Type(session, "Walls");
        Assert.False(session.Busy, session.PromptText);
        var wall = Assert.Single(session.Drawing.Entities.OfType<WallEntity>());
        Assert.Equal(2 * (4770 + 3770), wall.Length, 3);
        Assert.Contains(session.Log, l => l.Contains("Quantities now"));
        Assert.Equal((decimal)(17.08 * 3), Wall(session, "230"), 3);
    }

    [Fact]
    public void Drawing_on_and_running_again_joins_the_walls_already_made_and_takes_out_the_openings()
    {
        var session = Room();
        Type(session, "RUN", "Walls");
        var before = Wall(session, "230");

        // A thin partition with a door in it, and a window in an outer wall, drawn as lines on the walls made before.
        Type(session, "LINE", "2500,230", "2500,1500", "", "LINE", "2615,230", "2615,1500", "", "LINE", "2500,1500", "2615,1500", "",
            "LINE", "2500,2400", "2500,3770", "", "LINE", "2615,2400", "2615,3770", "", "LINE", "2500,2400", "2615,2400", "",
            "LINE", "2500,1500", "1600,1500", "", "ARC", "2500,2400", "1863.604,2136.396", "1600,1500",
            "LINE", "500,0", "500,230", "", "LINE", "1700,0", "1700,230", "", "LINE", "500,95", "1700,95", "", "LINE", "500,135", "1700,135", "");
        Type(session, "RUN", "Walls", "Component", "Component");
        Assert.False(session.Busy, session.PromptText);
        var drawing = session.Drawing;
        // It is one wall that runs through the door, up to the centre lines of the outer walls.
        var thin = drawing.Entities.OfType<WallEntity>().Where(w => Math.Abs(w.Thickness - 115) < 1).ToList();
        Assert.Single(thin);
        Assert.Equal([115.0, 3885.0], thin.SelectMany(w => w.Path).Select(p => p.Y).Where(y => y is < 1000 or > 3000).Order().Select(y => Math.Round(y, 3)));
        var counted = Takeoff.Counted(drawing);
        Assert.Single(counted, r => r.Mark.StartsWith("Door", StringComparison.Ordinal) && r.Quantity == 1);
        Assert.Single(counted, r => r.Mark.StartsWith("Window", StringComparison.Ordinal) && r.Quantity == 1);
        Assert.True(Wall(session, "230") < before);
        // 3.54 m between the faces of the outer walls and 3 m high, less the door.
        Assert.Equal(3.54m * 3 - 0.9m * 2.1m, Wall(session, "115"), 2);

        // A third run has nothing left to do, and leaves the components alone.
        var components = drawing.Entities.OfType<InsertEntity>().Count();
        session.Submit("RUN");
        session.Cancel();
        Assert.Equal(components, session.Drawing.Entities.OfType<InsertEntity>().Count());
    }

    [Fact]
    public void Another_thickness_is_asked_for_only_when_the_usual_one_finds_nothing()
    {
        var session = new Session(Drawing.New());
        Type(session, "LINE", "0,0", "5000,0", "", "LINE", "0,280", "5000,280", "", "RUN");
        Assert.Contains("thick", session.PromptText);
        Type(session, "Thickness", "280", "OK", "Walls");
        Assert.Equal(280, session.Drawing.Entities.OfType<WallEntity>().Single().Thickness, 3);
    }

    [Fact]
    public void Furniture_drawn_on_the_wall_layer_stays_and_a_selection_is_run_alone()
    {
        var session = Room();
        session.Drawing.CurrentLayer = "A-WALL";
        Type(session, "RECTANG", "1000,1000", "#2800,3000", "RUN", "Walls");
        Assert.Single(session.Drawing.Entities.OfType<PolyEntity>());
        session.Undo();
        session.Selection.Clear();
        session.Selection.Add(session.Drawing.Entities.OfType<PolyEntity>().Last().Id);
        Type(session, "RUN");
        Assert.Contains("thick", session.PromptText);
        session.Cancel();
        Assert.False(new Session(Drawing.New()).Submit("RUN"));
    }

    [Fact]
    public void Takeoff_lists_what_is_counted_from_the_drawing()
    {
        var session = Room();
        Type(session, "RUN", "Walls", "TAKEOFF", "List");
        Assert.Contains(session.Log, l => l.Contains("Counted from the drawing"));
    }
}
