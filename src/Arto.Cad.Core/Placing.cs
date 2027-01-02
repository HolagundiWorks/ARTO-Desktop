using System.Globalization;

namespace Arto.Cad;

/// <summary>Drawing a component to its type, and bringing what is drawn up to date with it.</summary>
public static class Placing
{
    private static double Units(Drawing drawing, double millimetres) => millimetres * 0.001 / drawing.MetresPerUnit;

    /// <summary>The block of a door or window of a type, in a wall of a thickness.</summary>
    public static string Block(Drawing drawing, string group, ComponentType type, double thickness)
    {
        var width = Units(drawing, type.Width);
        return group == Standards.Door ? Walls.Door(drawing, width, thickness, type.Kind == "Swing" ? "" : type.Kind)
            : Walls.Window(drawing, width, thickness, type.Kind == "Fixed" ? "" : type.Kind);
    }

    /// <summary>A type that is to be drawn: the group becomes the project's own, so that the code stays with its size.</summary>
    public static ComponentType Use(Drawing drawing, string group, string code)
    {
        var type = Standards.Find(drawing, group, code.Trim()) ?? throw new InvalidOperationException($"There is no {group} type {code}. STANDARDS makes one.");
        if (Standards.Defined(drawing, group).Count == 0) Standards.Define(drawing, group, Standards.All(drawing, group));
        return type;
    }

    /// <summary>Whether an opening is still of the type whose code it carries.</summary>
    internal static bool Fits(Drawing drawing, ComponentType type, InsertEntity insert)
    {
        var parts = insert.Block.Split('_');
        if (parts is not ["DOOR" or "WINDOW", var width, _, ..]
            || !double.TryParse(width.Replace('P', '.'), CultureInfo.InvariantCulture, out var drawn)) return true;
        return Math.Abs(drawn - Units(drawing, type.Width)) <= Units(drawing, 1) && OpeningKind(parts).Equals(type.Kind, StringComparison.OrdinalIgnoreCase);
    }

    internal static string OpeningKind(string[] parts)
    {
        if (parts is not ["DOOR" or "WINDOW", _, _, ..]) return "";
        if (parts.Length <= 3) return parts[0] == "DOOR" ? "Swing" : "Fixed";
        var kinds = parts[0] == "DOOR" ? Standards.DoorKinds : Standards.WindowKinds;
        return kinds.FirstOrDefault(k => k.Equals(parts[3], StringComparison.OrdinalIgnoreCase)) ?? "";
    }

    public static PolyEntity Rectangle(Pt centre, Pt along, double length, double width)
    {
        var (u, v) = (along * (length / 2), along.Left * (width / 2));
        return new([new(centre - u - v), new(centre + u - v), new(centre + u + v), new(centre - u + v)], true);
    }

    /// <summary>Redraws doors, windows and columns whose type has changed size.</summary>
    public static int Refresh(Drawing drawing)
    {
        var changed = 0;
        foreach (var insert in drawing.Entities.OfType<InsertEntity>().Where(i => i.Code.Length > 0).ToArray())
        {
            if (insert.Block.Split('_') is not ["DOOR" or "WINDOW", _, var thick, ..]
                || !double.TryParse(thick.Replace('P', '.'), CultureInfo.InvariantCulture, out var thickness)) continue;
            var group = insert.Block.StartsWith("DOOR", StringComparison.Ordinal) ? Standards.Door : Standards.Window;
            if (Standards.Defined(drawing, group).FirstOrDefault(t => t.Code == insert.Code) is not { } type || Fits(drawing, type, insert)) continue;
            drawing.Replace(insert with { Block = Block(drawing, group, type, thickness) });
            changed++;
        }
        foreach (var column in drawing.Entities.OfType<PolyEntity>().Where(p => p.TypeCode.Length > 0 && p.Vertices.Count == 4).ToArray())
        {
            if (!column.Layer.Contains("COLS", StringComparison.OrdinalIgnoreCase)
                || Standards.Defined(drawing, Standards.Column).FirstOrDefault(t => t.Code == column.TypeCode) is not { } type) continue;
            var v = column.Vertices.Select(x => x.P).ToArray();
            var (length, width) = (v[0].DistanceTo(v[1]), v[1].DistanceTo(v[2]));
            if (Math.Abs(length - Units(drawing, type.Width)) < 1e-6 && Math.Abs(width - Units(drawing, type.Height)) < 1e-6) continue;
            drawing.Replace(column with
            {
                Vertices = Rectangle((v[0] + v[2]) * 0.5, (v[1] - v[0]).Unit, Units(drawing, type.Width), Units(drawing, type.Height)).Vertices
            });
            changed++;
        }
        return changed;
    }
}
