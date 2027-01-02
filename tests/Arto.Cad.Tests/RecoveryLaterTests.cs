using Xunit;

namespace Arto.Cad.Tests;

public sealed class RecoveryLaterTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("recovery").FullName;
    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public async Task A_copy_written_later_is_of_the_drawing_as_it_was_and_clearing_wins()
    {
        var drawing = Drawing.New();
        drawing.Add(new LineEntity(new(0, 0), new(1000, 0)));
        using var recovery = new Recovery(folder);
        var writing = recovery.KeepLater(drawing);
        drawing.Add(new LineEntity(new(0, 500), new(1000, 500)));
        await writing;
        var copy = Assert.Single(Directory.GetFiles(folder, "*.dxf"));
        Assert.Single(Dxf.Read(File.ReadAllBytes(copy)).Drawing.Entities);

        // Saving clears the copy, whether the write it overtakes has run or not.
        for (var i = 0; i < 20; i++)
        {
            var late = recovery.KeepLater(drawing);
            recovery.Clear();
            await late;
            Assert.Empty(Directory.GetFiles(folder, "*.dxf"));
        }
    }
}
