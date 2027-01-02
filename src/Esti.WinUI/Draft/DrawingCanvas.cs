using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SkiaSharp;

namespace Arto.Cad;

/// <summary>
/// Model space: crosshair, snap marker, rubber band and selection window. The wheel zooms about the pointer, middle drag
/// pans, a middle double click shows everything and a right click is Enter.
/// </summary>
internal sealed partial class DrawingCanvas : UserControl
{
    private const double Reach = 10;
    // Half the side of the square that picks.
    private const float PickHalf = 6;
    // Where a selection box was started, while the button is still down.
    private Windows.Foundation.Point? boxFrom;
    private readonly Session session;
    private readonly SKTypeface? font;
    private readonly Image image = new() { Stretch = Stretch.Fill };
    private readonly Grid root = new();
    private WriteableBitmap? bitmap;
    private DrawingView view = new(1, 0, 0);
    private double fitScale = 1;
    private (Drawing Drawing, string Level, string Tab, string TraceLevel, string TraceTab) fitContext;
    public string ZoomLabel => view.ZoomLabel(fitScale);
    public event Action? ZoomChanged;
    private Windows.Foundation.Point pointer;
    private Windows.Foundation.Point? panFrom;
    private Pt? window;
    private Pt cursor;
    private string snap = "";
    private bool queued, fitPending = true, inside;
    private long middleAt;

    public event Action<Pt>? CursorMoved;
    public event Action? Used;
    /// <summary>A right click with no command running, at a place in the control.</summary>
    public event Action<Windows.Foundation.Point>? Menu;

