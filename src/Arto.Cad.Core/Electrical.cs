using System.Globalization;
using System.Text.RegularExpressions;

namespace Arto.Cad;

/// <summary>
/// The electrical layout: which symbol is which kind of point, what is wired to which switchboard, and the load, circuits
/// and cable that follow. A wire is a line, arc or open polyline on an E- layer. It is joined to what it touches, within 100 mm.
/// </summary>
public static class Electrical
{
    /// <summary>One kind of electrical symbol. The code starts its number: LP-01.</summary>
    public sealed record Kind(string Code, string Label, bool Power, double Watts)
    {
        public bool Board => Code == "SB";
        public bool Switch => Code is "SW1" or "SW2";
    }

    public static readonly IReadOnlyList<Kind> Kinds =
    [
        new("SB", "Switchboard", false, 0), new("LP", "Light point", false, 15), new("FP", "Fan point", false, 60), new("EF", "Exhaust fan", false, 40),
        new("SW1", "One-way switch", false, 0), new("SW2", "Two-way switch", false, 0), new("CB", "Calling bell", false, 10),
        new("P5", "6 A socket outlet", true, 100), new("P15", "16 A socket outlet", true, 1000), new("AC", "Air conditioner", true, 1500), new("WP", "Water purifier", true, 50),
        new("GY", "Water heater (geyser)", true, 2000), new("FR", "Refrigerator", true, 300), new("OV", "Oven", true, 1500), new("WF", "WiFi router", true, 20),
        new("TV", "TV", true, 150), new("INV", "Inverter", true, 0)
    ];

    // Read in order, so that a two way switch is not taken for a plain one. A word with no code is no electrical point.
    private static readonly (string Word, string Code)[] Words =
    [
        ("DUCTFAN", ""), ("FANCOIL", ""), ("SWITCHBOARD", "SB"), ("LIGHTINGCONTROLPANEL", "SB"), ("DISTRIBUTIONBOARD", "SB"),
        ("EXHAUST", "EF"), ("EXTRACTOR", "EF"), ("PUSHBUTTON", "CB"), ("BELL", "CB"), ("TWOWAY", "SW2"), ("2WAY", "SW2"), ("INTERMEDIATESWITCH", "SW2"),
        ("SWITCHED", "P5"), ("SWITCH", "SW1"), ("15A", "P15"), ("16A", "P15"), ("5A", "P5"), ("6A", "P5"), ("RECEPTACLE", "P5"), ("SOCKET", "P5"),
        ("GEYSER", "GY"), ("WATERHEATER", "GY"), ("PURIFIER", "WP"), ("FRIDGE", "FR"), ("REFRIGERATOR", "FR"), ("OVEN", "OV"), ("WIFI", "WF"), ("ROUTER", "WF"),
        ("TELEVISION", "TV"), ("INVERTER", "INV"), ("AIRCON", "AC"), ("SPLITAC", "AC"), ("FAN", "FP"), ("LIGHT", "LP"), ("LAMP", "LP"), ("LUMINAIRE", "LP")
    ];

    private const string Prefix = "arto.elec.";
    public const string MarkKey = "EL-";

    /// <summary>What can be set, with the usual value: loads in watts, volts, millimetres left out.</summary>
    public static readonly IReadOnlyList<(string Key, string Label, double Usual, double Least, double Most)> Settings =
    [
        ("LightCircuit", "Most on a lighting circuit, W", 1000, 50, 20000), ("PowerCircuit", "Most on a power circuit, W", 3000, 50, 50000),
        ("LightDiversity", "Lighting diversity", 1, 0.05, 1), ("PowerDiversity", "Power diversity", 1, 0.05, 1),
        ("Volts", "Volts", 230, 50, 1000), ("PowerFactor", "Power factor", 1, 0.3, 1), ("Margin", "Breaker margin", 1.25, 1, 3), ("Phases", "Phases", 1, 1, 3),
        ("Allowance", "Cable allowance, %", 10, 0, 100), ("Drop", "Cable down to each point, m", 0, 0, 20), ("Cores", "Cores", 3, 2, 5)
    ];

