using System.Globalization;

namespace Arto.Cad;

public static partial class Commands
{
    /// <summary>Numbers the electrical points, and works the load, circuits and cable from the wires drawn between them.</summary>
    private static IEnumerable<Prompt> ElectricalCommand(Session s)
    {
        var drawing = s.Drawing;
        var ask = new Prompt(Ask.Word, "Electrical <Number>", "Number", "All", "Check", "Kind", "Set", "Clear");
        yield return ask;
        switch (ask.Entered ? "Number" : ask.Keyword)
        {
            case "Number" or "All":
                var fresh = Electrical.Number(drawing, ask.Keyword == "All", () => EnsureLayer(s, "E-ANNO-IDEN", 3));
                var nodes = Electrical.Nodes(drawing);
                s.Say(nodes.Count == 0 ? "No electrical symbols. Put them from the library, or tell Draft which block is which with ELECTRICAL Kind."
                    : $"{fresh} numbered, {nodes.Count - fresh} kept. SCHEDULE has Boards, Points, Load, Circuits, Cables and Switches.");
                break;
            case "Check":
                nodes = Electrical.Nodes(drawing);
                var loose = Electrical.Loose(nodes, Electrical.Nets(drawing, nodes));
                s.Say(nodes.Count == 0 ? "No electrical symbols." : loose.Count == 0 ? $"All {nodes.Count} are wired to a switchboard."
                    : $"{loose.Count} of {nodes.Count} not wired: {string.Join(", ", loose.Select(n => n.Id.Length > 0 ? n.Id : n.Kind.Label).Order(StringComparer.Ordinal).Take(40))}. A wire is a line or polyline on E-LITE or E-POWR.");
                if (loose.Count > 0 && !s.Scripting) s.Show(loose.Select(n => n.Insert.Id));
                break;
            case "Kind":
                var pick = new Prompt(Ask.Objects, "Select the symbols");
                yield return pick;
                var blocks = Chosen(s, pick).OfType<InsertEntity>().Where(i => i.Code.Length == 0).Select(i => i.Block).Distinct().ToList();
                if (blocks.Count == 0)
                {
                    s.Say("Those are not blocks.");
                    yield break;
                }
                foreach (var known in Electrical.Kinds) s.Say($"  {known.Code}  {known.Label}");
                var kind = new Prompt(Ask.Word, $"{string.Join(", ", blocks)} is", [.. Electrical.Kinds.Select(k => k.Code), "None"]);
                yield return kind;
                if (kind.Entered) yield break;
                foreach (var block in blocks) Electrical.SetKind(drawing, block, kind.Keyword == "None" ? "" : kind.Keyword);
                s.Say($"{string.Join(", ", blocks)}: {Electrical.Kinds.FirstOrDefault(k => k.Code == kind.Keyword)?.Label ?? "not electrical"}.");
                break;
            case "Set":
                foreach (var (key, label, _, _, _) in Electrical.Settings) s.Say($"  {key}: {label} {Electrical.Setting(drawing, key).ToString(CultureInfo.InvariantCulture)}");
                s.Say("  Watts: " + string.Join("  ", Electrical.Kinds.Where(k => !k.Board && !k.Switch).Select(k => $"{k.Code} {Electrical.Watts(drawing, k).ToString(CultureInfo.InvariantCulture)}")));
                var which = new Prompt(Ask.Word, "Which one", [.. Electrical.Settings.Select(x => x.Key), "Watts"]);
                yield return which;
                if (which.Entered) yield break;
                if (which.Keyword == "Watts")
                {
                    var of = new Prompt(Ask.Word, "Load of", [.. Electrical.Kinds.Where(k => !k.Board && !k.Switch).Select(k => k.Code)]);
                    yield return of;
                    if (of.Entered) yield break;
                    var what = Electrical.Kinds.First(k => k.Code == of.Keyword);
                    var watts = new Prompt(Ask.Number, $"{what.Label}, watts <{Electrical.Watts(drawing, what).ToString(CultureInfo.InvariantCulture)}>");
                    yield return watts;
                    if (watts.Entered) yield break;
                    if (watts.Value is < 0 or > 100000) throw new InvalidOperationException("Use 0 to 100000 watts.");
                    Electrical.Set(drawing, "watts." + what.Code, watts.Value);
                    yield break;
                }
                var setting = Electrical.Settings.First(x => x.Key == which.Keyword);
                var value = new Prompt(Ask.Number, $"{setting.Label} <{Electrical.Setting(drawing, setting.Key).ToString(CultureInfo.InvariantCulture)}>");
                yield return value;
                if (value.Entered) yield break;
                if (value.Value < setting.Least || value.Value > setting.Most) throw new InvalidOperationException($"Use {setting.Least} to {setting.Most}.");
                if (setting.Key == "Phases" && value.Value is not (1 or 3)) throw new InvalidOperationException("Use 1 or 3 phases.");
                Electrical.Set(drawing, setting.Key, value.Value);
                break;
            case "Clear":
                var numbered = Electrical.Nodes(drawing).Where(n => n.Id.Length > 0).ToList();
                foreach (var node in numbered) drawing.Replace(node.Insert with { TypeCode = "" });
                drawing.Remove(drawing.Entities.Where(e => e.Key.StartsWith(Electrical.MarkKey, StringComparison.Ordinal)).Select(e => e.Id).ToList());
                s.Say($"{numbered.Count} numbers taken off.");
                break;
        }
    }
}
