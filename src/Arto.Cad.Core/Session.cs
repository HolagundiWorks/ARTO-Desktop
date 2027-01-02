using System.Globalization;
using System.Text.RegularExpressions;

namespace Arto.Cad;

public enum Ask { Point, Distance, Text, Objects, Object, Word , Number }

/// <summary>What the running command waits for, and what was answered.</summary>
public sealed class Prompt(Ask kind, string message, params string[] keywords)
{
    public Ask Kind { get; } = kind;
    public string Message { get; } = message;
    public string[] Keywords { get; } = keywords;
    /// <summary>The point that relative input, direct distance and ortho work from.</summary>
    public Pt? From { get; init; }
    /// <summary>Text that runs to the end of a script line, spaces and all.</summary>
    public bool Rest { get; init; }
    /// <summary>Typed coordinates are sizes from <see cref="From"/>, not places.</summary>
    public bool Offsets { get; init; }
    /// <summary>Answers to choose from in the window's list, each with the words to show; another may still be typed.</summary>
    public IReadOnlyList<(string Value, string Text)> Offers { get; init; } = [];
    /// <summary>Restricts a Magic Wand pick to the chosen item type.</summary>
    public string? WandType { get; init; }
    /// <summary>What the drawing would gain if the cursor's point were accepted.</summary>
    public Func<Pt, IEnumerable<Entity>>? Preview { get; init; }

    public bool Entered { get; internal set; }
    public Pt Point { get; internal set; }
    public double Value { get; internal set; }
    public string Text { get; internal set; } = "";
    public string Keyword { get; internal set; } = "";
    public Entity? Object { get; internal set; }
    public List<int> Ids { get; internal set; } = [];
}

/// <summary>
/// The command line: AutoCAD's way of working. A command name or alias starts a command; each prompt takes typed or
/// picked input; Enter or Space confirms, Enter on an empty line repeats the last command and Esc cancels.
/// </summary>
public sealed partial class Session
{
    private readonly List<Drawing> undo = [];
    private readonly List<Drawing> redo = [];
    private IEnumerator<Prompt>? running;
    private Drawing? before;
    private string last = "";
    private bool failed;
    private int messages;
    private bool scripting;
    internal bool Scripting => scripting;

    public Session(Drawing drawing) => Drawing = drawing;

    public Drawing Drawing { get; private set; }
    public List<int> Selection { get; } = [];
    private List<int> previous = [];
    public Prompt? Current => running?.Current;
    public bool Busy => running is not null;
    /// <summary>The name of the command under way, or nothing.</summary>
    public string Active => running is null ? "" : last;
    public List<string> Log { get; } = [];
    /// <summary>The cursor's place, for direct distance entry.</summary>
    public Pt Cursor { get; set; }
    public bool Ortho { get; set; }
    public bool OSnap { get; set; } = true;
    /// <summary>The file the drawing is saved in, when the window knows one; its folder holds the project's title blocks.</summary>
    public Func<string?>? DrawingFile { get; set; }
    public bool ShowWeights { get; set; }
    // Opening widths last used, in drawing units; zero for the usual ones.
    /// <summary>The length and width last given to RECTANG by size.</summary>
    public Pt RectangleSize { get; set; }
    public double DoorWidth { get; set; }
    public double WindowWidth { get; set; }
    public Pt ColumnSize { get; set; }
    public double BeamWidth { get; set; }
    public IReadOnlyList<string> Snaps { get; set; } = SnapModes.Usual;
    public event Action? Updated;
    /// <summary>File and view commands the window carries out: NEW, OPEN, SAVE, SAVEAS, EXPORT, ZOOM, AGENT, HISTORY.</summary>
    public event Action<string, string>? HostRequested;

    public string PromptText => Current is { } p
        ? p.Keywords.Length > 0 ? $"{p.Message} [{string.Join('/', p.Keywords)}]:" : $"{p.Message}:"
        : "Command:";

    /// <summary>Lights up some objects while a command asks about them.</summary>
    internal void Show(IEnumerable<int> ids)
    {
        Selection.Clear();
        Selection.AddRange(ids);
    }

