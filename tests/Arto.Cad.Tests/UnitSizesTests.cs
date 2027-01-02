using Xunit;

namespace Arto.Cad.Tests;

public class UnitSizesTests
{
    private static Session Project(bool imperial)
    {
        var session = new Session(Drawing.New());
        if (imperial) Assert.True(session.Script(["PROJECT project.system imperial"]).Ok);
        return session;
    }

    [Fact]
    public void Metric_and_imperial_sizes_are_the_same_trade_sizes()
    {
        foreach (var group in new[] { Standards.Column, Standards.Beam })
        {
            var metric = Standards.All(Project(false).Drawing, group);
            var imperial = Standards.All(Project(true).Drawing, group);
            Assert.Equal(metric.Select(t => t.Code), imperial.Select(t => t.Code));
            foreach (var (m, i) in metric.Zip(imperial))
            {
                // 230 mm is 9 inches and 380 mm is 15 in the trade; every other size is 25 mm to the inch.
                double Inches(double mm) => mm switch { 230 => 9, 380 => 15, _ => mm / 25 };
                Assert.Equal(Inches(m.Width) * 25.4, i.Width, 6);
                Assert.Equal(Inches(m.Height) * 25.4, i.Height, 6);
            }
        }
        Assert.Equal(Standards.Slabs(false).Select(t => t / 25), Standards.Slabs(true).Select(t => Math.Round(t / 25.4, 6)));
    }

    [Fact]
    public void A_size_says_whether_it_meets_the_code()
    {
        Assert.StartsWith("Meets", Standards.Basis(Standards.Column, 300, 450));
        Assert.StartsWith("Meets", Standards.Basis(Standards.Column, 12 * 25.4, 18 * 25.4));
        Assert.Contains("Under the 300 mm", Standards.Basis(Standards.Column, 230, 450));
        Assert.StartsWith("Meets", Standards.Basis(Standards.Beam, 230, 600));
        Assert.StartsWith("Outside", Standards.Basis(Standards.Beam, 150, 300));
        Assert.StartsWith("Outside", Standards.Basis(Standards.Beam, 230, 900));
        Assert.StartsWith("2 hours", Standards.Basis("slab", 125));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_block_is_drawn_at_the_sizes_of_the_projects_system(bool imperial)
    {
        // A symbol drawn to inch sizes keeps them in an imperial project, and has 25 mm for each in a metric one.
        var drawing = Project(imperial).Drawing;
        var name = Library.Names.First(n => n.EndsWith("in", StringComparison.Ordinal) && !Components.Replaces(n));
        var other = Project(!imperial).Drawing;
        double Width(Drawing d)
        {
            var block = Library.Add(d, name);
            var points = Geo.Flatten(new InsertEntity(block, default, 1, 1, 0).Curves(d)).ToList();
            return (points.Max(p => p.X) - points.Min(p => p.X)) * d.MetresPerUnit;
        }
        Assert.Equal(imperial ? 25.4 / 25 : 25 / 25.4, Width(drawing) / Width(other), 4);
        Assert.Equal(imperial, Library.Label(name, imperial).EndsWith("in", StringComparison.Ordinal));
    }

    [Fact]
    public void Slab_thickness_and_door_size_are_asked_for_and_kept()
    {
        var session = Project(false);
        var (ok, output) = session.Script(["SLAB Thickness 150 0,0 4000,3000", "WALL T 230 0,0 6000,0", "DOOR Size Pocket 800 3000,0 3000,500"]);
        Assert.True(ok, string.Join('\n', output));
        Assert.Equal(150, session.Drawing.Entities.OfType<ElementEntity>().Single().Size, 3);
        Assert.Contains(Standards.Defined(session.Drawing, Standards.Door), t => t is { Kind: "Pocket", Width: 800 });
        Assert.Single(session.Drawing.Entities.OfType<InsertEntity>(), i => i.Layer == "A-DOOR");
    }

    [Fact]
    public void Matched_layers_go_straight_to_the_standard_ones_and_the_rest_stay_sketch()
    {
        var other = new Drawing { Units = "mm" };
        foreach (var layer in new[] { "OUTER", "MISC" })
        {
            other.SetLayer(new(layer, 7));
            other.Add(new LineEntity(new(0, 0), new(1000, 0)) { Layer = layer });
        }
        var drawing = Drawing.New();
        drawing.Tab = "Concept";
        drawing.ImportAsConcept(other, new Dictionary<string, string> { ["outer"] = "A-WALL" });
        Assert.Equal([("A-WALL", "OUTER"), (Disciplines.SketchLayer, "MISC")], drawing.Entities.Select(e => (e.Layer, e.Source)));
        Assert.Throws<ArgumentException>(() => drawing.ImportAsConcept(other, new Dictionary<string, string> { ["MISC"] = "NOWHERE" }));
    }

    [Fact]
    public void Door_and_window_plans_are_components_and_their_elevations_stay_blocks()
    {
        Assert.All(Library.Names.Where(n => n.StartsWith("DOOR-", StringComparison.Ordinal)), n => Assert.True(Components.Replaces(n)));
        Assert.Contains(Library.Names, n => n.StartsWith("WIND-", StringComparison.Ordinal) && !Components.Replaces(n));
        Assert.DoesNotContain(Library.Names, n => n.StartsWith("FURN-", StringComparison.Ordinal) && Components.Replaces(n));
        Assert.All(Components.Kinds, k => Assert.NotEmpty(Components.Preview(k.Group, k.Kind, 48)));
    }
}
