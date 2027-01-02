using SkiaSharp;

namespace Arto.Cad;

/// <summary>The title plate: a ruled column down the right of a plotted sheet.</summary>
public static class TitleBlock
{
    private const float Mm = 72 / 25.4f;

    public static float Width(int shortSide) => (shortSide <= 210 ? 55 : 75) * Mm;

    public static void Draw(SKCanvas canvas, Drawing drawing, SKRect frame, float width, SKTypeface? font, string scale, string paper,
        SKBitmap? logo)
    {
        using var rule = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.5f, Color = SKColors.Black };
        using var ink = new SKPaint { IsAntialias = true, Color = SKColors.Black };
        canvas.DrawRect(frame, rule);
        var strip = new SKRect(frame.Right - width, frame.Top, frame.Right, frame.Bottom);
        canvas.DrawLine(strip.Left, strip.Top, strip.Left, strip.Bottom, rule);
        var (x, room) = (strip.Left + 2 * Mm, width - 4 * Mm);
        var y = strip.Top;
        string Get(string key) => Project.Get(drawing, key);

        // The sheet's own particulars stand at the foot.
        var rows = new (string Label, string Value)[]
        {
            ("Drawing no.", Get("sheet.number")), ("Revision", Get("sheet.revision")), ("Stage", Get("sheet.stage")),
            ("Scale", $"{scale} at {paper}"),
            ("Date", Get("sheet.date") is { Length: > 0 } date ? date : DateTime.Now.ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture)),
            ("Drawn by", Get("sheet.drawn")), ("Checked by", Get("sheet.checked")), ("Approved by", Get("sheet.approved"))
        };
        var row = 6 * Mm;
        var table = strip.Bottom - rows.Length * row;
        if (North.IsDefined(drawing))
        {
            // Above the sheet's particulars, turned as north lies on the drawing.
            var (radius, middle) = (7 * Mm, strip.MidX);
            table -= 2 * radius + 9 * Mm;
            canvas.DrawLine(strip.Left, table, strip.Right, table, rule);
            var centre = table + radius + 6 * Mm;
            canvas.Save();
            canvas.RotateDegrees((float)North.Angle(drawing), middle, centre);
            canvas.DrawCircle(middle, centre, radius, rule);
            using (var half = new SKPathBuilder())
            {
                half.MoveTo(middle, centre - radius);
                half.LineTo(middle + radius * 0.6f, centre + radius * 0.75f);
                half.LineTo(middle, centre + radius * 0.3f);
                half.Close();
                using var path = half.Detach();
                canvas.DrawPath(path, ink);
            }
            canvas.DrawLine(middle, centre - radius, middle - radius * 0.6f, centre + radius * 0.75f, rule);
            canvas.DrawLine(middle - radius * 0.6f, centre + radius * 0.75f, middle, centre + radius * 0.3f, rule);
            using var mark = new SKFont(font ?? SKTypeface.Default, 9) { Embolden = true };
            canvas.DrawText("N", middle, centre - radius - 2, SKTextAlign.Center, mark, ink);
            canvas.Restore();
            table = strip.Bottom - rows.Length * row - (2 * radius + 9 * Mm);
        }
        var foot = strip.Bottom - rows.Length * row;

        canvas.Save();
        canvas.ClipRect(new SKRect(strip.Left, strip.Top, strip.Right, table));
        if (logo is { Width: > 0, Height: > 0 })
        {
            // As large as fits the column and 18 mm, keeping its shape.
            var fit = Math.Min(room / logo.Width, 18 * Mm / logo.Height);
            y += 2 * Mm;
            using var image = SKImage.FromBitmap(logo);
            canvas.DrawImage(image, SKRect.Create(x, y, logo.Width * fit, logo.Height * fit),
                new SKSamplingOptions(SKCubicResampler.Mitchell));
            y += logo.Height * fit;
        }
        Section("", (Get("firm.name"), 11, true), (Get("firm.address"), 7, false), (Get("firm.phone"), 7, false),
            (Get("firm.email"), 7, false), (Get("firm.website"), 7, false),
            (Get("firm.registration") is { Length: > 0 } number ? $"Reg. no. {number}" : "", 7, false));
        Section("Client", (Get("client.name"), 9, true), (Get("client.address"), 7, false));
        Section("Project", (Get("project.name"), 9, true), (Get("project.location"), 7, false),
            (Get("project.number") is { Length: > 0 } project ? $"Project no. {project}" : "", 7, false));
        Section("Drawing", (Get("sheet.title"), 10, true));
        canvas.Restore();

        using var small = new SKFont(font ?? SKTypeface.Default, 6);
        using var value = new SKFont(font ?? SKTypeface.Default, 8);
        for (var i = 0; i < rows.Length; i++)
        {
            var top = foot + i * row;
            canvas.DrawLine(strip.Left, top, strip.Right, top, rule);
            canvas.DrawText(rows[i].Label, x, top + row - 2 * Mm, SKTextAlign.Left, small, ink);
            canvas.Save();
            canvas.ClipRect(new SKRect(strip.Left, top, strip.Right, top + row));
            canvas.DrawText(rows[i].Value, x + 20 * Mm, top + row - 2 * Mm, SKTextAlign.Left, value, ink);
            canvas.Restore();
        }

        void Section(string heading, params (string Text, float Size, bool Bold)[] lines)
        {
            y += 2 * Mm;
            if (heading.Length > 0)
            {
                using var label = new SKFont(font ?? SKTypeface.Default, 6);
                y += 6;
                canvas.DrawText(heading, x, y, SKTextAlign.Left, label, ink);
                y += 2;
            }
            foreach (var (text, size, bold) in lines.Where(l => l.Text.Length > 0))
            {
                using var face = new SKFont(font ?? SKTypeface.Default, size) { Embolden = bold };
                foreach (var line in Wrap(text, face, room))
                {
                    y += size * 1.3f;
                    canvas.DrawText(line, x, y, SKTextAlign.Left, face, ink);
                }
                // A little air under a name, before the smaller lines.
                if (bold) y += 2;
            }
            y += 3 * Mm;
            canvas.DrawLine(strip.Left, y, strip.Right, y, rule);
        }
    }

    /// <summary>Breaks text at spaces to fit a width; a word longer than the line is broken where it fills it.</summary>
    public static IEnumerable<string> Wrap(string text, SKFont font, float width)
    {
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var longer = line.Length == 0 ? word : $"{line} {word}";
            if (font.MeasureText(longer) <= width) { line = longer; continue; }
            if (line.Length > 0) yield return line;
            line = word;
            while (line.Length > 1 && font.MeasureText(line) > width)
            {
                var take = line.Length - 1;
                while (take > 1 && font.MeasureText(line[..take]) > width) take--;
                yield return line[..take];
                line = line[take..];
            }
        }
        if (line.Length > 0) yield return line;
    }
}