    public void Say(string line)
    {
        messages++;
        Log.Add(line);
        if (Log.Count <= 500) return;
        Log.RemoveRange(0, Log.Count - 500);
        problems.IntersectWith(Log);
    }

    private readonly HashSet<string> problems = [];

    /// <summary>The lines of the log that say something was not done, which are shown as errors.</summary>
    public IReadOnlySet<string> Problems => problems;

    /// <summary>Says that something asked for was not done.</summary>
    public void Problem(string line)
    {
        problems.Add(line);
        Say(line);
    }

    public void Load(Drawing drawing)
    {
        Cancel();
        Drawing = drawing;
        undo.Clear();
        redo.Clear();
        (undoFloor, redoFloor) = (0, 0);
        Selection.Clear();
        previous.Clear();
        Updated?.Invoke();
    }

    /// <summary>Takes one typed entry: a command name when idle, otherwise the answer to the prompt.</summary>
    public bool Submit(string entry)
    {
        failed = false;
        var text = entry.Trim();
        if (running is null)
        {
            if (text.Length == 0) text = last;
            if (text.Length > 0) Start(text);
        }
        else Answer(Current!, text);
        Updated?.Invoke();
        return !failed;
    }

    /// <summary>Whether a word starts a command, so the command bar knows a sentence from a command.</summary>
    public static bool IsCommand(string word) => Commands.Find(word) is not null;

    private void Start(string name)
    {
        var command = Commands.Find(name);
        if (command is null)
        {
            Fail($"Unknown command \"{name}\". Type HELP for the list.");
            return;
        }
        if (command.ScriptOnly && !scripting)
        {
            Fail($"{command.Name} is not a drawing tool any more. Draw the two faces with LINE or PLINE, then WALLWAND (WW) makes them a wall.");
            return;
        }
        if (!Allows(command))
        {
            Fail(MeasureRefusal(command.Name));
            return;
        }
        last = command.Name;
        Begin(command.Name, command.Run(this));
    }

    private void Begin(string name, IEnumerable<Prompt> steps)
    {
        Say($"Command: {name}");
        before = Drawing.Snapshot();
        running = steps.GetEnumerator();
        Advance();
    }

    private void Advance()
    {
        try
        {
            while (running!.MoveNext())
            {
                var prompt = running.Current;
                // A selection made before the command answers its first request for objects.
                if (prompt.Kind == Ask.Objects && Selection.Count > 0)
                {
                    prompt.Ids = [.. Selection];
                    previous = [.. Selection];
                    Selection.Clear();
                    continue;
                }
                return;
            }
            Finish();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or InvalidDataException)
        {
            // Not half a copy or half an array.
            if (exception is TooLargeException && before is { } whole && whole.Version != Drawing.Version) Drawing.Restore(whole);
            if (exception is TooLargeException) before = null;
            Fail(exception.Message);
            Finish();
        }
    }

    private void Finish()
    {
        running?.Dispose();
        running = null;
        Selection.Clear();
        acquired.Clear();
        Guides.Clear();
        // A grip edit leaves its object selected.
        if (keptSelection is not null) Selection.AddRange(keptSelection.Where(id => Drawing.Find(id) is not null));
        keptSelection = null;
        if (before is { } snapshot && snapshot.Version != Drawing.Version)
        {
            if (MaterialHatch && !MeasureOnly) Materials.Sync(Drawing);
            Remember(snapshot);
        }
        before = null;
    }

    private void Remember(Drawing snapshot)
    {
        undo.Add(snapshot);
        if (undo.Count > 200)
        {
            undo.RemoveAt(0);
            undoFloor = Math.Max(0, undoFloor - 1);
        }
        redo.Clear();
        redoFloor = 0;
    }

    public void Cancel()
    {
        if (running is not null)
        {
            Say("*Cancel*");
            Finish();
        }
        Selection.Clear();
        Updated?.Invoke();
    }

    private void Fail(string message)
    {
        failed = true;
        Problem(message);
    }

