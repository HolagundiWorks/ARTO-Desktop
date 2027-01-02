using System.Globalization;

namespace Arto.Cad;

/// <summary>
/// A staircase worked out from what it was asked to be, in millimetres. A flight of n risers has n - 1 treads: its last
/// riser is the edge of the landing or floor it arrives at.
/// </summary>
public sealed record Stair(string Kind, double Rise, double Width, int First, int Second, int Winders, double Going, double Landing, double Well, double Waist, double Slab, bool Folded = false)
{
    /// <summary>All the risers. Winders are treads, with one riser fewer between them.</summary>
    public int Risers => First + Second + (Winders > 0 ? Winders - 1 : 0);
    public double Riser => Rise / Risers;
    public bool Two => Kind != "Straight";
    /// <summary>The stair comes back on itself, beside the first flight.</summary>
    public bool Returns => Kind is "Dogleg" or "UShape";
    public double FirstRun => (First - 1) * Going;
    public double SecondRun => Two ? (Second - 1) * Going : 0;
    public double Pitch => Math.Atan2(Riser, Going);
    /// <summary>Across both flights, or one.</summary>
    public double Across => Returns ? 2 * Width + Well : Width;
    /// <summary>The going of a winder along the middle of the flight.</summary>
    public double WinderGoing => Winders == 0 ? 0 : (Kind == "LShape" ? Math.PI / 4 * Width : Math.PI / 2 * Width + Well) / Winders;
    public double LandingLevel => First * Riser;

    /// <summary>Risers of at most <paramref name="riserMax"/>, and treads of <paramref name="going"/>.</summary>
    public static Stair For(double rise, double width, bool dogleg, double riserMax, double going) =>
        Work(dogleg ? "Dogleg" : "Straight", rise, width, riserMax, 0, 0, going, 0, 0, false, 150, 150);

    public static Stair Of(Answers a) => Work(a["Kind"], a.Number("Rise"), a.Number("Width"), a.Number("RIser"), (int)a.Number("Number"), (int)a.Number("First"),
        a.Number("Tread"), a.Number("LAnding"), a.Number("WEll"), a.Yes("WInders"), a.Number("WAist"), a.Number("SLab"), (int)a.Number("WinderCount")) with
        { Folded = a["Construction"] == "Folded" };

    private static Stair Work(string kind, double rise, double width, double riserMax, int number, int first, double going, double landing, double well,
        bool winders, double waist, double slab, int perTurn = 0)
    {
        static InvalidOperationException No(string why) => new(why);
        if (!(rise > 0 && width > 0 && riserMax > 0 && going > 0 && waist > 0 && slab > 0)) throw No("Stair dimensions and slab thicknesses must be positive.");
        if (rise > 12000) throw No("A stair climbs one floor: the rise is more than 12 m.");
        if (width is < 300 or > 10000 || going is < 100 or > 1000) throw No("The width is 300 to 10000 mm and the tread 100 to 1000 mm.");
        var two = kind != "Straight";
        if (perTurn is < 0 or > 3) throw No("Use 1, 2 or 3 winders per quarter turn, or 0 for the default.");
        var turned = two && winders ? (kind == "LShape" ? 1 : 2) * (perTurn == 0 ? 3 : perTurn) : 0;
        var spare = turned > 0 ? turned - 1 : 0;
        var least = two ? 4 + spare : 2;
        var risers = number > 0 ? number : Math.Max((int)Math.Ceiling(rise / riserMax - 1e-9), least);
        if (risers < least || risers > 200) throw No($"This stair needs from {least} to 200 risers.");
        var flights = risers - spare;
        var one = !two ? flights : first > 0 ? first : (flights + 1) / 2;
        if (two && (one < 2 || flights - one < 2)) throw No($"The first flight has from 2 to {flights - 2} risers.");
        if (kind != "UShape") well = 0;
        if (landing <= 0 || turned > 0) landing = width;
        if (two && landing < width) throw No("The landing is as deep as the flight is wide, or deeper.");
        return new(kind, rise, width, one, two ? flights - one : 0, turned, going, landing, well, waist, slab);
    }

