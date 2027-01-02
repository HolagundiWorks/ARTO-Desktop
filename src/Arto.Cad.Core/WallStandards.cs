namespace Arto.Cad;

/// <summary>A walling material and the thicknesses it is laid in, without plaster: millimetres, and inches for imperial work.</summary>
public sealed record WallMaterial(string Name, string Prefix, string Word, double[] Metric, double[] Inches, double Usual);

/// <summary>
/// Walls are built to the sizes their material is made in. A wall is drawn at that thickness alone; plaster is a surface
/// treatment that is counted and never drawn.
/// </summary>
public static class WallStandards
{
    public static readonly IReadOnlyList<WallMaterial> Materials =
    [
        new("Brick", "BR", "Brick", [115, 230, 345], [4.5, 9, 13.5], 230),
        new("Clay brick", "CB", "ClayBrick", [90, 190], [3.5, 7.5], 190),
        new("Stone", "ST", "Stone", [230, 300, 380, 450], [9, 12, 15, 18], 300),
        new("AAC block", "AA", "AAC", [75, 100, 150, 200, 230], [3, 4, 6, 8, 9], 200),
        new("Clay block", "CL", "ClayBlock", [100, 150, 200], [4, 6, 8], 200),
        new("Cement block", "CM", "CementBlock", [100, 150, 200], [4, 6, 8], 200),
        new("RCC", "RC", "RCC", [100, 125, 150, 200, 230], [4, 5, 6, 8, 9], 150)
    ];

    /// <summary>Plaster coats by name, and the thickness of each in millimetres (metric, imperial).</summary>
    public static (string Name, double Metric, double Imperial) Coat(int coats) =>
        coats == 1 ? ("single coat", 12, 12.7) : ("double coat", 20, 19.05);

    private static double Size(WallMaterial material, int at, bool imperial) =>
        imperial ? material.Inches[at] * 25.4 : material.Metric[at];

    private static string Code(WallMaterial material, int at) => $"{material.Prefix}{material.Metric[at]:0}";

    public static IEnumerable<WallType> Types(bool imperial) => Materials.SelectMany(m => Enumerable.Range(0, m.Metric.Length)
        .Select(i => new WallType(Code(m, i), m.Name, Size(m, i, imperial), 0, imperial ? 3048 : 3000)));

    public static WallMaterial? Find(string text) => Materials.FirstOrDefault(m =>
        m.Name.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase) || m.Word.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase)
        || m.Prefix.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The sizes a material comes in, in millimetres.</summary>
    public static double[] Sizes(WallMaterial material, bool imperial) =>
        Enumerable.Range(0, material.Metric.Length).Select(i => Size(material, i, imperial)).ToArray();

    /// <summary>The standard wall of a thickness in millimetres: of the preferred material if it is made so, else of the
    /// first that is; null when nothing is.</summary>
    public static WallType? Matching(Drawing drawing, double millimetres, string prefer, double slack = 2)
    {
        var imperial = drawing.Imperial;
        return Materials.OrderBy(m => m.Name.Equals(prefer, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .SelectMany(m => Enumerable.Range(0, m.Metric.Length).Where(i => Math.Abs(Size(m, i, imperial) - millimetres) <= slack)
                .Select(i => Code(m, i)))
            .Select(code => WallTypes.All(drawing).First(t => t.Code.Equals(code, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault();
    }

    /// <summary>A thickness in millimetres as a wall is built: to the quarter inch in imperial work.</summary>
    public static double Rounded(Drawing drawing, double millimetres) =>
        drawing.Imperial ? Math.Max(1, Math.Round(millimetres / 6.35)) * 6.35 : millimetres;
}
