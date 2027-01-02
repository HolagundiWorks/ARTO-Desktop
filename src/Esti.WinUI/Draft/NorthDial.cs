using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Arto.Cad;

/// <summary>
/// The north arrow at the corner of the drawing. Drag it to turn north; press it to type the angle or pick it on the drawing.
/// </summary>
internal sealed partial class NorthDial : UserControl
{
    private const double Side = 48, Middle = Side / 2;

    private readonly Session session;
    private readonly RotateTransform turn = new() { CenterX = Middle, CenterY = Middle };
    private readonly Button face = new() { Width = Side, Height = Side, MinWidth = 0, Padding = new(0), CornerRadius = new(Middle) };
    private readonly TextBox typed = new() { Header = "North, degrees clockwise from up", Width = 200, IsSpellCheckEnabled = false };
    private double? dragged;
    private Point start;

    public NorthDial(Session session, Action<string[]> command)
    {
        this.session = session;
        var ink = (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"];
        var arrow = new Canvas { Width = Side, Height = Side, RenderTransform = turn, IsHitTestVisible = false };
        // Half filled, as a surveyor's north point.
        arrow.Children.Add(new Polygon { Points = { new(Middle, 14), new(Middle + 8, 38), new(Middle, 32) }, Fill = ink });
        arrow.Children.Add(new Polygon { Points = { new(Middle, 14), new(Middle - 8, 38), new(Middle, 32) }, Stroke = ink, StrokeThickness = 1 });
        var letter = new TextBlock { Text = "N", FontSize = TextSizes.Body, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Width = Side, TextAlignment = TextAlignment.Center };
        Canvas.SetTop(letter, -1);
        arrow.Children.Add(letter);
        face.Content = arrow;

        var apply = new Button { Content = "Set north", Height = 24, Padding = new(8, 0, 8, 0) };
        var pick = new Button { Content = "Pick on drawing", Height = 24, Padding = new(8, 0, 8, 0) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        buttons.Children.Add(apply);
        buttons.Children.Add(pick);
        var page = new StackPanel { Spacing = 8 };
        page.Children.Add(typed);
        page.Children.Add(buttons);
        var flyout = new Flyout { Content = page, Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        void Apply()
        {
            flyout.Hide();
            command(["NORTH", typed.Text.Trim()]);
        }
        apply.Click += (_, _) => Apply();
        typed.KeyDown += (_, args) => { if (args.Key == Windows.System.VirtualKey.Enter) { args.Handled = true; Apply(); } };
        pick.Click += (_, _) => { flyout.Hide(); command(["NORTH", "Pick"]); };
        flyout.Opening += (_, _) => typed.Text = North.Angle(session.Drawing).ToString("0.##", CultureInfo.InvariantCulture);
        face.Flyout = flyout;

        // A button keeps the pointer's events to itself, so they are asked for all the same.
        face.AddHandler(PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, args) =>
        {
            start = args.GetCurrentPoint(face).Position;
            dragged = null;
        }), true);
        face.AddHandler(PointerMovedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, args) =>
        {
            var at = args.GetCurrentPoint(face);
            if (!at.Properties.IsLeftButtonPressed) return;
            var p = at.Position;
            // A small shake is still a press.
            if (dragged is null && Math.Abs(p.X - start.X) + Math.Abs(p.Y - start.Y) < 4) return;
            dragged = (Math.Round(Math.Atan2(p.X - Middle, Middle - p.Y) * 180 / Math.PI) + 360) % 360;
            turn.Angle = dragged.Value;
        }), true);
        face.AddHandler(PointerReleasedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) =>
        {
            if (dragged is not { } degrees) return;
            dragged = null;
            flyout.Hide();
            command(["NORTH", degrees.ToString("0", CultureInfo.InvariantCulture)]);
        }), true);
        Content = face;
    }

    public void Refresh()
    {
        var drawing = session.Drawing;
        // Sections and elevations have no north.
        Visibility = Levels.IsView(drawing.CurrentLevel) ? Visibility.Collapsed : Visibility.Visible;
        if (dragged is not null) return;
        turn.Angle = North.Angle(drawing);
        var label = FormattableString.Invariant($"North, {North.Angle(drawing):0.##} degrees{(North.IsDefined(drawing) ? "" : ", not set")}");
        AutomationProperties.SetName(face, label);
        ToolTipService.SetToolTip(face, $"{label}. Drag to turn, or press to type it.");
    }
}