    /// <summary>The boundaries between winders in local plan coordinates, from the inside of the turn out.</summary>
    internal IEnumerable<(Pt Inner, Pt Outer)> WinderLines()
    {
        if (Winders == 0) yield break;
        var (x, w) = (FirstRun, Width);
        var count = Returns ? Winders / 2 : Winders;
        for (var i = 1; i < count; i++)
        {
            var angle = Math.PI * i / (2 * count);
            yield return (new(x, w), angle <= Math.PI / 4
                ? new(x + w * Math.Tan(angle), 0) : new(x + w, w - w / Math.Tan(angle)));
        }
        if (!Returns) yield break;
        yield return (new(x, Across / 2), new(x + w, Across / 2));
        for (var i = count - 1; i > 0; i--)
        {
            var angle = Math.PI * i / (2 * count);
            yield return (new(x, Across - w), angle <= Math.PI / 4
                ? new(x + w * Math.Tan(angle), Across) : new(x + w, Across - w + w / Math.Tan(angle)));
        }
    }

    // Quantities, in metres.

    private double Slope(double run) => run / Math.Cos(Pitch) / 1000;
    private double W => Width / 1000;
    private double LandingArea => !Two || Winders > 0 ? 0 : Landing * Across / 1e6;
    private double WinderArea => Winders == 0 ? 0 : (Kind == "LShape" ? Width * Width : Width * Across) / 1e6;
    private double WinderPitch => Winders == 0 ? 0 : Math.Atan2(Riser, WinderGoing);
    private double Inclined => (Slope(FirstRun) + Slope(SecondRun)) * W + (Winders > 0 ? WinderArea / Math.Cos(WinderPitch) : 0);

    private double Developed => Treads + RiserFaces;
    public double WaistConcrete => (Folded ? Developed : Inclined) * Waist / 1000;
    public double StepConcrete => Folded ? 0 : ((First - 1) * Going + Math.Max(0, Second - 1) * Going) * Width * Riser / 2 / 1e9 + WinderArea * Riser / 2000;
    public double LandingConcrete => LandingArea * Slab / 1000;
    public double Concrete => WaistConcrete + StepConcrete + LandingConcrete;
    public double Soffit => (Folded ? Developed : Inclined) + LandingArea;
    public double RiserFaces => Risers * Riser / 1000 * W;
    /// <summary>Both edges of the flights: the waist and the ends of the steps.</summary>
    public double Edges => Folded ? 2 * Developed * Waist / Width : 2 * ((Slope(FirstRun) + Slope(SecondRun)) * Waist / 1000 + (First - 1 + Math.Max(0, Second - 1)) * Going * Riser / 2e6);
    public double Shuttering => Soffit + RiserFaces + Edges;
    public double Treads => (FirstRun + SecondRun) * Width / 1e6 + WinderArea;
    /// <summary>Tread and landing tops, and the risers.</summary>
    public double Finish => Treads + LandingArea + RiserFaces;
    public double Skirting => (First + Second - 2) * (Going + Riser) / 1000 + (Two && Winders == 0 ? (Returns ? Across + 2 * Landing : 2 * Landing) / 1000 : 0);

    /// <summary>A set of bars: how many, how long each in metres, and what they weigh in kilograms.</summary>
    public sealed record Bars(string Where, string What, double Diameter, double Spacing, int Count, double Length)
    {
        public double Weight => Count * Length * Diameter * Diameter / 162;
    }

