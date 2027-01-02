using System.Globalization;
using System.Text.RegularExpressions;

namespace Arto.Cad;

/// <summary>What the numbering tool writes: C-01, C-02 and on.</summary>
public sealed record Numbering(string Prefix = "", int Start = 1, int Step = 1, int Digits = 1, string Suffix = "")
{
    public string At(int i) => Prefix + (Start + i * Step).ToString("D" + Digits, CultureInfo.InvariantCulture) + Suffix;

    /// <summary>Objects in reading order: rows from the top, or columns from the left. Those half overlapping are in one row.</summary>
    public static List<T> Ordered<T>(IEnumerable<T> items, Func<T, (Pt Middle, double Reach)> of, bool columns)
    {
        double Main(T item) => columns ? of(item).Middle.X : -of(item).Middle.Y;
        double Cross(T item) => columns ? -of(item).Middle.Y : of(item).Middle.X;
        var ordered = new List<T>();
        var row = new List<T>();
        void Close()
        {
            ordered.AddRange(row.OrderBy(Cross));
            row.Clear();
        }
        foreach (var item in items.OrderBy(Main))
        {
            if (row.Count > 0 && Main(item) - Main(row[0]) > Math.Max(of(item).Reach, of(row[0]).Reach)) Close();
            row.Add(item);
        }
        Close();
        return ordered;
    }

    /// <summary>Adds to every number in some writing. 01 becomes 02, and 9 becomes 10.</summary>
    public static string Raised(string text, decimal by) => Regex.Replace(text, @"\d+(\.\d+)?", m =>
    {
        if (!decimal.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return m.Value;
        var places = Math.Max(m.Value.Contains('.') ? m.Value.Length - m.Value.IndexOf('.') - 1 : 0, Places(by));
        var whole = m.Value.Split('.')[0];
        var raised = value + by;
        var written = Math.Abs(raised).ToString("F" + places, CultureInfo.InvariantCulture);
        // Leading zeros are kept only where there were some.
        if (whole.Length > 1 && whole[0] == '0') written = written.PadLeft(whole.Length + (places > 0 ? places + 1 : 0), '0');
        return (raised < 0 ? "-" : "") + written;
    }, RegexOptions.None, TimeSpan.FromSeconds(1));

    private static int Places(decimal value) => value == decimal.Truncate(value) ? 0 : value.ToString(CultureInfo.InvariantCulture).TrimEnd('0').Split('.') is [_, var part] ? part.Length : 0;

    /// <summary>The object with the numbers in its writing raised.</summary>
    public static Entity Raised(Entity entity, decimal by) => entity switch
    {
        TextEntity text => text with { Text = Raised(text.Text, by) },
        MTextEntity text => text with { Text = Raised(text.Text, by) },
        LeaderEntity leader => leader with { Text = Raised(leader.Text, by) },
        _ => entity
    };
}

public static partial class Commands
{
    internal const string NumberKey = "NO-";

