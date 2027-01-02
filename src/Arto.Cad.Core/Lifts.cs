using System.Globalization;

namespace Arto.Cad;

/// <summary>A lift shaft: its walls, car and doors in plan, and the pit, landings and overhead in section.</summary>
public sealed class LiftDesign : Design
{
    public override string Name => "LIFT";
    public override string Prefix => "L";
    public override string[] Views => ["Plan", "Section"];
    public override string Corner => "Specify the middle of the landing door, on the outer face";
    public override string Way => "Specify the direction into the lift";

    public override Input[] Inputs { get; } =
    [
        new("Width", "Clear shaft width", 1800, 72),
        new("Depth", "Clear shaft depth", 2000, 78),
        new("WAll", "Shaft wall", 230, 9),
        new("CarWidth", "Car width", 1100, 44),
        new("CarDepth", "Car depth", 1400, 56),
        new("DOor", "Door width", 800, 32),
        new("Gap", "Gap between car and landing", 30, 1.25),
        new("Floors", "Landings served", 2, Plain: true),
        new("Rise", "Floor-to-floor height", 3000, 120),
        new("Pit", "Pit depth", 1400, 56),
        new("Overhead", "Overhead above the top landing", 4200, 168),
        new("MachineRoom", "Machine room height (0 for none)", 2400, 96),
        new("SLab", "Slabs", 200, 8),
        new("CarHeight", "Car height", 2400, 96),
        new("DoorHeight", "Door height", 2100, 84),
        Mark
    ];

    public override void Follow(Answers answers, Drawing drawing)
    {
        if (NextLevel(drawing) is { } rise) answers.Set("Rise", rise);
        var floors = drawing.Levels.Count(l => Levels.IsFloor(l.Name));
        if (floors > 1) answers.Set("Floors", floors);
    }

    public override string Summary(Answers a)
    {
        double N(string key) => a.Number(key);
        if (new[] { "Width", "Depth", "WAll", "CarWidth", "CarDepth", "DOor", "Rise", "Pit", "SLab", "CarHeight", "DoorHeight" }.Any(k => N(k) <= 0)) throw No("Every size of a lift is more than 0.");
        if (N("CarWidth") >= N("Width")) throw No("The car is not narrower than the shaft.");
        if (N("CarDepth") + N("Gap") >= N("Depth")) throw No("The car and its gap do not fit the depth of the shaft.");
        if (N("DOor") > N("CarWidth")) throw No("The door is wider than the car.");
        if (N("DOor") > N("Width") - 200) throw No("The door leaves less than 100 mm of wall on each side.");
        if (N("Floors") is < 2 or > 60 || N("Floors") % 1 != 0) throw No("A lift serves from 2 to 60 landings.");
        if (N("Rise") <= N("DoorHeight")) throw No("The floor-to-floor height is not more than the door height.");
        if (N("Overhead") <= N("CarHeight")) throw No("The overhead must be more than the car height.");
        return string.Create(CultureInfo.InvariantCulture, $"Shaft {Size(a, N("Width"))} x {Size(a, N("Depth"))}, car {Size(a, N("CarWidth"))} x {Size(a, N("CarDepth"))}, {N("Floors"):0} landings.");
    }

    public override void Draw(Sketch to, Answers a, string view)
    {
        if (view == "Plan") Plan(to, a);
        else Section(to, a);
    }

    private static void Plan(Sketch k, Answers a)
    {
        const string L = "A-FLOR-EVTR";
        var (w, d, wall, door) = (a.Number("Width"), a.Number("Depth"), a.Number("WAll"), a.Number("DOor"));
        var (cw, cd, gap) = (a.Number("CarWidth"), a.Number("CarDepth"), a.Number("Gap"));
        // Along x into the lift from the outer face of the front wall, y across it.
        var x = wall + gap;
        k.Box(x, -cw / 2, x + cd, cw / 2, L);
        // A wall of its own with a gap for the landing door, so that it is joined, hatched and measured like any other.
        var half = wall / 2;
        Pt[] path = [new(half, door / 2), new(half, w / 2 + half), new(wall + d + half, w / 2 + half), new(wall + d + half, -w / 2 - half), new(half, -w / 2 - half), new(half, -door / 2)];
        k.Wall(path, wall);
        k.Line(x, -cw / 2, x + cd, cw / 2, L);
        k.Line(x, cw / 2, x + cd, -cw / 2, L);
        // The landing door in two leaves, and the car door behind it.
        k.Box(wall - 40, -door / 2, wall, 0, L);
        k.Box(wall - 40, 0, wall, door / 2, L);
        k.Line(x + 30, -door / 2, x + 30, door / 2, L);
        k.Word(x + cd / 2 + Sketch.Text, 0, $"LIFT {a["Mark"]}", L, Math.PI / 2);
        k.Word(x + cd / 2 - Sketch.Text, 0, $"{k.Size(cw)} x {k.Size(cd)}", L, Math.PI / 2, Sketch.Text * 0.8);
    }

