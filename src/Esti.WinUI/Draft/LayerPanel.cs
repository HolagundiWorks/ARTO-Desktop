using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Arto.Cad;

/// <summary>The layers tab: which layer is current, shown and locked. The rest is edited in the Layers window. LAYER shows it.</summary>
internal sealed partial class LayerPanel : UserControl
{
    private const string Widths = "*,24,32";

    private readonly Session session;
    private readonly StackPanel rows = new();
    private readonly Button edit;
    private readonly DropDownButton more;
    private string shown = "";

    public LayerPanel(Session session, Action<string[]> command)
    {
        this.session = session;
        FontSize = TextSizes.Body;
        edit = new Button { Content = Icons.Label("layers", "Edit layers…"), Height = 24, Padding = new(8, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(edit, "Edit layers");
        edit.Click += async (_, _) =>
        {
            await LayerDialog.Show(session, XamlRoot);
            shown = "";
            Refresh();
        };
        var actions = new MenuFlyout();
        foreach (var (icon, text, words) in new (string, string, string[])[]
        {
            ("view", "Isolate layers of objects", ["LAYISO"]), ("layers", "Restore isolated layers", ["LAYUNISO"]),
            ("checkmark", "Turn all layers on", ["LAYON"]), ("map", "Map to standard layers…", ["LAYMAP", "Suggest"]),
            ("layers", "Put back the standard layers", ["LAYERSET", "All"]), ("save", "Save these layer settings…", ["LAYERSTATE", "Save"]), ("layers", "Bring back saved settings…", ["LAYERSTATE", "Restore"])
        })
        {
            var item = new MenuFlyoutItem { Text = text, Icon = Icons.Get(icon) };
            item.Click += (_, _) => command(words);
            actions.Items.Add(item);
        }
        more = new DropDownButton { Content = Icons.Label("tools", "Layer actions"), Height = 24, Padding = new(8, 0, 8, 0), Flyout = actions };
        AutomationProperties.SetName(more, "Layer actions");

        var header = Line();
        foreach (var (text, column) in new[] { ("Layer", 0), ("On", 1), ("Lock", 2) })
        {
            var title = TextSizes.LabelText(text);
            title.VerticalAlignment = VerticalAlignment.Center;
            Place(header, title, column);
        }

        var page = new Grid { RowSpacing = 4, Padding = new(8, 4, 4, 4) };
        foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            page.RowDefinitions.Add(new() { Height = height });
        page.Children.Add(header);
        var scroll = new ScrollViewer { Content = rows };
        Grid.SetRow(scroll, 1);
        page.Children.Add(scroll);
        Grid.SetRow(edit, 2);
        page.Children.Add(edit);
        Grid.SetRow(more, 3);
        page.Children.Add(more);
        Content = page;
    }

    private static Button Flip(string icon, string label)
    {
        var button = new Button
        {
            Content = Icons.Get(icon), Width = 24, Height = 24, MinWidth = 0, Padding = new(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new(0)
        };
        Named(button, label);
        return button;
    }

    private static Grid Line()
    {
        var grid = new Grid { ColumnSpacing = 2, MinHeight = 24 };
        foreach (var width in Widths.Split(','))
            grid.ColumnDefinitions.Add(new() { Width = width == "*" ? new(1, GridUnitType.Star) : new(double.Parse(width, System.Globalization.CultureInfo.InvariantCulture)) });
        return grid;
    }

    private static void Place(Grid grid, FrameworkElement element, int column)
    {
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    private static void Named(Control control, string label)
    {
        AutomationProperties.SetName(control, label);
        ToolTipService.SetToolTip(control, label);
    }

    public void Refresh()
    {
        var drawing = session.Drawing;
        // Rows are rebuilt only when the layers change, so that a control keeps the focus while it is used.
        edit.Visibility = more.Visibility = session.MeasureOnly ? Visibility.Collapsed : Visibility.Visible;
        var state = (session.MeasureOnly ? "measure|" : "") + drawing.Tab + drawing.CurrentLayer + string.Join('|', drawing.Layers);
        if (state == shown) return;
        shown = state;
        rows.Children.Clear();
        foreach (var layer in drawing.Layers.Where(l => drawing.InTab(l.Name)))
        {
            var line = Line();
            // The current layer is the one in bold blue.
            var current = layer.Name == drawing.CurrentLayer;
            var pick = new Button
            {
                Content = new TextBlock { Text = layer.Name, TextTrimming = TextTrimming.CharacterEllipsis },
                MinWidth = 0, Height = 24, Padding = new(4, 0, 0, 0), FontSize = TextSizes.Body,
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new(0)
            };
            if (current)
            {
                var label = (TextBlock)pick.Content;
                label.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
                label.Foreground = (Brush)Microsoft.UI.Xaml.Application.Current.Resources["EstiInteractiveText"];
            }
            AutomationProperties.SetName(pick, current ? $"{layer.Name}, current layer" : $"Make {layer.Name} current");
            ToolTipService.SetToolTip(pick, current ? $"{layer.Name} is the current layer" : $"Make {layer.Name} current");
            pick.IsEnabled = !session.MeasureOnly;
            pick.Click += (_, _) => session.Change(d =>
            {
                d.CurrentLayer = layer.Name;
                d.SetLayer(d.LayerOf(layer.Name) with { Visible = true });
            });
            Place(line, pick, 0);
            // The icon shows the state, and the name says what a press does.
            var on = Flip(layer.Visible ? "eye" : "eye-off", layer.Visible ? $"Hide {layer.Name}" : $"Show {layer.Name}");
            on.Click += (_, _) => session.Apply(d => d.SetLayer(d.LayerOf(layer.Name) with { Visible = !layer.Visible }));
            Place(line, on, 1);
            var locked = Flip(layer.Locked ? "lock" : "unlock", layer.Locked ? $"Unlock {layer.Name}" : $"Lock {layer.Name}");
            locked.IsEnabled = !session.MeasureOnly;
            locked.Click += (_, _) => session.Change(d => d.SetLayer(d.LayerOf(layer.Name) with { Locked = !layer.Locked }));
            Place(line, locked, 2);
            rows.Children.Add(line);
        }
    }
}
