using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Arto.Cad;

/// <summary>Every layer with all its properties, to edit. A change applies at once, and UNDO takes it back.</summary>
internal static class LayerDialog
{
    private const string Widths = "40,*,112,128,104,32,32,32";
    private static readonly (int Index, string Name)[] Colours =
        [(7, "Black"), (1, "Red"), (2, "Yellow"), (3, "Green"), (4, "Cyan"), (5, "Blue"), (6, "Magenta"), (8, "Grey"), (9, "Light grey"), (30, "Orange")];

    public static async Task Show(Session session, XamlRoot root)
    {
        session.Cancel();
        var rows = new StackPanel { Spacing = 4 };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap };

        // A refused change says why, in the window, and shows what stands.
        void Change(Action<Drawing> change)
        {
            error.Text = "";
            try { session.Change(change); }
            catch (InvalidOperationException exception) { error.Text = exception.Message; }
            Fill();
        }

        void Fill()
        {
            var drawing = session.Drawing;
            rows.Children.Clear();
            foreach (var layer in drawing.Layers.ToArray())
            {
                var line = Line();
                var current = layer.Name == drawing.CurrentLayer;
                var use = Flip(current ? "checkmark" : "add", current ? $"{layer.Name} is the current layer" : $"Make {layer.Name} current");
                if (current) use.Foreground = (Brush)Application.Current.Resources["EstiInteractiveText"];
                else use.Content = "";
                use.Click += (_, _) => Change(d =>
                {
                    d.CurrentLayer = layer.Name;
                    d.SetLayer(d.LayerOf(layer.Name) with { Visible = true });
                });
                Place(line, use, 0);

                var name = new TextBox { Text = layer.Name, IsSpellCheckEnabled = false, IsReadOnly = layer.Name == "0" };
                if (current) name.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
                AutomationProperties.SetName(name, $"Name of {layer.Name}");
                var done = false;
                void Rename()
                {
                    if (done || name.Text == layer.Name) return;
                    done = true;
                    var to = name.Text;
                    // After the event that asked for it, since applying rebuilds the rows.
                    name.DispatcherQueue.TryEnqueue(() => Change(d => d.RenameLayer(layer.Name, to)));
                }
                name.LostFocus += (_, _) => Rename();
                name.KeyDown += (_, args) => { if (args.Key == Windows.System.VirtualKey.Enter) { args.Handled = true; Rename(); } };
                Place(line, name, 1);

                var colours = Colours.ToList();
                if (colours.All(c => c.Index != layer.Color)) colours.Add((layer.Color, $"Colour {layer.Color}"));
                var colour = Choice($"Colour of {layer.Name}", colours.Select(c => c.Name), colours.FindIndex(c => c.Index == layer.Color),
                    i => Change(d => d.SetLayer(d.LayerOf(layer.Name) with { Color = colours[i].Index })));
                Place(line, colour, 2);

                var types = LineTypes.Patterns.Keys.Prepend(LineTypes.Continuous).ToList();
                Place(line, Choice($"Line type of {layer.Name}", types, types.FindIndex(t => t.Equals(layer.LineType, StringComparison.OrdinalIgnoreCase)),
                    i => Change(d => d.SetLayer(d.LayerOf(layer.Name) with { LineType = types[i] }))), 3);

                var weights = LineWeights.Standard.Prepend(0).ToList();
                Place(line, Choice($"Line weight of {layer.Name}", weights.Select(w => w == 0 ? "Default" : FormattableString.Invariant($"{w:0.00} mm")),
                    weights.IndexOf(layer.Weight), i => Change(d => d.SetLayer(d.LayerOf(layer.Name) with { Weight = weights[i] }))), 4);

                var on = Flip(layer.Visible ? "eye" : "eye-off", layer.Visible ? $"Hide {layer.Name}" : $"Show {layer.Name}");
                on.Click += (_, _) => Change(d => d.SetLayer(d.LayerOf(layer.Name) with { Visible = !layer.Visible }));
                Place(line, on, 5);
                var locked = Flip(layer.Locked ? "lock" : "unlock", layer.Locked ? $"Unlock {layer.Name}" : $"Lock {layer.Name}");
                locked.Click += (_, _) => Change(d => d.SetLayer(d.LayerOf(layer.Name) with { Locked = !layer.Locked }));
                Place(line, locked, 6);
                var delete = Flip("close", $"Delete {layer.Name}");
                delete.IsEnabled = layer.Name != "0" && !current;
                delete.Click += (_, _) => Change(d => d.RemoveLayer(layer.Name));
                Place(line, delete, 7);
                rows.Children.Add(line);
            }
        }

        var header = Line();
        foreach (var (text, column) in new[] { ("Use", 0), ("Name", 1), ("Colour", 2), ("Line type", 3), ("Line weight", 4), ("On", 5), ("Lock", 6) })
        {
            var title = TextSizes.LabelText(text);
            title.VerticalAlignment = VerticalAlignment.Center;
            Place(header, title, column);
        }
        var wanted = new TextBox { PlaceholderText = "New layer name", IsSpellCheckEnabled = false, Width = 240 };
        AutomationProperties.SetName(wanted, "New layer name");
        var add = new Button { Content = Icons.Label("add", "Add layer"), Height = 24, Padding = new(8, 0, 8, 0) };
        AutomationProperties.SetName(add, "Add layer");
        void Add()
        {
            if (wanted.Text.Trim().Length == 0) return;
            var text = wanted.Text;
            wanted.Text = "";
            Change(d => d.AddLayer(text));
        }
        add.Click += (_, _) => Add();
        wanted.KeyDown += (_, args) => { if (args.Key == Windows.System.VirtualKey.Enter) { args.Handled = true; Add(); } };
        var foot = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foot.Children.Add(wanted);
        foot.Children.Add(add);

        var page = new StackPanel { Spacing = 8, Width = 704 };
        page.Children.Add(header);
        page.Children.Add(new ScrollViewer { Content = rows, MaxHeight = 400 });
        page.Children.Add(foot);
        page.Children.Add(error);
        Fill();
        var window = new ContentDialog { Title = "Layers", Content = page, CloseButtonText = "Close", XamlRoot = root, RequestedTheme = ElementTheme.Light };
        window.Resources["ContentDialogMaxWidth"] = 760d;
        await window.ShowAsync();
    }

    private static Grid Line()
    {
        var grid = new Grid { ColumnSpacing = 4, MinHeight = 24, Padding = new(0, 0, 12, 0) };
        foreach (var width in Widths.Split(','))
            grid.ColumnDefinitions.Add(new() { Width = width == "*" ? new(1, GridUnitType.Star) : new(double.Parse(width, System.Globalization.CultureInfo.InvariantCulture)) });
        return grid;
    }

    private static void Place(Grid grid, FrameworkElement element, int column)
    {
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    private static ComboBox Choice(string label, IEnumerable<string> items, int chosen, Action<int> pick)
    {
        var box = new ComboBox { ItemsSource = items.ToArray(), SelectedIndex = chosen, Height = 24, MinHeight = 24, MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(box, label);
        // After the event, since applying rebuilds the rows.
        box.SelectionChanged += (_, _) =>
        {
            var at = box.SelectedIndex;
            if (at >= 0 && at != chosen) box.DispatcherQueue.TryEnqueue(() => pick(at));
        };
        return box;
    }

    private static Button Flip(string icon, string label)
    {
        var button = new Button
        {
            Content = Icons.Get(icon), Width = 24, Height = 24, MinWidth = 0, Padding = new(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new(0)
        };
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
        return button;
    }
}