    private static void Section(Sketch k, Answers a)
    {
        const string cut = "A-SECT", seen = "A-ELEV", words = "A-ANNO-TEXT";
        var (d, w, rise, pit, slab) = (a.Number("Depth"), a.Number("WAll"), a.Number("Rise"), a.Number("Pit"), a.Number("SLab"));
        var (over, room, doors) = (a.Number("Overhead"), a.Number("MachineRoom"), a.Number("DoorHeight"));
        var floors = (int)a.Number("Floors");
        var travel = (floors - 1) * rise;
        var top = travel + over;
        k.Line(0, 0, -w, 0, cut);
        k.Box(-w, -pit - slab, d + w, -pit, cut, true);
        k.Box(d, -pit, d + w, top, cut, true);
        k.Box(-w, top, d + w, top + slab, cut, true);
        var from = -pit;
        for (var i = 0; i < floors; i++)
        {
            var level = i * rise;
            // The front wall is open at each landing for the door.
            k.Box(-w, from, 0, level, cut, true);
            k.Box(-w * 0.6, level, -w * 0.4, level + doors, seen);
            from = level + doors;
            k.Shape([new(-w - 600, level), new(-w, level), new(-w, level - slab), new(-w - 600, level - slab)], cut, true);
            k.Level(-w - 2300, level, -w - 600, i == 0 ? "LANDING 0" : $"LANDING +{k.Size(level)}");
        }
        k.Box(-w, from, 0, top, cut, true);
        var gap = a.Number("Gap");
        k.Box(gap, 0, gap + a.Number("CarDepth"), a.Number("CarHeight"), seen);
        k.Word(gap + a.Number("CarDepth") / 2, a.Number("CarHeight") / 2, "CAR", words);
        k.Line(gap + a.Number("CarDepth") / 2, a.Number("CarHeight"), gap + a.Number("CarDepth") / 2, top, seen);
        if (room > 0)
        {
            var at = top + slab;
            k.Box(-w, at, 0, at + room, cut, true);
            k.Box(d, at, d + w, at + room, cut, true);
            k.Box(-w, at + room, d + w, at + room + slab, cut, true);
            k.Word(d / 2, at + room / 2, "MACHINE ROOM", words);
        }
        var side = d + w + 600;
        k.Dim(d + w, -pit, d + w, 0, side, 0, "PIT <>");
        k.Dim(d + w, 0, d + w, travel, side, 0, "TRAVEL <>");
        k.Dim(d + w, travel, d + w, top, side, 0, "OVERHEAD <>");
        k.Dim(0, -pit - slab, d, -pit - slab, 0, -pit - slab - 500);
        k.Word(d / 2, -pit - slab - 1200, $"LIFT {a["Mark"]} SECTION", words, 0, Sketch.Text * 1.4);
    }
}

/// <summary>An escalator in plan and side elevation, from its rise, slope and step width.</summary>
public sealed class EscalatorDesign : Design
{
    public override string Name => "ESCALATOR";
    public override string Prefix => "ES";
    public override string[] Views => ["Plan", "Elevation"];
    public override string Corner => "Specify the right-hand corner of the lower landing";
    public override string Way => "Specify the direction of climbing";

    public override Input[] Inputs { get; } =
    [
        new("Rise", "Rise", 4000, 156),
        new("Angle", "Slope in degrees", 30, Plain: true),
        new("Width", "Step width", 1000, 40),
        new("Side", "Balustrade on each side", 300, 12),
        new("LAnding", "Flat length at each end", 2500, 96),
        new("STep", "Step depth", 400, 16),
        new("Truss", "Truss depth", 1100, 44),
        new("Handrail", "Handrail height", 900, 36),
        Mark
    ];