    private void Answer(Prompt prompt, string text)
    {
        if (text.Length == 0)
        {
            prompt.Entered = true;
            if (prompt.Kind == Ask.Objects) { previous = [.. prompt.Ids]; Selection.Clear(); }
            Advance();
            return;
        }
        Log.Add($"{PromptText} {text}");
        var keyword = prompt.Keywords.FirstOrDefault(k => k.Equals(text, StringComparison.OrdinalIgnoreCase)
            || Abbreviation(k).Equals(text, StringComparison.OrdinalIgnoreCase));
        // A name is taken as typed, except ? which asks for the list.
        if (keyword is not null && (prompt.Kind != Ask.Text || keyword == "?"))
        {
            prompt.Keyword = keyword;
            Advance();
            return;
        }
        switch (prompt.Kind)
        {
            case Ask.Text:
                prompt.Text = text;
                break;
            case Ask.Word:
                Fail($"Choose {string.Join(" or ", prompt.Keywords)}.");
                return;
            case Ask.Point:
                // As in AutoCAD, what is typed for a second corner, or as length<angle, is measured from the first; #x,y is a place.
                var typed = text.StartsWith('#') ? text[1..]
                    : !scripting && !text.StartsWith('@') && prompt.From is not null && (text.Contains('<') || prompt.Offsets && text.Contains(',')) ? "@" + text : text;
                if (ParsePoint(typed, prompt.From) is not { } point) { Fail("Point: x,y or @dx,dy or @length<angle."); return; }
                prompt.Point = point;
                break;
            case Ask.Number:
                if (ParseNumber(text) is not { } number) { Fail("Enter a number."); return; }
                prompt.Value = number;
                break;
            case Ask.Distance:
                if (ParseLength(text) is { } value) prompt.Value = value;
                else if (ParsePoint(text, prompt.From) is { } second && prompt.From is { } origin)
                {
                    prompt.Value = origin.DistanceTo(second);
                    prompt.Point = second;
                }
                else { Fail("Enter a number."); return; }
                break;
            case Ask.Object:
                var found = text.StartsWith('#') && int.TryParse(text[1..], out var id) ? Drawing.Find(id) : null;
                Pt? at = null;
                var hash = text.IndexOf('@', 1);
                // "#12@300,0" picks object 12 at that point, for commands where the side matters.
                if (found is null && text.StartsWith('#') && hash > 0 && int.TryParse(text[1..hash], out id))
                {
                    found = Drawing.Find(id);
                    at = ParsePoint(text[(hash + 1)..], null);
                }
                else if (found is null && ParsePoint(text, null) is { } picked)
                {
                    at = picked;
                    found = HitTest(picked, double.MaxValue);
                }
                if (found is null) { Fail("No object there."); return; }
                if (!Drawing.Editable(found)) { Fail("That object is on a locked or hidden layer."); return; }
                if (prompt.WandType is { } kind && !WandMatches(found, kind))
                {
                    Fail($"Choose a matching {kind.ToLowerInvariant()}.");
                    return;
                }
                prompt.Object = found;
                prompt.Point = at ?? found.Curves(Drawing).Select(c => c.At(0.5)).FirstOrDefault();
                break;
            case Ask.Objects:
                Select(prompt, text);
                Updated?.Invoke();
                return;
        }
        Advance();
    }

    // A code such as W1 is typed whole: its capital alone would take W away from Width.
    private static string Abbreviation(string keyword) => keyword.Any(char.IsDigit) ? keyword : new(keyword.Where(char.IsUpper).ToArray());

