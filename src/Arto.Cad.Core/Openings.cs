using System.Globalization;
using System.Text.RegularExpressions;

namespace Arto.Cad;

/// <summary>
/// Codes and numbers for doors and windows. The code, such as D1, is shared by all of one size and design; the number,
/// such as GF-D03, is one door's own on its floor. Both are kept once given.
/// </summary>
public static partial class Openings
{
    /// <summary>D for a door, W for a window, or null for any other block.</summary>
    public static string? Letter(string block) =>
        block.StartsWith("GATE_", StringComparison.Ordinal) ? "G"
        : block.StartsWith("DOOR_", StringComparison.Ordinal) || block.StartsWith("DOOR-", StringComparison.Ordinal) ? "D"
        : block.StartsWith("WINDOW_", StringComparison.Ordinal) && block.EndsWith("_VENTILATOR", StringComparison.Ordinal) ? "V"
        : block.StartsWith("WINDOW_", StringComparison.Ordinal) || block.StartsWith("WIND-", StringComparison.Ordinal) ? "W" : null;

    /// <summary>
    /// A hinged timber door by IS 4021, clause 6.3: its width in modules of 100 mm, DS or DT for one or two shutters, and its
    /// height in modules, such as 9 DS 21. Empty where the standard has no such size or kind.
    /// </summary>
    public static string Designation(string kind, double width, double height)
    {
        var shutters = kind switch { "Swing" => "DS", "Double" => "DT", _ => "" };
        static bool Modular(double size) => size > 0 && Math.Abs(size / 100 - Math.Round(size / 100)) < 0.001;
        return shutters.Length > 0 && Modular(width) && Modular(height)
            ? string.Create(CultureInfo.InvariantCulture, $"{Math.Round(width / 100)} {shutters} {Math.Round(height / 100)}") : "";
    }

