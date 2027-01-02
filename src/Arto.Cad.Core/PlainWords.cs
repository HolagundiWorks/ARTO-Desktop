using System.Text.RegularExpressions;

namespace Arto.Cad;

/// <summary>What an AI writes, as the plain text that the command history shows: without the marks of Markdown.</summary>
public static partial class PlainWords
{
    /// <summary>Only marks that come in pairs or start a line are taken out, so sums, layer names and sizes stay as they are.</summary>
    public static string Of(string text)
    {
        var lines = new List<string>();
        var code = false;
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (Fence().IsMatch(raw)) { code = !code; continue; }
            if (code) { lines.Add(raw); continue; }
            // The rule under the heading of a table, or between two parts.
            if (Rule().IsMatch(raw)) continue;
            var line = Bullet().Replace(Heading().Replace(raw, ""), "$1• ");
            line = Link().Replace(line, m => m.Groups[1].Value == m.Groups[2].Value ? m.Groups[1].Value : $"{m.Groups[1].Value} ({m.Groups[2].Value})");
            // What is in backticks is kept to the letter, so the bold around it goes first.
            line = Ticks().Replace(Bold().Replace(line, "$1$2"), "$1");
            lines.Add(line.TrimEnd());
        }
        return Blank().Replace(string.Join('\n', lines), "\n\n").Trim();
    }

    [GeneratedRegex(@"^\s*(```|~~~)")] private static partial Regex Fence();
    [GeneratedRegex(@"^\s*(\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)*\|?|\*{3,}|_{3,})\s*$")] private static partial Regex Rule();
    [GeneratedRegex(@"^\s{0,3}#{1,6}\s+")] private static partial Regex Heading();
    [GeneratedRegex(@"^(\s*)[-*+]\s+(?=\S)")] private static partial Regex Bullet();
    [GeneratedRegex(@"\[([^\]\n]+)\]\((https?://[^)\s]+)\)")] private static partial Regex Link();
    [GeneratedRegex(@"\*\*(?=\S)(.+?)(?<=\S)\*\*|(?<!\w)__(?=\S)(.+?)(?<=\S)__(?!\w)")] private static partial Regex Bold();
    [GeneratedRegex(@"`([^`\n]+)`")] private static partial Regex Ticks();
    [GeneratedRegex(@"\n{3,}")] private static partial Regex Blank();
}
