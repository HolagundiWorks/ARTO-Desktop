using Xunit;

namespace Arto.Cad.Tests;

public class StairTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    private static (double X, double Y) Size(Session s)
    {
        var outline = s.Drawing.Entities.OfType<PolyEntity>().Single(p => p.Layer == "A-FLOR-STRS").Vertices.Select(v => v.P).ToList();
        return (Math.Round(outline.Max(p => p.X) - outline.Min(p => p.X), 3), Math.Round(outline.Max(p => p.Y) - outline.Min(p => p.Y), 3));
    }

    [Fact]
    public void A_straight_stair_has_a_riser_line_for_every_riser_and_its_run_in_treads()
    {
        var session = Run("STAIR 0,0 1,0");
        var stair = Stair.For(3000, 1000, false, 175, 250);
        Assert.Equal(18, stair.Risers);
        Assert.Equal((4250, 1000), Size(session));
        var risers = session.Drawing.Entities.OfType<LineEntity>().Count(l => l.Layer == "A-FLOR-STRS" && l.A.X == l.B.X && Math.Abs(l.A.Y - l.B.Y) == 1000);
        // The first and last risers are the ends of the outline.
        Assert.Equal(16, risers);
        Assert.All(session.Drawing.Entities.Where(e => e.Level == "Ground"), e => Assert.Equal("A-FLOR-STRS", e.Layer));
        Assert.Equal("ST1-Section", Design.In(session.Drawing).Single(p => p.View == "Section").Anchor.Level);
    }

    [Fact]
    public void A_dogleg_turns_back_on_a_landing_and_rises_to_the_next_level()
    {
        var session = Run("LEVEL New Ground 0", "LEVEL New First 3500", "LEVEL Set Ground", "STAIR W 1200 D 0,0 0,1");
        // Twenty risers in two flights of nine treads, and a landing as deep as a flight is wide.
        Assert.Equal((2400, 9 * 250 + 1200), Size(session));
    }

    [Fact]
    public void Folded_winders_and_railings_survive_reopening_and_edits_from_the_section()
    {
        var s = Run("STANDARDS Height slab 180", "LEVEL New Ground 500", "LEVEL New First 3700", "LEVEL Set Ground",
            "STAIR Dogleg WInders Yes Construction Folded WAist 120 RType Glass RAiling 1000 RAilSides Left 0,0 1,0");
        var drawing = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(s.Drawing))).Drawing;
        var stair = StructureSchedules.Stairs(drawing).Single();
        Assert.True(stair.Stair.Folded);
        Assert.Equal(0, stair.Stair.StepConcrete);
        Assert.Equal(180, stair.Stair.Slab);
        Assert.Equal(6, stair.Stair.Winders);
        Assert.Equal(3200, stair.Stair.Rise);
        Assert.Equal(1, stair.Count);
        var section = Design.In(drawing).Single(p => p.View == "Section");
        Assert.Equal(500, ((LineEntity)section.Anchor).A.Y);
        drawing.CurrentLevel = section.Anchor.Level;
        var properties = Properties.Of(drawing, [section.Anchor.Id]).Items;
        Assert.Equal("Left", properties.Single(p => p.Label.StartsWith("Railing sides")).Value);
        properties.Single(p => p.Label == "Railing type").Set!(drawing, "None");
        Assert.All(Design.In(drawing), p => Assert.Equal("None", p.Answers["RType"]));
        Assert.DoesNotContain(drawing.Entities, e => e.Layer == "A-ELEV");
        Assert.DoesNotContain(drawing.Entities, e => e is CircleEntity && e.Layer == "A-FLOR-STRS");
    }

    [Fact]
    public void The_stair_and_building_section_follow_floor_changes()
    {
        var s = Run("LEVEL New Ground 500", "LEVEL New First 3500", "LEVEL Set Ground", "STAIR 0,0 1,0",
            "SECTION -500,500 5000,500", "LEVEL Height First 3300");
        Assert.All(Design.In(s.Drawing), p => Assert.Equal(3300, p.Answers.Number("Rise")));
        var cut = s.Drawing.Entities.OfType<LineEntity>().Where(e => e.Level == "Section-1" && e.Layer == "A-SECT").ToList();
        Assert.Contains(cut, e => e.A.Y == 500 && e.B.Y > 500 && e.A.X == e.B.X);
        Assert.Contains(cut, e => e.A.Y == 500 + 3300.0 / 19 && e.A.Y == e.B.Y);
        Assert.Contains(cut, e => e.B.Y == 3800 && e.A.X == e.B.X);
        Assert.True(s.Script(["LEVEL Set Ground", "ELEVATION -500,-500 5000,-500"]).Ok);
        Assert.Contains(s.Drawing.Entities, e => e.Level == "Elevation-1" && e.Layer == "A-ELEV" && e is LineEntity);
    }

    [Fact]
    public void Fit_uses_the_next_floor_and_tries_both_axes_before_drawing_the_detail()
    {
        var session = Run("LEVEL New Ground 0", "LEVEL New First 3500", "LEVEL Set Ground",
            "STAIR Fit 500,1000 2500,4250");
        var plan = Design.In(session.Drawing).Single(p => p.View == "Plan");
        var stair = Stair.Of(plan.Answers);
        Assert.Equal(("Dogleg", 20, 175.0, 250.0), (stair.Kind, stair.Risers, stair.Riser, stair.Going));
        Assert.Equal((2000d, 3250d), Size(session));
        Assert.All(((PolyEntity)plan.Anchor).Vertices, v =>
        {
            Assert.InRange(v.P.X, 499.999, 2500.001);
            Assert.InRange(v.P.Y, 999.999, 4250.001);
        });
        Assert.Equal("ST1-Section", Design.In(session.Drawing).Single(p => p.View == "Section").Anchor.Level);
    }

    [Fact]
    public void Fit_splits_the_flights_to_match_an_uneven_L_and_keeps_the_landings_clear()
    {
        var session = Run("STAIR LShape Fit 0,0 3500,2500");
        var stair = StructureSchedules.Stairs(session.Drawing).Single().Stair;
        Assert.Equal((11, 7), (stair.First, stair.Second));
        Assert.Equal((3500d, 2500d), Size(session));
    }

    [Fact]
    public void Fit_picks_a_rotated_outline_and_adjusts_winders_to_the_tread()
    {
        var session = Run("RECTANG 0,0 3100,2000", "ROTATE ALL  0,0 30",
            "STAIR Dogleg WInders Yes Tread 300 Fit Outline #1@0,0");
        var plan = Design.In(session.Drawing).Single(p => p.View == "Plan");
        var stair = Stair.Of(plan.Answers);
        Assert.Equal(4, stair.Winders);
        Assert.True(stair.WinderGoing >= stair.Going);
        Assert.Equal(18, stair.Risers);
        var axis = Pt.Polar(Math.PI / 6, 1);
        Assert.All(((PolyEntity)plan.Anchor).Vertices, v =>
        {
            Assert.InRange(Pt.Dot(v.P, axis), -0.001, 3100.001);
            Assert.InRange(Pt.Dot(v.P, axis.Left), -0.001, 2000.001);
        });
    }

    [Fact]
    public void A_straight_flight_fits_from_either_end_of_a_narrow_space()
    {
        var session = Run("STAIR Fit 4500,0 0,1000");
        var plan = (PolyEntity)Design.In(session.Drawing).Single(p => p.View == "Plan").Anchor;
        Assert.All(plan.Vertices, v =>
        {
            Assert.InRange(v.P.X, -0.001, 4500.001);
            Assert.InRange(v.P.Y, -0.001, 1000.001);
        });
    }

    [Fact]
    public void Fit_rejects_an_undersized_space_before_changing_the_drawing()
    {
        var s = new Session(Drawing.New());
        foreach (var word in new[] { "-STAIR", "Fit", "0,0" }) Assert.True(s.Submit(word));
        Assert.False(s.Submit("1900,1600"));
        Assert.Contains(s.Log, line => line.Contains("Required footprints"));
        Assert.Empty(s.Drawing.Entities);
        Assert.Empty(s.Drawing.Levels);
        Assert.False(s.Busy);
    }

    [Fact]
    public void A_folded_slab_that_cannot_fit_leaves_no_plan_or_detail()
    {
        var s = new Session(Drawing.New());
        Assert.False(s.Script(["STAIR Construction Folded WAist 180 0,0 1,0"]).Ok);
        Assert.Empty(s.Drawing.Entities);
        Assert.Empty(s.Drawing.Levels);
    }

    [Fact]
    public void A_stair_that_cannot_be_drawn_is_refused()
    {
        var session = new Session(Drawing.New());
        Assert.False(session.Script(["STAIR R 20000 0,0 1,0"]).Ok);
        Assert.Empty(session.Drawing.Entities);
    }
}
