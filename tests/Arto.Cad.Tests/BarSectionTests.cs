using Xunit;
using System.Text;

namespace Arto.Cad.Tests;

public class BarSectionTests
{
    [Fact]
    public void CircularSectionKeepsBarsInsideTie()
    {
        var r=new Rebar("C","Column",400,30,
            [new BarLayer("Perimeter","A","Fe500",20,10),new BarLayer("Link","B","Fe500",10,1)]) { Round=true };
        var parts=r.Geometry(400,400).ToArray();
        Assert.Equal(2,parts.OfType<PolyEntity>().Count());
        var bars=parts.OfType<CircleEntity>().ToArray();
        Assert.Equal(10,bars.Length);
        Assert.All(bars,b=>Assert.Equal(150d,Math.Sqrt(Math.Pow(b.Center.X-200,2)+Math.Pow(b.Center.Y-200,2)),6));
    }
    [Fact]
    public void PropertiesSurviveDxfAndFeedTakeoff()
    {
        var s=new Session(Drawing.New());
        Assert.True(s.Script(["BEAM 0,0 4000,0 "]).Ok);
        var d=s.Drawing;
        var id=d.Entities.OfType<PolyEntity>().First().Id;
        void Set(string field,string value)=>s.Change(x=>Properties.Of(x,[id]).Items.Single(p=>p.Label==field).Set!(x,value));
        Set("Section mark","B1");
        Set("Section depth (mm)","450");
        Set("Clear cover (mm)","25");
        Set("Bar layers","1");
        Set("L1 Mark","M1");
        Set("L1 Grade","Fe500");
        Set("L1 Diameter (mm)","16");
        Set("L1 Count","3");
        Set("L1 Approved cut (mm)","4150");
        var loaded=Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(d))).Drawing;
        var row=Assert.Single(Takeoff.Counted(loaded),r=>r.Inputs.StartsWith("BBS1|",StringComparison.Ordinal));
        Assert.Contains("|M1|Fe500|16|",row.Inputs);
        var result=s.Script(["BARSECTION 0,0 6000,0"]);
        Assert.True(result.Ok,string.Join(" ",result.Output));
        Assert.Equal(3,d.Entities.OfType<CircleEntity>().Count());
        foreach(var item in Schedules.Table(d,StructureSchedules.Bars(d),new Pt(15000,10000),"0","Bars")) d.Add(item);
        Set("L1 Count","4");
        Assert.Contains(d.Entities.OfType<TextEntity>(),e=>e.Text=="16.6");
        Assert.Equal(4,d.Entities.OfType<CircleEntity>().Count());
        Assert.Equal("4",StructureSchedules.Bars(d).Rows[0][5]);
        var reopened=Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(d))).Drawing;
        var beam=reopened.Entities.Single(e=>e.Reinforcement!=null);
        Properties.Of(reopened,[beam.Id]).Items.Single(x=>x.Label=="L1 Count").Set!(reopened,"5");
        Assert.Equal(5,reopened.Entities.OfType<CircleEntity>().Count());
        Assert.Equal(2,reopened.Entities.OfType<TextEntity>().Count(e=>e.Text.Contains("5Y16",StringComparison.Ordinal)));
        Assert.Contains("|5|4150|",Takeoff.Counted(reopened).Single(x=>x.Mark.StartsWith("Steel ",StringComparison.Ordinal)).Inputs);
        reopened.Remove([beam.Id]);
        Assert.DoesNotContain(reopened.Entities,e=>e.Layer=="S-DETAIL");
    }

    [Fact]
    public void FootingProfilesTrackSectionAndSpacing()
    {
        foreach(var family in Rebar.Foundations)
        {
            var drawing=Drawing.New();
            var bars=new Rebar("F1",family,450,40,[new BarLayer("Bottom","A","Fe500",12,4,0,150)
                {BySpacing=true,CutBasis="Width",Role="Parallel to L"}]) {Base=200,Head=500,Offset=100};
            var member=drawing.Add(Placing.Rectangle(new(0,0),new(1,0),1600,1200) with {Layer="S-FNDN",Reinforcement=bars});
            var (w,h,_)=bars.Resolved(drawing,member).Size(drawing,member);
            var resolved=bars.Resolved(drawing,member);
            Assert.Equal(1520,resolved.Layers[0].Cut);
            Assert.Equal(12,resolved.Layers[0].Count);
            Assert.Equal(12,resolved.Geometry(w,h).OfType<CircleEntity>().Count());
            Assert.Contains(family,StructureSchedules.Bars(drawing).Rows[0][1]);
        }
    }
}
