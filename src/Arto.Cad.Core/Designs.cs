using System.Globalization;

namespace Arto.Cad;

/// <summary>
/// One thing a design asks for. The capitals of <paramref name="Key"/> are what is typed for it. Lengths are in
/// millimetres, with a usual size of their own in inches; a <paramref name="Plain"/> number is a count or an angle.
/// </summary>
public sealed record Input(string Key, string Label, double Metric = 0, double Inches = 0, bool Plain = false,
    string[]? Choices = null, bool Text = false)
{
    public bool Length => !Plain && !Text && Choices is null;
}

/// <summary>The answers to a design's inputs, held as they are kept in the drawing.</summary>
public sealed class Answers(Design design, bool imperial)
{
    private readonly Dictionary<string, string> given = [];
    public Design Design { get; } = design;
    public bool Imperial { get; } = imperial;

    private string Usual(Input input) => input.Choices is { } choices ? choices[0] : input.Text ? ""
        : (Imperial && input.Length ? input.Inches * 25.4 : input.Metric).ToString("0.###", CultureInfo.InvariantCulture);

    public string this[string key] => given.GetValueOrDefault(key) ?? Usual(Design.Input(key));
    public double Number(string key) => double.Parse(this[key], CultureInfo.InvariantCulture);
    public bool Yes(string key) => this[key] == "Yes";

    public void Set(string key, double value)
    {
        if (!(value >= 0 && value <= 1e6)) throw new InvalidOperationException($"{Design.Input(key).Label}: that is not a size.");
        Put(key, value.ToString("0.###", CultureInfo.InvariantCulture));
    }

    public void Set(string key, string word)
    {
        var input = Design.Input(key);
        if (input.Choices is { } choices)
            word = choices.FirstOrDefault(c => c.Equals(word, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"{input.Label} is one of {string.Join(", ", choices)}.");
        else if (input.Text)
        {
            if (word.Length > 8 || !word.All(c => char.IsLetterOrDigit(c) || c == '-')) throw new InvalidOperationException("A mark is up to 8 letters and digits, such as ST1.");
            word = word.ToUpperInvariant();
        }
        Put(key, word);
    }

    private void Put(string key, string value)
    {
        if (value == Usual(Design.Input(key))) given.Remove(key);
        else given[key] = value;
    }

    /// <summary>Only what differs from the usual, so that it fits in one string of the DXF.</summary>
    public string Written() => (Imperial ? "i;" : "m;") + string.Join(';', Design.Inputs.Where(i => given.ContainsKey(i.Key)).Select(i => $"{i.Key}={given[i.Key]}"));

    public static Answers Read(Design design, string written)
    {
        var parts = written.Split(';', StringSplitOptions.RemoveEmptyEntries);
        var answers = new Answers(design, parts.Length > 0 && parts[0] == "i");
        foreach (var pair in parts.Skip(1).Select(p => p.Split('=', 2)))
            if (pair.Length == 2 && design.Inputs.FirstOrDefault(i => i.Key == pair[0]) is { } input
                && (input.Choices is not null || input.Text || double.TryParse(pair[1], CultureInfo.InvariantCulture, out var n) && double.IsFinite(n)))
                answers.given[pair[0]] = pair[1];
        return answers;
    }

    public Answers Copy() => Read(Design, Written());
}

/// <summary>
/// Something drawn from its sizes: a staircase, lift, escalator or balustrade. What was asked for is kept on the first
/// object of each view, so that the sizes can be changed later and every view of the same mark drawn again.
/// </summary>
public abstract class Design
{
    public abstract string Name { get; }
    public abstract string Prefix { get; }
    public abstract Input[] Inputs { get; }
    /// <summary>The first view is placed by a point and a direction; the others stand upright at a point.</summary>
    public abstract string[] Views { get; }
    public virtual string Corner => "Specify the corner to start from";
    public virtual string Way => "Specify the direction";
    /// <summary>What the sizes come to. Sizes that cannot be built are refused.</summary>
    public abstract string Summary(Answers answers);
    /// <summary>What is worth a second look, though it can be drawn.</summary>
    public virtual IEnumerable<string> Remarks(Answers answers) => [];
    /// <summary>Whether an input matters with the others as they are, so that a form can grey out the rest.</summary>
    public virtual bool Uses(Answers answers, string key) => true;

