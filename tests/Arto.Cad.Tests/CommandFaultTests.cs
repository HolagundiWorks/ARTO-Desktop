using Xunit;

namespace Arto.Cad.Tests;

/// <summary>Faults found by running every command with every kind of input.</summary>
public sealed class CommandFaultTests
{
    private static Session With(params string[] lines)
    {
        var session = new Session(Drawing.New());
        foreach (var line in lines)
        {
            var (ok, output) = session.Script([line]);
            Assert.True(ok, $"{line}: {string.Join(" / ", output)}");
        }
        return session;
    }

    /// <summary>Types each part as at the command bar; "_" is a bare Enter.</summary>
    private static void Type(Session session, params string[] entries)
    {
        foreach (var entry in entries) session.Submit(entry == "_" ? "" : entry);
    }

    [Fact]
    public void Title_block_rows_given_a_place_do_not_land_on_rows_that_have_one()
    {
        var block = new PlateTemplate("x", 75, [new PlateRow("project.name"), new PlateRow("scale") { X = 75, Y = 10, W = 75, H = 10 }]).Freed();
        var (loose, standing) = (block.Rows[0], block.Rows[1]);
        Assert.True(loose.Y - loose.H >= standing.Y);
    }

    [Fact]
    public void Undo_and_redo_typed_as_commands_step_one_at_a_time()
    {
        var session = With("LINE 0,0 1000,0", "LINE 0,500 1000,500");
        Type(session, "UNDO");
        Type(session, "UNDO");
        Assert.Empty(session.Drawing.Entities);
        Type(session, "REDO");
        Type(session, "REDO");
        Assert.Equal(2, session.Drawing.Entities.Count);
    }

    [Fact]
    public void Pedit_join_keeps_an_object_that_is_also_picked_again()
    {
        var session = With("LINE 0,0 1000,0", "LINE 1000,0 1000,1000");
        Type(session, "PEDIT", "500,0", "Join", "ALL", "_");
        var joined = Assert.IsType<PolyEntity>(Assert.Single(session.Drawing.Entities));
        Assert.Equal(3, joined.Vertices.Count);
    }

    [Fact]
    public void Note_lists_the_notes_when_asked()
    {
        var session = With();
        Type(session, "NOTE", "?");
        Assert.False(session.Busy);
        Assert.Contains("No notes yet.", session.Log);
    }

    [Fact]
    public void A_wall_beside_a_lone_line_on_a_wall_layer_is_drawn()
    {
        var session = With("LAYER Set A-WALL", "LINE 2000,-500 2000,500");
        var (ok, output) = session.Script(["PARAPET 0,0 4000,0 "]);
        Assert.True(ok, string.Join(" / ", output));
        Assert.True(session.Drawing.Entities.Count > 1);
    }
}
