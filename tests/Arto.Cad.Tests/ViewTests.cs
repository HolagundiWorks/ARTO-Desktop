using Xunit;

namespace Arto.Cad.Tests;

public sealed class ViewTests
{
    [Fact]
    public void Magic_wand_filters_overlapping_objects_and_keeps_mixed_picks_without_editing()
    {
        var drawing = Drawing.New();
        var wall = drawing.Add(new WallEntity([new(0, 0), new(3000, 0)], false, 230, 0, "W1") { Layer = "A-WALL" });
        var column = drawing.Add(Placing.Rectangle(new(500, 0), new(1, 0), 300, 450) with { Layer = "S-COLS" });
        var version = drawing.Version;
        var session = new Session(drawing);
        Assert.True(session.Submit("MW"));
        session.Pick(new(500, 0), 1);
        Assert.Equal(wall.Id, Assert.Single(session.Selection));
        Assert.True(session.Submit("Column"));
        session.Pick(new(500, 0), 1);
        Assert.Equal([wall.Id, column.Id], session.Selection);
        session.Pick(new(500, 0), 1);
        Assert.Equal(wall.Id, Assert.Single(session.Selection));
        Assert.True(session.Submit($"#{column.Id}"));
        Assert.True(session.Submit(""));
        Assert.False(session.Busy);
        Assert.Equal([wall.Id, column.Id], session.Selection);
        Assert.Equal(version, drawing.Version);
        Assert.False(session.Undo());
    }

    [Fact]
    public void Magic_wand_select_all_respects_the_current_view_and_cancel_clears_picks()
    {
        var drawing = Drawing.New();
        drawing.CurrentLevel = "Ground";
        var visible = drawing.Add(new CircleEntity(new(0, 0), 150) { Layer = "A-COLS" });
        drawing.Add(new CircleEntity(new(400, 0), 150) { Layer = "A-COLS", Level = "First" });
        drawing.Add(new CircleEntity(new(800, 0), 150) { Layer = "S-COLS" });
        drawing.SetLayer(new Layer("S-COLS", 1, Locked: true));
        drawing.Add(new LineEntity(new(0, 0), new(4000, 0)) { Layer = "0" });
        var session = new Session(drawing);
        Assert.True(session.Submit("WAND"));
        Assert.True(session.Submit("All"));
        Assert.Empty(session.Selection);
        Assert.True(session.Submit("Column"));
        Assert.True(session.Submit("All"));
        Assert.Equal(visible.Id, Assert.Single(session.Selection));
        session.Cancel();
        Assert.Empty(session.Selection);
        Assert.False(session.Busy);
    }

    [Fact]
    public void Magic_wand_picks_a_connected_wall_pair_without_converting_it()
    {
        var drawing = Drawing.New();
        var first = drawing.Add(new LineEntity(new(0, 0), new(3000, 0)) { Layer = "0" });
        var second = drawing.Add(new LineEntity(new(0, 230), new(3000, 230)) { Layer = "0" });
        var session = new Session(drawing);
        Assert.True(session.Submit("MAGICWAND"));
        session.Pick(new(500, 0), 1);
        Assert.True(session.Submit(""));
        Assert.Equal([first.Id, second.Id], session.Selection);
        Assert.All(drawing.Entities, e => Assert.IsType<LineEntity>(e));
    }

    [Theory]
    [InlineData("Z", "A", "All")]
    [InlineData("ZOOM", "All", "All")]
    [InlineData("ZA", "", "All")]
    [InlineData("Z", "E", "Extents")]
    public void Zoom_commands_request_the_correct_view(string command, string option, string expected)
    {
        var session = new Session(Drawing.New());
        var requests = new List<string>();
        session.HostRequested += (name, argument) => requests.Add($"{name} {argument}");
        Assert.True(session.Submit(command));
        if (option.Length > 0) Assert.True(session.Submit(option));
        Assert.Equal($"ZOOM {expected}", Assert.Single(requests));
        Assert.False(session.Busy);
    }

    [Fact]
    public void Zoom_all_includes_the_trace_but_excludes_other_floors_and_hidden_layers()
    {
        var drawing = Run("LINE 0,0 5000,0", "", "LEVEL New Ground 0", "LEVEL New First 3000",
            "LINE 0,0 1000,0", "", "LEVEL Trace Ground").Drawing;
        var extents = Renderer.Fit(drawing, 800, 600);
        var all = Renderer.Fit(drawing, 800, 600, includeTrace: true);
        Assert.True(all.Scale < extents.Scale);
        Assert.InRange(all.ToScreen(new(5000, 0)).X, 0, 800);
        Assert.Equal("100%", all.ZoomLabel(all.Scale));
        Assert.Equal("120%", all.ZoomAt(new(200, 150), 1.2).Pan(30, 50).ZoomLabel(all.Scale));
        drawing.TraceLevel = "";
        Assert.Equal(extents, Renderer.Fit(drawing, 800, 600, includeTrace: true));
    }

    private static Session Run(params string[] words)
    {
        var session = new Session(Drawing.New());
        var result = session.Script(words);
        Assert.True(result.Ok, string.Join('\n', result.Output));
        return session;
    }