    /// <summary>
    /// Numbers what is picked, in order: writing is renumbered in place, doors and windows are given their numbers, and
    /// anything else gets a mark at its middle, which numbering it again replaces. With nothing picked, each click places
    /// the next number.
    /// </summary>
    private static IEnumerable<Prompt> AutoNumber(Session s)
    {
        var drawing = s.Drawing;
        var pick = new Prompt(Ask.Objects, "Select what to number <click places instead>");
        yield return pick;
        var chosen = Chosen(s, pick);
        var (how, order, into) = (s.Numbering, "Rows", "Whole");
        Prompt ask;
        while (true)
        {
            var note = $"{how.At(0)}, {how.At(1)}, {how.At(2)}…";
            string[] options = chosen.Count > 0 ? ["Prefix", "Start", "sTep", "Digits", "sUffix", "Order", "Into"] : ["Prefix", "Start", "sTep", "Digits", "sUffix"];
            ask = chosen.Count > 0 ? new Prompt(Ask.Word, $"Number {chosen.Count} objects {note} by {order.ToLowerInvariant()} <do it>", options)
                : new Prompt(Ask.Point, $"Specify where {how.At(0)} goes", options);
            yield return ask;
            if (ask.Entered || ask.Keyword.Length == 0) break;
            switch (ask.Keyword)
            {
                case "Prefix" or "sUffix":
                    var text = new Prompt(Ask.Text, $"{(ask.Keyword == "Prefix" ? "Before" : "After")} the number <nothing>");
                    yield return text;
                    var words = text.Entered ? "" : text.Text.Trim();
                    if (words.Length > 30) throw new InvalidOperationException("Use up to 30 characters.");
                    how = ask.Keyword == "Prefix" ? how with { Prefix = words } : how with { Suffix = words };
                    break;
                case "Order":
                    var way = new Prompt(Ask.Word, $"Order <{order}>", "Rows", "Columns", "Picked");
                    yield return way;
                    if (!way.Entered) order = way.Keyword;
                    break;
                case "Into":
                    var where = new Prompt(Ask.Word, $"In writing that is there already, replace <{into}>", "Whole", "Number");
                    yield return where;
                    if (!where.Entered) into = where.Keyword;
                    break;
                default:
                    var number = new Prompt(Ask.Number, ask.Keyword switch { "Start" => $"First number <{how.Start}>", "sTep" => $"Step <{how.Step}>", _ => $"Digits, so that 2 writes 01 <{how.Digits}>" });
                    yield return number;
                    if (number.Entered) break;
                    if (number.Value % 1 != 0 || Math.Abs(number.Value) > 1e6) throw new InvalidOperationException("Use a whole number.");
                    var n = (int)number.Value;
                    how = ask.Keyword switch { "Start" => how with { Start = n }, "sTep" => how with { Step = n == 0 ? 1 : n }, _ => how with { Digits = Math.Clamp(n, 1, 6) } };
                    break;
            }
        }
        if (!s.Scripting) s.Numbering = how;
        var layer = EnsureLayer(s, "A-ANNO-IDEN", 7);
        var height = drawing.TextHeight;
        TextEntity Mark(Pt middle, string words) => new(middle - new Pt(0, height / 2), height, 0, words, 1) { Layer = layer };
        if (chosen.Count == 0)
        {
            if (ask.Entered) yield break;
            for (var i = 0; ; i++)
            {
                drawing.Add(Mark(ask.Point, how.At(i)));
                var following = how.At(i + 1);
                ask = new Prompt(Ask.Point, $"Specify where {following} goes") { Preview = p => [Mark(p, following)] };
                yield return ask;
                if (ask.Entered) yield break;
            }
        }

        // The marks of an earlier run are written again, not numbered themselves.
        var targets = chosen.Where(e => !e.Key.StartsWith(NumberKey, StringComparison.Ordinal) && e is not (DimEntity or HatchEntity or TagEntity or RoomEntity)).ToList();
        (Pt Middle, double Reach, Pt Corner, double Half) Place(Entity entity)
        {
            var points = Geo.Flatten(entity.Curves(drawing));
            if (points.Count == 0) return (default, 0, default, 0);
            var (min, max) = (new Pt(points.Min(p => p.X), points.Min(p => p.Y)), new Pt(points.Max(p => p.X), points.Max(p => p.Y)));
            return ((min + max) * 0.5, Math.Max(order == "Columns" ? max.X - min.X : max.Y - min.Y, height) / 2, max, (max.X - min.X) / 2);
        }
        var places = targets.ToDictionary(t => t.Id, Place);
        var ordered = order == "Picked" ? pick.Ids.Select(id => targets.FirstOrDefault(t => t.Id == id)).OfType<Entity>().ToList()
            : Numbering.Ordered(targets, t => (places[t.Id].Middle, places[t.Id].Reach), order == "Columns");
        var (done, doors) = (0, 0);
        foreach (var entity in ordered)
        {
            var words = how.At(done);
            string In(string was) => into == "Number" && Regex.IsMatch(was, @"\d") ? new Regex(@"\d+").Replace(was, (how.Start + done * how.Step).ToString("D" + how.Digits, CultureInfo.InvariantCulture), 1) : words;
            switch (entity)
            {
                case TextEntity text: drawing.Replace(text with { Text = In(text.Text) }); break;
                case MTextEntity text: drawing.Replace(text with { Text = In(text.Text) }); break;
                case InsertEntity { Code.Length: > 0 } opening:
                    var its = how.Start + done * how.Step;
                    if (its < 1) throw new InvalidOperationException("Doors and windows are numbered from 1.");
                    drawing.Replace(opening with { Number = its });
                    doors++;
                    break;
                default:
                    var key = entity.Key;
                    // A copy still has the name of what it was copied from.
                    if (key.Length == 0 || drawing.Entities.Any(e => e.Key == key && e.Id < entity.Id)) drawing.Replace(entity with { Key = key = Guid.NewGuid().ToString("N")[..10] });
                    drawing.Remove(drawing.Entities.Where(e => e.Key == NumberKey + key).Select(e => e.Id).ToList());
                    // Something too narrow for its number, such as a column, has it at its top right corner.
                    var place = places[entity.Id];
                    var mark = place.Half < words.Length * height * 0.35 ? new TextEntity(place.Corner + new Pt(height, height) * 0.3, height, 0, words) { Layer = layer } : Mark(place.Middle, words);
                    drawing.Add(mark with { Key = NumberKey + key, Level = entity.Level });
                    break;
            }
            done++;
        }
        s.Say($"{done} numbered{(done > 0 ? $", {how.At(0)} to {how.At(done - 1)}" : "")}.{(doors > 0 ? " Doors and windows keep their floor and letter before the number." : "")}"
            + (chosen.Any(e => e is RoomEntity) ? " Rooms number themselves, so they were left." : ""));
    }

