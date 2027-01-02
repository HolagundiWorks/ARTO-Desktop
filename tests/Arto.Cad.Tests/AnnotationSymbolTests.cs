using Xunit;

namespace Arto.Cad.Tests;

public class AnnotationSymbolTests
{
    // Each kind with the answers it asks for.
    internal static readonly string[] All =
    [
        """Viewmark 0,0 0,1000 "A" """, """Elevation 3000,0 4000,0 "B" """, """Callout 6000,0 6000,1000 "1" "A-02" """,
        """Section 0,-3000 5000,-3000 2500,-2000 "A" """, """Level 7000,-3000 "±0.000" """, """Spot 9500,-3000 "+1.200" """,
        "North 0,-6000 0,-5000", "Needle 2500,-6000 2500,-5000", """Room 5000,-6000 "kitchen" "12 m²" """,
        """Title 7500,-6000 "01" "Ground floor plan" "1:100" """, """Bar 12000,-6000 "02" "Section A" "1:50" """,
        """Slope 0,-9000 3000,-9000 "i=8.33%" """, """Steps 0,-10500 3000,-10500 "3" """, """Fall 4000,-9000 7000,-9000 "i=0.50%" """,
        "Break 8000,-9000 11000,-9000", """DoorTag 12000,-9000 "D1" """, """WindowTag 13000,-9000 "W1" """,
        """Detail 0,-14000 2000,-12500 3500,-13000 "01" """, "Enlarge 5500,-12500 400 7500,-14000 900",
        """Notes 9500,-12000 "ALL DIMENSIONS TO BE CHECKED" "ON SITE" """, """Access 14000,-13000 13000,-13000 "ACCESS" """,
        """Roof 16000,-13000 17000,-13000 "CLAY TILE" "i=30%" """
    ];

    private static Session Drawn()
    {
        var session = new Session(Drawing.New());
        foreach (var answers in All)
        {
            var before = session.Drawing.Entities.Count;
            var (_, output) = session.Script(["ANNOTATE " + answers.Trim()]);
            Assert.True(session.Drawing.Entities.Count == before + 1, $"{answers.Split(' ')[0]}: {string.Join(" || ", output)}");
        }
        return session;
    }

    [Fact]
    public void Every_annotation_places_one_block_that_survives_saving()
    {
        var session = Drawn();
        Assert.Equal(Commands.Annotations.Order(), All.Select(a => a.Split(' ')[0]).Order());

        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing))).Drawing;
        Assert.Equal(session.Drawing.Entities.Count, read.Entities.Count);
        static int Fills(Drawing d) => d.Blocks.Values.SelectMany(b => b.Entities).OfType<HatchEntity>().Count(h => h.Pattern == "FILL");
        Assert.True(Fills(session.Drawing) > 0);
        Assert.Equal(Fills(session.Drawing), Fills(read));
    }

}

public class AnnotationPlacingTests
{
    [Fact]
    public void A_click_places_a_symbol_whose_text_is_then_changed_in_properties()
    {
        var session = new Session(Drawing.New());
        foreach (var word in "ANNOTATE DoorTag 500,500".Split(' ')) session.Submit(word);
        var first = Assert.IsType<InsertEntity>(Assert.Single(session.Drawing.Entities));
        session.Cancel();
        var copy = session.Drawing.Add(first with { Id = 0, At = new(2000, 500) });

        var text = Properties.Of(session.Drawing, [first.Id]).Items.Single(p => p.Label == "Text");
        Assert.Equal("D1", text.Value);
        text.Set!(session.Drawing, "D7");
        Assert.Equal("D7", Properties.Of(session.Drawing, [first.Id]).Items.Single(p => p.Label == "Text").Value);
        Assert.Equal("D1", Properties.Of(session.Drawing, [copy.Id]).Items.Single(p => p.Label == "Text").Value);
    }

    [Fact]
    public void Every_annotation_has_a_picture()
    {
        foreach (var kind in Commands.Annotations) Assert.True(Commands.AnnotationPreview(kind, 64).Length > 200, kind);
    }
}