    private void Select(Prompt prompt, string text)
    {
        IEnumerable<Entity> found;
        var editable = Drawing.Entities.Where(Drawing.Editable);
        if (text.Equals("ALL", StringComparison.OrdinalIgnoreCase)) found = editable;
        else if (text.Equals("L", StringComparison.OrdinalIgnoreCase)) found = editable.TakeLast(1);
        else if (text.Equals("P", StringComparison.OrdinalIgnoreCase)) found = editable.Where(e => previous.Contains(e.Id));
        else if (text.StartsWith("LAYER:", StringComparison.OrdinalIgnoreCase))
            found = editable.Where(e => e.Layer.Equals(text[6..], StringComparison.OrdinalIgnoreCase));
        else if (Regex.IsMatch(text, @"^#\d+(,#?\d+)*$"))
        {
            var ids = text.Split(',').Select(part => int.Parse(part.TrimStart('#'), CultureInfo.InvariantCulture)).ToHashSet();
            found = editable.Where(e => ids.Contains(e.Id));
        }
        else if (Regex.Match(text, @"^([WC]):(.+),(.+),(.+),(.+)$", RegexOptions.IgnoreCase) is { Success: true } box)
        {
            var values = box.Groups.Values.Skip(2).Select(g => ParseLength(g.Value)).ToArray();
            if (values.Any(v => v is null)) { Fail("Window: W:x1,y1,x2,y2"); return; }
            found = InBox(new(values[0]!.Value, values[1]!.Value), new(values[2]!.Value, values[3]!.Value),
                box.Groups[1].Value.Equals("C", StringComparison.OrdinalIgnoreCase));
        }
        else if (ParsePoint(text, null) is { } point && HitTest(point, double.MaxValue) is { } hit) found = [hit];
        else { Fail("Select with a pick, #id, ALL, L, P, LAYER:name or W:x1,y1,x2,y2."); return; }
        var added = found.Select(e => e.Id).Except(prompt.Ids).ToList();
        prompt.Ids.AddRange(added);
        Selection.Clear();
        Selection.AddRange(prompt.Ids);
        Say($"{added.Count} found, {prompt.Ids.Count} total");
    }

    // Mouse input.

    /// <summary>A click in the drawing at an already snapped point.</summary>
    public void Pick(Pt point, double tolerance)
    {
        var prompt = Current;
        if (prompt is null or { Kind: Ask.Objects })
        {
            if (HitTest(point, tolerance) is { } hit && Drawing.Editable(hit))
            {
                var ids = prompt?.Ids ?? Selection;
                // A group is picked, or let go, as one.
                var members = hit.Group.Length == 0 ? [hit.Id] : Drawing.Entities.Where(e => e.Group == hit.Group && Drawing.Editable(e)).Select(e => e.Id).ToList();
                if (ids.Contains(hit.Id)) ids.RemoveAll(members.Contains);
                else ids.AddRange(members.Except(ids).ToList());
                if (prompt is not null) { Selection.Clear(); Selection.AddRange(prompt.Ids); }
            }
        }
        else if (prompt.Kind == Ask.Object)
        {
            if (HitTest(point, tolerance) is not { } hit) Say("No object there.");
            else if (!Drawing.Editable(hit)) Say("That object is on a locked layer.");
            else { prompt.Object = hit; prompt.Point = point; Advance(); }
        }
        else if (prompt.Kind == Ask.Point) { prompt.Point = point; Advance(); }
        else if (prompt is { Kind: Ask.Distance, From: { } from })
        {
            prompt.Value = from.DistanceTo(point);
            prompt.Point = point;
            Advance();
        }
        Updated?.Invoke();
    }

    /// <summary>A dragged box: left to right takes what is wholly inside, right to left also what it crosses.</summary>
    public void PickBox(Pt first, Pt second)
    {
        var prompt = Current;
        if (prompt is not (null or { Kind: Ask.Objects })) return;
        var ids = prompt?.Ids ?? Selection;
        var boxed = InBox(first, second, second.X < first.X).ToList();
        var groups = boxed.Select(e => e.Group).Where(g => g.Length > 0).ToHashSet();
        ids.AddRange(boxed.Concat(Drawing.Entities.Where(e => groups.Contains(e.Group) && Drawing.Editable(e))).Select(e => e.Id).Distinct().Except(ids).ToList());
        if (prompt is not null) { Selection.Clear(); Selection.AddRange(ids); }
        Updated?.Invoke();
    }

    public IEnumerable<Entity> InBox(Pt first, Pt second, bool crossing)
    {
        double left = Math.Min(first.X, second.X), right = Math.Max(first.X, second.X),
            bottom = Math.Min(first.Y, second.Y), top = Math.Max(first.Y, second.Y);
        bool Inside(Pt p) => p.X >= left && p.X <= right && p.Y >= bottom && p.Y <= top;
        Seg[] sides = [new(new(left, bottom), new(right, bottom)), new(new(right, bottom), new(right, top)),
            new(new(right, top), new(left, top)), new(new(left, top), new(left, bottom))];
        return Drawing.Entities.Where(Drawing.Editable).Where(entity =>
        {
            var curves = entity.Curves(Drawing).ToList();
            var points = Geo.Flatten(curves);
            if (points.Count == 0) return false;
            return points.All(Inside) || crossing && (points.Any(Inside) || curves.Any(c => sides.Any(s => Geo.Intersect(c, s).Any())));
        }).ToList();
    }

