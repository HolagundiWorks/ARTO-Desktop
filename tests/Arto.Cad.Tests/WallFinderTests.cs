using Xunit;

namespace Arto.Cad.Tests;

/// <summary>A small plan drawn as plain lines on one layer, as it comes from another program or a PDF.</summary>
internal sealed class PlainPlan
{
    public readonly Drawing Drawing = Drawing.New();
    public readonly List<int> Walls = [], Doors = [], Windows = [], Other = [];
    private readonly double k;

    // Sizes are given twice, in millimetres and in inches, since a plan is drawn in one or the other.
    public PlainPlan(bool imperial, string units, double turn = 0)
    {
        Drawing.Units = units;
        Drawing.Layers.RemoveAll(l => l.Name != "0");
        Drawing.CurrentLayer = "0";
        k = (imperial ? 0.0254 : 0.001) / Drawing.MetresPerUnit;
        double S(double mm, double inches) => imperial ? inches : mm;
        double t = S(230, 9), p = S(115, 4.5), w = S(9000, 360), h = S(6000, 240);
        double win = S(1500, 60), door = S(900, 36);

        // The outer wall, with a window in the bottom and one in the right side, and a front door in the top.
        double a = S(1500, 60), b = a + win;
        Wall(0, 0, a, 0, 0, t, true); Wall(b, 0, w, 0, 0, t, false);
        Window(a, b, 0, t);
        Line(Walls, 0, 0, 0, h); Line(Walls, t, t, t, h - t);
        // The right wall's faces run past its window, which has glass and a frame inside.
        Line(Walls, w, 0, w, h); Line(Walls, w - t, t, w - t, h - t);
        double c = S(2000, 80), d = c + win;
        Line(Walls, w - t, c, w, c); Line(Walls, w - t, d, w, d);
        foreach (var x in new[] { w - t * 0.6, w - t * 0.4 }) Line(Windows, x, c, x, d);
        double e = S(6000, 240), f = e + S(1000, 40);
        Line(Walls, 0, h, e, h); Line(Walls, t, h - t, e, h - t); Line(Walls, e, h - t, e, h);
        Line(Walls, f, h, w, h); Line(Walls, f, h - t, w - t, h - t); Line(Walls, f, h - t, f, h);
        Swing(e, h - t, f - e, 0, -Math.PI / 2);

        // A partition of the thinner size across the middle, with a door in it.
        double x1 = S(4500, 180), y1 = S(3500, 140), y2 = y1 + door;
        Line(Walls, x1, t, x1, y1); Line(Walls, x1 + p, t, x1 + p, y1); Line(Walls, x1, y1, x1 + p, y1);
        Line(Walls, x1, y2, x1, h - t); Line(Walls, x1 + p, y2, x1 + p, h - t); Line(Walls, x1, y2, x1 + p, y2);
        Swing(x1, y1, door, Math.PI / 2, Math.PI);

        // What is not a wall: stair treads, a bed, a shelf against the wall, a wardrobe and hatching.
        for (var i = 0; i < 10; i++) Line(Other, x1 + S(1000, 40) + i * S(230, 9), S(600, 24), x1 + S(1000, 40) + i * S(230, 9), S(1600, 64));
        Box(S(800, 32), S(3500, 140), S(1800, 72), S(2000, 80));
        Box(S(2800, 112), S(3500, 140), S(230, 9), S(500, 20));
        Box(t, S(1200, 48), S(300, 12), S(900, 36));
        Box(x1 - S(600, 24), t, S(600, 24), S(1800, 72));
        for (var i = 0; i < 12; i++) Line(Other, S(3300, 130) + i * S(75, 3), 0, S(3300, 130) + i * S(75, 3) + t, t);

        if (turn != 0)
            foreach (var entity in Drawing.Entities.ToArray()) Drawing.Replace(entity.Apply(Xf.Rotate(new(3, 4), turn)));
    }

