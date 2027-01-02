using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Cad;

// Estimation shows the same drawing with its measuring tools only. Session.MeasureOnly refuses everything else.
internal sealed partial class DraftWorkspace
{
    private MenuBar menu = null!;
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
        menu.Visibility = leftHost.Visibility = attach.Visibility = Drafting;
        measureTools.Visibility = only ? Visibility.Visible : Visibility.Collapsed;
        northDial.IsEnabled = !only;
        if (only) foot.Margin = new(8, 2, 8, 2);
        Refresh();
    }

    /// <summary>Leaves room at the foot of the window for the mode, company and project, which stand there in both modes.</summary>
    internal void ClearOf(FrameworkElement beside) => foot.Margin = root.ActualWidth > 0 && root.ActualWidth < 760
        // Too narrow for both, so the drawing's line stands above.
        ? new(8, 2, 8, beside.ActualHeight + 6)
        : new(beside.ActualWidth + beside.Margin.Left + 12, 2, 8, 2);

    private StackPanel MeasureTools()
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new(8, 4, 8, 0), Visibility = Visibility.Collapsed };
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