    public DrawingCanvas(Session session, SKTypeface? font)
    {
        this.session = session;
        this.font = font;
        root.Children.Add(image);
        root.Background = new SolidColorBrush(Microsoft.UI.Colors.White);
        Content = root;
        AutomationProperties.SetName(this, "Drawing");
        // The pointer is the crosshair drawn here.
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Cross);
        SizeChanged += (_, _) => { if (fitPending) Fit(); else Invalidate(); };
        root.PointerWheelChanged += (_, args) =>
        {
            var at = args.GetCurrentPoint(root);
            view = view.ZoomAt(new(at.Position.X, at.Position.Y), at.Properties.MouseWheelDelta > 0 ? 1.2 : 1 / 1.2);
            ZoomChanged?.Invoke();
            args.Handled = true;
            Track(at.Position);
        };
        root.PointerPressed += Press;
        root.PointerMoved += (_, args) =>
        {
            var at = args.GetCurrentPoint(root).Position;
            if (panFrom is { } from)
            {
                view = view.Pan(at.X - from.X, at.Y - from.Y);
                panFrom = at;
            }
            inside = true;
            Track(at);
        };
        root.PointerReleased += (_, args) =>
        {
            var from = boxFrom;
            boxFrom = null;
            root.ReleasePointerCaptures();
            panFrom = null;
            ReleaseGrip(args.GetCurrentPoint(root).Position);
            // Dragged: the box closes on release. A click leaves it open for a second click.
            if (window is not { } first || from is not { } start) return;
            var at = args.GetCurrentPoint(root).Position;
            if (Math.Abs(at.X - start.X) + Math.Abs(at.Y - start.Y) <= PickHalf) return;
            Track(at);
            session.PickBox(first, cursor);
            window = null;
            Invalidate();
            Used?.Invoke();
        };
        root.PointerExited += (_, _) => { inside = false; Invalidate(); };
    }

    /// <summary>How much of the foot of the canvas the command bar and its history lie over.</summary>
    public Func<double> Covered { get; set; } = () => 0;

    private DrawingView Fitted(bool includeTrace)
    {
        var drawing = session.Drawing;
        fitContext = (drawing, drawing.CurrentLevel, drawing.Tab, drawing.TraceLevel, drawing.TraceTab);
        var fitted = Renderer.Fit(drawing, ActualWidth, Math.Max(ActualHeight - Covered(), ActualHeight / 3), includeTrace);
        fitScale = fitted.Scale;
        return fitted;
    }

    public void Fit(bool includeTrace = false)
    {
        fitPending = ActualWidth < 1 || ActualHeight < 1;
        if (fitPending) return;
        // What is fitted stands clear of the command bar, unless that would leave less than a third of the height.
        view = Fitted(includeTrace);
        ZoomChanged?.Invoke();
        Invalidate();
    }

    public void Zoom(string how)
    {
        if (how is "All" or "Extents")
        {
            Fit(how == "All");
            return;
        }
        else if (how is "In" or "Out") view = view.ZoomAt(new(ActualWidth / 2, ActualHeight / 2), how == "In" ? 2 : 0.5);
        else if (how.Split(' ').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray() is [var x1, var y1, var x2, var y2]
            && Math.Abs(x2 - x1) > 0 && Math.Abs(y2 - y1) > 0)
        {
            var path = new DrawingPath("", "", [new(x1, y1), new(x2, y2)], false);
            view = DrawingView.Fit([path], ActualWidth, ActualHeight, 4);
        }
        ZoomChanged?.Invoke();
        Invalidate();
    }

    private void Track(Windows.Foundation.Point at)
    {
        pointer = at;
        var raw = view.ToDrawing(new(at.X, at.Y));
        (cursor, snap) = session.Resolve(new(raw.X, raw.Y), Reach / view.Scale);
        session.Cursor = cursor;
        CursorMoved?.Invoke(cursor);
        Invalidate();
    }

    private void Press(object sender, PointerRoutedEventArgs args)
    {
        var at = args.GetCurrentPoint(root);
        args.Handled = true;
        Track(at.Position);
        if (at.Properties.IsMiddleButtonPressed)
        {
            var now = Environment.TickCount64;
            if (now - middleAt < 400) Fit();
            middleAt = now;
            panFrom = at.Position;
            root.CapturePointer(args.Pointer);
        }
        // While a command runs, the right button is Enter, as in AutoCAD; otherwise it opens the menu.
        else if (at.Properties.IsRightButtonPressed && !session.Busy)
        {
            Used?.Invoke();
            Menu?.Invoke(at.Position);
            return;
        }
        else if (at.Properties.IsRightButtonPressed)
        {
            window = null;
            session.Submit("");
        }
        else
        {
            var tolerance = PickHalf / view.Scale;
            var selecting = session.Current is null or { Kind: Ask.Objects };
            if (window is null && PressAids(at.Position, tolerance))
            {
                if (gripFrom is not null) root.CapturePointer(args.Pointer);
            }
            else if (window is { } first)
            {
                session.PickBox(first, cursor);
                window = null;
            }
            // A click on empty space starts a selection window; the next click closes it.
            else if (selecting && session.HitTest(cursor, tolerance) is null)
            {
                window = cursor;
                boxFrom = at.Position;
                root.CapturePointer(args.Pointer);
            }
            else if (session.Current?.WandType is not null)
            {
                // Pick the item under the pointer, even if a nearby object has a stronger snap.
                var raw = view.ToDrawing(new(at.Position.X, at.Position.Y));
                session.Pick(new(raw.X, raw.Y), tolerance);
            }
            else session.Pick(cursor, tolerance);
        }
        Invalidate();
        Used?.Invoke();
    }

    public void CancelWindow()
    {
        window = null;
        Invalidate();
    }

    // A saved version laid against the drawing: kept only while that drawing is open, and never saved with it.
    private (Drawing Of, VersionDifference Difference)? comparison;

    public void Compare(Drawing? drawing, VersionDifference? difference)
    {
        comparison = drawing is null || difference is null ? null : (drawing, difference);
        Invalidate();
    }

    private void DrawComparison(SKCanvas canvas, Func<Pt, SKPoint> screen)
    {
        if (comparison is not var (drawing, difference) || !ReferenceEquals(drawing, session.Drawing)) return;
        using var mark = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3 };
        foreach (var (entities, color) in new[] { (difference.Removed, Renderer.Color(1)), (difference.Added, Renderer.Color(3)) })
        {
            mark.Color = color;
            foreach (var entity in entities.Where(e => drawing.InTab(e.Layer)
                && (e.Level == "" || e.Level.Equals(drawing.CurrentLevel, StringComparison.OrdinalIgnoreCase) || e.Level == Drawing.EveryLevel)))
                foreach (var curve in entity.Curves(drawing))
                {
                    var points = Geo.Flatten([curve]).Select(screen).ToList();
                    for (var i = 1; i < points.Count; i++) canvas.DrawLine(points[i - 1], points[i], mark);
                }
        }
    }

    // The drawing itself, painted once and laid under the crosshair and the other aids until something in it changes.
    private SKBitmap? surface, still;
    private object? stillOf;
    private bool stale;

    /// <summary>The drawing or how it is shown has changed; moving the pointer only needs Invalidate.</summary>
    public void Redraw()
    {
        var drawing = session.Drawing;
        if (!fitPending && fitContext != (drawing, drawing.CurrentLevel, drawing.Tab, drawing.TraceLevel, drawing.TraceTab))
            Fitted(includeTrace: true);
        ZoomChanged?.Invoke();
        stale = true;
        Invalidate();
    }

    private SKBitmap Still(int width, int height, float scale)
    {
        var drawing = session.Drawing;
        var chosen = new HashCode();
        foreach (var id in session.Selection) chosen.Add(id);
        var now = (drawing, drawing.Version, drawing.Tab, drawing.TraceTab, drawing.TraceLevel, drawing.CurrentLevel,
            drawing.CurrentLayer, view, chosen.ToHashCode(), session.Selection.Count, session.ShowWeights, width, height);
        if (still is not null && !stale && now.Equals(stillOf)) return still;
        if (still is null || still.Width != width || still.Height != height)
        {
            still?.Dispose();
            still = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        }
        using var canvas = new SKCanvas(still);
        canvas.Scale(scale);
        Renderer.Draw(canvas, drawing, view, font, session.Selection, [], RenderStyle.Screen with { Weights = session.ShowWeights });
        (stillOf, stale) = (now, false);
        return still;
    }

    public void Invalidate()
    {
        if (queued) return;
        queued = DispatcherQueue.TryEnqueue(Render);
    }

    private void Render()
    {
        queued = false;
        var scale = XamlRoot?.RasterizationScale ?? 1;
        int width = (int)(ActualWidth * scale), height = (int)(ActualHeight * scale);
        if (width < 1 || height < 1) return;
        if (bitmap is null || bitmap.PixelWidth != width || bitmap.PixelHeight != height)
            image.Source = bitmap = new WriteableBitmap(width, height);
        if (surface is null || surface.Width != width || surface.Height != height)
        {
            surface?.Dispose();
            surface = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        }
        using (var canvas = new SKCanvas(surface))
        {
            canvas.DrawBitmap(Still(width, height, (float)scale), 0, 0, SKSamplingOptions.Default);
            canvas.Scale((float)scale);
            var prompt = session.Current;
            IReadOnlyList<Entity> preview = [];
            try { if (inside && prompt?.Preview is { } show) preview = show(cursor).ToList(); }
            // A preview of an impossible shape shows nothing.
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException) { }
            Renderer.Draw(canvas, session.Drawing, view, font, session.Selection, preview,
                RenderStyle.Screen with { Weights = session.ShowWeights }, over: true);

            using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, Color = Renderer.Color(7) };
            SKPoint Screen(Pt p)
            {
                var s = view.ToScreen(new DrawingPoint(p.X, p.Y));
                return new((float)s.X, (float)s.Y);
            }
            DrawComparison(canvas, Screen);
            DrawAids(canvas, Screen);
            if (window is { } first)
            {
                var a = Screen(first);
                var b = Screen(cursor);
                var rect = SKRect.Create(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
                // Blue takes what is inside; green, drawn right to left, also what it crosses.
                var color = Renderer.Color(cursor.X < first.X ? 3 : 5);
                using var fill = new SKPaint { Color = color.WithAlpha(0x22) };
                canvas.DrawRect(rect, fill);
                paint.Color = color;
                // Dashed for the box that also takes what it crosses.
                using var dash = SKPathEffect.CreateDash([6, 4], 0);
                paint.PathEffect = cursor.X < first.X ? dash : null;
                canvas.DrawRect(rect, paint);
                paint.PathEffect = null;
                paint.Color = Renderer.Color(7);
            }
            if (inside)
            {
                var mark = snap.Length > 0 ? Screen(cursor) : new SKPoint((float)pointer.X, (float)pointer.Y);
                // As in AutoCAD: a pick box alone while objects are asked for, a crosshair alone for a point, both when idle.
                var asked = session.Current?.Kind;
                if (asked is not (Ask.Objects or Ask.Object))
                {
                    canvas.DrawLine(mark.X - 24, mark.Y, mark.X + 24, mark.Y, paint);
                    canvas.DrawLine(mark.X, mark.Y - 24, mark.X, mark.Y + 24, paint);
                }
                if (asked is null or Ask.Objects or Ask.Object) canvas.DrawRect(mark.X - PickHalf, mark.Y - PickHalf, 2 * PickHalf, 2 * PickHalf, paint);
                if (snap.Length > 0 && snap is not ("polar" or "track"))
                {
                    paint.Color = Renderer.Color(2);
                    paint.StrokeWidth = 2;
                    if (snap is "center" or "nearest") canvas.DrawCircle(mark, 6, paint);
                    else canvas.DrawRect(mark.X - 6, mark.Y - 6, 12, 12, paint);
                    using var text = new SKFont(font ?? SKTypeface.Default, 11);
                    using var fill = new SKPaint { Color = paint.Color, IsAntialias = true };
                    canvas.DrawText(snap, mark.X + 10, mark.Y - 10, SKTextAlign.Left, text, fill);
                }
            }
        }
        var pixels = surface.Bytes;
        pixels.CopyTo(0, bitmap.PixelBuffer, 0, pixels.Length);
        bitmap.Invalidate();
    }
}