    private void Wall(double x1, double y1, double x2, double y2, double near, double far, bool left)
    {
        Line(Walls, x1, near, x2, near);
        Line(Walls, left ? far : x1, far, left ? x2 : x2 - far, far);
        Line(Walls, left ? x2 : x1, near, left ? x2 : x1, far);
    }

    private void Window(double from, double to, double near, double far)
    {
        foreach (var y in new[] { near, near + (far - near) * 0.4, near + (far - near) * 0.6, far }) Line(Windows, from, y, to, y);
    }

    private void Swing(double x, double y, double width, double closed, double open)
    {
        var hinge = new Pt(x, y);
        var leaf = hinge + Pt.Polar(open, width);
        Line(Doors, x, y, leaf.X, leaf.Y);
        var from = Geo.Positive(open - closed) < Math.PI ? closed : open;
        Doors.Add(Drawing.Add(new ArcEntity(hinge * k, width * k, from, Math.PI / 2)).Id);
    }

    private void Box(double x, double y, double w, double h)
    {
        Pt[] at = [new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h)];
        Other.Add(Drawing.Add(new PolyEntity(at.Select(p => new Vertex(p * k)).ToArray(), true)).Id);
    }

    private void Line(List<int> kind, double x1, double y1, double x2, double y2) =>
        kind.Add(Drawing.Add(new LineEntity(new Pt(x1, y1) * k, new Pt(x2, y2) * k)).Id);
}

public class WallFinderTests
{
    private static bool Inside(IReadOnlyList<Pt> outline, Pt p) => outline.Select((a, i) => (a, b: outline[(i + 1) % outline.Count]))
        .Count(e => e.a.Y > p.Y != e.b.Y > p.Y && p.X < e.a.X + (p.Y - e.a.Y) / (e.b.Y - e.a.Y) * (e.b.X - e.a.X)) % 2 == 1;

    [Theory]
    [InlineData(false, "mm", 0)]
    [InlineData(false, "m", 0)]
    [InlineData(false, "mm", 0.4)]
    [InlineData(true, "in", 0)]
    [InlineData(true, "ft", 0)]
    [InlineData(true, "mm", 0)]
    public void Walls_doors_and_windows_are_told_from_everything_else(bool imperial, string units, double turn)
    {
        var plan = new PlainPlan(imperial, units, turn);
        var found = WallFinder.Find(plan.Drawing, plan.Drawing.Entities.Select(e => e.Id).ToList(), imperial);
        string Say(IEnumerable<int> ids) => string.Join('\n', ids.Select(plan.Drawing.Find));
        Assert.True(!plan.Walls.Except(found.Walls).Any(), "missed walls\n" + Say(plan.Walls.Except(found.Walls)));
        Assert.True(!found.Walls.Except(plan.Walls).Any(), "not walls\n" + Say(found.Walls.Except(plan.Walls)));
        Assert.Equal(plan.Doors.Order(), found.Doors);
        Assert.True(plan.Windows.Order().SequenceEqual(found.Windows), "windows\n" + Say(plan.Windows.Except(found.Windows).Concat(found.Windows.Except(plan.Windows))));
        Assert.Equal((2, 2), (found.Openings.Count(o => o.Window), found.Openings.Count(o => !o.Window)));
    }

    [Fact]
    public void Main_walls_keep_the_native_size_of_each_system()
    {
        Assert.Equal(230, WallFinder.MainWall(false));
        Assert.Equal(9 * 25.4, WallFinder.MainWall(true));
        Assert.Contains(230, WallFinder.Sizes(false));
        Assert.DoesNotContain(230, WallFinder.Sizes(true));
        Assert.DoesNotContain(228.6, WallFinder.Sizes(false));
    }