    public Entity? HitTest(Pt point, double tolerance)
    {
        if (Current?.WandType is { } kind) return WandHit(point, tolerance, kind);
        Entity? best = null;
        var distance = tolerance;
        foreach (var entity in Drawing.Entities.Where(Drawing.Visible))
        {
            var near = entity.Curves(Drawing).Select(c => c.DistanceTo(point)).DefaultIfEmpty(double.MaxValue).Min();
            // Later objects lie on top, but a hatch never hides the outline it touches.
            const double tie = 1e-6;
            var wins = entity is HatchEntity && best is not (null or HatchEntity) ? near < distance - tie
                : best is HatchEntity && entity is not HatchEntity ? near <= distance + tie
                : near <= distance;
            if (wins) (best, distance) = (entity, near);
        }
        return best;
    }

    /// <summary>Applies object snap, then ortho, to the raw cursor point.</summary>
    private (Pt Point, string Snap)? Snapped(Pt raw, double tolerance)
    {
        bool Wanted(string kind) => Snaps.Contains(kind switch
        {
            "end" => "END", "mid" => "MID", "center" => "CEN", "quadrant" => "QUA", _ => "INS"
        });
        var near = Drawing.Entities.Where(e => Drawing.Visible(e) || Drawing.Traced(e))
            .SelectMany(e => e.Snaps(Drawing)).Where(s => Wanted(s.Kind) && s.Point.DistanceTo(raw) <= tolerance)
            .OrderBy(s => s.Kind == "mid" ? 1 : 0).ThenBy(s => s.Point.DistanceTo(raw)).FirstOrDefault();
        if (near.Kind is not null) return (near.Point, near.Kind);
        // The rest come from the lines and arcs under the cursor.
        var curves = Drawing.Entities.Where(e => Drawing.Visible(e) || Drawing.Traced(e)).SelectMany(e => e.Curves(Drawing))
            .Where(c => c.DistanceTo(raw) <= tolerance).Take(8).ToList();
        if (Snaps.Contains("INT"))
        {
            var cross = curves.SelectMany((a, i) => curves.Skip(i + 1).SelectMany(b => Geo.Intersect(a, b)))
                .Where(p => p.DistanceTo(raw) <= tolerance).Cast<Pt?>().FirstOrDefault();
            if (cross is { } at) return (at, "intersection");
        }
        if (Snaps.Contains("PER") && Current!.From is { } from)
            foreach (var curve in curves)
                if (curve.Param(from) is >= -1e-9 and <= 1 + 1e-9) return (curve.At(curve.Param(from)), "perpendicular");
        if (Snaps.Contains("NEA") && curves.Count > 0) return (curves.MinBy(c => c.DistanceTo(raw))!.Nearest(raw), "nearest");
        return null;
    }

    // Input parsing.

