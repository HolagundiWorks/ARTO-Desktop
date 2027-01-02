using System.Text;
using Xunit;

namespace Arto.Cad.Tests;

public sealed class LimitTests
{
    [Theory]
    [InlineData("LINE 0,0 1000,0", "SCALE ALL  0,0 1e11")]
    [InlineData("CIRCLE 0,0 100", "ARRAY ALL  Rectangular 1 100 1 999999999999")]
    [InlineData("LINE 0,0 900000000000,0", "COPY ALL  0,0 900000000000,0 ")]
    // A counter as deep as this is drawn further out than any of its own numbers.
    [InlineData("LINE 0,0 1000,0", "COUNTER 900000000000 900000000000,-900000000000 -900000000000,-900000000000 ")]
    public void What_could_not_be_opened_again_is_refused_whole(string first, string second)
    {
        var session = new Session(Drawing.New());
        Assert.True(session.Script([first]).Ok);
        var objects = session.Drawing.Entities.Count;
        var (ok, output) = session.Script([second]);
        Assert.False(ok);
        Assert.Contains(output, line => line.Contains("too large"));
        Assert.Equal(objects, session.Drawing.Entities.Count);
        Assert.Equal(objects, Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing))).Drawing.Entities.Count);
    }
}