    [Fact]
    public void Findwalls_moves_what_it_found_and_makes_components()
    {
        var plan = new PlainPlan(false, "mm");
        var session = new Session(plan.Drawing);
        var (ok, output) = session.Script(["FINDWALLS ALL  OK Walls Component Component"]);
        Assert.True(ok, string.Join('\n', output));
        var drawing = session.Drawing;
        Assert.Equal(["115", "230"], drawing.Entities.OfType<WallEntity>().Select(w => $"{w.Thickness:0}").Distinct().Order());
        Assert.All(plan.Walls, id => Assert.Null(drawing.Find(id)));
        Assert.All(plan.Other, id => Assert.Equal("0", drawing.Find(id)!.Layer));
        Assert.All(plan.Doors.Concat(plan.Windows), id => Assert.Null(drawing.Find(id)));
        var doors = drawing.Entities.OfType<InsertEntity>().Where(i => i.Layer == "A-DOOR").ToList();
        Assert.Equal(["DOOR_1000_230", "DOOR_900_115"], doors.Select(d => d.Block).Order());
        Assert.Equal(["WINDOW_1500_230", "WINDOW_1500_230"], drawing.Entities.OfType<InsertEntity>().Where(i => i.Layer == "A-GLAZ").Select(d => d.Block));
        // Their sizes are now types of the project, so they are listed with its components.
        Assert.Contains(Standards.Defined(drawing, Standards.Door), t => t is { Width: 1000, Kind: "Swing" });
        Assert.Contains(Standards.Defined(drawing, Standards.Window), t => t is { Width: 1500, Kind: "Fixed" });
        // The hatch of the walls stops at every opening, also where the wall's faces ran past the window.
        Assert.All(drawing.Entities.OfType<InsertEntity>(), i => Assert.DoesNotContain(drawing.Entities.OfType<HatchEntity>(), h => Inside(h.Outline, i.At)));
        // The walls run on through the openings, and only the openings are taken off: the wall over a door is counted.
        Assert.Equal(["115 False", "230 True"], drawing.Entities.OfType<WallEntity>().Select(w => $"{w.Thickness:0} {w.Closed}").Order());
        decimal Area(string thick) => Takeoff.Counted(drawing).Single(r => r.Mark.StartsWith("Wall", StringComparison.Ordinal) && r.Mark.Contains($" {thick} ")).Quantity;
        // 29.08 m round, 3 m high, less two windows of 1.5 x 1.2 and a door of 1 x 2.1; 5.54 m between the faces, less a door of 0.9 x 2.1.
        Assert.Equal(81.54m, Area("230"), 2);
        Assert.Equal(14.73m, Area("115"), 2);
        // The component stands where the drawn door stood: the leaf ends where it ended.
        var inner = doors.Single(d => d.Block == "DOOR_900_115");
        var points = Geo.Flatten(inner.Curves(drawing));
        Assert.Contains(points, p => p.DistanceTo(new(4500 - 900, 3500)) < 1);
        Assert.Contains(points, p => p.DistanceTo(new(4500, 3500)) < 1);
        session.Undo();
        Assert.All(plan.Doors, id => Assert.NotNull(session.Drawing.Find(id)));
    }

    // Two outer walls 5 m apart with a partition between them; the door at 'from' in it is 900 wide.
    private static Drawing Door(double from, string second = "WT2", double turn = 0)
    {
        var drawing = Drawing.New();
        void Wall(double thick, string type, params Pt[] path) => drawing.Add(new WallEntity(path, false, thick, 0, type) { Layer = "A-WALL" });
        Wall(230, "WT1", new(0, -2000), new(0, 2000));
        Wall(230, "WT1", new(5000, 2000), new(5000, -2000));
        if (from > 115) Wall(115, "WT2", new(0, 0), new(from, 0));
        if (from + 900 < 4885) Wall(115, second, new(5000, 0), new(from + 900, 0));
        var line = drawing.Add(new LineEntity(new(from, 0), new(from, 900)));
        foreach (var entity in drawing.Entities.ToArray()) drawing.Replace(entity.Apply(Xf.Rotate(default, turn)));
        Components.Replace(drawing, [new(false, "Swing", Pt.Polar(turn, from + 450), Pt.Polar(turn, 1), 900, 115, false, false, [line.Id])], false);
        return drawing;
    }