    [Fact]
    public void A_discipline_tab_shows_only_its_layers_and_keeps_the_rest()
    {
        var session = Run("LINE 0,0 1000,0", "", "LIBRARY FURN-Desk 0,0", "", "TAB Plumbing", "LINE 0,0 0,500", "");
        var drawing = session.Drawing;
        Assert.Equal("P-PIPE", drawing.CurrentLayer);
        Assert.Equal(["A-WALL", "P-PIPE"], drawing.Entities.Where(drawing.Visible).Select(e => e.Layer));
        Assert.Equal(3, drawing.Entities.Count);
        Assert.True(session.Script(["TAB All"]).Ok);
        Assert.Equal(3, drawing.Entities.Count(drawing.Visible));
        Assert.Equal(3, Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(drawing))).Drawing.Entities.Count);
    }

    [Fact]
    public void Each_tab_offers_its_own_blocks_and_lists_its_own_layers()
    {
        var drawing = Run("TAB Structural").Drawing;
        Assert.Subset(drawing.Layers.Select(l => l.Name).ToHashSet(), new HashSet<string> { "S-COLS", "S-BEAM", "S-LNTL" });
        Assert.False(Disciplines.Offers("Structural", "FURN"));
        Assert.True(Disciplines.Offers("Plumbing", "PLMB"));
        Assert.False(Disciplines.Offers("Electrical", "DOOR"));
        // Every group offered on a tab is placed on a layer that tab shows. Concept moves what it places to the sketch layer.
        foreach (var tab in Disciplines.Tabs.Where(t => t.Name != "Concept"))
            foreach (var (group, value) in Library.Groups)
                if (Disciplines.Offers(tab.Name, group)) Assert.True(Disciplines.Shows(tab.Name, value.Layer), $"{tab.Name} {group}");
    }

    [Fact]
    public void Another_floor_and_another_discipline_show_underneath()
    {
        var session = Run("LINE 0,0 1000,0", "", "LEVEL New Ground 0", "LEVEL New First 3000", "TAB Plumbing", "LINE 0,0 0,500", "",
            "LEVEL Trace Ground");
        var drawing = session.Drawing;
        // The ground floor's wall is on a layer the plumbing tab reads against.
        Assert.Equal(["Ground"], drawing.Entities.Where(drawing.Traced).Select(e => e.Level));
        Assert.True(session.Script(["LEVEL Trace Off", "LIBRARY FURN-Desk 0,0", "", "TRACE Working"]).Ok);
        Assert.Equal(["A-FURN"], drawing.Entities.Where(drawing.Traced).Select(e => e.Layer));
        Assert.DoesNotContain(drawing.Entities.Where(drawing.Editable), e => e.Layer == "A-FURN");
    }

    [Fact]
    public void Lintels_span_the_openings_and_show_on_the_structural_tab()
    {
        var session = Run("WALL 0,0 6000,0", "", "DOOR 2000,0 2000,500", "", "WINDOW 4500,0", "", "LINTEL ALL ", "LINTEL ALL ");
        var drawing = session.Drawing;
        var lintels = drawing.Entities.OfType<PolyEntity>().Where(e => e.Layer == "S-LNTL").ToList();
        Assert.Equal(2, lintels.Count);
        Assert.Equal(900 + 300, lintels[0].Vertices[1].P.X - lintels[0].Vertices[0].P.X, 3);
        Assert.True(session.Script(["TAB Structural"]).Ok);
        Assert.Equal(2, drawing.Entities.Count(e => e.Layer == "S-LNTL" && drawing.Visible(e)));
        Assert.DoesNotContain(drawing.Entities.Where(drawing.Visible), e => e.Layer is "A-DOOR" or "A-GLAZ");
    }

    [Fact]
    public void Floor_lines_are_drawn_in_sections_and_elevations()
    {
        var session = Run("LINE 0,0 8000,0", "", "LEVEL New Ground 0", "LEVEL New First 3000", "LEVEL New Section-A 0");
        var drawing = session.Drawing;
        Assert.Equal("Section-A", drawing.CurrentLevel);
        var seen = drawing.Entities.Where(drawing.Visible).ToList();
        Assert.All(seen, e => Assert.Equal(Levels.Layer, e.Layer));
        Assert.Equal([0d, 3000d], seen.OfType<LineEntity>().Select(l => l.A.Y));
        Assert.Contains(seen.OfType<TextEntity>(), t => t.Text == "First +3.000");
        // A change of height moves the line, without a second copy.
        Assert.True(session.Script(["LEVEL Elevation First 3600"]).Ok);
        Assert.Equal([0d, 3600d], drawing.Entities.Where(drawing.Visible).OfType<LineEntity>().Select(l => l.A.Y));
    }

    [Fact]
    public void Levels_are_renamed_with_their_objects_and_kept_while_they_have_any()
    {
        var drawing = Drawing.New();
        Levels.Define(drawing, [new(null, "Ground", 0)]);
        drawing.Add(new LineEntity(default, new(100, 0)));
        Levels.Define(drawing, [new("Ground", "Stilt", 0), new(null, "Section-A", 0)]);
        Assert.Equal("Stilt", drawing.CurrentLevel);
        Assert.Equal("Stilt", drawing.Entities.Single(e => e.Layer != Levels.Layer).Level);
        Assert.Throws<InvalidOperationException>(() => Levels.Define(drawing, [new("Section-A", "Section-A", 0)]));
    }
}
