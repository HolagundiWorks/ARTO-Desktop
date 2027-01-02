using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Arto.Cad;

/// <summary>The tabs of both modes: over and under the drawing in Draft, and over the sections of a page in QS.</summary>
internal static class ViewTabs
{
    public const double Flare = 8;

    /// <summary>A row of tabs. Neighbours share the room their curves take.</summary>
    public static StackPanel Row() => new() { Orientation = Orientation.Horizontal, Spacing = -Flare };

    /// <summary>The quiet strip tabs stand on, against which the one in view stands out as part of the surface.</summary>
    public static Border Shelf(string padding) => (Border)Microsoft.UI.Xaml.Markup.XamlReader.Load(
        $"<Border xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Background=\"{{ThemeResource EstiLayer}}\" Padding=\"{padding}\" />");

    public static ScrollViewer Scroll(StackPanel tabs) => new()
    {
        Content = tabs, HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, IsTabStop = false
    };

    /// <param name="above">Over the surface, standing on its upper edge; otherwise hanging from its lower edge.</param>
    public static T Shaped<T>(T tab, bool above) where T : Control
    {
        tab.CornerRadius = above ? new(8, 8, 0, 0) : new(0, 0, 8, 8);
        tab.BorderThickness = new(0);
        tab.FontSize = TextSizes.Body;
        tab.VerticalAlignment = above ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        tab.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("ms-appx:///LevelTab.xaml") });
        return tab;
    }

    /// <summary>A tab between the two curves that carry the drawing's surface into it, as on a browser's tabs.</summary>
    public static Grid ViewTab(string text, string name, bool above, Action run)
    {
        var tab = Marked.Bold(Shaped(new ToggleButton { Content = text, Tag = name, Height = 24, MinHeight = 24, Padding = new(8, 0, 8, 0) }, above));
        AutomationProperties.SetName(tab, text);
        tab.Click += (_, _) => run();

        var holder = new Grid();
        foreach (var width in new[] { new GridLength(Flare), GridLength.Auto, new GridLength(Flare) })
            holder.ColumnDefinitions.Add(new() { Width = width });
        string[] curves = above
            ? ["M 0,8 L 8,8 L 8,0 A 8,8 0 0 1 0,8 Z", "M 8,8 L 0,8 L 0,0 A 8,8 0 0 0 8,8 Z"]
            : ["M 0,0 L 8,0 L 8,8 A 8,8 0 0 0 0,0 Z", "M 8,0 L 0,0 L 0,8 A 8,8 0 0 1 8,0 Z"];
        for (var i = 0; i < 2; i++)
        {
            var curve = (Microsoft.UI.Xaml.Shapes.Path)Microsoft.UI.Xaml.Markup.XamlReader.Load(
                $"<Path xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Data=\"{curves[i]}\" " +
                $"Fill=\"{{ThemeResource EstiBackground}}\" VerticalAlignment=\"{(above ? "Bottom" : "Top")}\" />");
            Grid.SetColumn(curve, i * 2);
            holder.Children.Add(curve);
        }
        Grid.SetColumn(tab, 1);
        holder.Children.Add(tab);
        return holder;
    }

    public static void Open(StackPanel tabs, string name)
    {
        foreach (var holder in tabs.Children.OfType<Grid>())
        {
            var tab = holder.Children.OfType<ToggleButton>().Single();
            var open = ((string)tab.Tag).Equals(name, StringComparison.OrdinalIgnoreCase);
            tab.IsChecked = open;
            foreach (var curve in holder.Children.OfType<Microsoft.UI.Xaml.Shapes.Path>())
                curve.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            Canvas.SetZIndex(holder, open ? 1 : 0);
        }
    }
}
