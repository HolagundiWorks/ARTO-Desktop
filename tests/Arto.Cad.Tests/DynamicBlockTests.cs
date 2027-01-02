using System.Text;
using Xunit;

namespace Arto.Cad.Tests;

public sealed class DynamicBlockTests
{
    private static Session Door()
    {
        var parts = new DynamicPart[]
        {
            new(new LineEntity(new(0, 0), new(900, 0)), false, null),
            new(new LineEntity(new(0, 0), new(0, 900)), false, new HashSet<string> { "Open" }),
            new(new LineEntity(new(0, 0), new(600, 600)), true, new HashSet<string> { "Half" })
        };
        var flips = new DynamicFlip[] { new("Hinge", new(450, 0), new(450, 1), new HashSet<int> { 0, 1, 2 }) };
        var drawing = Drawing.New();
        var variants = DynamicBlocks.Build("Door/1", parts, ["Open", "Half"], flips);
        Assert.Equal(4, variants.Count);
        foreach (var (name, entities) in variants) drawing.Blocks[name] = new(default, entities);
        drawing.Add(new InsertEntity(variants[0].Name, new(0, 0)));
        return new(drawing);
    }

    private static (string State, bool Flipped) Now(Session s)
    {
        var variant = DynamicBlocks.Parse(Assert.IsType<InsertEntity>(s.Drawing.Entities[0]).Block)!;
        return (variant.State, variant.Flips[0].Flipped);
    }

    [Fact]
    public void State_and_flip_swap_the_block_and_survive_saving()
    {
        var session = Door();
        var (ok, output) = session.Script(["BSTATE 0,450  half", "BSTATE 0,0 ", "BSTATE ALL  Hinge"]);
        Assert.True(ok, string.Join('\n', output));
        Assert.Equal(("Half", true), Now(session));
        var block = session.Drawing.Blocks[((InsertEntity)session.Drawing.Entities[0]).Block];
        // The base line is mirrored about x = 450, and the half-open leaf is the one shown.
        Assert.Equal(2, block.Entities.Count);
        Assert.Contains(block.Entities.Cast<LineEntity>(), l => l.A.X == 900 && l.B.X == 300);
        var read = new Session(Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing))).Drawing);
        Assert.Equal(("Half", true), Now(read));
        var (_, items) = Properties.Of(read.Drawing, [read.Drawing.Entities[0].Id]);
        Assert.Equal(["Open", "Half"], items.First(p => p.Label == "Visibility").Choices!.OrderByDescending(x => x));
        Assert.Equal("Door-1", items.First(p => p.Label == "Name").Value);
    }

    [Fact]
    public void An_unknown_state_is_refused()
    {
        var session = Door();
        Assert.False(session.Script(["BSTATE ALL  Ajar"]).Ok);
        Assert.Equal(("Open", false), Now(session));
    }
}
