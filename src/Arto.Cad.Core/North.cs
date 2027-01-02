using System.Globalization;

namespace Arto.Cad;

/// <summary>Which way north is on the drawing, in degrees clockwise from the top of the sheet. Kept with the project details.</summary>
public static class North
{
    public const string Key = "sheet.north";

    public static bool IsDefined(Drawing drawing) => Project.Get(drawing, Key).Length > 0;

    public static double Angle(Drawing drawing) =>
        double.TryParse(Project.Get(drawing, Key), NumberStyles.Float, CultureInfo.InvariantCulture, out var degrees) ? degrees : 0;

    /// <summary>The unit vector towards north.</summary>
    public static Pt Way(Drawing drawing)
    {
        var radians = Angle(drawing) * Math.PI / 180;
        return new(Math.Sin(radians), Math.Cos(radians));
    }

    public static void Set(Drawing drawing, double degrees) =>
        Project.Set(drawing, Key, degrees.ToString("R", CultureInfo.InvariantCulture));

    /// <summary>A written angle as it is kept: within a full turn, to a hundredth.</summary>
    internal static string Written(string text)
    {
        if (text.Length == 0) return "";
        if (!double.TryParse(text.TrimEnd('°'), NumberStyles.Float, CultureInfo.InvariantCulture, out var degrees) || !double.IsFinite(degrees))
            throw new InvalidOperationException("North is an angle in degrees, clockwise from the top of the sheet.");
        var within = Math.Round((degrees % 360 + 360) % 360, 2) % 360;
        return within.ToString("0.##", CultureInfo.InvariantCulture);
    }
}

public static partial class Commands
{
    private static IEnumerable<Prompt> SetNorth(Session s)
    {
        var angle = new Prompt(Ask.Number, $"North angle in degrees clockwise from up <{North.Angle(s.Drawing):0.##}>", "Pick");
        yield return angle;
        if (angle.Entered) yield break;
        var degrees = angle.Value;
        if (angle.Keyword == "Pick")
        {
            var from = new Prompt(Ask.Point, "Pick a point");
            yield return from;
            if (from.Entered) yield break;
            var to = new Prompt(Ask.Point, "Pick a point north of it") { From = from.Point };
            yield return to;
            if (to.Entered) yield break;
            var way = to.Point - from.Point;
            if (way.Length < Geo.Eps) throw new InvalidOperationException("Pick two different points.");
            degrees = Math.Atan2(way.X, way.Y) * 180 / Math.PI;
        }
        North.Set(s.Drawing, degrees);
        s.Say($"North is {North.Angle(s.Drawing):0.##}° from the top of the sheet.");
    }
}
