using System.Text;
using Xunit;

namespace Arto.Cad.Tests;

public class LibraryTests
{
    [Fact]
    public void Every_symbol_loads_with_a_size_a_person_would_recognise()
    {
        Assert.Equal(403, Library.Names.Count);
        var drawing = Drawing.New();
        foreach (var name in Library.Names)
        {
            var block = Library.Load(drawing, name);
            var points = block.Entities.SelectMany(e => Geo.Flatten(e.Curves(drawing))).ToList();
            var size = Math.Max(points.Max(p => p.X) - points.Min(p => p.X), points.Max(p => p.Y) - points.Min(p => p.Y));
            Assert.True(size is > 20 and < 20000, $"{name} is {size} mm");
            Assert.Contains(Library.Group(name), Library.Groups.Keys);
        }
    }

    [Fact]
    public void Symbols_of_a_kind_are_one_dynamic_block_to_choose_from()
    {
        var session = new Session(Drawing.New());
        Assert.True(session.Script(["LIBRARY DOOR-Swing30in 0,0", ""]).Ok);
        var drawing = session.Drawing;
        var door = Assert.IsType<InsertEntity>(drawing.Entities.Single());
        Assert.Equal("DOOR-Swing~30in", door.Block);
        Assert.Equal(Library.Members("DOOR-Swing").Count, DynamicBlocks.Family(drawing, "DOOR-Swing").Count());
        var (ok, output) = session.Script([$"BSTATE #{door.Id}  36in"]);
        Assert.True(ok, string.Join('\n', output));
        Assert.Equal("DOOR-Swing~36in", ((InsertEntity)drawing.Find(door.Id)!).Block);
        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(drawing))).Drawing;
        Assert.Equal("DOOR-Swing~36in", read.Entities.OfType<InsertEntity>().Single().Block);
    }

    [Fact]
    public void Every_symbol_has_a_preview_with_ink_on_it()
    {
        foreach (var name in Library.Names)
        {
            using var picture = SkiaSharp.SKBitmap.Decode(Library.Preview(name, 64));
            Assert.Equal(64, picture.Width);
            Assert.True(picture.Pixels.Any(p => p.Red < 160), name);
        }
    }

    [Fact]
    public void A_symbol_is_placed_by_name_turned_and_kept_in_the_drawing()
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(["LIBRARY Sofa3 R 90 1000,2000 5000,2000"]);
        Assert.True(ok, string.Join('\n', output));
        Assert.Equal(2, session.Drawing.Entities.Count);
        var sofa = Assert.IsType<InsertEntity>(session.Drawing.Entities[0]);
        Assert.Equal(("FURN-Sofa~Sofa 3", "A-FURN"), (sofa.Block, sofa.Layer));
        var points = Geo.Flatten(sofa.Curves(session.Drawing)).ToList();
        // Turned a quarter, the long side runs up the sheet, centred on the point.
        Assert.InRange(points.Max(p => p.Y) - points.Min(p => p.Y), 2000, 2400);
        Assert.InRange((points.Max(p => p.X) + points.Min(p => p.X)) / 2, 995, 1005);
        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing)));
        Assert.Equal(0, read.Skipped);
        Assert.Contains("FURN-Sofa~Sofa 3", read.Drawing.Blocks.Keys);
    }

    [Fact]
    public void Sizes_follow_the_drawing_units_and_an_unknown_name_is_refused()
    {
        var metres = Drawing.New();
        metres.Units = "m";
        var bed = Library.Load(metres, "FURN-DoubleBed").Entities.SelectMany(e => Geo.Flatten(e.Curves(metres))).ToList();
        Assert.InRange(bed.Max(p => p.Y) - bed.Min(p => p.Y), 1.8, 2.3);
        var session = new Session(metres);
        Assert.False(session.Script(["LIBRARY Piano 0,0"]).Ok);
        Assert.Empty(session.Drawing.Entities);
    }
}