    public override void Follow(Answers answers, Drawing drawing)
    {
        if (NextLevel(drawing) is { } rise) answers.Set("Rise", rise);
    }

    private static double Run(Answers a) => a.Number("Rise") / Math.Tan(a.Number("Angle") * Math.PI / 180);

    public override string Summary(Answers a)
    {
        var (rise, angle, width) = (a.Number("Rise"), a.Number("Angle"), a.Number("Width"));
        if (rise <= 0 || rise > 60000) throw No("The rise must be more than 0.");
        if (angle is < 20 or > 35) throw No("The slope is from 20 to 35 degrees; 30 is usual.");
        if (angle > 30 && rise > 6000) throw No("Steeper than 30 degrees is only for a rise of up to 6 m.");
        if (width is < 500 or > 1200) throw No("The step width is from 500 to 1200 mm.");
        if (a.Number("LAnding") < 1200) throw No("The flat length at each end is 1200 mm or more.");
        if (a.Number("STep") < 100 || a.Number("Truss") <= 0 || a.Number("Side") <= 0 || a.Number("Handrail") <= 100) throw No("Every size of an escalator is more than 0.");
        return string.Create(CultureInfo.InvariantCulture, $"{Size(a, Math.Round(Run(a) + 2 * a.Number("LAnding")))} long, {Size(a, width + 2 * a.Number("Side"))} wide, at {angle:0.#} degrees.");
    }

    public override void Draw(Sketch k, Answers a, string view)
    {
        const string L = "A-FLOR-STRS", words = "A-ANNO-TEXT";
        const double t = Sketch.Text;
        var (run, rise, land, side, width) = (Run(a), a.Number("Rise"), a.Number("LAnding"), a.Number("Side"), a.Number("Width"));
        var length = run + 2 * land;
        if (view == "Plan")
        {
            var all = width + 2 * side;
            k.Box(0, 0, length, all, L);
            foreach (var y in new[] { side, side + width }) k.Line(0, y, length, y, L);
            var steps = Math.Max(1, (int)Math.Round(run / a.Number("STep")));
            for (var i = 0; i <= steps; i++) k.Line(land + run * i / steps, side, land + run * i / steps, side + width, L);
            // The comb plates.
            foreach (var x in new[] { land / 2, length - land / 2 }) k.Line(x, side, x, side + width, L);
            k.Arrow(length * 0.3, all / 2, length * 0.7, all / 2, L, 250);
            k.Word(length / 2, all / 2 + t * 1.5, "UP", L);
            k.Word(length / 2, all / 2 - t * 1.5, $"ESCALATOR {a["Mark"]}", L);
            return;
        }
        var (deep, rail, angle) = (a.Number("Truss"), a.Number("Handrail"), a.Number("Angle") * Math.PI / 180);
        const string seen = "A-ELEV";
        k.Line(0, 0, land, 0, seen);
        k.Line(land, 0, land + run, rise, seen);
        k.Line(land + run, rise, length, rise, seen);
        // The underside of the truss runs beside the slope, its depth square to it.
        var shift = deep * Math.Tan(angle / 2);
        Pt[] under = [new(0, 0), new(0, -deep), new(land + shift, -deep), new(land + run + shift, rise - deep), new(length, rise - deep), new(length, rise)];
        for (var i = 0; i + 1 < under.Length; i++) k.Line(under[i].X, under[i].Y, under[i + 1].X, under[i + 1].Y, seen);
        foreach (var up in new[] { rail, rail - 80 })
        {
            k.Line(land * 0.3, up, land, up, seen);
            k.Line(land, up, land + run, rise + up, seen);
            k.Line(land + run, rise + up, length - land * 0.3, rise + up, seen);
        }
        k.Line(land * 0.3, 0, land * 0.3, rail, seen);
        k.Line(length - land * 0.3, rise, length - land * 0.3, rise + rail, seen);
        k.Level(-1800, 0, 0, "FLOOR 0");
        k.Level(-1800, rise, land + run, $"FLOOR +{k.Size(rise)}");
        k.Dim(0, -deep, land, -deep, 0, -deep - 500);
        k.Dim(land, -deep, land + run, -deep, 0, -deep - 500);
        k.Dim(land + run, -deep, length, -deep, 0, -deep - 500);
        k.Dim(length, 0, length, rise, length + 500, 0);
        k.Word(length / 2, -deep - 1200, $"ESCALATOR {a["Mark"]} ELEVATION, {a["Angle"]} DEGREES", words, 0, t * 1.4);
    }
}