    [Theory]
    [InlineData(2000, 0)]
    [InlineData(2000, 0.7)]
    // Beside an outer wall, on either side, there is wall on one side of the door only.
    [InlineData(115, 0)]
    [InlineData(3985, 0)]
    [InlineData(3985, 0.7)]
    public void A_wall_drawn_with_a_gap_for_a_door_runs_through_it(double from, double turn)
    {
        var drawing = Door(from, turn: turn);
        var wall = Assert.Single(drawing.Entities.OfType<WallEntity>(), w => w.Thickness == 115);
        Assert.Equal(2, wall.Path.Count);
        Assert.Equal(5000, wall.Length, 3);
        Assert.Single(wall.Openings(drawing));
    }

    [Fact]
    public void Walls_of_two_types_on_either_side_of_a_door_stay_two()
    {
        var thin = Door(2000, "PW").Entities.OfType<WallEntity>().Where(w => w.Thickness == 115).ToList();
        Assert.Equal(["PW", "WT2"], thin.Select(w => w.Type).Order());
        Assert.Equal(5000, thin.Sum(w => w.Length), 3);
    }

    [Fact]
    public void A_no_leaves_that_kind_alone_and_layer_only_moves()
    {
        var plan = new PlainPlan(true, "in");
        var session = new Session(plan.Drawing);
        var (ok, output) = session.Script(["FW ALL  Imperial OK No Layer No"]);
        Assert.True(ok, string.Join('\n', output));
        Assert.All(plan.Walls.Concat(plan.Windows), id => Assert.Equal("0", session.Drawing.Find(id)!.Layer));
        Assert.All(plan.Doors, id => Assert.Equal("A-DOOR", session.Drawing.Find(id)!.Layer));
    }

    [Fact]
    public void A_plan_at_the_wrong_size_says_to_calibrate()
    {
        var plan = new PlainPlan(false, "mm");
        plan.Drawing.Enlarge(0.01);
        var session = new Session(plan.Drawing);
        var (ok, output) = session.Script(["FINDWALLS ALL  OK"]);
        Assert.False(ok);
        Assert.Contains(output, l => l.Contains("CALIBRATE"));
        // One length that is known sets it right: the 9 m side, drawn 90 long.
        (ok, output) = session.Script(["CALIBRATE ALL  0,0 90,0 9000"]);
        Assert.True(ok, string.Join('\n', output));
        Assert.Equal(plan.Walls.Order(), WallFinder.Find(session.Drawing, session.Drawing.Entities.Select(e => e.Id).ToList(), false).Walls);
    }

    [Fact]
    public void The_wand_takes_the_walls_joined_to_the_line_and_of_its_thickness()
    {
        var plan = new PlainPlan(false, "mm");
        var session = new Session(plan.Drawing);
        var partition = plan.Drawing.Entities.OfType<LineEntity>().Single(l => l.A == new Pt(4500, 230) && l.B == new Pt(4500, 3500));
        var (ids, thickness) = WallFinder.Joined(plan.Drawing, partition, new(4500, 1000));
        Assert.Equal(115, thickness, 3);
        // Both sides of the door in it, with the jambs, and nothing of the thicker walls.
        Assert.Equal(6, ids.Count);
        Assert.Subset(plan.Walls.ToHashSet(), ids.ToHashSet());

        var (ok, output) = session.Script([$"WALLWAND #{partition.Id}  Layer"]);
        Assert.True(ok, string.Join('\n', output));
        Assert.Equal(ids.Order(), session.Drawing.Entities.Where(e => e.Layer == "A-WALL").Select(e => e.Id).Order());

        var outer = plan.Drawing.Entities.OfType<LineEntity>().First(l => l.A == new Pt(0, 0) && l.B == new Pt(0, 6000));
        var rest = WallFinder.Joined(session.Drawing, session.Drawing.Find(outer.Id)!, new(0, 3000)).Ids;
        Assert.Equal(plan.Walls.Except(ids).Order(), rest);
        Assert.False(session.Script([$"WALLWAND #{plan.Doors[0]} "]).Ok);
    }