    public static double Setting(Drawing drawing, string key) => Read(drawing, key, Settings.First(s => s.Key == key).Usual);
    private static double Read(Drawing drawing, string key, double usual) =>
        double.TryParse(drawing.Info.GetValueOrDefault(Prefix + key, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : usual;
    public static double Watts(Drawing drawing, Kind kind) => Read(drawing, "watts." + kind.Code, kind.Watts);

    public static void Set(Drawing drawing, string key, double value) => drawing.Info[Prefix + key] = value.ToString(CultureInfo.InvariantCulture);
    public static void SetKind(Drawing drawing, string block, string code) => drawing.Info[Prefix + "kind." + block] = code;

    /// <summary>The kind the user chose for a block, or what its name says when it is an electrical one.</summary>
    public static Kind? KindOf(Drawing drawing, InsertEntity insert)
    {
        if (insert.Code.Length > 0) return null;
        var code = drawing.Info.GetValueOrDefault(Prefix + "kind." + insert.Block) ?? Guess(insert);
        return Kinds.FirstOrDefault(k => k.Code == code);
    }

    private static string Guess(InsertEntity insert)
    {
        var name = insert.Block.ToUpperInvariant();
        if (!name.StartsWith("ELEC-", StringComparison.Ordinal) && !name.StartsWith("HVAC-", StringComparison.Ordinal) && !insert.Layer.StartsWith("E-", StringComparison.OrdinalIgnoreCase)) return "";
        if (Kinds.Any(k => k.Code == name)) return name;
        name = new string(name.Where(char.IsLetterOrDigit).ToArray());
        return Words.FirstOrDefault(w => name.Contains(w.Word, StringComparison.Ordinal)).Code ?? "";
    }

    public sealed record Node(InsertEntity Insert, Kind Kind, Pt Min, Pt Max)
    {
        public string Id => Insert.TypeCode;
        public Pt Middle => (Min + Max) * 0.5;
    }

    public static List<Node> Nodes(Drawing drawing)
    {
        var nodes = new List<Node>();
        foreach (var insert in drawing.Entities.OfType<InsertEntity>().Where(i => !Levels.IsView(i.Level)))
        {
            if (KindOf(drawing, insert) is not { } kind) continue;
            var points = Geo.Flatten(insert.Curves(drawing));
            if (points.Count == 0) points = [insert.At];
            nodes.Add(new(insert, kind, new(points.Min(p => p.X), points.Min(p => p.Y)), new(points.Max(p => p.X), points.Max(p => p.Y))));
        }
        return nodes;
    }

    private static bool IsNumber(string id, Kind kind) => Regex.IsMatch(id, $"^{kind.Code}-[0-9]{{1,5}}$");
    /// <summary>LP-2 before LP-10.</summary>
    private static int Order(string id) => int.TryParse(id.Split('-')[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    private static List<string> Sorted(IEnumerable<string> ids) => ids.Distinct().OrderBy(id => id.Split('-')[0], StringComparer.Ordinal).ThenBy(Order).ToList();

    /// <summary>
    /// Gives each symbol its number, floor by floor from the top left. Those numbered already keep theirs unless
    /// <paramref name="all"/>; a copy's repeated number is given again. Returns how many are new.
    /// </summary>
    public static int Number(Drawing drawing, bool all, Func<string> layer)
    {
        var nodes = Nodes(drawing);
        var fresh = 0;
        foreach (var kind in nodes.GroupBy(n => n.Kind))
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            var wanting = new List<Node>();
            foreach (var node in kind.OrderBy(n => n.Insert.Id))
                if (all || !IsNumber(node.Id, node.Kind) || !used.Add(node.Id)) wanting.Add(node);
            var next = all || used.Count == 0 ? 1 : used.Max(Order) + 1;
            var floors = wanting.GroupBy(n => n.Insert.Level).OrderBy(g => drawing.Levels.FirstOrDefault(l => l.Name == g.Key)?.Elevation ?? 0);
            foreach (var node in floors.SelectMany(f => Numbering.Ordered(f, n => (n.Middle, (n.Max.Y - n.Min.Y) / 2), false)))
            {
                var id = $"{node.Kind.Code}-{next++:00}";
                if (id != node.Id) fresh++;
                drawing.Replace(node.Insert with { TypeCode = id });
            }
        }
        // The marks follow. One that the user has moved close by stays where it was put.
        var height = drawing.TextHeight;
        nodes = Nodes(drawing);
        var marks = drawing.Entities.OfType<TextEntity>().Where(t => t.Key.StartsWith(MarkKey, StringComparison.Ordinal)).ToList();
        var kept = new HashSet<int>();
        var on = nodes.Count > 0 ? layer() : "";
        foreach (var node in nodes)
        {
            var reach = node.Min.DistanceTo(node.Max) / 2;
            // By the symbol it was written for, or by what it says, since symbols are counted afresh when a file is opened.
            var key = MarkKey + node.Insert.Id.ToString(CultureInfo.InvariantCulture);
            var own = marks.Where(m => !kept.Contains(m.Id) && m.Level == node.Insert.Level && (m.Key == key || m.Text == node.Id) && m.At.DistanceTo(node.Middle) < reach + height * 8)
                .MinBy(m => m.At.DistanceTo(node.Middle));
            if (own is not null)
            {
                kept.Add(own.Id);
                if (own.Text != node.Id || own.Key != key) drawing.Replace(own with { Text = node.Id, Key = key });
                continue;
            }
            drawing.Add(new TextEntity(new(node.Middle.X, node.Min.Y - height * 1.5), height, 0, node.Id, 1)
                { Layer = on, Level = node.Insert.Level, Key = key });
        }
        drawing.Remove(marks.Where(m => !kept.Contains(m.Id)).Select(m => m.Id).ToList());
        return fresh;
    }

    public sealed record Wire(string Level, bool Power, List<Pt> Points, double Length, Pt Min, Pt Max);
    /// <summary>Wires that are joined, with the boards and the points they reach.</summary>
    public sealed record Net(List<Wire> Wires, List<Node> Boards, List<Node> Points);

    private static List<Wire> Wires(Drawing drawing)
    {
        var wires = new List<Wire>();
        foreach (var entity in drawing.Entities.Where(e => e is LineEntity or ArcEntity or PolyEntity { Closed: false } && !Levels.IsView(e.Level)
            && e.Layer.StartsWith("E-", StringComparison.OrdinalIgnoreCase) && !e.Layer.StartsWith("E-ANNO", StringComparison.OrdinalIgnoreCase)))
        {
            var curves = entity.Curves(drawing).ToList();
            var points = Geo.Flatten(curves);
            if (points.Count < 2) continue;
            wires.Add(new(entity.Level, entity.Layer.StartsWith("E-POWR", StringComparison.OrdinalIgnoreCase), points, curves.Sum(c => c.Length),
                new(points.Min(p => p.X), points.Min(p => p.Y)), new(points.Max(p => p.X), points.Max(p => p.Y))));
        }
        return wires;
    }

    private static bool Near(Pt aMin, Pt aMax, Pt bMin, Pt bMax, double gap) =>
        aMin.X - gap <= bMax.X && bMin.X - gap <= aMax.X && aMin.Y - gap <= bMax.Y && bMin.Y - gap <= aMax.Y;

    private static IEnumerable<Seg> Segments(Wire wire) => Enumerable.Range(0, wire.Points.Count - 1).Select(i => new Seg(wire.Points[i], wire.Points[i + 1]));

    // Two wires that only meet at a board are two circuits, so a meeting there does not count.
    private static bool Ends(Wire ends, Wire on, double gap, IReadOnlyList<Node> stops) => new[] { ends.Points[0], ends.Points[^1] }
        .Any(p => Segments(on).Any(s => s.DistanceTo(p) <= gap) && !stops.Any(n => n.Insert.Level == ends.Level && Near(p, p, n.Min, n.Max, gap)));

    private static bool Reaches(Wire wire, Node node, double gap)
    {
        if (!Near(wire.Min, wire.Max, node.Min, node.Max, gap)) return false;
        Pt[] corners = [node.Min, new(node.Max.X, node.Min.Y), node.Max, new(node.Min.X, node.Max.Y)];
        double Away(Pt p) => new Pt(Math.Max(Math.Max(node.Min.X - p.X, p.X - node.Max.X), 0), Math.Max(Math.Max(node.Min.Y - p.Y, p.Y - node.Max.Y), 0)).Length;
        return Segments(wire).Any(s => Away(s.A) <= gap || Away(s.B) <= gap || corners.Any(c => s.DistanceTo(c) <= gap)
            || Enumerable.Range(0, 4).Any(i => Geo.Intersect(s, new Seg(corners[i], corners[(i + 1) % 4])).Any()));
    }

    /// <summary>
    /// Joins the wires. A point carries the circuit on; a board ends it, and so does a switch when
    /// <paramref name="switchesEnd"/>, which tells what each switch controls.
    /// </summary>
    public static List<Net> Nets(Drawing drawing, IReadOnlyList<Node> nodes, bool switchesEnd = false)
    {
        var gap = 0.1 / drawing.MetresPerUnit;
        var wires = Wires(drawing).OrderBy(w => w.Min.X).ToList();
        var parent = Enumerable.Range(0, wires.Count).ToArray();
        int Root(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
        bool Terminal(Node node) => node.Kind.Board || switchesEnd && node.Kind.Switch;
        var stops = nodes.Where(Terminal).ToList();
        for (var i = 0; i < wires.Count; i++)
            for (var j = i + 1; j < wires.Count && wires[j].Min.X - gap <= wires[i].Max.X; j++)
                if (wires[i].Level == wires[j].Level && Near(wires[i].Min, wires[i].Max, wires[j].Min, wires[j].Max, gap) && (Ends(wires[i], wires[j], gap, stops) || Ends(wires[j], wires[i], gap, stops)))
                    parent[Root(i)] = Root(j);
        var reached = new List<(Node Node, List<int> Wires)>();
        foreach (var node in nodes)
        {
            var its = Enumerable.Range(0, wires.Count).Where(i => wires[i].Level == node.Insert.Level && Reaches(wires[i], node, gap)).ToList();
            reached.Add((node, its));
            if (!Terminal(node)) foreach (var other in its.Skip(1)) parent[Root(other)] = Root(its[0]);
        }
        var nets = new Dictionary<int, Net>();
        for (var i = 0; i < wires.Count; i++)
        {
            if (!nets.TryGetValue(Root(i), out var net)) nets[Root(i)] = net = new([], [], []);
            net.Wires.Add(wires[i]);
        }
        foreach (var (node, its) in reached)
            foreach (var root in its.Select(Root).Distinct())
                (Terminal(node) ? nets[root].Boards : nets[root].Points).Add(node);
        return nets.Values.Where(n => n.Boards.Count + n.Points.Count > 0).ToList();
    }

    public sealed record Circuit(string Board, string Name, string What, bool Power, List<Node> Points)
    {
        public double Watts { get; set; }
        public double Amps { get; set; }
        /// <summary>The breaker in amps; negative when the load is more than the largest takes.</summary>
        public double Breaker { get; set; }
        public double Cable { get; set; }
        public string Phase { get; set; } = "";
        public double Metres { get; set; }
    }

    // Copper, in square millimetres, for each breaker.
    private static readonly (double Amps, double Cable)[] Breakers = [(6, 1.5), (10, 1.5), (16, 2.5), (20, 4), (25, 4), (32, 6), (40, 10), (50, 10), (63, 16)];

    /// <summary>The points wired to each board, without repeats.</summary>
    private static Dictionary<string, List<Node>> Wired(IReadOnlyList<Node> nodes, IEnumerable<Net> nets)
    {
        var wired = nodes.Where(n => n.Kind.Board).Select(n => n.Id).Distinct().ToDictionary(id => id, _ => new List<Node>());
        foreach (var net in nets)
            foreach (var board in net.Boards)
                foreach (var point in net.Points)
                    if (!wired[board.Id].Contains(point)) wired[board.Id].Add(point);
        return wired;
    }

    public static List<Circuit> Circuits(Drawing drawing, IReadOnlyList<Node> nodes, IReadOnlyList<Net> nets)
    {
        var circuits = new List<Circuit>();
        var wired = Wired(nodes, nets);
        foreach (var board in Sorted(wired.Keys))
        {
            var loads = wired[board].Where(p => Watts(drawing, p.Kind) > 0).OrderBy(p => Kinds.ToList().IndexOf(p.Kind)).ThenBy(p => Order(p.Id)).ToList();
            void Fill(IEnumerable<Node> points, bool power, double most)
            {
                Circuit? open = null;
                foreach (var point in points)
                {
                    var watts = Watts(drawing, point.Kind);
                    if (open is null || open.Watts + watts > most + 1e-9) circuits.Add(open = Open(power, power ? "Power" : "Lighting"));
                    open.Points.Add(point);
                    open.Watts += watts;
                }
            }
            Circuit Open(bool power, string what) => new(board, (power ? "P" : "L") + (circuits.Count(c => c.Board == board && c.Power == power) + 1), what, power, []);
            Fill(loads.Where(p => !p.Kind.Power), false, Setting(drawing, "LightCircuit"));
            // A heavy appliance has a circuit of its own.
            foreach (var point in loads.Where(p => p.Kind.Code is "AC" or "GY" or "OV"))
            {
                var own = Open(true, point.Kind.Label);
                own.Points.Add(point);
                own.Watts = Watts(drawing, point.Kind);
                circuits.Add(own);
            }
            Fill(loads.Where(p => p.Kind.Power && p.Kind.Code is not ("AC" or "GY" or "OV")), true, Setting(drawing, "PowerCircuit"));
        }
        foreach (var circuit in circuits)
        {
            circuit.Amps = circuit.Watts / (Setting(drawing, "Volts") * Setting(drawing, "PowerFactor"));
            var breaker = Breakers.FirstOrDefault(b => b.Amps >= circuit.Amps * Setting(drawing, "Margin") - 1e-9);
            (circuit.Breaker, circuit.Cable) = breaker.Amps > 0 ? breaker : (-Breakers[^1].Amps, 0);
        }
        // The heaviest first, each on the phase that carries least.
        var carried = new double[Setting(drawing, "Phases") >= 2 ? 3 : 1];
        foreach (var circuit in circuits.OrderByDescending(c => c.Watts))
        {
            var least = Array.IndexOf(carried, carried.Min());
            carried[least] += circuit.Watts;
            circuit.Phase = carried.Length == 1 ? "" : "RYB"[least].ToString();
        }
        // A run of wire is shared between the boards it joins, and on each between the circuits by their points on it.
        var allowance = 1 + Setting(drawing, "Allowance") / 100;
        foreach (var net in nets)
            foreach (var board in net.Boards)
            {
                var its = circuits.Where(c => c.Board == board.Id).Select(c => (Circuit: c, Count: c.Points.Count(net.Points.Contains))).Where(x => x.Count > 0).ToList();
                foreach (var (circuit, count) in its)
                    circuit.Metres += (net.Wires.Sum(w => w.Length) * drawing.MetresPerUnit / net.Boards.Count * count / its.Sum(x => x.Count) + Setting(drawing, "Drop") * count) * allowance;
            }
        return circuits;
    }

    /// <summary>What is not wired: points that no board reaches, and boards that reach no point.</summary>
    public static List<Node> Loose(IReadOnlyList<Node> nodes, IEnumerable<Net> nets)
    {
        var joined = nets.Where(n => n.Boards.Count > 0 && n.Points.Count > 0).SelectMany(n => n.Boards.Concat(n.Points)).ToHashSet();
        return nodes.Where(n => !joined.Contains(n)).ToList();
    }

    private static string N(double value, string form = "0.##") => value == 0 ? "" : value.ToString(form, CultureInfo.InvariantCulture);

    private static readonly (string Heading, string[] Codes)[] Columns =
    [
        ("5 amp", ["LP", "FP", "P5"]), ("15 amp", ["P15"]), ("One way switches", ["SW1"]), ("Two way switches", ["SW2"]), ("AC", ["AC"]), ("Water purifier", ["WP"]), ("Geyser", ["GY"]),
        ("Fridge", ["FR"]), ("Oven", ["OV"]), ("WiFi", ["WF"]), ("Bell", ["CB"]), ("TV", ["TV"]), ("Exhaust fan", ["EF"]), ("Inverter", ["INV"])
    ];

    public static Schedule Schedule(Drawing drawing, string name)
    {
        // The schedules go by number, so work on a copy in which every symbol has one of its own.
        var numbered = drawing.Snapshot();
        Number(numbered, false, () => "E-ANNO-IDEN");
        drawing = numbered;
        var nodes = Nodes(drawing);
        var nets = Nets(drawing, nodes);
        var wired = Wired(nodes, nets);
        var boards = Sorted(wired.Keys);
        switch (name)
        {
            case "Boards":
            {
                var used = Columns.Where(c => wired.Values.Any(p => p.Any(n => c.Codes.Contains(n.Kind.Code)))).ToList();
                var rows = boards.Select(b => (IReadOnlyList<string>)[b, .. used.Select(c => string.Join(", ", Sorted(wired[b].Where(p => c.Codes.Contains(p.Kind.Code)).Select(p => p.Id))))]).ToList();
                // A point on two boards is counted once.
                if (rows.Count > 0) rows.Add(["Total", .. used.Select(c => N(wired.Values.SelectMany(p => p).Distinct().Count(p => c.Codes.Contains(p.Kind.Code))))]);
                return new("Schedule of switchboards", ["Board", .. used.Select(c => c.Heading)], rows);
            }
            case "Points":
            {
                var rooms = drawing.Entities.OfType<RoomEntity>().ToList();
                return new("Schedule of electrical points", ["Point", "Kind", "Room", "Floor", "Boards", "Load W"], nodes.Where(n => !n.Kind.Board)
                    .OrderBy(n => Kinds.ToList().IndexOf(n.Kind)).ThenBy(n => Order(n.Id)).Select(n => (IReadOnlyList<string>)[n.Id, n.Kind.Label,
                        rooms.FirstOrDefault(r => r.Level == n.Insert.Level && Geo.Inside(r.Outline, n.Middle))?.Name ?? "", n.Insert.Level,
                        string.Join(", ", boards.Where(b => wired[b].Contains(n))) is { Length: > 0 } on ? on : "not wired", N(Watts(drawing, n.Kind))]).ToList());
            }
            case "Load":
            {
                var circuits = Circuits(drawing, nodes, nets);
                IReadOnlyList<string> Row(string board, IReadOnlyList<Node> points, IReadOnlyList<Circuit> its)
                {
                    double Sum(bool power) => points.Where(p => p.Kind.Power == power).Sum(p => Watts(drawing, p.Kind));
                    int Count(bool power) => points.Count(p => p.Kind.Power == power && Watts(drawing, p.Kind) > 0);
                    var (light, power) = (Sum(false), Sum(true));
                    return [board, N(Count(false)), N(light), N(Count(true)), N(power), N((light + power) / 1000, "0.00"),
                        N((light * Setting(drawing, "LightDiversity") + power * Setting(drawing, "PowerDiversity")) / 1000, "0.00"), $"{its.Count(c => !c.Power)} + {its.Count(c => c.Power)}"];
                }
                var rows = boards.Select(b => Row(b, wired[b], circuits.Where(c => c.Board == b).ToList())).ToList();
                if (rows.Count > 0) rows.Add(Row("Total", wired.Values.SelectMany(p => p).Distinct().ToList(), circuits));
                return new("Schedule of electrical load", ["Board", "Light points", "Lighting W", "Power points", "Power W", "Total kW", "Demand kW", "Circuits, light + power"], rows);
            }
            case "Circuits":
                return new("Schedule of circuits", ["Circuit", "Type", "Points", "Load W", "Current A", "MCB A", "Cable mm²", "Phase", "Cable m"], Circuits(drawing, nodes, nets).Select(c =>
                    (IReadOnlyList<string>)[$"{c.Board}/{c.Name}", c.What, string.Join(", ", c.Points.Select(p => p.Id)), N(c.Watts), N(c.Amps, "0.0"),
                        c.Breaker < 0 ? $"over {N(-c.Breaker)}" : N(c.Breaker), N(c.Cable), c.Phase, N(c.Metres, "0.0")]).ToList());
            case "Cables":
            {
                var circuits = Circuits(drawing, nodes, nets);
                var rows = circuits.Where(c => c.Cable > 0).GroupBy(c => c.Cable).OrderBy(g => g.Key)
                    .Select(g => (IReadOnlyList<string>)[N(g.Key), N(Setting(drawing, "Cores")), N(g.Count()), N(g.Sum(c => c.Metres), "0.0")]).ToList();
                if (rows.Count > 0) rows.Add(["Total", "", N(circuits.Count(c => c.Cable > 0)), N(circuits.Where(c => c.Cable > 0).Sum(c => c.Metres), "0.0")]);
                return new("Schedule of cables", ["Cable mm²", "Cores", "Circuits", "Length m"], rows);
            }
            default:
            {
                var legs = Nets(drawing, nodes, true);
                // Two switches joined by a wire of their own work the same points: a two way pair.
                var group = nodes.Where(n => n.Kind.Switch).ToDictionary(n => n, n => new HashSet<Node> { n });
                foreach (var leg in legs)
                {
                    var switches = leg.Boards.Where(b => b.Kind.Switch).ToList();
                    foreach (var other in switches.Skip(1))
                    {
                        if (group[other] == group[switches[0]]) continue;
                        group[switches[0]].UnionWith(group[other]);
                        foreach (var member in group[other].ToList()) group[member] = group[switches[0]];
                    }
                }
                return new("Schedule of switches", ["Switch", "Type", "Controls"], group.Keys.OrderBy(s => s.Kind.Code, StringComparer.Ordinal).ThenBy(s => Order(s.Id)).Select(s =>
                {
                    var points = Sorted(legs.Where(l => l.Boards.Any(group[s].Contains)).SelectMany(l => l.Points).Select(p => p.Id));
                    return (IReadOnlyList<string>)[s.Id, s.Kind.Label, points.Count == 0 ? "not wired to a point" : string.Join(", ", points)];
                }).ToList());
            }
        }
    }
}
