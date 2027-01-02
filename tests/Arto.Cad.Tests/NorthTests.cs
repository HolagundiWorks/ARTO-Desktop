using Xunit;

namespace Arto.Cad.Tests;

public class NorthTests
{
    [Fact]
    public void North_is_typed_or_picked_kept_in_the_file_and_followed_by_the_north_symbol()
    {
        var session = new Session(Drawing.New());
        Assert.False(North.IsDefined(session.Drawing));
        session.Script(["NORTH -90"]);
        Assert.Equal(270, North.Angle(session.Drawing));
        session.Script(["NORTH Pick 0,0 100,100"]);
        Assert.Equal(45, North.Angle(session.Drawing));

        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing))).Drawing;
        Assert.Equal(45, North.Angle(read));
        Assert.Throws<InvalidOperationException>(() => Project.Set(read, North.Key, "upwards"));

        session.Script(["NORTH 90"]);
        foreach (var word in "ANNOTATE North 0,0".Split(' ')) session.Submit(word);
        session.Submit("");
        var symbol = Assert.IsType<InsertEntity>(Assert.Single(session.Drawing.Entities));
        var letter = session.Drawing.Blocks[symbol.Block].Entities.OfType<TextEntity>().Single();
        Assert.True(symbol.At.X + letter.At.X - session.Drawing.Blocks[symbol.Block].Base.X > symbol.At.X);
    }
}