    /// <summary>A number in drawing units. In inch and foot drawings, 10'6" and 6" are also read.</summary>
    public double? ParseLength(string text)
    {
        if (ParseNumber(text) is { } plain) return plain * Drawing.Typed;
        if (!Drawing.Imperial) return null;
        var match = Regex.Match(text, @"^(-)?(?:(\d+(?:\.\d+)?)')?-?(?:(\d+(?:\.\d+)?)"")?$");
        if (!match.Success || !match.Groups[2].Success && !match.Groups[3].Success) return null;
        var inches = (match.Groups[2].Success ? double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * 12 : 0)
            + (match.Groups[3].Success ? double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture) : 0);
        if (match.Groups[1].Success) inches = -inches;
        return inches * 0.0254 / Drawing.MetresPerUnit;
    }

    /// <summary>A plain number, such as a count or an angle.</summary>
    public static double? ParseNumber(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var plain) && double.IsFinite(plain) && Math.Abs(plain) <= 1e12
            ? plain : null;

    /// <summary>x,y — @dx,dy — length&lt;angle — @length&lt;angle — or a length along the cursor's direction.</summary>
    public Pt? ParsePoint(string text, Pt? from)
    {
        var relative = text.StartsWith('@');
        if (relative) text = text[1..];
        var basis = relative ? from ?? Cursor : new Pt(0, 0);
        if (text.Split('<') is [var length, var angle])
            return ParseLength(length) is { } r && double.TryParse(angle, NumberStyles.Float, CultureInfo.InvariantCulture, out var a)
                ? basis + Pt.Polar(a * Math.PI / 180, r) : null;
        if (text.Split(',') is [var x, var y])
            return ParseLength(x) is { } px && ParseLength(y) is { } py ? basis + new Pt(px, py) : null;
        if (!relative && from is { } origin && ParseLength(text) is { } distance)
        {
            var toward = Cursor - origin;
            if (Ortho) toward = Math.Abs(toward.X) >= Math.Abs(toward.Y) ? toward with { Y = 0 } : toward with { X = 0 };
            return toward.Length > 0 ? origin + toward.Unit * distance : null;
        }
        return null;
    }

    // Scripts, which an agent uses.

    /// <summary>
    /// Runs command lines as typed at the command bar: spaces and ; are Enter, and each line ends the command. All lines
    /// apply as one undo step, or none do.
    /// </summary>
    /// <param name="around">Sets where the lines draw, and returns what puts the window's own settings back.</param>
    public (bool Ok, IReadOnlyList<string> Output) Script(IEnumerable<string> lines, Func<Drawing, Action>? around = null)
    {
        if (running is not null) return (false, ["The user is in the middle of a command. Try again when it has ended."]);
        var snapshot = Drawing.Snapshot();
        var selection = Selection.ToArray();
        Selection.Clear();
        var output = new List<string>();
        var (depth, redoBefore, floorBefore) = (undo.Count, redo.ToArray(), redoFloor);
        var ok = true;
        var restore = around?.Invoke(Drawing);
        scripting = true;
        foreach (var line in lines)
        {
            var from = Log.Count;
            ok = RunLine(line);
            output.AddRange(Log.Skip(Math.Min(from, Log.Count)));
            if (!ok) break;
        }
        scripting = false;
        if (running is not null) Finish();
        while (undo.Count > depth) undo.RemoveAt(undo.Count - 1);
        if (!ok)
        {
            Drawing.Restore(snapshot);
            redo.Clear();
            redo.AddRange(redoBefore);
            redoFloor = floorBefore;
            output.Add("No change was made.");
        }
        else if (snapshot.Version != Drawing.Version) Remember(snapshot);
        restore?.Invoke();
        Selection.Clear();
        Selection.AddRange(selection.Where(id => Drawing.Find(id) is not null));
        Updated?.Invoke();
        return (ok, output);
    }

    private bool RunLine(string line)
    {
        var rest = line.Trim();
        if (rest.Length == 0) return true;
        var first = true;
        var (version, said) = (Drawing.Version, messages);
        while (true)
        {
            var whole = Current is { Rest: true };
            var cut = whole ? -1 : rest.IndexOfAny([' ', ';']);
            var token = cut < 0 ? rest : rest[..cut];
            // A name with spaces is written in quotes.
            if (!whole && Current is { Kind: Ask.Text } && rest.StartsWith('"') && rest.IndexOf('"', 1) is var close and > 0)
            {
                token = rest[1..close];
                cut = close + 1 < rest.Length ? close + 1 : -1;
            }
            if (first)
            {
                if (Commands.Find(token) is { Host: true }) { Say($"{token.ToUpperInvariant()} is for the user, not a script."); return false; }
                if (Commands.Find(token) is { Name: "UNDO" or "REDO" }) { Say("Use the undo tool."); return false; }
            }
            else if (running is null) { Say($"Unexpected \"{rest}\" after the command ended."); return false; }
            if (!Submit(token)) return false;
            first = false;
            if (cut < 0) break;
            rest = rest[(cut + 1)..];
        }
        // The end of the line is one more Enter, then the command must be over or able to end.
        if (running is null) return true;
        var waiting = PromptText;
        for (var i = 0; i < 2 && running is not null; i++)
            if (!Submit("")) return false;
        // A command that Enter ends without doing or saying anything was cut short.
        if (running is null && (Drawing.Version != version || messages != said + 1)) return true;
        Say($"Incomplete command. {waiting}");
        return false;
    }

    public bool Undo()
    {
        if (undo.Count <= (MeasureOnly ? undoFloor : 0)) return false;
        redo.Add(Drawing.Snapshot());
        Drawing.Restore(undo[^1]);
        undo.RemoveAt(undo.Count - 1);
        Selection.Clear();
        Updated?.Invoke();
        return true;
    }

    public bool Redo()
    {
        if (redo.Count <= (MeasureOnly ? redoFloor : 0)) return false;
        undo.Add(Drawing.Snapshot());
        Drawing.Restore(redo[^1]);
        redo.RemoveAt(redo.Count - 1);
        Selection.Clear();
        Updated?.Invoke();
        return true;
    }

    /// <summary>UNDO and REDO as commands: what they change is not itself a change to be undone.</summary>
    internal bool Step(bool back)
    {
        before = null;
        return back ? Undo() : Redo();
    }

    /// <summary>Whether cut walls and columns are hatched by material as they are drawn.</summary>
    public bool MaterialHatch { get; set; }

    /// <summary>A change made from a panel or menu, undone like a command. Refused while the drawing may only be measured.</summary>
    public void Change(Action<Drawing> change) => Change(change, 0);

    public void Change(Action<Drawing> change, int selectAnchor)
    {
        if (!MeasureOnly) Apply(change, selectAnchor);
        else
        {
            Fail(MeasureRefusal("That"));
            Updated?.Invoke();
        }
    }

    /// <summary>A change that is not the user's editing, such as showing a layer or taking ARTO's types: never refused.</summary>
    public void Apply(Action<Drawing> change) => Apply(change, 0);

    private void Apply(Action<Drawing> change, int selectAnchor)
    {
        Cancel();
        var snapshot = Drawing.Snapshot();
        change(Drawing);
        if (snapshot.Version != Drawing.Version)
        {
            if (MaterialHatch) Materials.Sync(Drawing);
            Remember(snapshot);
        }
        if (selectAnchor != 0 && Drawing.Find(selectAnchor) is { } anchor)
            Show(Drawing.Entities.Where(e => e.Group == anchor.Group && e.Level == anchor.Level).Select(e => e.Id));
        Updated?.Invoke();
    }

    // Quantity surveying: the drawing is measured and looked at, never edited.

    // What was done before measuring began is not undone or redone from there.
    private int undoFloor, redoFloor;

    /// <summary>Only measuring and looking are allowed. Held here, so that no menu, key, pane or AI request gets round it.</summary>
    public bool MeasureOnly { get; private set; }

    /// <summary>Where the project's, client's and firm's details are changed when the drawing belongs to a project; empty when it is here.</summary>
    public string DetailsFrom { get; set; } = "";

    /// <summary>Where the floor levels are declared when the drawing belongs to a project; empty when it is here.</summary>
    public string LevelsFrom { get; set; } = "";

    internal void OwnLevels(string name)
    {
        if (LevelsFrom.Length > 0 && Levels.IsFloor(name)) throw new InvalidOperationException($"The project's levels are set in {LevelsFrom}.");
    }

    public void Measure(bool only)
    {
        if (MeasureOnly == only) return;
        Cancel();
        MeasureOnly = only;
        (undoFloor, redoFloor) = (undo.Count, redo.Count);
        Updated?.Invoke();
    }

    public bool Allows(Command command) => !MeasureOnly || Commands.Measuring.Contains(command.Name);

    private static string MeasureRefusal(string what) => $"{what} is not available in QS, where the drawing is only measured. Switch to Draft to use it.";

    /// <summary>A script, which an agent writes, never opens a dialog or a file.</summary>
    internal void Request(string command, string argument)
    {
        if (!scripting) HostRequested?.Invoke(command, argument);
        else if (command is "DRAWING" or "VIEW") Say("That is another file of the set: ask the user to open it in ARTO.");
    }
}
