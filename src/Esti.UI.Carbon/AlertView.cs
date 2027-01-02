using Esti.Application;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace Esti.WinUI;

/// <summary>
/// Shows an <see cref="Alert"/> the same way everywhere: its colour always comes with its own icon shape and words, so
/// nothing is told by colour alone.
/// </summary>
internal static class AlertView
{
    // On a 32 grid, even-odd: a cross in a circle, a mark in a triangle, a tick in a circle and an i in a circle.
    private const string Circle = "F0 M 16 2 A 14 14 0 1 0 16 30 A 14 14 0 1 0 16 2 Z ";
    private static readonly Dictionary<Alert, string> Shapes = new()
    {
        [Alert.Error] = Circle + "M 10.6 9 L 16 14.4 L 21.4 9 L 23 10.6 L 17.6 16 L 23 21.4 L 21.4 23 L 16 17.6 L 10.6 23 L 9 21.4 L 14.4 16 L 9 10.6 Z",
        [Alert.Warning] = "F0 M 16 2 L 31 29 L 1 29 Z M 14.8 11 L 17.2 11 L 17.2 20.5 L 14.8 20.5 Z M 14.6 22.8 L 17.4 22.8 L 17.4 25.6 L 14.6 25.6 Z",
        [Alert.Success] = Circle + "M 14 21.8 L 8.2 16 L 9.9 14.3 L 14 18.4 L 22.1 10.3 L 23.8 12 Z",
        [Alert.Information] = Circle + "M 14.6 14 L 17.4 14 L 17.4 23 L 14.6 23 Z M 14.6 8.8 L 17.4 8.8 L 17.4 11.6 L 14.6 11.6 Z"
    };

    public const string NoticeTag = "notice";

    private static Brush Brush(string key) => (Brush)Microsoft.UI.Xaml.Application.Current.Resources[key];

    /// <summary>The colour of words and of the icon, which passes 4.5:1 on every surface of the app.</summary>
    public static Brush Words(Alert alert) => Brush(alert switch
    {
        Alert.Error => "EstiSupportError", Alert.Warning => "EstiSupportWarningText",
        Alert.Success => "EstiSupportSuccess", Alert.Information => "EstiSupportInformation", _ => "EstiText"
    });

    private static Brush Fill(Alert alert) => Brush(alert switch
    {
        Alert.Error => "EstiErrorFill", Alert.Warning => "EstiWarningFill", Alert.Success => "EstiSuccessFill", _ => "EstiInformationFill"
    });

    /// <summary>The word a screen reader says before the message.</summary>
    public static string Spoken(Alert alert, string message) => alert is Alert.Error or Alert.Warning ? $"{alert}: {message}" : message;

    /// <param name="size">16 beside a line of text, 12 inside a tag.</param>
    public static FrameworkElement? Icon(Alert alert, double size = 16)
    {
        if (!Shapes.TryGetValue(alert, out var shape)) return null;
        var path = (Microsoft.UI.Xaml.Shapes.Path)XamlReader.Load(
            $"<Path xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Data=\"{shape}\" />");
        path.Fill = Words(alert);
        var icon = new Viewbox { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
            Child = new Canvas { Width = 32, Height = 32, Children = { path } } };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        return icon;
    }

    private static TextBlock Line(Alert alert, string text, string size, TextWrapping wrapping) => new()
    {
        Text = text, FontFamily = (FontFamily)Microsoft.UI.Xaml.Application.Current.Resources["EstiFont"],
        FontSize = (double)Microsoft.UI.Xaml.Application.Current.Resources[size], TextWrapping = wrapping,
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = Words(alert)
    };

    /// <summary>A state in a table or beside a label: an icon and the word on the alert's tint. It is no taller than a row.</summary>
    public static FrameworkElement Tag(Alert alert, string text)
    {
        var words = Line(alert, text, "EstiLabelSize", TextWrapping.NoWrap);
        if (Icon(alert, 12) is not { } icon) return words;
        var row = new Grid { ColumnSpacing = WorkspaceSpacing.Micro };
        row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(words, 1);
        row.Children.Add(icon);
        row.Children.Add(words);
        return new Border
        {
            Child = row, Background = Fill(alert), Padding = new Thickness(WorkspaceSpacing.Micro, 0, WorkspaceSpacing.Micro, 0),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center
        };
    }

    /// <summary>A sentence that stays on the page until what it is about is dealt with, with room for an action at the right.</summary>
    public static Border Notice(Alert alert, string text, UIElement? action = null)
    {
        var words = Line(alert, text, "EstiBodySize", TextWrapping.Wrap);
        words.Foreground = Brush("EstiText");
        AutomationProperties.SetName(words, Spoken(alert, text));
        var row = new Grid { ColumnSpacing = WorkspaceSpacing.Related };
        row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        if (Icon(alert) is { } icon) row.Children.Add(icon);
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        if (action is FrameworkElement button)
        {
            Grid.SetColumn(button, 2);
            row.Children.Add(button);
        }
        return new Border
        {
            Tag = NoticeTag, Child = row, Background = Fill(alert), BorderBrush = Words(alert), BorderThickness = new Thickness(2, 0, 0, 0), MinHeight = 24,
            Padding = new Thickness(WorkspaceSpacing.Related, WorkspaceSpacing.Fine, WorkspaceSpacing.Micro, WorkspaceSpacing.Fine)
        };
    }
}
