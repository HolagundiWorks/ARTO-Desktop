using Esti.Domain;
using Esti.Infrastructure.Reports;
using Xunit;

namespace Esti.Infrastructure.Tests;

public class SteelComparisonTests
{
    private static readonly ReinforcementQuantity Bar = new("a", new("id", "T1", "Fe500", 12, "Straight", 12, 2, 1), 2, 24, 24, "Fixture");
    private static readonly SteelComparison Settings = new(12, 1, 0, 0.6m, "Threaded", 0, 60, 100);

    [Fact]
    public void StockAndInstalledCost()
    {
        var (a,b) = Settings.Calculate(Bar);
        Assert.Equal((4L,6.3m,4L,22.8m,47.5m,2880m), (a.Pieces,a.PieceLength,a.StockBars,a.Offcut,a.WastePercent,a.Total));
        Assert.Equal((2L,24m,0m,1640m), (b.StockBars,b.PurchasedMass,b.Offcut,b.Total));
        var revised = (Settings with { IncludedLap = .6m, CouplerAdjustment = -.1m }).Calculate(Bar);
        Assert.Equal(24m, revised.Lapped.CutMass);
        Assert.Equal(22.6m, revised.Coupled.CutLength);
    }

    [Fact]
    public void RejectImpossibleCuts()
    {
        foreach (var invalid in new[]{ Settings with { StockLength = 6 }, Settings with { IncludedLap = 12 },
            Settings with { JointsPerBar = -1 }, Settings with { RatePerJoint = -1 }, Settings with { CouplerAdjustment = -12 } })
            Assert.Throws<ArgumentException>(() => invalid.Calculate(Bar));
    }

    [Theory]
    [InlineData(".pdf")]
    [InlineData(".xlsx")]
    public void ExportComparison(string extension)
    {
        var report = ProjectReports.Steel("Beam", [Bar], Bar, Settings);
        Assert.Equal(1240m, report.Tables[1].Rows[^1].Cells[3].Number);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + extension);
        try
        {
            ReportWriter.Write(path, report);
            Assert.True(new FileInfo(path).Length > 1000);
        }
        finally { File.Delete(path); }
    }
}