    [Fact]
    public void Lines_drawn_by_hand_are_made_walls_and_the_wall_tool_is_for_scripts_only()
    {
        var session = new Session(Drawing.New());
        Assert.False(session.Submit("WALL"));
        Assert.False(session.Busy);
        Assert.DoesNotContain(Commands.Matching("WAL"), c => c.Name == "WALL");
        foreach (var entry in new[] { "LINE", "0,0", "5000,0", "", "LINE", "0,230", "5000,230", "" }) Assert.True(session.Submit(entry), entry);
        var line = session.Drawing.Entities[0];
        foreach (var entry in new[] { "WW", $"#{line.Id}", "", "" }) Assert.True(session.Submit(entry), entry);
        Assert.False(session.Busy);
        var wall = Assert.IsType<WallEntity>(Assert.Single(session.Drawing.Entities, e => e is not HatchEntity));
        Assert.Equal(230, wall.Thickness, 6);
        Assert.True(session.Script(["WALL T 230 0,4000 5000,4000"]).Ok);
    }

    [Fact]
    public void Door_and_window_blocks_become_components()
    {
        var drawing = Drawing.New();
        drawing.CurrentLayer = "0";
        void Line(double a, double b, double c, double d) => drawing.Add(new LineEntity(new(a, b), new(c, d)) { Layer = "0" });
        foreach (var y in new[] { 0, 230 }) { Line(0, y, 2000, y); Line(2900, y, 5000, y); Line(6200, y, 9000, y); }
        // A door block hinged on the right, opening downwards, and a window block with sills that stand out. Neither has a telling name.
        drawing.Blocks["X1"] = new(default, [new LineEntity(new(0, 0), new(0, 900)) { Id = -1 }, new ArcEntity(new(0, 0), 900, 0, Math.PI / 2) { Id = -2 }]);
        drawing.Blocks["X2"] = new(default, [new LineEntity(new(0, 0), new(1200, 0)) { Id = -1 }, new LineEntity(new(0, 230), new(1200, 230)) { Id = -2 },
            new LineEntity(new(0, 100), new(1200, 100)) { Id = -3 }, new LineEntity(new(0, 130), new(1200, 130)) { Id = -4 }, new LineEntity(new(-50, -60), new(1250, -60)) { Id = -5 }]);
        drawing.Blocks["CHAIR"] = new(default, [new CircleEntity(default, 250) { Id = -1 }]);
        drawing.Add(new InsertEntity("X1", new(2900, 0), -1, -1) { Layer = "0" });
        drawing.Add(new InsertEntity("X2", new(5000, 0)) { Layer = "0" });
        drawing.Add(new InsertEntity("CHAIR", new(4000, 2000)) { Layer = "0" });
        var session = new Session(drawing);
        var (ok, output) = session.Script(["FINDWALLS ALL  OK Layer Component Component"]);
        Assert.True(ok, string.Join('\n', output));
        var placed = session.Drawing.Entities.OfType<InsertEntity>().ToList();
        Assert.Equal(["CHAIR", "DOOR_900_230", "WINDOW_1200_230"], placed.Select(i => i.Block).Order());
        var points = Geo.Flatten(placed.Single(i => i.Block == "DOOR_900_230").Curves(session.Drawing));
        Assert.Contains(points, p => p.DistanceTo(new(2900, -900)) < 1);
        Assert.All(placed.Where(i => i.Block != "CHAIR"), i => Assert.NotEqual("", i.Code));
    }

    [Fact]
    public void Layers_that_say_what_they_hold_are_believed()
    {
        var drawing = Drawing.New();
        var single = drawing.Add(new LineEntity(new(0, 0), new(4000, 0)) { Layer = "SK-CONC", Source = "Brick_Walls" });
        var sofa = drawing.Add(new LineEntity(new(0, 230), new(4000, 230)) { Layer = "SK-CONC", Source = "Furniture" });
        var found = WallFinder.Find(drawing, [single.Id, sofa.Id], false);
        Assert.Equal([single.Id], found.Walls);
    }
}
