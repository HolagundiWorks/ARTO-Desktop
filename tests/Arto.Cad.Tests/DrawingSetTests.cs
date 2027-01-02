using Arto.Cad;
using Xunit;

namespace Arto.Cad.Tests;

public sealed class DrawingSetTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("arto-set").FullName;

    public void Dispose() => Directory.Delete(folder, true);

    private static void Run(Drawing drawing, params string[] lines)
    {
        var session = new Session(drawing);
        Assert.True(session.Script(lines).Ok, string.Join(" / ", session.Log));
    }
    private Drawing Read(string file) => Dxf.Read(File.ReadAllBytes(Path.Combine(folder, file))).Drawing;

    // Two floors of a room, with a light on the ground floor.
    private string Single()
    {
        var drawing = Drawing.New();
        Run(drawing, "LEVEL New Ground 0", "WALL T 230 0,0 6000,0 6000,4000 0,4000 C", "DOOR W 900 3000,0 2600,500",
            "LEVEL New First 3000", "LEVEL Set First", "WALL T 230 0,0 6000,0 6000,4000 0,4000 C", "LEVEL Set Ground",
            "LAYER New E-LITE", "LAYER Set E-LITE", "CIRCLE 3000,2000 150");
        var path = Path.Combine(folder, "House.dxf");
        Dxf.Save(drawing, path);
        return path;
    }

    private IReadOnlyList<string> Split(string path) => DrawingSet.Split(path, Dxf.Read(File.ReadAllBytes(path)).Drawing);

    [Fact]
    public void Splitting_makes_a_file_for_each_floor_and_discipline_and_puts_the_one_drawing_away()
    {
        var path = Single();
        Split(path);
        Assert.Equal(["House-Architecture-First.dxf", "House-Architecture-Ground.dxf", "House-Electrical-Ground.dxf"],
            Directory.GetFiles(folder, "*.dxf").Select(Path.GetFileName).Order());
        Assert.False(File.Exists(path));
        Assert.True(File.Exists(Path.Combine(folder, DrawingSet.Originals, "House.dxf")));

        var ground = Read("House-Architecture-Ground.dxf");
        Assert.Equal(4, ground.Entities.OfType<WallEntity>().Sum(w => w.Stretches().Count()));
        Assert.Single(ground.Entities.OfType<InsertEntity>());
        Assert.DoesNotContain(ground.Entities, e => e.Layer == "E-LITE");

        var lights = Read("House-Electrical-Ground.dxf");
        Assert.Single(lights.Entities, e => e.Layer == "E-LITE");
        Assert.Empty(lights.Entities.OfType<WallEntity>());
        // The architecture plan lies underneath, in view on its own tab and counted by nobody.
        var under = Assert.Single(lights.Entities.OfType<InsertEntity>(), i => i.Layer == References.Layer);
        Assert.True(Disciplines.Shows("Electrical", under.Layer));
        Assert.DoesNotContain(Takeoff.Sheet(lights, "x").Rows, r => r.Mark.Contains("Wall", StringComparison.Ordinal));
    }

    [Fact]
    public void A_split_foundation_plan_stays_separate_and_view_levels_follow_the_current_plan()
    {
        var path = Single();
        var drawing = Dxf.Read(File.ReadAllBytes(path)).Drawing;
        Run(drawing, "LEVEL Centre", "LINE 0,0 3000,0", "FOOTING 1500 1800 1000,0", "LEVEL Set Ground");
        Dxf.Save(drawing, path);
        Split(path);
        var centre = Read("House-Structural-Centre-Lines.dxf");
        Assert.Equal(Levels.Centre, centre.CurrentLevel);
        Assert.Contains(centre.Entities, e => e.Layer == "S-FNDN");
        var plan = Read("House-Architecture-Ground.dxf");
        Assert.DoesNotContain(plan.Entities, e => e.Layer == "S-FNDN");
        var file = DrawingSet.CreateView(folder, plan, true, new(-1000, 2000), new(7000, 2000), new(3000, 3000));
        Run(plan, "LEVEL Height First 3400");
        Dxf.Save(plan, Path.Combine(folder, "House-Architecture-Ground.dxf"));
        Assert.Single(DrawingSet.Redraw(folder, plan));
        var view = Read(Path.GetFileName(file));
        Assert.Equal([0d, 3400d], view.Entities.OfType<LineEntity>().Where(l => l.Layer == Levels.Layer).Select(l => l.A.Y));
        Assert.Empty(DrawingSet.Redraw(folder, plan));
    }

    [Fact]
    public void Nothing_is_split_when_a_file_is_there_already()
    {
        var path = Single();
        File.WriteAllText(Path.Combine(folder, "House-Architecture-First.dxf"), "kept");
        Assert.Throws<InvalidOperationException>(() => Split(path));
        Assert.True(File.Exists(path));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(folder, "House-Architecture-First.dxf")));
        Assert.False(File.Exists(Path.Combine(folder, "House-Architecture-Ground.dxf")));
    }

    [Fact]
    public void A_section_is_a_file_of_its_own_and_follows_the_plans()
    {
        Split(Single());
        var plan = Read("House-Architecture-Ground.dxf");
        var made = DrawingSet.CreateView(folder, plan, true, new(-1000, 2000), new(7000, 2000), new(3000, 3000));
        Assert.Equal("House-Section-1.dxf", Path.GetFileName(made));
        var section = Read("House-Section-1.dxf");
        Assert.Contains(section.Entities, e => e.Layer == "A-SECT");
        Assert.Contains(section.Entities, e => e.Layer == Levels.Layer);
        Assert.Empty(DrawingSet.Redraw(folder, plan));

        Run(section, "LAYER Set A-ANNO-TEXT", "TEXT 0,-900 200 0 My note");
        Dxf.Save(section, made);
        Run(plan, "WALL T 230 3000,0 3000,4000");
        Dxf.Save(plan, Path.Combine(folder, "House-Architecture-Ground.dxf"));
        var before = Read("House-Section-1.dxf").Entities.Count;
        Assert.Single(DrawingSet.Redraw(folder, plan));
        var after = Read("House-Section-1.dxf");
        Assert.True(after.Entities.Count > before);
        Assert.Contains(after.Entities, e => e is TextEntity { Text: "My note" });
    }

    [Fact]
    public void In_a_set_another_floor_or_discipline_is_asked_for_as_another_file()
    {
        Split(Single());
        var session = new Session(Read("House-Architecture-Ground.dxf"));
        var asked = new List<string>();
        session.HostRequested += (command, argument) => asked.Add($"{command} {argument}");
        foreach (var line in new[] { "TAB", "Electrical", "LEVEL", "Set", "First", "DRAWING", "Plumbing", "First" }) session.Submit(line);
        Assert.Equal(["DRAWING Electrical Ground", "DRAWING Architecture First", "DRAWING Plumbing First"], asked);
        Assert.Equal("Ground", session.Drawing.CurrentLevel);
    }

    [Fact]
    public void ARTO_is_given_each_files_quantities_and_the_single_drawings_are_emptied()
    {
        var path = Single();
        var database = Path.Combine(folder, "House" + SharedDatabase.Extension);
        SharedDatabase.Create(database);
        var whole = Dxf.Read(File.ReadAllBytes(path)).Drawing;
        new SharedSync(database).Sync(whole, "House.dxf", change => change(whole));
        DrawingSet.Publish(database, path, Split(path));

        using var db = SharedDatabase.Connect(database);
        using var transaction = db.BeginTransaction();
        var sheets = SharedDatabase.Read(db, transaction).Where(r => r.Key.StartsWith("takeoff/", StringComparison.Ordinal))
            .Select(r => r.Value).ToList();
        Assert.Contains(sheets, s => s.Contains("\"drawing\":\"House.dxf\"", StringComparison.Ordinal) && s.Contains("\"rows\":[]", StringComparison.Ordinal));
        Assert.Contains(sheets, s => s.Contains("House-Architecture-Ground.dxf", StringComparison.Ordinal));
        Assert.Contains(sheets, s => s.Contains("House-Architecture-First.dxf", StringComparison.Ordinal));
    }

    [Fact]
    public void Sections_and_elevations_follow_levels_set_in_the_project_open_or_not()
    {
        Split(Single());
        var plan = Read("House-Architecture-Ground.dxf");
        var section = DrawingSet.CreateView(folder, plan, true, new(-1000, 2000), new(7000, 2000), new(3000, 3000));
        var elevation = DrawingSet.CreateView(folder, plan, false, new(-1000, -2000), new(7000, -2000), new(3000, 3000));
        double[] Marks(Drawing view) => [.. view.Entities.OfType<LineEntity>().Where(l => l.Layer == Levels.Layer).Select(l => l.A.Y).Order()];

        // The section is the file on screen; its window draws it, and the elevation is drawn as a file.
        var open = Read(Path.GetFileName(section));
        var first = open.Levels.FindIndex(l => l.Name == "First");
        open.Levels[first] = new("First", 3600);
        DrawingSet.RedrawOpen(folder, open);
        Assert.Equal([0d, 3600d], Marks(open));
        Assert.Single(DrawingSet.Redraw(folder, open, section));
        Assert.Equal([0d, 3600d], Marks(Read(Path.GetFileName(elevation))));
        Assert.Equal([0d, 3000d], Marks(Read(Path.GetFileName(section))));
    }
}
