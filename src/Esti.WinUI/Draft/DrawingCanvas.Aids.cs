using SkiaSharp;

namespace Arto.Cad;

/// <summary>What is drawn to help the hand: the object under the pointer, grips, tracking lines and the sizes at the pointer.</summary>
internal sealed partial class DrawingCanvas
{
    // Grips are only shown for a selection small enough to pick one out of.
    private const int MostGripped = 100;
    private long leftAt;
    private Windows.Foundation.Point leftPlace;
    private Windows.Foundation.Point? gripFrom;
    private string typed = "";

    /// <summary>What is in the command bar, shown at the pointer while a point is asked for.</summary>
    public string Typed
    {
        set
        {
            if (typed == value) return;
            typed = value;
            Invalidate();
        }
    }

    /// <summary>A double click on text or a dimension.</summary>
    public event Action<int>? EditText;

    private IEnumerable<(int Id, int Grip, Pt At)> Handles() => session.Busy || session.MeasureOnly || session.Selection.Count > MostGripped ? []
        : session.Selection.Select(session.Drawing.Find).OfType<Entity>().Where(session.Drawing.Editable)
            .SelectMany(e => Grips.Of(e).Select((p, i) => (e.Id, i, p)));

    // A press on a grip takes hold of it. A press twice on writing opens it.
    private bool PressAids(Windows.Foundation.Point at, double tolerance)
    {
        var now = Environment.TickCount64;
        var twice = now - leftAt < 450 && Math.Abs(at.X - leftPlace.X) + Math.Abs(at.Y - leftPlace.Y) < 6;
        (leftAt, leftPlace) = (now, at);
        if (session.Busy) return false;
        if (twice && !session.MeasureOnly && session.HitTest(cursor, tolerance) is { } twiceOn && TextEdit.Fields(session.Drawing, twiceOn.Id).Count > 0)
        {
            leftAt = 0;
            EditText?.Invoke(twiceOn.Id);
            return true;
        }
        foreach (var (id, grip, place) in Handles())
        {
            if (place.DistanceTo(cursor) > tolerance) continue;
            gripFrom = at;
            session.StartGrip(id, grip);
            return true;
        }
        return false;
    }

    // Dragged: the grip is let go where the button is. A click keeps hold for a second click.
    private void ReleaseGrip(Windows.Foundation.Point at)
    {
        if (gripFrom is not { } from) return;
        gripFrom = null;
        if (!session.Busy || Math.Abs(at.X - from.X) + Math.Abs(at.Y - from.Y) <= PickHalf) return;
        Track(at);
        session.Pick(cursor, PickHalf / view.Scale);
        Invalidate();
        Used?.Invoke();
    }

    private void DrawAids(SKCanvas canvas, Func<Pt, SKPoint> screen)
    {
        var blue = Renderer.Color(5);
        using var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 4, Color = blue.WithAlpha(0x55) };

        // What a click would pick.
        var pick = cursor;
        if (session.Current?.WandType is not null)
        {
            var raw = view.ToDrawing(new(pointer.X, pointer.Y));
            pick = new(raw.X, raw.Y);
        }
        if (inside && window is null && session.Current?.Kind is null or Ask.Objects or Ask.Object
            && session.HitTest(pick, PickHalf / view.Scale) is { } under)
            foreach (var curve in under.Curves(session.Drawing))
            {
                var points = Geo.Flatten([curve]);
                for (var i = 1; i < points.Count; i++) canvas.DrawLine(screen(points[i - 1]), screen(points[i]), line);
            }

        using var fill = new SKPaint { IsAntialias = true, Color = blue };
        foreach (var (_, _, place) in Handles())
        {
            var p = screen(place);
            canvas.DrawRect(p.X - 4, p.Y - 4, 8, 8, fill);
        }

        using var dash = SKPathEffect.CreateDash([2, 4], 0);
        line.StrokeWidth = 1;
        line.Color = blue;
        line.PathEffect = dash;
        if (inside)
            foreach (var (from, to) in session.Guides) canvas.DrawLine(screen(from), screen(to), line);
        line.PathEffect = null;

        // Length and angle from the last point, or what is being typed.
        if (!inside || session.Current is not { From: { } start, Kind: Ask.Point or Ask.Distance }) return;
        var way = cursor - start;
        var degrees = way.Length < Geo.Eps ? 0 : (way.Angle * 180 / Math.PI + 360) % 360;
        var label = typed.Length > 0 ? typed : FormattableString.Invariant($"{session.Drawing.Format(way.Length)}  <  {degrees:0.#}°");
        using var face = new SKFont(font ?? SKTypeface.Default, 12);
        var at = screen(cursor);
        var box = SKRect.Create(at.X + 16, at.Y + 16, face.MeasureText(label) + 12, 20);
        using var paper = new SKPaint { Color = SKColors.White };
        canvas.DrawRect(box, paper);
        canvas.DrawRect(box, line);
        using var ink = new SKPaint { IsAntialias = true, Color = Renderer.Color(7) };
        canvas.DrawText(label, box.Left + 6, box.Bottom - 6, SKTextAlign.Left, face, ink);
    }
}
