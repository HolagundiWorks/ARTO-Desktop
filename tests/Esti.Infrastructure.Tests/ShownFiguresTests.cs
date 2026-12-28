using Esti.Domain;
using Esti.Infrastructure.Reports;
using Xunit;

namespace Esti.Infrastructure.Tests;

public sealed class ShownFiguresTests
{
    [Theory]
    [InlineData("area", "12.5447", "17556.00")] // 12.54 m² at 1400
    [InlineData("volume", "3.9529", "5530.00")] // 3.95 m³ at 1400
    public void AmountIsTheShownQuantityTimesTheRate(string template, string measured, string amount)
    {
        var item = new DraftItem("item", "", "", "Room", template, null, null,
            [new("row", "Room", false, "1", measured, "", "", "", "")]) { Pricing = new(1400, "Test", 1, [], []) };
        var line = Assert.Single(EstimatePricing.Calculate(new(0, [item]), []).Lines);
        Assert.Equal(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), line.Amount);
    }

    [Fact]
    public void DirectVolumeIsNotPrintedAsALength()
    {
        var item = new DraftItem("item", "", "", "Slab", "volume", null, null,
            [new("row", "Slab", false, "2", "3.9529", "", "", "", "")]) { Pricing = new(100, "Test", 1, [], []) };
        var draft = new DraftEstimate(0, [item]);
        var report = ProjectReports.Estimate("Estimate", "DRAFT", EstimatePricing.Calculate(draft, []), true,
            new(new("P", "Test", "", ""), new("Estimate", EstimateType.Civil, ""), draft));
        var row = report.Tables.Single(table => table.Title == "Measurements").Rows[1];
        Assert.Equal("Slab (3.95 m³ each)", row.Cells[1].Text);
        Assert.Equal("", row.Cells[3].Text);
        Assert.Equal("7.91", row.Cells[6].Text);
    }

    [Fact]
    public void TonnesKeepTheirKilograms()
    {
        Assert.Equal(1.235m, MoneyRounding.Quantity(1.2345m, "t"));
        Assert.Equal(1.23m, MoneyRounding.Quantity(1.2345m, "kg"));
    }

    [Fact]
    public void ATypedRateUnitIsShownAsSquareOrCubicMetres()
    {
        var item = new DraftItem("item", "", "", "Slab", "volume", null, null,
            [new("row", "Slab", false, "1", "2", "", "", "", "")]) { Pricing = new(100, "Test", 1, [], []) { ManualUnit = "m3" } };
        Assert.Equal("m³", Assert.Single(EstimatePricing.Calculate(new(0, [item]), []).Lines).PricingUnit);
    }
}
