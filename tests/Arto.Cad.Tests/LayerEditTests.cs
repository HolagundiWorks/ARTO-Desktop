using Xunit;

namespace Arto.Cad.Tests;

public class LayerEditTests
{
    [Fact]
    public void Renaming_a_layer_takes_its_objects_and_a_used_layer_is_not_deleted()
    {
        var session = new Session(Drawing.New());
        session.Script(["LINE 0,0 100,0"]);
        var drawing = session.Drawing;
        var on = drawing.Entities[0].Layer;
        drawing.RenameLayer(on, "walls new");
        Assert.Equal("WALLS NEW", drawing.Entities[0].Layer);
        Assert.Equal("WALLS NEW", drawing.CurrentLayer);
        Assert.DoesNotContain(drawing.Layers, l => l.Name == on);

        drawing.AddLayer("spare");
        Assert.Throws<InvalidOperationException>(() => drawing.RemoveLayer("WALLS NEW"));
        Assert.Throws<InvalidOperationException>(() => drawing.RemoveLayer("SPARE"));
        Assert.Throws<InvalidOperationException>(() => drawing.RenameLayer("0", "X"));
        Assert.Throws<InvalidOperationException>(() => drawing.RenameLayer("SPARE", "walls new"));
        drawing.AddLayer("walls new");
        drawing.RemoveLayer("SPARE");
        Assert.DoesNotContain(drawing.Layers, l => l.Name == "SPARE");
    }
}
