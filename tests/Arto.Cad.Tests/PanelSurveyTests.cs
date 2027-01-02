using Xunit;

namespace Arto.Cad.Tests;

public class PanelSurveyTests
{
    [Fact]
    public void ReviewedPanelSurvivesDxfAndDuplicatesAreRejected()
    {
        var d=Drawing.New();
        Pt[] corners=[new(0,0),new(4000,0),new(4000,3000),new(0,3000)];
        for(int i=0;i<4;i++) d.Add(new LineEntity(corners[i],corners[(i+1)%4]){Layer="FRAME"});
        d.Add(new MTextEntity(new(1000,1000),10,0,100,"P1"));
        var s=new Session(d);
        void Apply(string answer)
        {
            foreach(var word in new[]{"PANELTAKEOFF","FRAME","Fe500/20,P1/150/10/150/200",answer}) s.Submit(word);
        }
        Apply("No");
        Assert.Empty(s.Drawing.Entities.OfType<ElementEntity>());
        Apply("Yes");
        var rows=Takeoff.Sheet(Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(s.Drawing))).Drawing,"Test").Rows;
        Assert.Contains(rows,r=>r.Mark=="Slabs concrete" && r.Quantity==1.8m);
        Assert.Contains(rows,r=>r.Mark=="Slabs shuttering" && r.Quantity==12m);
        Assert.Equal(2,rows.Count(r=>r.Inputs.StartsWith("BBS1|")));
        Apply("Yes");
        Assert.Single(s.Drawing.Entities.OfType<ElementEntity>());
    }
}
