using System.Text;
using Arto.Cad;
using Xunit;

namespace Arto.Cad.Tests;

public sealed class NomenclatureTests
{
    [Fact]
    public void Standard_layers_follow_the_guideline_fields()
    {
        foreach (var layer in LayerMap.Standard.Where(l => l.Name != "0"))
            Assert.Matches("^[A-Z](-[A-Z]{4}){1,3}$", layer.Name);
        Assert.Equal(LayerMap.Standard.Count, LayerMap.Standard.Select(l => l.Name).Distinct().Count());
    }

    [Fact]
    public void An_older_arto_drawing_opens_with_the_present_layer_names()
    {
        var drawing = Drawing.New();
        drawing.Layers.RemoveAll(l => l.Name is "S-LNTL" || l.Name == Levels.CentreLayer);
        drawing.SetLayer(new("S-LINT", 30, Visible: false));
        drawing.SetLayer(new("S-CENTRE", 8));
        drawing.Add(new WallEntity([new(0, 0), new(4000, 0)], false, 230, 0, "") { Layer = "A-WALL" });
        drawing.Add(new LineEntity(new(0, 0), new(900, 0)) { Layer = "S-LINT" });
        drawing.Blocks["MARK"] = new(default, [new LineEntity(new(0, 0), new(1, 0)) { Id = -1, Layer = "S-CENTRE" }]);
        drawing.CurrentLayer = "S-LINT";

        var opened = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(drawing))).Drawing;

        Assert.DoesNotContain(opened.Layers, l => l.Name is "S-LINT" or "S-CENTRE");
        Assert.False(opened.Layers.Single(l => l.Name == "S-LNTL").Visible);
        Assert.Equal("S-LNTL", opened.Entities.OfType<LineEntity>().Single().Layer);
        Assert.Equal(Levels.CentreLayer, opened.Blocks["MARK"].Entities.Single().Layer);
        Assert.Equal("S-LNTL", opened.CurrentLayer);
    }

    [Fact]
    public void A_door_drawn_to_its_own_width_has_its_size_in_the_schedule()
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(["WALL 0,0 6000,0", "DOOR D1 2000,0 1700,800"]);
        Assert.True(ok, string.Join("\n", output));
        var door = session.Drawing.Entities.OfType<InsertEntity>().Single();
        Standards.Set(session.Drawing, Standards.Door, Standards.Find(session.Drawing, Standards.Door, "D1")! with { Width = 700 });
        var row = Schedules.Of(session.Drawing, "Openings").Rows.Single();
        Assert.Equal("D1", door.Code);
        Assert.NotEqual("700", row[2]);
        Assert.Equal($"{int.Parse(row[2]) / 100} DS {int.Parse(row[3]) / 100}", row[7]);
    }

    [Theory]
    [InlineData("Double", 1200, 2000, "12 DT 20")]
    [InlineData("Swing", 900, 2100, "9 DS 21")]
    [InlineData("Swing", 750, 2100, "")]
    [InlineData("Sliding", 1800, 2100, "")]
    public void Hinged_doors_are_designated_by_is_4021(string kind, double width, double height, string expected) =>
        Assert.Equal(expected, Openings.Designation(kind, width, height));
}