/// <summary>A balustrade in elevation, level or on a slope: posts, handrail, bottom rail and balusters no farther apart than asked.</summary>
public sealed class BalustradeDesign : Design
{
    public override string Name => "BALUSTRADE";
    public override string Prefix => "BL";
    public override string[] Views => ["Elevation"];
    public override string Corner => "Specify the lower left corner";

    public override Input[] Inputs { get; } =
    [
        new("Length", "Length on plan", 3000, 120),
        new("Height", "Handrail height", 900, 36),
        new("Rise", "Rise over the length (0 for level)"),
        new("POsts", "Greatest distance between posts", 1200, 48),
        new("PostSize", "Post size", 50, 2),
        new("Baluster", "Baluster size", 12, 0.5),
        new("Gap", "Greatest clear gap", 100, 4),
        new("BOttom", "Clear under the bottom rail", 100, 4),
        new("RAil", "Depth of the rails", 50, 2),
        Mark
    ];

    private static (int Bays, double Bay, int Each) Work(Answers a)
    {
        double N(string key) => a.Number(key);
        var length = N("Length");
        if (length <= 0 || new[] { "POsts", "PostSize", "Baluster", "Gap", "RAil" }.Any(k => N(k) <= 0)) throw No("Every size of a balustrade is more than 0.");
        if (N("Height") <= 2 * N("RAil") + N("BOttom")) throw No("The handrail height leaves no room for balusters.");
        if (N("Rise") >= length * 1.7) throw No("The slope is under 60 degrees.");
        var bays = Math.Max(1, (int)Math.Ceiling((length - N("PostSize")) / N("POsts") - 1e-9));
        var bay = (length - N("PostSize")) / bays;
        var clear = bay - N("PostSize");
        if (clear <= 0) throw No("The posts are too close together.");
        // n balusters leave n + 1 gaps.
        var each = Math.Max(0, (int)Math.Ceiling((clear - N("Gap")) / (N("Gap") + N("Baluster")) - 1e-9));
        if (bays * (each + 1) > 5000) throw No("That is too many balusters to draw.");
        return (bays, bay, each);
    }

    public override string Summary(Answers a)
    {
        var (bays, bay, each) = Work(a);
        var gap = (bay - a.Number("PostSize") - each * a.Number("Baluster")) / (each + 1);
        return string.Create(CultureInfo.InvariantCulture, $"{bays + 1} posts, {bays * each} balusters, {Size(a, gap)} clear between them.");
    }

    public override void Draw(Sketch k, Answers a, string view)
    {
        const string L = "A-ELEV";
        var (bays, bay, each) = Work(a);
        var (length, high, post, bar, bottom, rail) = (a.Number("Length"), a.Number("Height"), a.Number("PostSize"), a.Number("Baluster"), a.Number("BOttom"), a.Number("RAil"));
        var slope = a.Number("Rise") / length;
        double Y(double x) => x * slope;
        void Upright(double x, double wide, double from, double to) =>
            k.Shape([new(x, Y(x) + from), new(x + wide, Y(x + wide) + from), new(x + wide, Y(x + wide) + to), new(x, Y(x) + to)], L);
        void Rail(double from, double to) => k.Shape([new(0, from), new(length, Y(length) + from), new(length, Y(length) + to), new(0, to)], L);
        k.Line(0, 0, length, Y(length), L);
        Rail(high - rail, high);
        Rail(bottom, bottom + rail);
        var gap = (bay - post - each * bar) / (each + 1);
        for (var i = 0; i <= bays; i++)
        {
            Upright(i * bay, post, 0, high - rail);
            if (i == bays) break;
            for (var j = 0; j < each; j++) Upright(i * bay + post + gap + j * (gap + bar), bar, bottom + rail, high - rail);
        }
        for (var i = 0; i < bays; i++) k.Dim(i * bay + post / 2, 0, (i + 1) * bay + post / 2, 0, 0, -500);
        k.Dim(0, 0, 0, high, -500, 0);
        k.Word(length / 2, -1100, $"BALUSTRADE {a["Mark"]} ELEVATION", "A-ANNO-TEXT", 0, Sketch.Text * 1.4);
    }
}