    /// <summary>A size as the project writes it.</summary>
    protected static string Size(Answers a, double mm) => (a.Imperial ? mm / 25.4 : mm).ToString("0.#", CultureInfo.InvariantCulture) + (a.Imperial ? "\"" : " mm");

    /// <summary>Every view side by side, as a PNG, for the form.</summary>
    public byte[] Picture(Drawing like, Answers answers, int width, int height, SkiaSharp.SKTypeface? font = null)
    {
        var sheet = Drawing.New();
        sheet.Units = like.Units;
        sheet.TextHeight = like.TextHeight;
        foreach (var (key, value) in like.Info) sheet.Info[key] = value;
        var (right, gap) = (0.0, 1.0 / sheet.MetresPerUnit);
        foreach (var view in Views)
        {
            var made = Made(sheet, answers, view, default, 0);
            var points = made.SelectMany(e => Geo.Flatten(e.Curves(sheet))).ToList();
            var move = Xf.Move(new(right - points.Min(p => p.X), -points.Min(p => p.Y)));
            foreach (var entity in made) sheet.Add(entity.Apply(move));
            right += points.Max(p => p.X) - points.Min(p => p.X) + gap;
        }
        return Renderer.Png(sheet, width, height, font);
    }

    public abstract void Draw(Sketch to, Answers answers, string view);
    /// <summary>Sizes that follow the drawing, such as the height to the next level.</summary>
    public virtual void Follow(Answers answers, Drawing drawing) { }

    public Input Input(string key) => Inputs.First(i => i.Key == key);
    public static readonly Input Mark = new("Mark", "Mark", Text: true);

    public static readonly IReadOnlyList<Design> All = [new StairDesign(), new LiftDesign(), new EscalatorDesign(), new BalustradeDesign()];
    public static Design Of(string name) => All.First(d => d.Name == name);

    protected static InvalidOperationException No(string why) => new(why);

    protected static double? NextLevel(Drawing drawing)
    {
        var here = drawing.Levels.FirstOrDefault(l => l.Name.Equals(drawing.CurrentLevel, StringComparison.OrdinalIgnoreCase));
        if (here is null || !Levels.IsFloor(here.Name)) return null;
        var above = drawing.Levels.Where(l => l.Elevation > here.Elevation && Levels.IsFloor(l.Name)).MinBy(l => l.Elevation);
        return above is null ? null : (above.Elevation - here.Elevation) * drawing.MetresPerUnit * 1000;
    }

    /// <summary>A view found in the drawing: the object that carries its sizes, the view and the sizes.</summary>
    public sealed record Placed(Entity Anchor, Design Design, string View, Answers Answers)
    {
        public string Mark => Answers["Mark"];
    }

    public static Placed? Read(Entity entity)
    {
        if (!entity.TypeCode.StartsWith('@') || entity.TypeCode[1..].Split('|') is not [var name, var view, var written]) return null;
        return All.FirstOrDefault(d => d.Name == name) is { } design && design.Views.Contains(view) ? new(entity, design, view, Answers.Read(design, written)) : null;
    }

    public static IEnumerable<Placed> In(Drawing drawing) => drawing.Entities.Select(Read).OfType<Placed>();

    /// <summary>The next mark not in use, such as ST2.</summary>
    public string FreeMark(Drawing drawing)
    {
        var used = In(drawing).Select(p => p.Mark).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var n = 1;
        while (used.Contains(Prefix + n)) n++;
        return Prefix + n;
    }

    /// <summary>One view in drawing units, its origin at a point.</summary>
    public List<Entity> Made(Drawing drawing, Answers answers, string view, Pt at, double angle, bool namedSection = false)
    {
        Summary(answers);
        var sketch = new Sketch(drawing) { NamedSection = namedSection, Datum = namedSection ? at.Y : 0 };
        Draw(sketch, answers, view);
        return sketch.Placed(at, angle, $"@{Name}|{view}|{answers.Written()}");
    }

    private static (Pt A, Pt B) Ends(Entity anchor) => anchor switch
    {
        LineEntity line => (line.A, line.B),
        PolyEntity { Vertices.Count: > 1 } poly => (poly.Vertices[0].P, poly.Vertices[1].P),
        _ => throw new InvalidOperationException("That drawing has been changed by hand and can't be drawn again.")
    };

