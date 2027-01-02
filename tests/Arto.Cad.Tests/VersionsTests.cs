using Xunit;

namespace Arto.Cad.Tests;

public sealed class VersionsTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("versions").FullName;
    public void Dispose() => Directory.Delete(folder, true);

    private static Drawing Sample()
    {
        var drawing = Drawing.New();
        drawing.Add(new LineEntity(new(0, 0), new(1000, 0)) { Layer = "A-WALL" });
        drawing.Add(new LineEntity(new(0, 500), new(1000, 500)) { Layer = "E-LITE" });
        drawing.Add(new TextEntity(new(0, 0), 100, 0, "note") { Layer = "A-ANNO-TEXT" });
        return drawing;
    }

    [Fact]
    public void A_version_of_one_tab_compares_and_restores_only_that_tab()
    {
        var path = Path.Combine(folder, "house.dxf");
        var drawing = Sample();
        var saved = Versions.Save(drawing, path, "first", ["Electrical"], new DateTime(2026, 1, 1, 10, 0, 0));
        var listed = Assert.Single(Versions.List(path));
        Assert.Equal(("first", "Electrical"), (listed.Name, Assert.Single(listed.Tabs)));
        var version = Versions.Load(saved.File);
        Assert.True(Versions.Compare(drawing, version, saved.Tabs).Same);
        Assert.True(Versions.Compare(drawing, version, ["All"]).Same);

        var light = drawing.Entities.Single(e => e.Layer == "E-LITE");
        drawing.Replace(new LineEntity(new(0, 900), new(1000, 900)) { Id = light.Id, Layer = "E-LITE" });
        drawing.Add(new LineEntity(new(5, 5), new(9, 9)) { Layer = "A-WALL" });
        var difference = Versions.Compare(drawing, version, saved.Tabs);
        Assert.Equal((1, 1), (difference.Added.Count, difference.Removed.Count));

        Versions.Restore(drawing, version, saved.Tabs);
        Assert.Equal(500, drawing.Entities.OfType<LineEntity>().Single(l => l.Layer == "E-LITE").A.Y);
        // The wall added since is not the electrician's, so it stays.
        Assert.Equal(2, drawing.Entities.Count(e => e.Layer == "A-WALL"));
    }

    [Fact]
    public void What_is_drawn_on_the_concept_tab_stays_a_sketch()
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(["TAB Concept", "WALL 0,0 3000,0 "]);
        Assert.True(ok, string.Join("\n", output));
        var drawing = session.Drawing;
        Assert.All(drawing.Entities, e => Assert.Equal(Disciplines.SketchLayer, e.Layer));
        Assert.All(drawing.Entities, e => Assert.True(drawing.Visible(e)));
        drawing.Tab = "Working";
        Assert.All(drawing.Entities, e => Assert.False(drawing.Visible(e)));
        Assert.True(session.Script(["TAB All"]).Ok);
        Assert.False(Disciplines.Sketch(drawing.CurrentLayer));
    }
}