    /// <summary>The floor's short name: GF, FF, SF, and so on.</summary>
    public static string Floor(string level)
    {
        var words = level.Split([' ', '-', '_'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || level == Drawing.EveryLevel) return "GF";
        var known = words[0].ToUpperInvariant() switch
        {
            "GROUND" => "GF", "FIRST" => "FF", "SECOND" => "SF", "THIRD" => "TF", "FOURTH" => "4F", "FIFTH" => "5F",
            "BASEMENT" => "B" + (words.Length > 1 ? words[^1] : ""), _ => ""
        };
        if (known.Length > 0) return known.ToUpperInvariant();
        var joined = string.Concat(words.Length == 1 ? words : words.Select(w => char.IsDigit(w[0]) ? w : w[..1])).ToUpperInvariant();
        return joined.Length > 3 ? joined[..3] : joined;
    }

    /// <summary>The number as it is written, such as GF-D03, or empty for what is not a door or window.</summary>
    public static string Number(InsertEntity insert) =>
        Letter(insert.Block) is { } letter && insert.Number > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{Floor(insert.Level)}-{letter}{insert.Number:00}") : "";

    // What makes two of them the same: the design and size, not the wall they are in or the way they face.
    private static string Design(InsertEntity insert)
    {
        var scale = string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(insert.ScaleX):0.###}x{Math.Abs(insert.ScaleY):0.###}");
        if (insert.Block.Split('_') is ["DOOR" or "WINDOW", var width, _, ..] made)
            return $"{made[0]}|{width}|{(made.Length > 3 ? made[3] : "")}|{scale}";
        var variant = DynamicBlocks.Parse(insert.Block);
        return $"{variant?.Block ?? insert.Block}|{variant?.State}|{scale}";
    }

    private static List<InsertEntity> Others(Drawing drawing, InsertEntity insert, string letter) =>
        drawing.Entities.OfType<InsertEntity>().Where(i => i.Id != insert.Id && i.Code.Length > 0 && Letter(i.Block) == letter).ToList();

    /// <summary>The object with its code and number given, as it goes onto the drawing.</summary>
    internal static InsertEntity Marked(Drawing drawing, InsertEntity insert)
    {
        if (Letter(insert.Block) is not { } letter) return insert;
        var others = Others(drawing, insert, letter);
        var design = Design(insert);
        // A code the project has defined goes with its size and kind, and with no other.
        var group = insert.Block.StartsWith("DOOR", StringComparison.Ordinal) ? Standards.Door : Standards.Window;
        IReadOnlyList<ComponentType> declared = letter == "G" ? [] : Standards.Defined(drawing, group);
        var own = declared.FirstOrDefault(t => t.Code == insert.Code && Placing.Fits(drawing, t, insert))
            ?? (insert.Block.Split('_') is ["DOOR" or "WINDOW", _, _, ..] ? declared.FirstOrDefault(t => Placing.Fits(drawing, t, insert)) : null);
        var kept = declared.Select(t => t.Code).ToHashSet();
        var loose = others.Where(o => !kept.Contains(o.Code)).ToList();
        var code = own?.Code ?? loose.FirstOrDefault(o => Design(o) == design)?.Code
            ?? (insert.Code.Length > 0 && !kept.Contains(insert.Code) && others.All(o => o.Code != insert.Code) ? insert.Code
                : Free(others.Select(o => o.Code).Concat(kept), letter));
        var floor = others.Where(o => Floor(o.Level) == Floor(insert.Level)).Select(o => o.Number).ToHashSet();
        var number = insert.Number > 0 && !floor.Contains(insert.Number) ? insert.Number : floor.DefaultIfEmpty(0).Max() + 1;
        return insert with { Code = code, Number = number };
    }

    private static string Free(IEnumerable<string> used, string letter)
    {
        var taken = used.ToHashSet();
        var n = 1;
        while (taken.Contains(letter + n.ToString(CultureInfo.InvariantCulture))) n++;
        return letter + n.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Changes the code of one, and so of all of its design.</summary>
    public static void Recode(Drawing drawing, int id, string code)
    {
        var insert = drawing.Find(id) as InsertEntity ?? throw new InvalidOperationException("That object has gone.");
        var letter = Letter(insert.Block) ?? throw new InvalidOperationException("Only doors and windows have codes.");
        var wanted = code.Trim().ToUpperInvariant();
        if (!CodeForm().IsMatch(wanted)) throw new InvalidOperationException("Use a short code of letters and digits, such as D1.");
        var design = Design(insert);
        var same = drawing.Entities.OfType<InsertEntity>().Where(i => Letter(i.Block) == letter && Design(i) == design).ToList();
        if (Others(drawing, insert, letter).Any(o => o.Code == wanted && Design(o) != design))
            throw new InvalidOperationException($"{wanted} is the code of another size or design.");
        foreach (var one in same) drawing.Entities[drawing.Entities.IndexOf(one)] = one with { Code = wanted };
        drawing.Changed();
    }

    /// <summary>Closes the gaps in codes and numbers, keeping their order. Returns how many doors and windows changed.</summary>
    public static int Renumber(Drawing drawing)
    {
        var all = drawing.Entities.OfType<InsertEntity>().Where(i => Letter(i.Block) is not null).ToList();
        var wanted = all.ToDictionary(i => i.Id, i => i);
        foreach (var kind in all.GroupBy(i => Letter(i.Block)!))
        {
            var n = 0;
            foreach (var code in kind.GroupBy(i => i.Code).OrderBy(g => Order(g.Key)).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                var next = kind.Key + (++n).ToString(CultureInfo.InvariantCulture);
                foreach (var one in code) wanted[one.Id] = wanted[one.Id] with { Code = next };
            }
            foreach (var floor in kind.GroupBy(i => Floor(i.Level)))
            {
                var number = 0;
                foreach (var one in floor.OrderBy(i => i.Number).ThenBy(i => i.Id)) wanted[one.Id] = wanted[one.Id] with { Number = ++number };
            }
        }
        var changed = all.Where(i => wanted[i.Id] != i).ToList();
        foreach (var one in changed) drawing.Entities[drawing.Entities.IndexOf(one)] = wanted[one.Id];
        if (changed.Count > 0) drawing.Changed();
        return changed.Count;
    }

    private static int Order(string code) => int.TryParse(Digits().Match(code).Value, CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue;

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9\-]{0,9}$")]
    private static partial Regex CodeForm();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}