    // Which way round an outline runs; nothing for a line.
    private static double Hand(Entity anchor) => anchor is not PolyEntity poly ? 0
        : poly.Vertices.Select((v, i) => Pt.Cross(v.P - poly.Vertices[0].P, poly.Vertices[(i + 1) % poly.Vertices.Count].P - poly.Vertices[0].P)).Sum();

    /// <summary>Draws every view of a mark again with other sizes, each where it stands. Returns how many there were.</summary>
    public static int Redraw(Drawing drawing, Placed changed, Answers answers, bool refreshViews = true)
    {
        var views = In(drawing).Where(p => p.Design == changed.Design && p.Mark.Equals(changed.Mark, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var view in views)
        {
            // The place is where the old sizes would have been drawn from. One turned over with MIRROR turns the other way.
            var (old, wanted) = (view.Answers.Copy(), answers.Copy());
            var model = view.Design.Made(drawing, old, view.View, default, 0)[0];
            if (view.Design.Inputs.Any(i => i.Key == "TUrn") && Hand(model) * Hand(view.Anchor) < 0)
            {
                foreach (var each in new[] { old, wanted }) each.Set("TUrn", each["TUrn"] == "Left" ? "Right" : "Left");
                model = view.Design.Made(drawing, old, view.View, default, 0)[0];
            }
            var was = Ends(model);
            var now = Ends(view.Anchor);
            var turned = (now.B - now.A).Angle - (was.B - was.A).Angle;
            var from = now.A - Xf.Rotate(default, turned).Vector(was.A);
            var made = view.Design.Made(drawing, wanted, view.View, from, turned, Levels.IsView(view.Anchor.Level));
            var group = view.Anchor.Group;
            if (group.Length == 0) group = drawing.FreeGroup();
            drawing.Remove(drawing.Entities.Where(e => e.Group == group && e.Level == view.Anchor.Level && e.Id != view.Anchor.Id).Select(e => e.Id).ToList());
            drawing.Replace(made[0] with { Id = view.Anchor.Id, Group = group, Level = view.Anchor.Level });
            foreach (var entity in made.Skip(1)) drawing.Add(entity with { Group = group, Level = view.Anchor.Level });
        }
        if (refreshViews && changed.Design is StairDesign && views.Any(p => p.View == "Plan")) Levels.Annotate(drawing);
        return views.Count;
    }

    public static void Place(Drawing drawing, IEnumerable<Entity> made, string level)
    {
        var group = drawing.FreeGroup();
        foreach (var entity in made) drawing.Add(entity with { Group = group, Level = level });
    }
}

/// <summary>A drawing being made in millimetres about its own origin. Writing is held by its middle until it is placed.</summary>
public sealed class Sketch(Drawing drawing)
{
    internal bool NamedSection { get; init; }
    internal double Datum { get; init; }
    public const double Text = 125;
    private readonly List<Entity> made = [];

    private string On(string layer)
    {
        if (!drawing.Layers.Any(l => l.Name.Equals(layer, StringComparison.OrdinalIgnoreCase)))
            drawing.SetLayer(LayerMap.Standard.FirstOrDefault(l => l.Name == layer) ?? new(layer, 7));
        return layer;
    }

    private void Add(Entity entity, string layer) => made.Add(entity with { Layer = On(layer) });

    public void Line(double x1, double y1, double x2, double y2, string layer)
    {
        if (new Pt(x1, y1).DistanceTo(new(x2, y2)) > 1e-3) Add(new LineEntity(new(x1, y1), new(x2, y2)), layer);
    }

    /// <summary>A closed outline without the corners that are not corners, filled as concrete when it is cut.</summary>
    public void Shape(IEnumerable<Pt> corners, string layer, bool cut = false)
    {
        var points = corners.ToList();
        for (var i = 0; i < points.Count && points.Count > 3;)
        {
            Pt a = points[(i + points.Count - 1) % points.Count], b = points[i], c = points[(i + 1) % points.Count];
            if (Math.Abs(Pt.Cross((b - a).Unit, (c - b).Unit)) < 1e-9) { points.RemoveAt(i); i = Math.Max(0, i - 1); }
            else i++;
        }
        Add(new PolyEntity(points.Select(p => new Vertex(p)).ToArray(), true), layer);
        if (cut) Add(new HatchEntity(points.ToArray(), "CONCRETE", 150, 0), "A-ANNO-PATT");
    }

