using Esti.Domain;
using Xunit;

namespace Esti.Infrastructure.Tests;

public sealed class DraftSorMappingTests
{
    [Fact]
    public void A_quantity_change_reuses_the_mapping_but_a_type_or_unit_change_requires_review()
    {
        var door = new StandardType("D1", "Swing", 900, 2100, 0, "");
        DrawingStandards Standards(StandardType t) => DrawingStandards.Empty with
        {
            Types = new Dictionary<string, IReadOnlyList<StandardType>> { ["door"] = [t] }
        };
        var mark = "Door D1 900 x 2100";
        var type = DraftSorMapping.Identify(mark, "count", "counted from the drawing", Standards(door));
        Assert.Equal(1.89m, DraftSorMapping.Conversion(type, "m2")!.Value.Factor);
        Assert.Null(DraftSorMapping.Conversion(type, "kg"));
        Assert.NotEqual(type.Key, DraftSorMapping.Identify(mark, "count", "counted from the drawing", Standards(door with { Kind = "Sliding" })).Key);
        Assert.NotEqual(type.Key, DraftSorMapping.Identify(mark, "area", "counted from the drawing", Standards(door)).Key);
        var work = new WorkDefinition("door", 1, "Swing door", "m2", "Works", "Test", "Synthetic", "", "") { Rate = "10", Currency = "INR" };
        var profile = new ProjectProfile
        {
            SpecificationsFrozenAt = DateTimeOffset.UtcNow,
            Specifications = [new("door-source", "D1", "Swing door", "m2", "Synthetic", "Openings", []) { CatalogueWork = work with { Code = "D1" } }],
            DraftSorMappings = new Dictionary<string,string> { [type.Key] = "door-source" }
        };
        var row = new MeasurementRow("r", mark, false, "2", "", "", "", "", "");
        var input = new DraftSorMeasure(type, "Ground", row, 2m);
        decimal? Total(decimal quantity) => EstimatePricing.Calculate(DraftSorMapping.Build(profile, [input with { Quantity = quantity }]), [work]).Total;
        Assert.Equal(37.80m, Total(2));
        Assert.Equal(56.70m, Total(3));
        Assert.Throws<InvalidOperationException>(() => DraftSorMapping.Build(profile, [input with { Type = type with { Key = "new type" } }]));
    }
}