    /// <summary>The main bars along each flight, anchored at both ends, and the distribution bars across them.</summary>
    public IEnumerable<Bars> Steel(double main, double mainAt, double dist, double distAt, double cover, double anchorage)
    {
        if (!(main > 0 && dist > 0 && mainAt >= 25 && distAt >= 25 && cover >= 0 && cover * 2 < Width)) throw new InvalidOperationException("The bars need a diameter, a spacing of 25 mm or more and a cover that fits the flight.");
        int Along(double length, double at) => (int)Math.Floor(Math.Max(0, length - 2 * cover) / at) + 1;
        foreach (var (name, run) in new[] { ("Flight 1", FirstRun), ("Flight 2", SecondRun), ("Winders", Winders > 0 ? Winders * WinderGoing : 0) })
        {
            if (run <= 0) continue;
            var slope = Folded ? run + Riser * (name switch { "Flight 1" => First, "Flight 2" => Second, _ => Winders - 1 })
                : run / Math.Cos(name == "Winders" ? WinderPitch : Pitch);
            yield return new(name, "Main", main, mainAt, Along(Width, mainAt), (slope + 2 * anchorage * main) / 1000);
            yield return new(name, "Distribution", dist, distAt, Along(slope, distAt), (Width - 2 * cover) / 1000);
        }
        if (!Two || Winders > 0) yield break;
        var across = Returns ? Across : Width;
        yield return new("Landing", "Main", main, mainAt, Along(across, mainAt), (Landing + 2 * anchorage * main) / 1000);
        yield return new("Landing", "Distribution", dist, distAt, Along(Landing, distAt), (across - 2 * cover) / 1000);
    }
}

public sealed class StairDesign : Design
{
    public override string Name => "STAIR";
    public override string Prefix => "ST";
    public override string[] Views => ["Plan", "Section"];
    public override string Corner => "Specify the outer corner of the first step (right-hand when it turns left)";
    public override string Way => "Specify the direction of climbing";

    public override Input[] Inputs { get; } =
    [
        new("Kind", "Kind", Choices: ["Straight", "Dogleg", "LShape", "UShape"]),
        new("Rise", "Floor-to-floor height", 3000, 120),
        new("Width", "Flight width", 1000, 42),
        new("RIser", "Greatest riser", 175, 7),
        new("Number", "Number of risers (0 works it out)", Plain: true),
        new("Tread", "Tread", 250, 10),
        new("First", "Risers in the first flight (0 for half)", Plain: true),
        new("LAnding", "Landing depth (0 for the flight width)"),
        new("WEll", "Well between the flights (U-shaped)", 150, 6),
        new("TUrn", "Turns to the", Choices: ["Left", "Right"]),
        new("WInders", "Winders instead of the landing", Choices: ["No", "Yes"]),
        new("WinderCount", "Winders per quarter turn (0 for auto)", Plain: true),
        new("Construction", "Stair construction", Choices: ["Waist slab", "Folded"]),
        new("WAist", "Flight slab thickness", 150, 6),
        new("SLab", "Landing and floor slab thickness", 150, 6),
        new("RType", "Railing type", Choices: ["Balusters", "Glass", "Horizontal", "Solid", "None"]),
        new("RAiling", "Railing height", 900, 36),
        new("RAilSides", "Railing sides (going up)", Choices: ["Both", "Left", "Right"]),
        new("RNumbers", "Riser numbering", Choices: ["Both", "Plan", "Section", "None"]),
        new("BReak", "Plan break mark", Choices: ["Yes", "No"]),
        new("DIMs", "Dimensions on", Choices: ["Section", "Both", "None"]),
        new("Bars", "Bars in the section", Choices: ["No", "Yes"]),
        new("MAin", "Main bar diameter", 12, 12 / 25.4),
        new("MainSpacing", "Main bar spacing", 150, 6),
        new("DIst", "Distribution bar diameter", 8, 8 / 25.4),
        new("DistSpacing", "Distribution bar spacing", 200, 8),
        new("COver", "Cover", 25, 1),
        new("SteelGrade", "Steel grade", Choices: ["Unspecified","Fe415","Fe500","Fe500D","Fe550","Fe550D"]),
        Mark
    ];

    public override void Follow(Answers answers, Drawing drawing)
    {
        if (NextLevel(drawing) is { } rise) answers.Set("Rise", rise);
        answers.Set("SLab", Standards.Height(drawing, "slab"));
    }

    internal static string AutoSection(Drawing drawing, Answers answers)
    {
        var design = (StairDesign)answers.Design;
        var floor = drawing.Levels.FirstOrDefault(l => l.Name == drawing.CurrentLevel)?.Elevation ?? 0;
        var at = new Pt(0, floor);
        if (!drawing.Levels.Any(l => Levels.IsFloor(l.Name))) Levels.Add(drawing, DrawingSet.FirstFloor, 0);
        var name = answers["Mark"] + "-Section";
        for (var n = 2; drawing.Levels.Any(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); n++)
            name = $"{answers["Mark"]}-Section-{n}";
        Levels.Add(drawing, name, 0);
        Design.Place(drawing, design.Made(drawing, answers, "Section", at, 0, namedSection: true), name);
        Levels.Annotate(drawing, name);
        return $"Stair section drawn on {name}.";
    }

