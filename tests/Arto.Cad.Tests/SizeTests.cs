using Arto.Cad;
using Xunit;

namespace Arto.Cad.Tests;

public sealed class SizeTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("arto-size-").FullName;

    public void Dispose() => Directory.Delete(directory, true);

    private static Session Hatched(int hatches)
    {
        var session = new Session(Drawing.New());
        session.Script(["RECTANG 0,0 20000,15000"]);
        for (var i = 0; i < hatches; i++) session.Script(["HATCH BRICK 75 10000,7000"]);
        return session;
    }

    [Fact]
    public void A_heavily_hatched_drawing_saves_and_opens_again()
    {
        var file = Path.Combine(directory, "heavy.dxf");
        var drawing = Hatched(40).Drawing;
        Dxf.Save(drawing, file);
        Assert.Equal(drawing.Entities.Count, Dxf.Read(File.ReadAllBytes(file)).Drawing.Entities.Count);
    }

    [Fact]
    public void A_drawing_too_large_to_open_again_is_not_saved_over_the_file()
    {
        var file = Path.Combine(directory, "kept.dxf");
        File.WriteAllText(file, "earlier");
        Assert.Throws<IOException>(() => Dxf.Save(Hatched(140).Drawing, file));
        Assert.Equal("earlier", File.ReadAllText(file));
    }
}
