using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Cad;

/// <summary>The object snap settings, as AutoCAD's OSNAP window: snap on or off and the points it catches.</summary>
internal static class SnapDialog
{
    private static readonly string[] Names =
        ["Endpoint", "Midpoint", "Centre", "Quadrant", "Intersection", "Insertion", "Perpendicular", "Nearest"];

    public static async Task Show(Session session, XamlRoot root)
    {
        var on = new CheckBox { Content = "Object snap on (F3)", IsChecked = session.OSnap };
        var boxes = SnapModes.All.Zip(Names, (mode, name) =>
            (Mode: mode, Box: new CheckBox { Content = name, IsChecked = session.Snaps.Contains(mode), MinWidth = 160 })).ToList();
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        for (var i = 0; i < boxes.Count; i++)
        {
            if (i % 2 == 0) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            Grid.SetRow(boxes[i].Box, i / 2);
            Grid.SetColumn(boxes[i].Box, i % 2);
            grid.Children.Add(boxes[i].Box);
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (var (text, value) in new[] { ("Select all", true), ("Clear all", false) })
        {
            var button = new Button { Content = text, Height = 24, Padding = new(8, 0, 8, 0) };
            button.Click += (_, _) => { foreach (var (_, box) in boxes) box.IsChecked = value; };
            buttons.Children.Add(button);
        }
        var page = new StackPanel { Spacing = 8 };
        page.Children.Add(on);
        page.Children.Add(grid);
        page.Children.Add(buttons);
        var window = new ContentDialog
        {
            Title = "Object snap", Content = page, PrimaryButtonText = "OK", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = root, RequestedTheme = ElementTheme.Light
        };
        if (await window.ShowAsync() != ContentDialogResult.Primary) return;
        session.OSnap = on.IsChecked == true;
        session.Snaps = boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Mode).ToArray();
    }
}
