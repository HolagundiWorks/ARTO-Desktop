using SkiaSharp;

namespace Arto.Cad;

/// <summary>How the model is painted: on the screen, or on a sheet with real line widths.</summary>
public sealed record RenderStyle(bool Paper, bool Monochrome, bool Weights = false)
{
    public static readonly RenderStyle Screen = new(false, false);
    public static readonly RenderStyle Mono = new(true, true);
    public static readonly RenderStyle Colour = new(true, false);

    public SKColor Ink(Layer layer) => !Paper ? Renderer.Color(layer.Color)
        // Colour 7 and the lightest greys plot solid black.
        : Monochrome || layer.Color == 7 || layer.Color >= 254 ? SKColors.Black : Renderer.Color(layer.Color);

    /// <summary>
    /// Line width. On paper, the layer's weight, or else walls and columns heavy and hatching fine. The screen shows one
    /// pixel unless weights are turned on.
    /// </summary>
    public float Width(Entity entity, Layer layer)
    {
        var mm = layer.Weight > 0 ? (float)layer.Weight
            : entity is HatchEntity ? 0.13f : entity.Layer is "A-WALL" or "A-COLS" ? 0.5f : 0.25f;
        return Paper ? mm * 72 / 25.4f : Weights ? Math.Max(1, mm * 96 / 25.4f) : 1;
    }
}

/// <summary>
/// Draws the model, for the window and for the picture an agent asks for. The colours are CAD index colours and belong
/// to the drawing, not to the app's theme. Each is shown in a shade that reads on the white canvas: at least
/// <see cref="MinimumContrast"/>:1, the WCAG 2 AA level for text. The index kept in the file does not change.
/// </summary>
public static class Renderer
{
    public static readonly SKColor Background = SKColors.White;
    public const double MinimumContrast = 4.5;
    public const byte LockedAlpha = 0xCC;

    public static SKColor Color(int index) => index switch
    {
        // Red, yellow, green, cyan, blue, magenta, black, grey, light grey and orange.
        1 => new(0xDA, 0x1E, 0x28), 2 => new(0x8E, 0x6A, 0x00), 3 => new(0x19, 0x80, 0x38), 4 => new(0x00, 0x7D, 0x79),
        5 => new(0x0F, 0x62, 0xFE), 6 => new(0xA3, 0x17, 0x8F), 7 => new(0x16, 0x16, 0x16), 8 => new(0x52, 0x52, 0x52),
        9 => new(0x6F, 0x6F, 0x6F), 30 => new(0xBA, 0x4E, 0x00),
        >= 250 => Readable(SKColor.FromHsv(0, 0, 20 + (index - 250) * 5)),
        // The standard palette: 24 hues, five shades each, full and half saturation.
        _ => Readable(SKColor.FromHsv((index / 10 - 1) * 15, index % 2 == 0 ? 100 : 50, ((index % 10) / 2) switch { 0 => 100, 1 => 80, 2 => 60, 3 => 50, _ => 30 }))
    };