    public override string Summary(Answers a)
    {
        if (a.Number("WinderCount") % 1 != 0) throw No("Enter a whole number of winders.");
        var s = Stair.Of(a);
        if (s.Folded && s.Waist >= Math.Min(s.Riser, Math.Min(s.Going, s.Winders > 0 ? s.WinderGoing : s.Going)))
            throw No("The folded slab must be thinner than the riser and the going.");
        if (a["RType"] != "None" && a.Number("RAiling") is > 0 and < 50)
            throw No("Give a railing height of at least 50 mm, or zero for no railing.");
        Steel(a, s);
        return $"{s.Risers} risers of {Size(a, s.Riser)}, treads of {Size(a, s.Going)}, "
            + (s.Two ? $"flights of {s.First} and {s.Second} risers{(s.Winders > 0 ? $" with {s.Winders} winders" : "")}." : "one flight.");
    }

    public override bool Uses(Answers a, string key) => key switch
    {
        "First" or "TUrn" => a["Kind"] != "Straight",
        "LAnding" => a["Kind"] != "Straight" && !a.Yes("WInders"),
        "WEll" => a["Kind"] == "UShape",
        "WInders" => a["Kind"] != "Straight",
        "WinderCount" => a["Kind"] != "Straight" && a.Yes("WInders"),
        "RAiling" or "RAilSides" => a["RType"] != "None",
        _ => true
    };

    public static List<Stair.Bars> Steel(Answers a, Stair s) =>
        s.Steel(a.Number("MAin"), a.Number("MainSpacing"), a.Number("DIst"), a.Number("DistSpacing"), a.Number("COver"), 40).ToList();

    // The usual limits for homes in the National Building Code of India, given as advice and never enforced.
    public override IEnumerable<string> Remarks(Answers a)
    {
        var s = Stair.Of(a);
        if (s.Riser > 190.5) yield return "The riser is over 190 mm, the usual limit in homes.";
        if (s.Going < 249) yield return "The tread is under 250 mm, the usual least in homes.";
        if (Math.Max(s.First, s.Second) > 15) yield return "A flight has more than 15 risers; a landing is usual before that.";
        if (s.Winders > 0 && s.WinderGoing < 200) yield return "The winders are narrow at the middle of the flight.";
    }

    public override void Draw(Sketch to, Answers a, string view)
    {
        var s = Stair.Of(a);
        if (view == "Plan") Plan(to, a, s);
        else Section(to, a, s);
    }

    private static string Counted(Sketch k, int treads, double going) => $"{treads} x {k.Size(going)} = {k.Size(treads * going)}";

