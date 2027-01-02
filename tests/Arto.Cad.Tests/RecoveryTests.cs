using Xunit;

namespace Arto.Cad.Tests;

public class RecoveryTests
{
    [Fact]
    public void Work_left_by_a_closed_window_is_offered_and_an_open_window_is_not()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var session = new Session(Drawing.New());
            Assert.True(session.Script(["LINE 0,0 1000,0"]).Ok);
            var lost = new Recovery(folder);
            lost.Keep(session.Drawing);
            using var next = new Recovery(folder);
            Assert.Null(next.Left());

            lost.Dispose();
            var copy = next.Left();
            Assert.NotNull(copy);
            Assert.Single(Dxf.Read(File.ReadAllBytes(copy)).Drawing.Entities);
            Recovery.Delete(copy);
            Assert.Null(next.Left());
        }
        finally { Directory.Delete(folder, true); }
    }
}
