using Esti.Domain;
using Esti.Infrastructure.Reports;
using Xunit;

namespace Esti.Infrastructure.Tests;

public class ProjectSteelTests
{
    private static readonly ProjectSteel Settings=new(12000,60,"Threaded",100);
    private static readonly SteelRun First=new("B1","A","Fe500",16,1.58m,2,7000,0,0,0,0,"Top");

    [Fact]
    public void OffcutsCrossMembersButNeverGradesOrDiameters()
    {
        var marks=new[]{First,First with {Member="C1",Mark="B",LengthMm=5000},
            First with {Grade="Fe415",LengthMm=5000},First with {Diameter=12,KgPerM=.89m,LengthMm=5000}};
        var (lap,coupled)=Settings.Plan(marks);
        Assert.Equal(4,lap.Bars.Count);
        Assert.Equal(4,coupled.Bars.Count);
        Assert.Equal(2,lap.Bars.Count(b=>b.RemainingMm==0 && b.Cuts.Count==2));
        foreach(var bar in lap.Bars)
        {
            Assert.Equal(12000,bar.RemainingMm+bar.Cuts.Sum(c=>c.Count*c.LengthMm));
            Assert.All(bar.Cuts,c=>Assert.Equal((bar.Grade,bar.Diameter),(marks[c.Index].Grade.ToUpperInvariant(),marks[c.Index].Diameter)));
        }
        for(int i=0;i<marks.Length;i++)
            Assert.Equal(marks[i].Count,lap.Bars.SelectMany(b=>b.Cuts).Where(c=>c.Index==i).Sum(c=>c.Count));
    }

    [Fact]
    public void SpliceAmountsAndReport()
    {
        var run=First with {LengthMm=12600,IncludedMm=600,Joints=1,LapMm=600};
        var (lap,coupled)=Settings.Plan([run]);
        Assert.Equal(4,lap.Bars.Count);
        Assert.Equal(2,coupled.Bars.Count);
        Assert.Equal(200,coupled.JointCost);
        Assert.Equal(0,coupled.WasteKg);
        var report=ProjectReports.CuttingPlan("Example",[run],Settings,"Test");
        Assert.Equal(lap.Total-coupled.Total,report.Tables[0].Rows[^1].Cells[^1].Number);
        Assert.Equal(2,report.Tables[^1].Rows.Count);
    }

    [Fact]
    public void IncompatibleOrMissingDataFails()
    {
        Assert.Throws<ArgumentException>(()=>Settings.Plan([First,First with {KgPerM=1}]));
        Assert.Throws<ArgumentException>(()=>Settings.Plan([First with {Grade="Unspecified"}]));
        Assert.Throws<ArgumentException>(()=>Settings.Plan([First with {LengthMm=12001}]));
    }

    [Theory]
    [InlineData("weight")]
    [InlineData("steel")]
    public void BillUsesScheduledMassAndKeepsSection(string template)
    {
        var mark=First with {Diagram="P0,0 100,0 100,200"};
        var row=mark.Measurement(template,"Beam");
        var result=MeasurementCalculator.Calculate(new DraftItem("s","","","Steel",template,null,null,[row]));
        Assert.Equal(22.12m,result.Rows[row.Id].Quantity);
        Assert.Contains(mark.Diagram,row.Notes);
    }

    [Fact]
    public void DraftCarriesSectionAndRetainsRateKeyAcrossMembers()
    {
        const string notes="BBS1|GF / B1|A|Fe500|16|1.58|2|7000|0|0|0|0|Beam 230x450 mm|P0,0 230,0 230,450 0,450/C28,28,8 · Drawing units mm; counted from the drawing";
        var run=Assert.Single(SteelRun.Drawing("Plan",notes));
        Assert.Contains("C28,28,8",run.Diagram);
        Assert.Equal(7000,run.LengthMm);
        var first=DraftSorMapping.Identify("Steel Fe500 D16 GF B1 A","weight",notes,DrawingStandards.Empty);
        var second=DraftSorMapping.Identify("Steel Fe500 D16 GF C1 B","weight",notes.Replace("B1","C1"),DrawingStandards.Empty);
        Assert.Equal(first.Key,second.Key);
    }
}
