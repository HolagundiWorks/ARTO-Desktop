using Xunit;

namespace Arto.Cad.Tests;

public class ElementTests
{
    [Fact]
    public void Building_parts_are_drawn_measured_and_kept_in_the_file()
    {
        var s = new Session(Drawing.New());
        var (ok, output) = s.Script(
        [
            "SLAB 0,0 4000,3000", "FLOOROPENING 100,100 900,900", "SHAFT 1000,100 1900,900", "DUCT 2000,100 2400,500",
            "ROOF 0,5000 4000,8000 1:50 2000,4000", "RAMP 450 12 0,-3000 5000,-3000", "RAILING 0,-5000 3000,-5000 ",
            "COUNTER 600 0,-7000 3000,-7000 ", "CABINET Base 0,-9000 1000,-9000 600,600,450", "PARKING 3 10000,0 20000,0",
            "PARAPET 0,10000 4000,10000 ", "COMPOUNDWALL 0,12000 9000,12000 ", "GATE 4500,12000 ", "PLOTLINE 0,0 30000,30000"
        ]);
        Assert.True(ok, string.Join('\n', output));
        var parts = s.Drawing.Entities.OfType<ElementEntity>().ToList();
        Assert.Equal(12e6, parts[0].Area, 1);
        Assert.Equal(5400, parts.Single(p => p.Element == ElementEntity.Ramp).Length, 6);
        Assert.Equal(["BU 600", "BU 600", "BU 450"], parts.Where(p => p.Element == ElementEntity.Cabinet).Select(p => p.Note));
        Assert.Equal(["P1", "P2", "P3"], parts.Where(p => p.Element == ElementEntity.Parking).Select(p => p.Note));
        Assert.Equal(["PW", "CW"], s.Drawing.Entities.OfType<WallEntity>().Select(w => w.Type));
        Assert.Equal("G1", s.Drawing.Entities.OfType<InsertEntity>().Single().Code);
        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(s.Drawing))).Drawing;
        Assert.Equal(parts.Select(p => (p.Element, p.Note, p.Points.Count)),
            read.Entities.OfType<ElementEntity>().Select(p => (p.Element, p.Note, p.Points.Count)));
    }
}
