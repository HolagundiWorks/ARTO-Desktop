using System.Text.Json;
using Xunit;

namespace Arto.Cad.Tests;

public class ModelExportTests
{
    private static Drawing Room()
    {
        var session = new Session(Drawing.New());
        var (ok, said) = session.Script(["WALL T 230 0,0 6000,0 6000,4000 0,4000 C", "DOOR W 900 2000,0 2300,600", "WINDOW W 1200 4000,4000"]);
        Assert.True(ok, string.Join("\n", said));
        return session.Drawing;
    }

    [Fact]
    public void WallsDoorsAndWindowsAreWrittenInMetres()
    {
        using var made = JsonDocument.Parse(ModelExport.Json(Room(), "House"));
        var level = made.RootElement.GetProperty("levels")[0];
        var wall = level.GetProperty("walls")[0];
        Assert.Equal(4, wall.GetProperty("stretches").GetArrayLength());
        Assert.Equal(3.0, wall.GetProperty("height").GetDouble(), 3);
        var openings = level.GetProperty("openings").EnumerateArray().ToList();
        Assert.Equal(2, openings.Count);
        var door = openings.Single(o => !o.GetProperty("window").GetBoolean());
        Assert.Equal(0, door.GetProperty("sill").GetDouble());
        Assert.InRange(door.GetProperty("width").GetDouble(), 0.6, 1.5);
        Assert.True(openings.Single(o => o.GetProperty("window").GetBoolean()).GetProperty("sill").GetDouble() > 0);
    }

    [Fact]
    public void TheFileIsWrittenBesideTheDrawingOnlyWhenItChanges()
    {
        var folder = Directory.CreateTempSubdirectory("arto-model").FullName;
        try
        {
            var path = Path.Combine(folder, "House.dxf");
            Assert.Null(ModelExport.Write(Drawing.New(), path));
            var drawing = Room();
            Assert.Equal(Path.Combine(folder, "House-Model.json"), ModelExport.Write(drawing, path));
            Assert.Null(ModelExport.Write(drawing, path));
        }
        finally { Directory.Delete(folder, true); }
    }
}
