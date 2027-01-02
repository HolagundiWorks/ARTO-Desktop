using System.IO.Compression;
using System.Text.RegularExpressions;
using Xunit;

namespace Arto.Cad.Tests;

/// <summary>What came over from the ARTO CAD Kit: the drawn-to-size designs, numbering, grids, layers, wiring and schedules.</summary>
public class CadKitTests
{
    private static Session Run(params string[] lines) => On(new Session(Drawing.New()), lines);

    private static Session On(Session session, params string[] lines)
    {
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    private static string[] Said(Session session, params string[] lines)
    {
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return [.. output];
    }

    private static Drawing Again(Drawing drawing) => Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(drawing))).Drawing;
    private static IReadOnlyList<string> Row(Session s, string schedule, string first) => Schedules.Of(s.Drawing, schedule).Rows.Single(r => r[0] == first);

    private static readonly string[] Six = ["COLUMN Size 230 450 0,0 4000,0 9000,0 0,5000 4000,5000 9000,5000"];

    public static TheoryData<string> Designs => ["STAIR", "LIFT", "ESCALATOR", "BALUSTRADE"];

    [Theory, MemberData(nameof(Designs))]
    public void Every_input_of_a_design_can_be_typed_by_its_own_short_form(string name)
    {
        // The capitals of a key are what may be typed for it, so no two may share them.
        var words = Commands.DesignWords(Design.Of(name));
        var shorts = words.Select(w => new string(w.Where(char.IsUpper).ToArray())).ToList();
        Assert.Equal(shorts.Count, shorts.Distinct().Count());
    }

    [Theory]
    [InlineData("STR")]
    [InlineData("Dogleg")]
    [InlineData("LShape")]
    [InlineData("UShape")]
    [InlineData("Dogleg WI Y")]
    [InlineData("LShape WI Y Bars Y TU R")]
    public void A_staircase_has_a_plan_and_a_section_that_can_be_changed_together(string kind)
    {
        if (kind == "STR") kind = "Straight";
        var session = Run($"STAIR {kind} 0,0 1,0 20000,0");
        var views = Design.In(session.Drawing).ToList();
        Assert.Equal(["Plan", "Section"], views.Select(v => v.View));
        Assert.Contains(session.Drawing.Entities, e => e is HatchEntity { Pattern: "CONCRETE" });

        // The sizes are in the file, so the stair can still be changed after it is opened again.
        var reopened = new Session(Again(session.Drawing));
        var plan = Design.In(reopened.Drawing).First(v => v.View == "Plan");
        On(reopened, $"STAIREDIT #{plan.Anchor.Id} Width 1500 RIser 150 ");
        var after = Design.In(reopened.Drawing).ToList();
        Assert.Equal(2, after.Count);
        Assert.All(after, v => Assert.Equal(1500, v.Answers.Number("Width")));
        Assert.All(after, v => Assert.Equal(20, Stair.Of(v.Answers).Risers));
    }

    [Fact]
    public void No_two_commands_share_a_name_or_short_form() =>
        Assert.Empty(Commands.All.SelectMany(c => c.Aliases.Prepend(c.Name)).GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key));

    [Fact]
    public void The_waist_is_what_is_left_under_the_inner_corners_of_the_steps()
    {
        var session = Run("STAIR WAist 160 0,0 1,0 20000,0");
        var cut = session.Drawing.Entities.OfType<PolyEntity>().Where(p => p.Layer == "A-SECT").MaxBy(p => p.Vertices.Count)!;
        var edges = cut.Edges().OfType<Seg>().ToList();
        var soffit = edges.MaxBy(e => e.Length)!;
        var steps = edges.Where(e => Math.Abs(e.Length - 250) < 0.1).ToList();
        Assert.Equal(17, steps.Count);
        // The inner corner is the end of a tread that a riser stands on.
        Assert.All(steps.SkipLast(1), e => Assert.Equal(160, Math.Max(e.A.X, e.B.X) is var x && Math.Max(e.A.Y, e.B.Y) is var y ? soffit.At(soffit.Param(new(x, y))).DistanceTo(new(x, y)) : 0, 1));
    }

    [Fact]
    public void Sizes_from_the_form_are_drawn_as_they_were_given()
    {
        var session = Run("LEVEL New GF 0", "LEVEL New FF 3300", "LEVEL Set GF");
        var answers = session.DesignAnswers(Design.Of("STAIR"));
        Assert.Equal(3300, answers.Number("Rise"));
        answers.Set("Rise", 2700);
        answers.Set("Mark", "S9");
        session.Ready(answers);
        foreach (var line in new[] { "-STAIR", "0,0", "1,0" }) session.Submit(line);
        var placed = Design.In(session.Drawing).Single(p => p.View == "Plan");
        Assert.Equal(2700, Design.In(session.Drawing).Single(p => p.View == "Section").Answers.Number("Rise"));
        Assert.Equal(("S9", 2700.0), (placed.Mark, placed.Answers.Number("Rise")));
        // The next one is asked for again: its height follows the levels and it has a mark of its own.
        var next = session.DesignAnswers(Design.Of("STAIR"));
        Assert.Equal((3300.0, "ST1"), (next.Number("Rise"), next["Mark"]));
    }

    [Theory, MemberData(nameof(Designs))]
    public void The_form_has_a_picture_of_every_design(string name)
    {
        var picture = Design.Of(name).Picture(Drawing.New(), new Session(Drawing.New()).DesignAnswers(Design.Of(name)), 400, 300);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], picture[..4]);
    }

    [Fact]
    public void A_dogleg_stair_is_measured_in_concrete_shuttering_and_steel()
    {
        var session = Run("STAIR Dogleg 0,0 1,0 20000,0");
        var stair = StructureSchedules.Stairs(session.Drawing).Single();
        Assert.Equal(1, stair.Count);
        var s = stair.Stair;
        Assert.Equal(s.Concrete, s.WaistConcrete + s.StepConcrete + s.LandingConcrete, 6);
        // Steps are triangles: half a riser by a tread, for each tread.
        Assert.Equal((s.Risers - 2) * s.Riser * s.Going / 2 * s.Width / 1e9, s.StepConcrete, 6);
        Assert.Contains(Takeoff.Counted(session.Drawing), r => r.Mark == "Stair ST1 concrete" && r.Unit == "m3");
        var bars = Schedules.Of(session.Drawing, "Bars").Rows;
        Assert.True(bars.Count >= 5);
        // A 12 mm bar weighs 0.888 kg a metre.
        var main = bars.First(r => r[3] == "12");
        Assert.Equal(0.888, double.Parse(main[8]) / double.Parse(main[7]), 2);
    }

    [Theory]
    [InlineData("LIFT 0,0 1,0 20000,0", 2)]
    [InlineData("ESCALATOR 0,0 1,0 20000,0", 2)]
    [InlineData("BALUSTRADE 0,0", 1)]
    public void Lifts_escalators_and_balustrades_are_drawn_from_their_sizes(string line, int views)
    {
        var session = Run(line);
        var placed = Design.In(session.Drawing).ToList();
        Assert.Equal(views, placed.Count);
        Assert.Equal(views, Design.In(Again(session.Drawing)).Count());
        // One undo takes the whole of it away.
        Assert.True(session.Undo());
        Assert.Empty(session.Drawing.Entities);
    }

    [Fact]
    public void A_copied_staircase_is_not_the_first_one_and_changes_by_itself()
    {
        var session = Run("STAIR 0,0 1,0", "COPY ALL  0,0 0,9000");
        var two = Design.In(session.Drawing).Where(p => p.View == "Plan").ToList();
        Assert.Equal(2, two.Count);
        Assert.NotEqual(two[0].Anchor.Group, two[1].Anchor.Group);
    }

    [Fact]
    public void A_new_drawing_has_the_standard_layers_and_they_stay()
    {
        var session = Run("PURGE", "LAYERSET Structural");
        Assert.All(LayerMap.Standard, l => Assert.Contains(session.Drawing.Layers, d => d.Name == l.Name));
        Assert.All(LayerMap.Standard, l => Assert.Contains(Again(session.Drawing).Layers, d => d.Name == l.Name));
    }

    [Fact]
    public void A_layer_state_brings_back_what_was_shown()
    {
        var session = Run("LAYERSTATE Save plain", "LAYER OFF A-WALL", "LAYERSTATE Restore plain");
        Assert.True(session.Drawing.LayerOf("A-WALL").Visible);
    }

    [Fact]
    public void A_grid_is_drawn_through_the_columns_selected()
    {
        var session = Run([.. Six, "GRID Columns ALL"]);
        var grid = Grids.Read(session.Drawing)!;
        Assert.Equal([0, 4000, 9000], grid.Xs.Select(x => Math.Round(x)));
        Assert.Equal([0, 5000], grid.Ys.Select(y => Math.Round(y)));
        var bubbles = session.Drawing.Entities.OfType<TextEntity>().Select(t => t.Text).ToList();
        Assert.All(new[] { "1", "2", "3", "A", "B" }, b => Assert.Contains(b, bubbles));
    }

    [Fact]
    public void Columns_a_little_out_of_line_share_a_grid_line_and_a_line_can_be_added_and_taken_out()
    {
        var session = Run("COLUMN Size 230 450 0,0 4000,40 9000,-30 0,5000 4000,5000 9000,5020", "GRID Columns ALL", "GRID Add Numbered 6500,0");
        Assert.Equal(4, Grids.Read(session.Drawing)!.Xs.Length);
        Assert.Equal(2, Grids.Read(session.Drawing)!.Ys.Length);
        On(session, "GRID Remove 6500,0");
        Assert.Equal(3, Grids.Read(session.Drawing)!.Xs.Length);
    }

    [Fact]
    public void Columns_are_numbered_from_the_top_left_and_numbering_again_replaces()
    {
        var session = Run([.. Six, "AUTONUMBER ALL  Prefix C- Digits 2 "]);
        string[] Marks() => session.Drawing.Entities.OfType<TextEntity>().OrderByDescending(t => Math.Round(t.At.Y / 1000)).ThenBy(t => t.At.X).Select(t => t.Text).ToArray();
        Assert.Equal(["C-01", "C-02", "C-03", "C-04", "C-05", "C-06"], Marks());
        On(session, "AUTONUMBER ALL  Prefix K Start 10 sTep 10 ");
        Assert.Equal(["K10", "K20", "K30", "K40", "K50", "K60"], Marks());
        Assert.Equal("K10, K20, K30, K40, K50, K60", Schedules.Of(session.Drawing, "Columns").Rows[0][1]);
    }

    [Theory]
    [InlineData("LVL 09", 1, "LVL 10")]
    [InlineData("+3.00 m", 3, "+6.00 m")]
    [InlineData("Flat 101", 100, "Flat 201")]
    public void Numbers_in_writing_go_up(string was, int by, string now) => Assert.Equal(now, Numbering.Raised(was, by));

    [Fact]
    public void Columns_are_measured_below_the_slab()
    {
        var session = Run("LEVEL New GF 0", "LEVEL New FF 3300", "LEVEL Set GF", Six[0], "COLUMN Round 300 12000,0");
        var columns = StructureSchedules.Columns(session.Drawing);
        var height = 3300 - Standards.Height(session.Drawing, "slab");
        var square = columns.Single(c => !c.Round);
        Assert.Equal((6, 230.0, 450.0, height), (square.Count, square.Width, square.Depth, square.Height));
        Assert.Equal(6 * 0.23 * 0.45 * height / 1000, square.Concrete, 6);
        Assert.Equal(6 * 2 * (0.23 + 0.45) * height / 1000, square.Shuttering, 6);
        var round = columns.Single(c => c.Round);
        Assert.Equal(Math.PI * 0.15 * 0.15 * height / 1000, round.Concrete, 6);
    }

    [Fact]
    public void A_beam_under_a_slab_is_counted_only_below_it()
    {
        double Beam(Session s) => double.Parse(Row(s, "Structure", "Beams")[2]);
        var alone = Run("BEAM 0,0 4000,0 ");
        var under = Run("BEAM 0,0 4000,0 ", "SLAB Thickness 150 -500,-500 9500,5500");
        var deep = Standards.Height(alone.Drawing, "beam");
        Assert.Equal(Beam(alone) * (deep - 150) / deep, Beam(under), 2);
        Assert.Equal(9.0, double.Parse(Row(under, "Structure", "Slabs")[2]), 3);
    }

    [Fact]
    public void A_placed_table_follows_the_drawing_and_stays_where_it_is()
    {
        var session = Run("COLUMN 0,0", "SCHEDULE Columns Place 0,-3000", "COLUMN 4000,0 8000,0");
        TextEntity Title() => session.Drawing.Entities.OfType<TextEntity>().Single(t => t.Text == "Schedule of columns");
        var at = Title().At;
        session = new Session(Again(session.Drawing));
        Assert.Contains("1 table brought up to date.", Said(session, "SCHEDULE Update"));
        Assert.Contains("The tables placed are up to date.", Said(session, "SCHEDULE Update"));
        Assert.True(at.DistanceTo(Title().At) < 0.01);
        Assert.Contains(session.Drawing.Entities.OfType<TextEntity>(), t => t.Text == "3");
    }

    [Fact]
    public void Boq_counts_the_stair_once_and_includes_slab_and_reinforcement()
    {
        var drawing = Again(Run("STAIR 0,-9000 1,-9000", "SLAB 0,0 9000,5000").Drawing);
        var rows = Schedules.Of(drawing, "BOQ").Rows;
        Assert.Single(rows, r => r[0].StartsWith("Stair ") && r[0].EndsWith(" concrete"));
        Assert.DoesNotContain(rows, r => r[0] == "Stairs concrete");
        Assert.Contains(rows, r => r[0] == "Slabs concrete" && r[1] == "m3");
        var shared = Takeoff.Sheet(drawing, "plan.dxf").Rows;
        foreach (var mark in new[] { "Slabs concrete", "Slabs formwork", "Stair ST1 reinforcement" })
        {
            var sent = Assert.Single(shared, r => r.Mark == mark);
            var shown = Assert.Single(rows, r => r[0] == mark);
            Assert.Equal(sent.Unit, shown[1]);
            Assert.Equal(sent.Quantity, decimal.Parse(shown[2], System.Globalization.CultureInfo.InvariantCulture));
        }
        Assert.Equal(decimal.Parse(StructureSchedules.Bars(drawing).Rows.Last()[8], System.Globalization.CultureInfo.InvariantCulture),
            Assert.Single(shared, r => r.Unit == "kg").Quantity);
        Assert.Empty(Schedules.Of(Drawing.New(), "BOQ").Rows);
    }

    [Fact]
    public void Every_schedule_has_a_cell_for_every_column()
    {
        foreach (var session in new[] { Run(), Run([.. Six, "STAIR 0,-9000 1,-9000", "SLAB 0,0 9000,5000", .. Wired]) })
            foreach (var name in Schedules.Names)
            {
                var schedule = Schedules.Of(session.Drawing, name);
                Assert.All(schedule.Rows, r => Assert.Equal(schedule.Columns.Count, r.Count));
            }
    }

    [Fact]
    public void Schedules_are_written_to_excel_and_csv()
    {
        var session = Run([.. Six, "STAIR 0,-9000 1,-9000"]);
        var folder = Directory.CreateTempSubdirectory().FullName;
        var book = Path.Combine(folder, "all.xlsx");
        Workbook.Save(session.Drawing, "All", book);
        using (var zip = ZipFile.OpenRead(book))
        {
            var sheets = zip.Entries.Count(e => e.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal));
            Assert.Equal(Schedules.Names.Count(n => Schedules.Of(session.Drawing, n).Rows.Count > 0), sheets);
            foreach (var entry in zip.Entries) using (var part = entry.Open()) System.Xml.Linq.XDocument.Load(part);
        }
        var csv = Path.Combine(folder, "columns.csv");
        Workbook.Save(session.Drawing, "Columns", csv);
        Assert.StartsWith("Mark,Numbers,Size,Height", File.ReadAllText(csv));
        Assert.Throws<InvalidOperationException>(() => Workbook.Save(session.Drawing, "All", csv));
        Assert.Equal("a\r\n'=1+1\r\n-5\r\n\"x,\"\"y\"\"\"\r\n", Workbook.Csv(new("t", ["a"], [["=1+1"], ["-5"], ["x,\"y\""]])));
        Assert.False(session.Script(["SCHEDULE Export"]).Ok);
    }

    private static readonly string[] Wired =
    [
        "LIBRARY ELEC-LightingControlPanel 0,20000", "LIBRARY ELEC-SinglePoleSwitch 1000,22000", "LIBRARY ELEC-PendantLight 3000,22000", "LIBRARY ELEC-CeilingFan 5000,22000",
        "LIBRARY ELEC-SwitchedReceptacle 4000,19000", "LIBRARY ELEC-PendantLight 20000,20000",
        "LAYER Set E-LITE", "PLINE 0,20000 1000,22000 ", "PLINE 1000,22000 3000,22000 5000,22000 ", "LAYER Set E-POWR", "PLINE 0,20000 4000,19000 ", "ELECTRICAL Number"
    ];

    [Fact]
    public void Electrical_points_are_numbered_and_put_on_the_board_that_their_wire_reaches()
    {
        var session = Run(Wired);
        Assert.Equal("SB-01", Row(session, "Points", "LP-01")[4]);
        Assert.Equal("not wired", Row(session, "Points", "LP-02")[4]);
        Assert.Equal("FP-01, LP-01", Row(session, "Switches", "SW1-01")[2]);
        Assert.Contains(Said(session, "ELECTRICAL Check"), l => l.StartsWith("1 of 6 not wired: LP-02", StringComparison.Ordinal));
        var light = Row(session, "Circuits", "SB-01/L1");
        Assert.Equal(("LP-01, FP-01", "75", "6", "1.5"), (light[2], light[3], light[5], light[6]));
        // The two runs with the 10 % allowance, in metres.
        Assert.Equal((Math.Sqrt(5) + 4) * 1.1, double.Parse(light[8]), 1);
        Assert.Equal(double.Parse(Row(session, "Cables", "Total")[3]), Schedules.Of(session.Drawing, "Circuits").Rows.Sum(r => double.Parse(r[8])), 1);
    }

    [Fact]
    public void Numbers_of_electrical_points_stay_and_a_copy_gets_the_next()
    {
        var session = Run(Wired);
        session = new Session(Again(session.Drawing));
        var fan = session.Drawing.Entities.OfType<InsertEntity>().Single(i => i.TypeCode == "FP-01");
        session.Drawing.Add(fan with { At = fan.At + new Pt(0, 5000) });
        On(session, "ELECTRICAL Number", "ELECTRICAL Number");
        Assert.Equal(["FP-01", "FP-02"], session.Drawing.Entities.OfType<InsertEntity>().Select(i => i.TypeCode).Where(c => c.StartsWith("FP", StringComparison.Ordinal)));
        Assert.Equal(fan.At, session.Drawing.Entities.OfType<InsertEntity>().Single(i => i.TypeCode == "FP-01").At);
        // One mark for each symbol, however often it runs.
        Assert.Equal(7, session.Drawing.Entities.OfType<TextEntity>().Count(t => Regex.IsMatch(t.Text, @"^[A-Z0-9]+-\d\d$")));
        On(session, "ELECTRICAL Clear");
        Assert.DoesNotContain(session.Drawing.Entities, e => e.Layer == "E-ANNO-IDEN");
    }

    [Fact]
    public void A_heavy_load_has_its_own_circuit_and_a_bigger_breaker()
    {
        var session = Run(["LIBRARY ELEC-LightingControlPanel 0,0", "LIBRARY ELEC-SwitchedReceptacle 4000,0", "ELECTRICAL Set Watts GY 4500",
            "LAYER Set E-POWR", "PLINE 0,0 4000,0 "]);
        Electrical.SetKind(session.Drawing, session.Drawing.Entities.OfType<InsertEntity>().Last().Block, "GY");
        On(session, "ELECTRICAL");
        var row = Row(session, "Circuits", "SB-01/P1");
        // 4500 W at 230 V is 19.6 A, and a quarter more is 24.5 A.
        Assert.Equal(("Water heater (geyser)", "GY-01", "19.6", "25", "4"), (row[1], row[2], row[4], row[5], row[6]));
    }

    [Fact]
    public void Lines_become_walls_and_their_openings_change_together()
    {
        var session = Run("LINE 0,0 6000,0 ", "LINEWALLS ALL  230", "DOOR 2000,0 1900,500", "WINDOW 4500,0");
        Assert.Single(session.Drawing.Entities.OfType<WallEntity>());
        Assert.Empty(session.Drawing.Entities.OfType<LineEntity>());
        var before = session.Drawing.Entities.OfType<InsertEntity>().Select(i => i.At).ToList();
        On(session, "OPENINGEDIT ALL  Height 2400 Sill 600 Move 200 ");
        var now = session.Drawing.Entities.OfType<InsertEntity>().ToList();
        Assert.All(now, i => Assert.Equal(2400, i.Height));
        Assert.Equal([0, 600], now.Select(i => i.Sill).Order());
        Assert.All(now.Zip(before), p => Assert.Equal(200, p.First.At.X - p.Second.X, 3));
    }

    [Fact]
    public void Writing_is_lined_up_pushed_apart_and_fitted()
    {
        var session = Run("TEXT 0,0 200 0 ONE", "TEXT 300,50 200 0 TWO", "TEXT 9000,0 500 0 A VERY LONG NAME", "RECTANG 8500,-1000 10500,1000", "TEXTALIGN ALL  Left ");
        List<TextEntity> Texts() => session.Drawing.Entities.OfType<TextEntity>().ToList();
        double Left(Entity e) => Geo.Flatten(e.Curves(session.Drawing)).Min(p => p.X);
        Assert.Single(Texts().Select(t => Math.Round(Left(t), 3)).Distinct());
        On(session, "TEXTSPREAD ALL ");
        var ys = Texts().Select(t => t.At.Y).Order().ToList();
        Assert.True(ys[1] - ys[0] > 200 && ys[2] - ys[1] > 200);

        var fit = Run("TEXT 8600,0 500 0 A VERY LONG NAME", "RECTANG 8500,-1000 14500,1000");
        fit.Drawing.Replace(fit.Drawing.Entities.OfType<PolyEntity>().Single() with { Vertices = [new(new(8500, -1000)), new(new(12500, -1000)), new(new(12500, 1000)), new(new(8500, 1000))] });
        On(fit, "TEXTFIT ALL ");
        var points = Geo.Flatten(fit.Drawing.Entities.OfType<TextEntity>().Single().Curves(fit.Drawing));
        Assert.True(points.Min(p => p.X) >= 8500 && points.Max(p => p.X) <= 12500);
    }

    [Fact]
    public void Shapes_are_numbered_with_their_areas_in_a_table()
    {
        var session = Run("RECTANG 0,0 3000,2000", "RECTANG 4000,0 6000,2000", "AREATABLE ALL  P 0,-2000", "LINEGRID 2 3 0,-9000 3000,-7000");
        var words = session.Drawing.Entities.OfType<TextEntity>().Select(t => t.Text).ToList();
        Assert.All(new[] { "P1", "P2", "6.00 m²", "4.00 m²", "10.00" }, w => Assert.Contains(w, words));
    }

    [Fact]
    public void Areas_exempt_from_fsi_are_left_out_of_it()
    {
        var session = Run("PLOTLINE 0,0 20000,10000", "BUILTUP 1000,1000 11000,9000", "BUILTUP Exempt 1000,1000 3000,3000");
        string Value(string row) => Row(session, "Areas", row)[1];
        Assert.Equal("0.38", Value("FSI"));
        Assert.Equal("4", Value("Exempt from FSI m²"));
    }

    [Fact]
    public void A_permit_copy_is_on_permit_layers_and_the_drawing_is_not_touched()
    {
        var session = Run([.. Six, "STAIR 0,-9000 1,-9000", "RECTANG 0,0 100,100"]);
        var before = session.Drawing.Entities.Select(e => e.Layer).ToList();
        var (copy, moved) = Permit.Copy(session.Drawing);
        Assert.NotEmpty(moved);
        Assert.Contains(copy.Entities, e => e.Layer.StartsWith("BP-", StringComparison.Ordinal));
        Assert.Equal(before, session.Drawing.Entities.Select(e => e.Layer));
    }

    [Theory]
    [InlineData("AUTODIM Grid")]
    [InlineData("AUTODIM Columns")]
    public void Dimensions_run_again_replace_themselves(string line)
    {
        var session = Run([.. Six, "GRID Columns ALL", line]);
        var count = session.Drawing.Entities.OfType<DimEntity>().Count();
        Assert.True(count > 0);
        On(session, line);
        Assert.Equal(count, session.Drawing.Entities.OfType<DimEntity>().Count());
    }
}
