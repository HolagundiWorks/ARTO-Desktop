namespace Arto.Cad;

public static partial class Commands
{
    // Answers that draw one of each kind, small, for its picture.
    private static readonly Dictionary<string, string> Samples = new()
    {
        ["Viewmark"] = "0,0\n0,1000", ["Elevation"] = "0,0\n1000,0", ["Callout"] = "0,0\n0,1000", ["Section"] = "0,0\n1800,0\n900,500",
        ["Level"] = "0,0", ["Spot"] = "0,0", ["North"] = "0,0\n0,1000", ["Needle"] = "0,0\n0,1000", ["Room"] = "0,0",
        ["Title"] = "0,0", ["Bar"] = "0,0", ["Slope"] = "0,0\n1800,0", ["Steps"] = "0,0\n1800,0", ["Fall"] = "0,0\n1800,0",
        ["Break"] = "0,0\n1800,0", ["DoorTag"] = "0,0", ["WindowTag"] = "0,0", ["Detail"] = "0,0\n900,600\n1800,300",
        ["Enlarge"] = "0,0\n200\n1100,-600\n500", ["Notes"] = "0,0\nCHECK ON SITE\n", ["Access"] = "0,0\n-1000,0", ["Roof"] = "0,0\n1000,0"
    };

    /// <summary>A picture of one kind of annotation, as a PNG.</summary>
    public static byte[] AnnotationPreview(string kind, int side)
    {
        var session = new Session(Drawing.New());
        // A room tag is shown in its room.
        if (kind == "Room") foreach (var answer in new[] { "RECTANG", "-900,-600", "900,600" }) session.Submit(answer);
        // As picked on the drawing, so that the usual writing is used.
        foreach (var answer in Samples[kind].Split('\n').Prepend(kind).Prepend("ANNOTATE")) session.Submit(answer);
        return Library.Picture(session.Drawing, side);
    }
}
