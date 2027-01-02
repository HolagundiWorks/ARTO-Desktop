using System.Text;
using Xunit;

namespace Arto.Cad.Tests;

public class LayerMapTests
{
    private static Session Foreign()
    {
        var session = new Session(new Drawing());
        foreach (var name in new[] { "0", "AR_WALLS", "Doors", "XYZ" }) session.Drawing.SetLayer(new(name, 7));
        session.Drawing.Add(new LineEntity(default, new(1000, 0)) { Layer = "AR_WALLS" });
        session.Drawing.Add(new LineEntity(default, new(0, 900)) { Layer = "Doors" });
        session.Drawing.Add(new LineEntity(default, new(5, 5)) { Layer = "XYZ" });
        return session;
    }

    [Theory]
    [InlineData("AR_WALLS", "A-WALL")]
    [InlineData("WALL-HATCH", "A-ANNO-PATT")]
    [InlineData("windows", "A-GLAZ")]
    [InlineData("FURNITURE", "A-FURN")]
    [InlineData("WINDING", null)]
    [InlineData("XYZ", null)]
    public void A_name_suggests_a_standard_layer(string name, string? expected) => Assert.Equal(expected, LayerMap.Suggest(name));

    [Fact]
    public void Suggesting_changes_nothing_and_applying_moves_and_remembers()
    {
        var session = Foreign();
        Assert.True(session.Script(["LAYMAP Suggest"]).Ok);
        Assert.Equal("AR_WALLS", session.Drawing.Entities[0].Layer);
        var (ok, output) = session.Script(["LAYMAP Auto"]);
        Assert.True(ok, string.Join('\n', output));
        Assert.Equal(["A-WALL", "A-DOOR", "XYZ"], session.Drawing.Entities.Select(e => e.Layer));
        Assert.DoesNotContain(session.Drawing.Layers, l => l.Name is "AR_WALLS" or "Doors");
        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing))).Drawing;
        Assert.Equal(["AR_WALLS", "Doors", ""], read.Entities.Select(e => e.Source));
        Assert.True(session.Undo());
        Assert.Equal("AR_WALLS", session.Drawing.Entities[0].Layer);
    }

    [Fact]
    public void One_layer_can_be_mapped_by_hand_but_only_to_a_standard_one()
    {
        var session = Foreign();
        Assert.False(session.Script(["LAYMAP Map XYZ MY-LAYER"]).Ok);
        Assert.False(session.Script(["LAYMAP Map 0 A-WALL"]).Ok);
        Assert.True(session.Script(["LAYMAP Map XYZ A-FURN"]).Ok);
        Assert.Equal("A-FURN", session.Drawing.Entities[2].Layer);
    }

    [Fact]
    public void Objects_on_a_locked_layer_stay()
    {
        var session = Foreign();
        session.Drawing.SetLayer(new("AR_WALLS", 7, Locked: true));
        Assert.Equal((1, 1), LayerMap.Apply(session.Drawing, new Dictionary<string, string> { ["AR_WALLS"] = "A-WALL", ["Doors"] = "A-DOOR" }));
        Assert.Equal("AR_WALLS", session.Drawing.Entities[0].Layer);
    }
}
