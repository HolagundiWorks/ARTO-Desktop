using System.Text;
using Xunit;

namespace Arto.Cad.Tests;

public class EllipseTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    private static void Near(Pt expected, Pt actual) => Assert.True(expected.DistanceTo(actual) < 1e-6, $"{actual} is not {expected}");

    [Fact]
    public void Both_ways_of_drawing_an_ellipse_give_the_same_one()
    {
        var session = Run("ELLIPSE -2000,0 2000,0 1000", "EL C 0,0 2000,0 1000");
        var (a, b) = ((EllipseEntity)session.Drawing.Entities[0], (EllipseEntity)session.Drawing.Entities[1]);
        Assert.Equal(a.Center, b.Center);
        Assert.Equal(a.Major, b.Major);
        Assert.Equal(0.5, a.Ratio);
        // Its area in the takeoff is exact.
        Assert.Equal(Math.PI * 2000 * 1000, Takeoff.Measure(session.Drawing, a, "Area").Value, 3);
    }

    [Fact]
    public void An_ellipse_is_saved_and_read_back_as_an_ellipse()
    {
        var session = Run("ELLIPSE C 100,200 1100,200 300");
        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing)));
        Assert.Equal(0, read.Skipped);
        var ellipse = Assert.IsType<EllipseEntity>(Assert.Single(read.Drawing.Entities));
        Near(new(100, 200), ellipse.Center);
        Near(new(1000, 0), ellipse.Major);
        Assert.Equal(0.3, ellipse.Ratio, 9);
    }

    [Fact]
    public void Another_programs_elliptical_arc_keeps_its_ends_when_mirrored()
    {
        var dxf = "0\nSECTION\n2\nENTITIES\n0\nELLIPSE\n8\n0\n10\n0\n20\n0\n11\n100\n21\n0\n40\n0.5\n41\n0\n42\n1.5707963267948966\n0\nENDSEC\n0\nEOF\n";
        var arc = Assert.IsType<EllipseEntity>(Assert.Single(Dxf.Read(Encoding.UTF8.GetBytes(dxf)).Drawing.Entities));
        Near(new(100, 0), arc.At(arc.From));
        Near(new(0, 50), arc.At(arc.From + arc.Sweep));
        var mirrored = (EllipseEntity)arc.Apply(Xf.Mirror(default, new(0, 1)));
        Near(new(0, 50), mirrored.At(mirrored.From));
        Near(new(-100, 0), mirrored.At(mirrored.From + mirrored.Sweep));
    }
}
