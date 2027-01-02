using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace Arto.Cad;

/// <summary>
/// The 16 px icons: Carbon's where it has one, and for drawing elements, trades and drafting settings, glyphs made here
/// in the same manner on the same 32 grid.
/// </summary>
internal static partial class Icons
{
    private static readonly Dictionary<string, string> Drawn = new()
    {
        ["attachment"] = "F1 M 28.1 18.9 L 13.1 3.9 c -2.5 -2.6 -6.6 -2.6 -9.2 -0.1 S 1.3 10.5 3.9 13 c 0 0 0.1 0.1 0.1 0.1 L 6.8 16 l 1.4 -1.4 l -2.9 -2.9 C 3.6 10 3.6 7.1 5.3 5.4 s 4.6 -1.8 6.3 -0.1 c 0 0 0 0 0.1 0.1 l 14.9 14.9 c 1.8 1.7 1.8 4.6 0.1 6.3 c -1.7 1.8 -4.6 1.8 -6.3 0.1 c 0 0 0 0 -0.1 -0.1 l -7.4 -7.4 c -1 -1 -0.9 -2.6 0 -3.5 c 1 -0.9 2.5 -0.9 3.5 0 l 4.1 4.1 l 1.4 -1.4 c 0 0 -4.2 -4.2 -4.2 -4.2 c -1.8 -1.7 -4.6 -1.6 -6.3 0.2 c -1.6 1.7 -1.6 4.4 0 6.2 l 7.5 7.5 c 2.5 2.6 6.6 2.6 9.2 0.1 S 30.7 21.5 28.1 18.9 C 28.1 19 28.1 18.9 28.1 18.9 L 28.1 18.9 z",
        ["refresh"] = "F1 M 16 6 A 10 10 0 1 0 26 16 L 24 16 A 8 8 0 1 1 16 8 L 16 11 L 22 7 L 16 3 Z",
        ["wall"] = "F0 M 2 6 H 30 V 26 H 2 Z M 4 8 V 12 H 15 V 8 Z M 17 8 V 12 H 28 V 8 Z M 4 14 V 18 H 9 V 14 Z M 11 14 V 18 H 21 V 14 Z M 23 14 V 18 H 28 V 14 Z M 4 20 V 24 H 15 V 20 Z M 17 20 V 24 H 28 V 20 Z",
        ["door"] = "F1 M 6 4 H 8 V 28 H 6 Z M 8 4 C 19.05 4 28 12.95 28 24 H 26 C 26 14.06 17.94 6 8 6 Z M 4 26 H 28 V 28 H 4 Z",
        ["window"] = "F0 M 3 9 H 29 V 23 H 3 Z M 5 11 V 15 H 27 V 11 Z M 5 17 V 21 H 27 V 17 Z",
        ["column"] = "F0 M 7 7 H 25 V 25 H 7 Z M 9 9 V 23 H 23 V 9 Z M 13 13 H 19 V 19 H 13 Z",
        ["beam"] = "F0 M 2 12 H 30 V 20 H 2 Z M 4 14 V 18 H 9 V 14 Z M 11 14 V 18 H 16 V 14 Z M 18 14 V 18 H 23 V 14 Z M 25 14 V 18 H 28 V 14 Z",
        ["lintel"] = "F1 M 2 8 H 30 V 14 H 2 Z M 4 16 H 10 V 28 H 4 Z M 22 16 H 28 V 28 H 22 Z",
        ["grid"] = "F1 M 9 2 H 11 V 30 H 9 Z M 21 2 H 23 V 30 H 21 Z M 2 9 H 30 V 11 H 2 Z M 2 21 H 30 V 23 H 2 Z",
        ["stair"] = "F1 M 3 28 V 22 H 10 V 16 H 17 V 10 H 24 V 4 H 29 V 6 H 26 V 12 H 19 V 18 H 12 V 24 H 5 V 28 Z",
        ["annotation"] = "F0 M 16 3 A 9 9 0 1 1 15.99 3 Z M 16 5 A 7 7 0 1 0 16.01 5 Z M 7 11 H 25 V 13 H 7 Z M 15 21 H 17 V 26 H 29 V 28 H 15 Z",
        ["levels"] = "F1 M 3 6 H 29 V 8 H 3 Z M 3 15 H 29 V 17 H 3 Z M 3 24 H 29 V 26 H 3 Z",
        ["levelmark"] = "F0 M 8 6 H 24 L 16 18 Z M 11.7 8 L 16 14.4 L 20.3 8 Z M 3 22 H 29 V 24 H 3 Z",
        ["hatch"] = "F1 M 4 26 L 26 4 L 28 6 L 6 28 Z M 3 17 L 17 3 L 19 5 L 5 19 Z M 13 27 L 27 13 L 29 15 L 15 29 Z",
        ["cross"] = "F1 M 4 26 L 26 4 L 28 6 L 6 28 Z M 6 4 L 28 26 L 26 28 L 4 6 Z",
        ["tiles"] = "F0 M 3 3 H 29 V 29 H 3 Z M 5 5 V 15 H 15 V 5 Z M 17 5 V 15 H 27 V 5 Z M 5 17 V 27 H 15 V 17 Z M 17 17 V 27 H 27 V 17 Z",
        ["sand"] = "F1 M 6 7 H 9 V 10 H 6 Z M 17 4 H 20 V 7 H 17 Z M 25 12 H 28 V 15 H 25 Z M 12 14 H 15 V 17 H 12 Z M 5 22 H 8 V 25 H 5 Z M 19 21 H 22 V 24 H 19 Z M 13 26 H 16 V 29 H 13 Z",
        ["concrete"] = "F1 M 4 14 L 9 5 L 14 14 Z M 18 11 L 23 3 L 28 11 Z M 14 28 L 19 19 L 24 28 Z M 5 22 H 8 V 25 H 5 Z M 26 18 H 29 V 21 H 26 Z",
        ["solid"] = "F1 M 4 4 H 28 V 28 H 4 Z",
        ["eye"] = "F0 M 16 7 C 24 7 29 13 31 16 C 29 19 24 25 16 25 C 8 25 3 19 1 16 C 3 13 8 7 16 7 Z M 16 9 C 10 9 6 13 3.5 16 C 6 19 10 23 16 23 C 22 23 26 19 28.5 16 C 26 13 22 9 16 9 Z M 16 11.5 A 4.5 4.5 0 1 0 16 20.5 A 4.5 4.5 0 1 0 16 11.5 Z",
        ["eye-off"] = "F1 M 3.6 2.2 L 29.8 28.4 L 28.4 29.8 L 2.2 3.6 Z M 1 16 C 2.3 14 4.5 11.4 7.6 9.6 L 9.1 11.1 C 6.700 12.4 4.8 14.4 3.5 16 C 6 19 10 23 16 23 C 17.3 23 18.500 22.800 19.600 22.500 L 21.200 24.100 C 19.600 24.700 17.900 25 16 25 C 8 25 3 19 1 16 Z M 13 8 C 14 7.400 15 7 16 7 C 24 7 29 13 31 16 C 30 17.500 28.500 19.500 26.400 21.200 L 25 19.800 C 26.500 18.600 27.600 17.200 28.500 16 C 26 13 22 9 16 9 C 15.200 9 14.400 9.100 13.700 9.300 Z",
        ["lock"] = "F0 M 9 13 V 9 A 7 7 0 0 1 23 9 V 13 H 26 V 29 H 6 V 13 Z M 11 13 H 21 V 9 A 5 5 0 0 0 11 9 Z M 8 15 V 27 H 24 V 15 Z M 15 18 H 17 V 24 H 15 Z",
        ["unlock"] = "F0 M 9 13 V 8 A 7 7 0 0 1 23 8 H 21 A 5 5 0 0 0 11 8 V 13 H 26 V 29 H 6 V 13 Z M 8 15 V 27 H 24 V 15 Z M 15 18 H 17 V 24 H 15 Z",
        ["panel--left"] = "F0 M 2 4 H 30 V 28 H 2 Z M 4 6 V 26 H 10 V 6 Z M 12 6 V 26 H 28 V 6 Z",
        ["panel--right"] = "F0 M 2 4 H 30 V 28 H 2 Z M 4 6 V 26 H 20 V 6 Z M 22 6 V 26 H 28 V 6 Z",
        ["ortho"] = "F1 M 6 4 H 9 V 23 H 28 V 26 H 6 Z M 9 15 H 17 V 23 H 15 V 17 H 9 Z",
        ["snap"] = "F0 M 7 7 H 25 V 25 H 7 Z M 10 10 V 22 H 22 V 10 Z M 15 1 H 17 V 7 H 15 Z M 15 25 H 17 V 31 H 15 Z M 1 15 H 7 V 17 H 1 Z M 25 15 H 31 V 17 H 25 Z",
        ["weights"] = "F1 M 3 5 H 29 V 6 H 3 Z M 3 12 H 29 V 15 H 3 Z M 3 21 H 29 V 27 H 3 Z",
        ["electrical"] = "F1 M 18 2 L 7 18 H 14 L 12 30 L 25 13 H 17 Z",
        ["plumbing"] = "F1 M 16 3 C 16 3 25 14 25 20 A 9 9 0 0 1 7 20 C 7 14 16 3 16 3 Z",
        ["furniture"] = "F1 M 7 8 H 25 V 15 H 22 V 19 H 10 V 15 H 7 Z M 3 14 H 8 V 21 H 24 V 14 H 29 V 25 H 26 V 28 H 23 V 25 H 9 V 28 H 6 V 25 H 3 Z",
        ["landscape"] = "F1 M 16 2 A 10 10 0 0 1 17.5 21.9 V 30 H 14.5 V 21.9 A 10 10 0 0 1 16 2 Z",
        ["air"] = "F1 M 3 9 H 21 A 3 3 0 1 0 18 6 H 16 A 5 5 0 1 1 21 11 H 3 Z M 3 15 H 25 A 4 4 0 1 1 21 19 H 23 A 2 2 0 1 0 25 17 H 3 Z M 3 22 H 14 V 24 H 3 Z",
        ["people"] = "F1 M 16 2 A 4 4 0 1 1 15.99 2 Z M 10 12 H 22 V 21 H 20 V 30 H 17 V 22 H 15 V 30 H 12 V 21 H 10 Z",
        ["elevation"] = "F0 M 6 3 H 26 V 27 H 29 V 29 H 3 V 27 H 6 Z M 8 5 V 27 H 12 V 17 H 20 V 27 H 24 V 5 Z M 14 19 V 27 H 18 V 19 Z",
        ["interior"] = "F0 M 2 14 L 16 3 L 30 14 L 28.8 15.5 L 27 14.1 V 29 H 5 V 14.1 L 3.2 15.5 Z M 7 12.5 V 27 H 25 V 12.5 L 16 5.5 Z M 13 18 H 19 V 27 H 13 Z"
    };

    /// <summary>The icon in the colour of whatever holds it. It is decoration: the text or name beside it says what it does.</summary>
    public static PathIcon Get(string name)
    {
        var (size, data) = Drawn.TryGetValue(name, out var own) ? (32, own) : Esti.WinUI.CarbonIcons.Icons[name];
        var icon = (PathIcon)XamlReader.Load($"<PathIcon xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Data=\"{data}\" />");
        icon.Data.Transform = new ScaleTransform { ScaleX = 16d / size, ScaleY = 16d / size };
        icon.Width = icon.Height = 16;
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return icon;
    }

    /// <summary>An icon with its words.</summary>
    public static StackPanel Label(string icon, string text)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        panel.Children.Add(Get(icon));
        panel.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        return panel;
    }
}