    /// <summary>Copies in a row, with the numbers in the writing going up from one to the next.</summary>
    private static IEnumerable<Prompt> NumberCopy(Session s)
    {
        var objects = Objects();
        yield return objects;
        var chosen = Chosen(s, objects);
        if (chosen.Count == 0) yield break;
        var (step, count) = (1m, 0);
        Prompt from;
        while (true)
        {
            from = new Prompt(Ask.Point, $"Specify base point (numbers go up by {step.ToString(CultureInfo.InvariantCulture)}{(count > 0 ? $", {count} copies" : "")})", "Step", "Count");
            yield return from;
            if (from.Entered) yield break;
            if (from.Keyword.Length == 0) break;
            var number = new Prompt(Ask.Number, from.Keyword == "Step" ? "How much the numbers go up by" : "How many copies in a row");
            yield return number;
            if (number.Entered) continue;
            if (from.Keyword == "Step") step = (decimal)Math.Clamp(number.Value, -1e6, 1e6);
            else count = number.Value is >= 1 and <= 1000 ? (int)number.Value : throw new InvalidOperationException("From 1 to 1000 copies.");
        }
        for (var made = 1; ;)
        {
            var to = new Prompt(Ask.Point, count > 0 ? "Specify where the first copy goes" : "Specify second point")
            {
                From = from.Point, Preview = p => chosen.Select(e => Numbering.Raised(e.Apply(Xf.Move(p - from.Point)), step * made))
            };
            yield return to;
            if (to.Entered) yield break;
            for (var i = 1; i <= Math.Max(1, count); i++, made++)
                AddCopies(s.Drawing, chosen.Select(e => Numbering.Raised(e.Apply(Xf.Move((to.Point - from.Point) * i)), step * made)));
            if (count > 0) yield break;
        }
    }

    /// <summary>Adds copies as they are, except that objects held together in a group are a group of their own.</summary>
    internal static void AddCopies(Drawing drawing, IEnumerable<Entity> copies)
    {
        var groups = new Dictionary<string, string>();
        foreach (var copy in copies.ToList())
        {
            var group = copy.Group;
            if (group.Length > 0 && !groups.TryGetValue(copy.Group, out group!)) groups[copy.Group] = group = drawing.FreeGroup();
            drawing.Add(copy with { Group = group });
        }
    }
}

public sealed partial class Session
{
    /// <summary>How the numbering tool was last told to write.</summary>
    public Numbering Numbering { get; set; } = new();
}