    private static void Plan(Sketch k, Answers a, Stair s)
    {
        const string L = "A-FLOR-STRS";
        const double t = Sketch.Text;
        var (w, g, l1, l2) = (s.Width, s.Going, s.FirstRun, s.SecondRun);
        var (land, all) = (s.Landing, s.Across);
        var u0 = l1 + land - w;
        k.Shape(s.Kind switch
        {
            "Straight" => [new(0, 0), new(l1, 0), new(l1, w), new(0, w)],
            "LShape" => [new(0, 0), new(l1 + land, 0), new(l1 + land, w + l2), new(u0, w + l2), new(u0, w), new(0, w)],
            // Round the well, when there is one.
            _ => (Pt[])[new(0, 0), new(l1 + land, 0), new(l1 + land, all), new(l1 - l2, all), new(l1 - l2, all - w), .. s.Well > 0 ? (Pt[])[new(l1, all - w), new(l1, w)] : [], new(0, w)]
        }, L);
        // The first riser is an end of the outline; so is the last one of a straight flight.
        for (var i = 1; i <= s.First - (s.Two ? 1 : 2); i++) k.Line(i * g, 0, i * g, w, L);
        for (var i = 0; i < s.Second - 1; i++)
            if (s.Returns) k.Line(l1 - i * g, all - w, l1 - i * g, all, L);
            else k.Line(u0, w + i * g, u0 + w, w + i * g, L);
        if (s.Returns && s.Well == 0) k.Line(Math.Max(0, l1 - l2), w, l1, w, L);
        if (s.Winders > 0)
        {
            foreach (var (inside, outside) in s.WinderLines()) k.Line(inside.X, inside.Y, outside.X, outside.Y, L);
            if (s.Returns && s.Well > 0) k.Line(l1, w, l1, all - w, L);
        }

        if (a["RType"] != "None" && a.Number("RAiling") > 0)
        {
            // The plan is drawn turning left, then reflected for a right turn.
            var inset = Math.Min(50, w / 8);
            var inner = a["TUrn"] == "Right" ? "Right" : "Left";
            void Rail(bool inside)
            {
                var y = inside ? w - inset : inset;
                var x = inside ? u0 + inset : l1 + land - inset;
                var path = new List<Pt> { new(0, y) };
                if (!s.Two) path.Add(new(l1, y));
                else if (!s.Returns) path.AddRange([new(x, y), new(x, w + l2)]);
                else
                {
                    var back = all - y;
                    path.AddRange([new(x, y), new(x, back), new(l1 - l2, back)]);
                }
                for (var i = 1; i < path.Count; i++)
                    k.Line(path[i - 1].X, path[i - 1].Y, path[i].X, path[i].Y, L);
                foreach (var p in path) k.Circle(p.X, p.Y, 25, L);
            }
            if (a["RAilSides"] is "Both" || a["RAilSides"] == inner) Rail(true);
            if (a["RAilSides"] is "Both" || a["RAilSides"] != inner) Rail(false);
        }
        var head = Math.Min(g * 0.6, w / 6);
        var middle = l1 + land / 2;
        if (!s.Two) k.Arrow(g / 2, w / 2, l1 - g / 2, w / 2, L, head);
        else if (s.Returns)
        {
            k.Line(g / 2, w / 2, middle, w / 2, L);
            k.Line(middle, w / 2, middle, all - w / 2, L);
            k.Arrow(middle, all - w / 2, l1 - l2 + g / 2, all - w / 2, L, head);
        }
        else
        {
            k.Line(g / 2, w / 2, u0 + w / 2, w / 2, L);
            k.Arrow(u0 + w / 2, w / 2, u0 + w / 2, w + l2 - g / 2, L, head);
        }
        var size = Math.Min(t * 0.8, Math.Min(g * 0.42, w / 9));
        if (a["RNumbers"] is "Both" or "Plan")
        {
            var number = 0;
            foreach (var edge in StairProjection.Edges(s))
            {
                var point = edge.Right + (edge.Left - edge.Right) * 0.32;
                k.Word(point.X, point.Y, (++number).ToString(System.Globalization.CultureInfo.InvariantCulture), L, 0, size);
            }
        }
        if (a.Yes("BReak"))
        {
            var x = Math.Clamp(Math.Floor(1200 / s.Riser) * g + g / 2, g / 2, l1 - g / 2);
            var delta = Math.Min(g * 0.4, w / 8);
            Pt[] zigzag = [new(x - delta, 0), new(x, w * 0.42), new(x + delta, w * 0.42),
                new(x - delta, w * 0.58), new(x, w * 0.58), new(x + delta, w)];
            for (var i = 1; i < zigzag.Length; i++)
                k.Line(zigzag[i - 1].X, zigzag[i - 1].Y, zigzag[i].X, zigzag[i].Y, L);
        }
        k.Word(g * 1.5, w / 2 + t, "UP", L);
        k.Word(l1 / 2, w * 0.15, Counted(k, s.First - 1, g), L, 0, size);
        if (s.Returns) k.Word(l1 - l2 / 2, all - w * 0.15, Counted(k, s.Second - 1, g), L, 0, size);
        else if (s.Two) k.Word(u0 + w * 0.8, w + l2 / 2, Counted(k, s.Second - 1, g), L, Math.PI / 2);
        k.Word(s.Two ? middle : l1 / 2, w * 0.8, a["Mark"], L);
        if (s.Two && s.Winders == 0)
            k.Word(middle, s.Returns ? all / 2 : w * 0.25, $"FL +{k.Size(s.LandingLevel)}", L, 0, size);

        if (a["DIMs"] == "Both")
        {
            const double off = 500;
            k.Dim(0, 0, l1, 0, l1 / 2, -off);
            k.Dim(0, 0, 0, w, -off, w / 2);
            if (s.Two) k.Dim(l1, 0, l1 + land, 0, middle, -off);
            if (s.Returns)
            {
                k.Dim(l1 - l2, all, l1, all, l1, all + off);
                k.Dim(l1 + land, 0, l1 + land, all, l1 + land + off, all / 2);
            }
            else if (s.Two) k.Dim(l1 + land, w, l1 + land, w + l2, l1 + land + off, w);
        }
        // The corner picked is the outer one of the first step on either hand.
        if (a["TUrn"] == "Right") k.MirrorAcross(0);
    }