    /// <summary>The WCAG contrast ratio of two opaque colours.</summary>
    public static double Contrast(SKColor a, SKColor b)
    {
        static double Luminance(SKColor c)
        {
            static double Linear(byte v) => v <= 10 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
            return 0.2126 * Linear(c.Red) + 0.7152 * Linear(c.Green) + 0.0722 * Linear(c.Blue);
        }
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    // Darkens a colour, keeping its hue, until it reads on the canvas.
    private static SKColor Readable(SKColor color)
    {
        while (Contrast(color, Background) < MinimumContrast)
            color = new((byte)(color.Red * 0.95), (byte)(color.Green * 0.95), (byte)(color.Blue * 0.95));
        return color;
    }

    private static SKPoint Screen(DrawingView view, Pt p)
    {
        var at = view.ToScreen(new DrawingPoint(p.X, p.Y));
        return new((float)at.X, (float)at.Y);
    }

    public static void Draw(SKCanvas canvas, Drawing drawing, DrawingView view, SKTypeface? font,
        IReadOnlyCollection<int> selection, IEnumerable<Entity> preview, RenderStyle? style = null, bool roomTints = false, bool over = false)
    {
        style ??= RenderStyle.Screen;
        // Over a picture of the drawing already painted, only the preview is added.
        if (!over) canvas.Clear(Background);
        // Presentation only: each room is washed with a pale colour for what it is used for. Nothing is added to the drawing.
        if (roomTints)
        {
            using var wash = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
            foreach (var room in drawing.Entities.OfType<RoomEntity>().Where(drawing.Visible))
            {
                if (room.Outline.Count < 3) continue;
                wash.Color = Tint(room.Name);
                using var builder = new SKPathBuilder();
                builder.MoveTo(Screen(view, room.Outline[0]));
                foreach (var point in room.Outline.Skip(1)) builder.LineTo(Screen(view, point));
                builder.Close();
                using var outline = builder.Detach();
                canvas.DrawPath(outline, wash);
            }
        }
        using var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var dash = SKPathEffect.CreateDash([6, 4], 0);
        using var face = new SKFont(font ?? SKTypeface.Default);
        var chosen = selection as HashSet<int> ?? [.. selection];
        var patterns = new Dictionary<string, SKPathEffect?>();
        var faded = false;
        // The traced level lies underneath, and is not plotted.
        if (!style.Paper && !over)
        {
            faded = true;
            foreach (var entity in drawing.Entities.Where(drawing.Traced)) Draw(entity, false, false);
            faded = false;
        }
        if (!over) foreach (var entity in drawing.Entities.Where(drawing.Visible)) Draw(entity, chosen.Contains(entity.Id), false);
        foreach (var entity in preview) Draw(entity, false, true);
        foreach (var effect in patterns.Values) effect?.Dispose();

        void Draw(Entity entity, bool selected, bool ghost)
        {
            var layer = drawing.LayerOf(entity.Layer == "" ? drawing.CurrentLayer : entity.Layer);
            var color = style.Ink(layer);
            // Dimmed, and still above 3:1 on white.
            if (layer.Locked && !style.Paper) color = color.WithAlpha(LockedAlpha);
            if (faded) color = color.WithAlpha(0x44);
            line.Color = ghost ? color.WithAlpha(0x99) : color;
            line.StrokeWidth = selected ? 2.5f : style.Width(entity, layer);
            line.PathEffect = selected || ghost ? dash : Dashes(layer.LineType);
            fill.Color = line.Color;
            switch (entity)
            {
                case InsertEntity insert:
                    foreach (var child in insert.Contents(drawing)) Draw(child, selected, ghost);
                    break;
                case TextEntity text:
                    face.Size = (float)(text.Height * view.Scale * 1.35);
                    if (face.Size < 2 && !style.Paper) break;
                    canvas.Save();
                    var at = Screen(view, text.At);
                    canvas.RotateDegrees((float)(-text.Rotation * 180 / Math.PI), at.X, at.Y);
                    canvas.DrawText(text.Text, at.X, at.Y, text.Align == 1 ? SKTextAlign.Center : SKTextAlign.Left, face, fill);
                    if (selected) canvas.DrawLine(at.X - (text.Align == 1 ? (float)(text.Width * view.Scale / 2) : 0), at.Y + 3,
                        at.X + (float)(text.Width * view.Scale / (text.Align == 1 ? 2 : 1)), at.Y + 3, line);
                    canvas.Restore();
                    break;
                case HatchEntity hatch:
                    // SOLID is the grey poché of a cut wall; FILL is the full black of an arrowhead.
                    if (hatch.Pattern is "SOLID" or "FILL")
                    {
                        using var region = Path(hatch.Outline, true);
                        fill.Color = hatch.Pattern == "FILL" ? color : color.WithAlpha(0x66);
                        canvas.DrawPath(region, fill);
                    }
                    else if (hatch.Spacing * view.Scale > 2 || style.Paper)
                    {
                        // Pattern strokes are never dashed.
                        line.PathEffect = selected || ghost ? dash : null;
                        foreach (var segment in hatch.Lines(drawing, hatch.Spacing))
                            canvas.DrawLine(Screen(view, segment.A), Screen(view, segment.B), line);
                    }
                    if (selected || !style.Paper && hatch.Spacing * view.Scale <= 2 && hatch.Pattern is not ("SOLID" or "FILL"))
                    {
                        using var edge = Path(hatch.Outline, true);
                        canvas.DrawPath(edge, line);
                    }
                    break;
                case WipeoutEntity wipe:
                    using (var blank = Path(wipe.Outline, true))
                    {
                        fill.Color = Background;
                        canvas.DrawPath(blank, fill);
                        // The frame is for working, and is not plotted.
                        if (!style.Paper) canvas.DrawPath(blank, line);
                    }
                    break;
                // After the hatch, which is painted in its own way.
                case IComposite composite:
                    foreach (var part in composite.Parts(drawing).ToList()) Draw(part with { Layer = entity.Layer }, selected, ghost);
                    break;
                default:
                    var points = Geo.Flatten(entity.Curves(drawing));
                    if (points.Count < 2) break;
                    using (var path = Path(points, false)) canvas.DrawPath(path, line);
                    break;
            }
        }

        SKPathEffect? Dashes(string type)
        {
            if (patterns.TryGetValue(type, out var made)) return made;
            if (LineTypes.Patterns.TryGetValue(type, out var parts))
            {
                var lengths = parts.Select(p => (float)(p * drawing.LineTypeScale / drawing.MetresPerUnit * view.Scale)).ToArray();
                // Too fine to see: a solid line reads better than a grey smear.
                if (lengths.Sum() >= 4) made = SKPathEffect.CreateDash(lengths, 0);
            }
            return patterns[type] = made;
        }

        SKPath Path(IReadOnlyList<Pt> points, bool closed)
        {
            using var builder = new SKPathBuilder();
            builder.MoveTo(Screen(view, points[0]));
            for (var i = 1; i < points.Count; i++) builder.LineTo(Screen(view, points[i]));
            if (closed) builder.Close();
            return builder.Detach();
        }
    }

    public static DrawingView Fit(Drawing drawing, double width, double height, bool includeTrace = false)
    {
        var paths = drawing.Entities.Where(e => e is not XLineEntity && (drawing.Visible(e) || includeTrace && drawing.Traced(e)))
            .Select(e => new DrawingPath("", e.Layer, Plot.Extent(drawing, e).Select(p => new DrawingPoint(p.X, p.Y)).ToArray(), false))
            .Where(p => p.Points.Count > 0).ToList();
        if (paths.Count > 0) return DrawingView.Fit(paths, width, height);
        // An empty drawing opens on about 20 metres.
        var scale = width > 0 ? width * drawing.MetresPerUnit / 20 : 1;
        return new(scale, width * 0.1, height * 0.9);
    }

    // Carbon's palest steps, so lines and words stay readable over them.
    private static SKColor Tint(string name)
    {
        bool Has(params string[] words) => words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
        return Has("toilet", "bath", "wash", "powder") ? new(0xD9, 0xFB, 0xFB)
            : Has("kitchen", "utility", "store", "pantry") ? new(0xFF, 0xF2, 0xE8)
            : Has("bed", "study") ? new(0xF6, 0xF2, 0xFF)
            : Has("living", "dining", "lounge", "family", "hall") ? new(0xED, 0xF5, 0xFF)
            : Has("balcony", "terrace", "sitout", "garden", "court", "verandah") ? new(0xDE, 0xFB, 0xE6)
            : new(0xF2, 0xF4, 0xF8);
    }

    public static byte[] Png(Drawing drawing, int width = 1600, int height = 1000, SKTypeface? font = null,
        (Pt Low, Pt High)? region = null, RenderStyle? style = null, bool roomTints = false)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var view = region is { } box
            ? DrawingView.Fit([new("", "", [new(box.Low.X, box.Low.Y), new(box.High.X, box.High.Y)], false)], width, height)
            : Fit(drawing, width, height);
        Draw(surface.Canvas, drawing, view, font, [], [], style, roomTints);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }
}