    public void Box(double x1, double y1, double x2, double y2, string layer, bool cut = false) =>
        Shape([new(x1, y1), new(x2, y1), new(x2, y2), new(x1, y2)], layer, cut);

    public void Circle(double x, double y, double radius, string layer) => Add(new CircleEntity(new(x, y), radius), layer);
    public void Add(Entity entity) => Add(entity, entity.Layer);

    /// <summary>A wall along its middle, of the standard type made that thick.</summary>
    public void Wall(IReadOnlyList<Pt> path, double thickness)
    {
        var type = WallStandards.Matching(drawing, thickness, "Brick");
        Add(new WallEntity(path, false, type?.Core ?? thickness, type?.Finish ?? 0, type?.Code ?? ""), "A-WALL");
    }

    public void Word(double x, double y, string text, string layer, double angle = 0, double size = Text) =>
        Add(new TextEntity(new(x, y), size, angle, text, 1), layer);

    /// <summary>A dimension between two points with its line through a third. &lt;&gt; in the words is the size.</summary>
    public void Dim(double x1, double y1, double x2, double y2, double lineX, double lineY, string words = "")
    {
        if (new Pt(x1, y1).DistanceTo(new(x2, y2)) > 1e-3)
            Add(new DimEntity(new(x1, y1), new(x2, y2), new(lineX, lineY), "A", Text) { Override = words, Ends = drawing.DimEnds }, "A-ANNO-DIMS");
    }

    public void Arrow(double x1, double y1, double x2, double y2, string layer, double head = 150)
    {
        Line(x1, y1, x2, y2, layer);
        var (tip, back) = (new Pt(x2, y2), (new Pt(x1, y1) - new Pt(x2, y2)).Unit * head);
        foreach (var side in new[] { 0.5, -0.5 })
            if (tip + back + back.Left * side is var end) Line(tip.X, tip.Y, end.X, end.Y, layer);
    }

    /// <summary>A level line with its triangle and height, the mark at the left end.</summary>
    public void Level(double x, double y, double to, string text)
    {
        Line(x, y, to, y, "A-ANNO-LEVL");
        Shape([new(x, y), new(x + Text * 0.6, y + Text), new(x - Text * 0.6, y + Text)], "A-ANNO-LEVL");
        Word(x + Text * (1.2 + text.Length * 0.35), y + Text * 0.9, text, "A-ANNO-TEXT");
    }

    /// <summary>A size in the drawing's own way of writing.</summary>
    public string Size(double millimetres) => Standards.Show(drawing, millimetres);

    internal string Elevation(double millimetres) =>
        Commands.Elevation(drawing, Datum + millimetres / (drawing.MetresPerUnit * 1000));

    /// <summary>Everything drawn after this is turned over across the line through y.</summary>
    public void MirrorAcross(double y)
    {
        for (var i = 0; i < made.Count; i++)
            made[i] = made[i] is TextEntity text ? text with { At = new(text.At.X, 2 * y - text.At.Y), Rotation = -text.Rotation }
                : made[i].Apply(Xf.Mirror(new(0, y), new(1, y)));
    }

    public List<Entity> Placed(Pt at, double angle, string code)
    {
        if (made.Count == 0) throw new InvalidOperationException("There is nothing to draw.");
        var k = 0.001 / drawing.MetresPerUnit;
        var steps = new[] { Xf.Scale(default, k), Xf.Rotate(default, angle), Xf.Move(at) };
        var placed = made.Select(e =>
        {
            foreach (var step in steps) e = e.Apply(step);
            if (e is not TextEntity text) return e;
            var turn = Math.Cos(text.Rotation) < -1e-9 || Math.Abs(Math.Cos(text.Rotation)) <= 1e-9 && Math.Sin(text.Rotation) < 0 ? text.Rotation + Math.PI : text.Rotation;
            return text with { Rotation = turn, At = text.At - Pt.Polar(turn, 1).Left * (text.Height / 2) };
        }).ToList();
        placed[0] = placed[0] with { TypeCode = code };
        return placed;
    }
}
