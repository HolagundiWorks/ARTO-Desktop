using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Arto.Cad;

// Quantity surveying shows the same drawing with its measuring tools only. Session.MeasureOnly refuses everything else.
internal sealed partial class DraftWorkspace
{
    private Button attach = null!;
    private StackPanel measureTools = null!;

    private Visibility Drafting => session.MeasureOnly ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Chooses between measuring the drawing and editing it.</summary>
    internal void Measure(bool only)
    {
        asking = false;
        input.Text = "";
        canvas.CancelWindow();
        session.Measure(only);
        // The left pane holds properties to change and elements to draw.
        leftHost.Visibility = attach.Visibility = Drafting;
        measureTools.Visibility = only ? Visibility.Visible : Visibility.Collapsed;
        northDial.IsEnabled = !only;
        Refresh();
    }

    /// <summary>Shows a message of the window in the command history.</summary>
    /// <param name="problem">Something was not done, or needs a look.</param>
    internal void Tell(string message, bool problem = false)
    {
        if (problem) session.Problem(message);
        else session.Say(message);
        Refresh();
    }

    internal bool Measuring => session.MeasureOnly;

    internal void SelectAll() => session.SelectAll();

    /// <summary>Whether the mode takes the command that a menu line starts.</summary>
    internal bool Takes(string command) => Commands.Find(FirstWord(command)) is not { } found ? !session.MeasureOnly : session.Allows(found);

    internal void FromMenu(Action<DraftWorkspace> run)
    {
        if (dialog) return;
        FocusCommand();
        run(this);
    }

    /// <summary>What the bottom bar says of the drawing: the place, the layer and the level.</summary>
    internal TextBlock Place => status;

    /// <summary>The drawing's part of the bottom bar: the zoom, and the settings that hold while drawing.</summary>
    internal Panel Tools { get; private set; } = null!;

    internal void CompactTools(bool on) => settingsBar.Compact(on);

    /// <summary>The same part for a page with no drawing, which shows it inactive.</summary>
    internal static Panel IdleTools()
    {
        // With nothing switched on, so that it reads as inactive.
        var idle = new Settings(new Session(Drawing.New()) { OSnap = false }, () => { });
        idle.Lead(new ToggleButton { Content = Icons.Label("layers", "Trace"), Height = 24, MinHeight = 24, MinWidth = 0, Padding = new(8, 0, 8, 0),
            FontSize = TextSizes.Body });
        idle.Refresh();
        return Beside(new TextBlock { Text = "Zoom 100%", FontSize = (double)Application.Current.Resources["EstiLabelSize"] }, idle);
    }

    private static StackPanel Beside(TextBlock zoom, Settings settings)
    {
        zoom.VerticalAlignment = VerticalAlignment.Center;
        return new() { Orientation = Orientation.Horizontal, Spacing = 8, Children = { zoom, settings } };
    }

    private StackPanel MeasureTools()
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Visibility = Visibility.Collapsed };
        void Dress(Button button, string icon, string text, string tip)
        {
            button.Content = Icons.Label(icon, text);
            button.Height = 24;
            button.MinHeight = 24;
            button.Padding = new(8, 0, 8, 0);
            button.FontSize = TextSizes.Body;
            AutomationProperties.SetName(button, text);
            ToolTipService.SetToolTip(button, tip);
            bar.Children.Add(button);
        }
        void Tool(string icon, string text, string command, string tip)
        {
            var button = new Button();
            button.Click += (_, _) => Run(command.Split(' '));
            Dress(button, icon, text, tip);
        }
        Tool("ruler", "Distance", "DIST", "Distance between two points");
        Tool("tiles", "Area", "AREA", "Area and perimeter of the corners you pick, or of a closed object");
        Tool("list", "Count", "TAKEOFF Count", "Count objects under an item name, for the estimate");
        var kinds = new MenuFlyout();
        foreach (var (text, command) in new[] { ("Length, wall area or volume", "TAKEOFF Length"), ("Area or volume of closed objects", "TAKEOFF Area"),
            ("List what is measured", "TAKEOFF List"), ("Remove an item", "TAKEOFF Remove") })
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += (_, _) => Run(command.Split(' '));
            kinds.Items.Add(item);
        }
        Dress(new DropDownButton { Flyout = kinds }, "list", "Takeoff", "Measure objects under an item name, for the estimate");
        return bar;
    }
}
