namespace Arto.Cad;

/// <summary>Whether walls that meet are drawn and counted as one mass. Kept with the drawing; on unless turned off.</summary>
public static class WallJoins
{
    private const string Setting = "wall.join";

    public static bool On(Drawing drawing) => !drawing.Info.TryGetValue(Setting, out var value) || value != "off";

    public static void Turn(Drawing drawing, bool on)
    {
        if (on) drawing.Info.Remove(Setting);
        else drawing.Info[Setting] = "off";
        drawing.Changed();
    }

    /// <summary>Where walls of different thickness meet the thicker runs through; of two alike, the first drawn.</summary>
    internal static IEnumerable<Pt[]> Stronger(Drawing drawing, WallEntity wall) => !On(drawing) ? []
        : drawing.Entities.OfType<WallEntity>().Where(o => o.Level == wall.Level && o.Id != wall.Id
                && (o.Thickness > wall.Thickness + Geo.Eps || Math.Abs(o.Thickness - wall.Thickness) <= Geo.Eps && o.Id < wall.Id))
            .SelectMany(o => (o with { Path = drawing.Surroundings.Paths.GetValueOrDefault(o.Id, o.Path) }).Bodies());
}

public static partial class Commands
{
    private static IEnumerable<Prompt> WallJoin(Session s)
    {
        var option = new Prompt(Ask.Word, $"Merge walls where they meet <{(WallJoins.On(s.Drawing) ? "On" : "Off")}>", "On", "Off");
        yield return option;
        if (option.Entered) yield break;
        WallJoins.Turn(s.Drawing, option.Keyword == "On");
        s.Say($"Wall joins {option.Keyword.ToLowerInvariant()}.");
    }

    private static readonly string[] PlasterWords = ["None", "Single", "Double", "Mixed"];
    private static readonly int[] PlasterCoats = [0, 11, 22, 21];

    internal static int PlasterOf(string word) =>
        PlasterCoats[Math.Max(0, System.Array.FindIndex(PlasterWords, w => w.Equals(word, StringComparison.OrdinalIgnoreCase)))];

    internal static string PlasterName(int plaster) => plaster switch
    {
        11 => "Single coat plaster", 22 => "Double coat plaster", 21 => "Double and single coat plaster", _ => "No plaster"
    };

    internal static string PlasterWord(int plaster) => PlasterWords[Math.Max(0, System.Array.IndexOf(PlasterCoats, plaster))];

    private static IEnumerable<Prompt> Plaster(Session s)
    {
        var coats = new Prompt(Ask.Word, "Plaster on both faces (Mixed: double on one, single on the other)", PlasterWords);
        yield return coats;
        if (coats.Entered) yield break;
        var objects = Objects();
        yield return objects;
        var walls = Chosen(s, objects).OfType<WallEntity>().Where(s.Drawing.Editable).ToList();
        var chosen = PlasterOf(coats.Keyword);
        foreach (var wall in walls) s.Drawing.Replace(wall with { Plaster = chosen });
        s.WallPlaster = chosen;
        s.Say($"{PlasterName(chosen)} on {walls.Count} wall{(walls.Count == 1 ? "" : "s")}.");
    }
}
