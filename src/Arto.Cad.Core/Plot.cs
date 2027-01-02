using SkiaSharp;

namespace Arto.Cad;

/// <param name="Scale">The drawing scale's denominator, such as 100 for 1:100. Zero fits the area to the sheet; below zero
/// takes the largest standard scale that fits.</param>
/// <param name="Block">A designed title block; without one the usual plate is drawn.</param>
public sealed record PlotSettings(string Paper, double Scale, bool Mono, Pt? First = null, Pt? Second = null, bool RoomTints = false,
    PlateTemplate? Block = null);

/// <summary>Plots to a PDF sheet: vector lines, black on white unless colour is asked for.</summary>
public static class Plot
{
    private const float PointsPerMm = 72 / 25.4f;
    private const float Margin = 10 * PointsPerMm;

    // Sheet sizes in millimetres, long side first.
    public static readonly IReadOnlyDictionary<string, (int Long, int Short)> Papers = new Dictionary<string, (int, int)>
    {
        ["A4"] = (297, 210), ["A3"] = (420, 297), ["A2"] = (594, 420), ["A1"] = (841, 594), ["A0"] = (1189, 841)
    };

    /// <summary>The scales drawings are usually issued at, the largest drawing first.</summary>
    public static readonly IReadOnlyList<double> Scales = [1, 2, 5, 10, 20, 25, 50, 100, 200, 500, 1000, 2000, 5000, 10000];

    /// <summary>Keys a drawing remembers its plot choices under.</summary>
    public const string PaperKey = "draft.plot.paper", BlockKey = "draft.plot.block", ScaleKey = "draft.plot.scale", ColourKey = "draft.plot.colour";

    /// <summary>Writes the sheet and returns a note on the orientation and scale used and on anything cut off.</summary>
    /// <param name="logo">The firm's logo for the title plate, when there is one.</param>
    public static string Pdf(Drawing drawing, Stream target, PlotSettings settings, SKTypeface? font, string title, byte[]? logo = null)
    {
        if (!Papers.TryGetValue(settings.Paper, out var paper)) throw new ArgumentException("Choose A4, A3, A2, A1 or A0.");
        var points = settings.First is { } a && settings.Second is { } b
            ? [a, b]
            : drawing.Entities.Where(e => drawing.Visible(e) && e is not XLineEntity).SelectMany(e => Extent(drawing, e)).ToList();
        if (points.Count == 0) throw new InvalidOperationException("There is nothing to plot.");
        double left = points.Min(p => p.X), right = points.Max(p => p.X), bottom = points.Min(p => p.Y), top = points.Max(p => p.Y);
        var (width, height) = (Math.Max(right - left, 1e-9), Math.Max(top - bottom, 1e-9));
        var block = settings.Block;
        // With project details there is a title plate down the right; without them, a title line at the foot.
        var details = drawing.Info.Keys.Any(k => !k.StartsWith("draft.", StringComparison.Ordinal));
        var usual = block is null && details ? TitleBlock.Width(paper.Short) : 0;

        // Upright or lying, whichever draws the area larger beside the title block; when neither does, as the area is shaped.
        (bool Landscape, SKSize Page, SKRect Frame, SKRect Room, double Fit) Sheet(bool lying)
        {
            var page = new SKSize((lying ? paper.Long : paper.Short) * PointsPerMm, (lying ? paper.Short : paper.Long) * PointsPerMm);
            var frame = new SKRect(Margin, Margin, page.Width - Margin, page.Height - Margin);
            IEnumerable<SKRect> rooms = block is not null ? PlateComposer.Rooms(block, frame)
                : usual > 0 ? [new(frame.Left, frame.Top, frame.Right - usual, frame.Bottom)]
                : [new(frame.Left, frame.Top, frame.Right, frame.Bottom - 6 * PointsPerMm)];
            var (room, fit) = rooms.Select(r => (Room: SKRect.Inflate(r, -2, -2), Fit: Math.Min((r.Width - 4) / width, (r.Height - 4) / height)))
                .MaxBy(r => r.Fit);
            return (lying, page, frame, room, fit);
        }
        var (across, upright) = (Sheet(true), Sheet(false));
        var chosen = upright.Fit > across.Fit * 1.0001 || upright.Fit >= across.Fit * 0.9999 && height > width ? upright : across;
        var (_, sheet, border, inside, most) = chosen;

        var unit = drawing.MetresPerUnit * 1000 * PointsPerMm;
        var denominator = settings.Scale;
        if (denominator < 0) denominator = Scales.FirstOrDefault(n => unit / n <= most * 1.0001);
        var scale = denominator > 0 ? unit / denominator : most;
        var used = denominator > 0 ? denominator : unit / scale;
        var view = new DrawingView(scale, inside.MidX - (left + right) / 2 * scale, inside.MidY + (bottom + top) / 2 * scale);

        using var document = SKDocument.CreatePdf(target) ?? throw new IOException("The PDF could not be started.");
        var canvas = document.BeginPage(sheet.Width, sheet.Height);
        canvas.Save();
        canvas.ClipRect(inside);
        // A picked area prints alone, without what stands round it on the screen.
        if (settings.First is not null && settings.Second is not null)
        {
            var picked = new SKRect((float)(view.OffsetX + left * scale), (float)(view.OffsetY - top * scale), (float)(view.OffsetX + right * scale), (float)(view.OffsetY - bottom * scale));
            picked.Inflate(1, 1);
            canvas.ClipRect(picked);
        }
        Renderer.Draw(canvas, drawing, view, font, [], [], settings.Mono ? RenderStyle.Mono : RenderStyle.Colour, settings.RoomTints);
        canvas.Restore();
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.Black };
        using var face = new SKFont(font ?? SKTypeface.Default, 8);
        var note = denominator > 0 ? $"1:{denominator:0.##}" : $"Fit (about 1:{used:0})";
        if (block is not null)
            new PlateComposer(font, logo).Draw(canvas, new PlateSheet(settings.Paper, !chosen.Landscape, drawing, note), block, border);
        else if (usual > 0)
        {
            using var picture = logo is null ? null : SKBitmap.Decode(logo);
            TitleBlock.Draw(canvas, drawing, border, usual, font, note, settings.Paper, picture);
        }
        else canvas.DrawText($"{title}    {note}    {settings.Paper}    {DateTime.Now:dd MMM yyyy}", sheet.Width - Margin, sheet.Height - Margin,
            SKTextAlign.Right, face, paint);
        document.EndPage();
        document.Close();
        var told = $"{note} on {settings.Paper} {(chosen.Landscape ? "landscape" : "portrait")}";
        return scale > most * 1.0001 ? $"{told}. The drawing is larger than the sheet and is cut off." : told;
    }

    public static IEnumerable<Pt> Extent(Drawing drawing, Entity entity) => entity is IAnnotation annotation
        // Dimension and note text counts too.
        ? annotation.Parts(drawing).SelectMany(part => Geo.Flatten(part.Curves(drawing)))
        : Geo.Flatten(entity.Curves(drawing));
}