    /// <summary>One run of steps in the section, climbing right (1) or left (-1), and its slab.</summary>
    private sealed record Flight(double X, double Y, int Risers, int Way, double Riser, double Going, double Deep)
    {
        public double End => X + Way * (Risers - 1) * Going;
        // The waist is what is left under the inner corners of the steps, not under their nosings.
        public double Under(double x) => Y - Deep + Way * (x - X) * Riser / Going;
        public double At(double y) => X + Way * (y - (Y - Deep)) * Going / Riser;
        public IEnumerable<Pt> Steps()
        {
            yield return new(X, Y);
            for (var i = 0; i < Risers; i++)
            {
                yield return new(X + Way * i * Going, Y + (i + 1) * Riser);
                if (i < Risers - 1) yield return new(X + Way * (i + 1) * Going, Y + (i + 1) * Riser);
            }
        }
    }

    private static void Section(Sketch k, Answers a, Stair s)
    {
        const string cut = "A-SECT", seen = "A-ELEV", words = "A-ANNO-TEXT";
        const double t = Sketch.Text, off = 500, slabRun = 600;
        var (r, g, h) = (s.Riser, s.Going, s.Rise);
        var deep = s.Folded ? s.Waist : s.Waist / Math.Cos(s.Pitch);
        var one = new Flight(0, 0, s.First, 1, r, g, deep);
        // An L is opened out into a line, and so are winders; a stair that returns is cut through its first flight.
        var developed = s.Two && (!s.Returns || s.Winders > 0);
        var bottom = -s.Slab;
        var x1 = s.FirstRun;
        var flights = new List<Flight> { one };
        double left = -slabRun, right;

        // The floor line comes first: the view is found again by it.
        k.Line(0, 0, -slabRun, 0, cut);
        k.Shape([new(-slabRun, 0), new(0, 0), new(0, -s.Slab), new(-slabRun, -s.Slab)], cut, true);
        // The slab under a flight meets the floor under the first riser, or below it.
        Pt Foot(Flight f) => f.At(0) >= f.X ? new(f.At(0), 0) : new(f.X, f.Under(f.X));

        // Offset each tread down and each riser forward, keeping the thickness at the folds.
        IEnumerable<Pt> Fold(IEnumerable<Pt> steps, int way, double thickness)
        {
            foreach (var p in steps.Reverse()) yield return new(p.X + way * thickness, p.Y - thickness);
        }
        IEnumerable<Pt> Underside(Flight f, double far, double top)
        {
            if (s.Folded) return Fold(f.Steps(), f.Way, s.Waist);
            var meet = f.Way * Math.Min(f.Way * f.At(top - s.Slab), f.Way * far);
            return [new(meet, top - s.Slab), f == one ? Foot(f) : new(f.X, f.Under(f.X))];
        }

        if (s.Winders > 0)
        {
            var goings = Enumerable.Range(0, s.Risers - 1).Select(i => i >= s.First - 1 && i < s.First - 1 + s.Winders ? s.WinderGoing : g).ToList();
            var xs = new List<double> { 0 };
            foreach (var going in goings) xs.Add(xs[^1] + going);
            var shape = new List<Pt> { new(0, 0) };
            for (var i = 0; i < s.Risers; i++)
            {
                shape.Add(new(xs[i], (i + 1) * r));
                if (i < s.Risers - 1) shape.Add(new(xs[i + 1], (i + 1) * r));
            }
            right = xs[^1] + slabRun;
            shape.Add(new(right, h));
            shape.Add(new(right, h - s.Slab));
            if (s.Folded) shape.AddRange(Fold(shape.Take(2 * s.Risers), 1, s.Waist).ToList());
            else
            {
                var tail = goings[^1];
                shape.Add(new(Math.Min(right, xs[^1] + (r - s.Slab + s.Waist / Math.Cos(Math.Atan2(r, tail))) * tail / r), h - s.Slab));
                for (var i = s.Risers - 1; i > 0; i--)
                    shape.Add(new(xs[i], i * r - s.Waist / Math.Cos(Math.Atan2(r, goings[Math.Min(i, goings.Count - 1)]))));
                shape.Add(Foot(one));
            }
            k.Shape(shape, cut, true);
            var second = s.First - 1 + s.Winders;
            flights.Add(new(xs[second], second * r, s.Second, 1, r, g, deep));
            k.Word((xs[s.First - 1] + xs[second]) / 2, s.LandingLevel - s.Waist * 1.5 - t * 2, $"{s.Winders} WINDERS", words);
            if (a["DIMs"] != "None") k.Dim(xs[s.First - 1], 0, xs[second], 0, xs[second], bottom - off, $"{s.Winders} x {k.Size(s.WinderGoing)} = <>");
        }
        else
        {
            var top = s.LandingLevel;
            right = x1 + (s.Two ? s.Landing : slabRun);
            var under = top - s.Slab;
            k.Shape([.. one.Steps(), new(right, top), new(right, under), .. Underside(one, right, top)], cut, true);
            if (s.Two)
            {
                var way = s.Returns ? -1 : 1;
                var two = new Flight(s.Returns ? x1 : right, top, s.Second, way, r, g, deep);
                flights.Add(two);
                var far = two.End + way * slabRun;
                k.Shape([.. two.Steps(), new(far, h), new(far, h - s.Slab), .. Underside(two, far, h)],
                    s.Returns ? seen : cut, !s.Returns);
                (left, right) = (Math.Min(left, far), Math.Max(right, far));
                k.Word(x1 + s.Landing / 2, Math.Min(under, one.Under(x1 + s.Landing / 2 - 800)) - t * 3.2, $"LANDING SLAB {k.Size(s.Slab)}", words);
                if (a["DIMs"] != "None") k.Dim(x1, top, x1 + s.Landing, top, x1, top + 1700);
            }
        }

        foreach (var f in flights)
        {
            var (from, to) = (new Pt(f.X, f.Y + r), new Pt(f.End, f.Y + f.Risers * r));
            if (a["RNumbers"] is "Both" or "Section")
            {
                var first = (int)Math.Round(f.Y / r);
                for (var i = 0; i < f.Risers; i++)
                    k.Word(f.X + f.Way * (i * g + g * 0.4), f.Y + (i + 1) * r + t * 0.5,
                        (first + i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), words, 0, Math.Min(t * 0.7, g * 0.38));
            }
            var rail = a["RType"] == "None" ? 0 : a.Number("RAiling");
            if (rail > 0)
            {
                k.Line(from.X, from.Y + rail, to.X, to.Y + rail, seen);
                k.Line(from.X, from.Y + rail - 50, to.X, to.Y + rail - 50, seen);
                if (a["RType"] == "Balusters")
                    for (var i = 0; i < f.Risers - 1; i++)
                    {
                        var x = f.X + f.Way * (i + 0.5) * g;
                        k.Line(x, f.Y + (i + 1) * r, x, f.Y + (i + 1.5) * r + rail - 50, seen);
                    }
                else if (a["RType"] == "Horizontal")
                {
                    for (var i = 1; i <= 3; i++)
                        k.Line(from.X, from.Y + rail * i / 4, to.X, to.Y + rail * i / 4, seen);
                }
                else if (a["RType"] == "Glass")
                    k.Line(from.X, from.Y + 50, to.X, to.Y + 50, seen);
                else k.Shape([.. f.Steps().Skip(1), new(to.X, to.Y + rail), new(from.X, from.Y + rail)], seen);
                k.Line(from.X, from.Y, from.X, from.Y + rail, seen);
                k.Line(to.X, to.Y, to.X, to.Y + rail, seen);
            }
            if (a.Yes("Bars"))
            {
                const string steel = "S-RBAR";
                var (main, dist, cover) = (a.Number("MAin"), a.Number("DIst"), a.Number("COver"));
                if (s.Folded)
                {
                    var path = Fold(f.Steps(), f.Way, s.Waist - cover - main / 2).Reverse().ToList();
                    var next = cover;
                    for (var i = 1; i < path.Count; i++)
                    {
                        var segment = new Seg(path[i - 1], path[i]);
                        k.Line(segment.A.X, segment.A.Y, segment.B.X, segment.B.Y, steel);
                        while (next < segment.Length)
                        {
                            var point = segment.At(next / segment.Length);
                            k.Circle(point.X, point.Y, dist / 2, steel);
                            next += a.Number("DistSpacing");
                        }
                        next -= segment.Length;
                    }
                }
                else
                {
                    var up = (cover + main / 2) / Math.Cos(s.Pitch);
                    k.Line(f.X, f.Under(f.X) + up, f.End, f.Under(f.End) + up, steel);
                    var lift = up + (main + dist) / 2 / Math.Cos(s.Pitch);
                    for (var x = cover; x <= Math.Abs(f.End - f.X) - cover; x += a.Number("DistSpacing") * Math.Cos(s.Pitch))
                        k.Circle(f.X + f.Way * x, f.Under(f.X + f.Way * x) + lift, dist / 2, steel);
                }
            }
            var (mid, tilt) = ((f.X + f.End) / 2, f.Way * s.Pitch);
            // Below the slab, or above the handrail of a flight seen beyond, clear of the one in front.
            var side = f.Way > 0 ? new Pt(mid, f.Under(mid)) - Pt.Polar(tilt, 1).Left * (t * 1.5)
                : new Pt(mid, f.Y + r * (f.Risers + 1) / 2.0 + rail) + Pt.Polar(tilt, 1).Left * (t * 1.5);
            k.Word(side.X, side.Y, $"{f.Risers} RISERS, {(s.Folded ? "FOLDED" : "WAIST")} {k.Size(s.Waist)}", words, tilt);
        }

        var mark = left - 1500;
        if (a["RType"] != "None" && a.Number("RAiling") > 0)
            k.Word((left + right) / 2, h + a.Number("RAiling") + t * 2, $"{a["RType"].ToUpperInvariant()} RAILING {k.Size(a.Number("RAiling"))} · {a["RAilSides"].ToUpperInvariant()}", words);
        if (!k.NamedSection) k.Level(mark, 0, left, "FLOOR 0");
        if (s.Two && s.Winders == 0) k.Level(mark, s.LandingLevel, left, $"LANDING {k.Elevation(s.LandingLevel)}");
        if (!k.NamedSection) k.Level(mark, h, left, $"FLOOR +{k.Size(h)}");
        if (a["DIMs"] != "None")
        {
            k.Dim(0, 0, x1, 0, x1, bottom - off, $"{s.First - 1} x {k.Size(g)} = <>");
            k.Dim(right, 0, right, h, right + off, h, $"{s.Risers} x {k.Size(r)} = <>");
            if (developed && flights.Count > 1) k.Dim(flights[1].X, 0, flights[1].End, 0, flights[1].End, bottom - off, $"{s.Second - 1} x {k.Size(g)} = <>");
        }
        if (a.Yes("Bars"))
            k.Word((left + right) / 2, bottom - off * 2, $"MAIN BARS {a["MAin"]} DIA AT {k.Size(a.Number("MainSpacing"))}, DISTRIBUTION {a["DIst"]} DIA AT {k.Size(a.Number("DistSpacing"))}, COVER {k.Size(a.Number("COver"))}", words);
        k.Word((left + right) / 2, bottom - off * 2 - 300, $"STAIR {a["Mark"]} {(developed ? "SECTION, OPENED OUT" : "SECTION")}".Replace("  ", " "), words, 0, t * 1.4);
    }
}
