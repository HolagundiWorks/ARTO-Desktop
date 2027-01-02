using Xunit;

namespace Arto.Cad.Tests;

public class ImportTests
{
    [Fact]
    public void A_drawing_in_metres_comes_in_as_one_block_at_its_place_and_size()
    {
        var other = Drawing.New();
        other.Units = "m";
        other.Add(new LineEntity(new(2, 1), new(5, 1)));
        other.Add(new LineEntity(new(2, 1), new(2, 3)));
        var drawing = Drawing.New();

        var name = drawing.ImportAsBlock(other, "site plan.v2");

        Assert.Equal("SITE_PLAN_V2", name);
        var insert = Assert.IsType<InsertEntity>(Assert.Single(drawing.Entities));
        Assert.Equal(new Pt(2000, 1000), insert.At);
        var (min, max) = drawing.Extent()!.Value;
        Assert.Equal(new Pt(2000, 1000), min);
        Assert.Equal(new Pt(5000, 3000), max);
        Assert.Equal("SITE_PLAN_V2_2", drawing.ImportAsBlock(other, "site plan.v2"));
    }

    [Fact]
    public void A_file_without_units_is_said_to_have_none()
    {
        var drawing = Drawing.New();
        drawing.Add(new LineEntity(new(0, 0), new(1, 1)));
        var bytes = System.Text.Encoding.UTF8.GetBytes(Dxf.Write(drawing));
        Assert.True(Dxf.Read(bytes).UnitsGiven);
        var text = System.Text.Encoding.UTF8.GetString(bytes).Replace("$INSUNITS", "$NOTHING");
        Assert.False(Dxf.Read(System.Text.Encoding.UTF8.GetBytes(text)).UnitsGiven);
    }
}

public class ImportScaleTests
{
    [Theory]
    [InlineData("m", 1000)]
    [InlineData("mm", 1)]
    public void A_scaled_block_comes_in_at_the_size_it_has_in_its_file(string units, double factor)
    {
        var other = Drawing.New();
        other.Units = units;
        other.Blocks["LEAF"] = new(default, [new LineEntity(new(0, 0), new(1, 0)) { Id = -1 }]);
        // A block inside a block, both stretched, as CAD files have them.
        other.Blocks["PAIR"] = new(default, [new InsertEntity("LEAF", new(1, 0), 3, 3) { Id = -1 }]);
        other.Add(new InsertEntity("LEAF", new(2, 0), 0.5, 0.5));
        other.Add(new InsertEntity("PAIR", new(10, 0), 2, 2));
        var expected = other.Extent()!.Value;

        foreach (var whole in new[] { false, true })
        {
            var drawing = Drawing.New();
            if (whole) drawing.ImportAsBlock(other, "all");
            else drawing.Import(other);
            var (min, max) = drawing.Extent()!.Value;
            Assert.Equal(expected.Min.X * factor, min.X, 6);
            Assert.Equal(expected.Max.X * factor, max.X, 6);
        }
    }
}
