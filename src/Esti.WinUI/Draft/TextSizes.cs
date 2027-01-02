using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Arto.Cad;

/// <summary>
/// The text hierarchy, from the shared tokens: title, section heading, body, and label for hints, column headings and status.
/// </summary>
internal static class TextSizes
{
    public static double Title => Size("EstiTitleSize");
    public static double Section => Size("EstiSectionSize");
    public static double Body => Size("EstiBodySize");
    public static double Label => Size("EstiLabelSize");

    /// <summary>The heading of a window.</summary>
    public static TextBlock TitleText(string text) => Heading(text, Title);

    /// <summary>The heading of a section of a pane or window.</summary>
    public static TextBlock SectionText(string text) => Heading(text, Section);

    /// <summary>A hint or a column heading.</summary>
    public static TextBlock LabelText(string text) => new()
    {
        Text = text, FontSize = Label, TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
        Foreground = (Brush)Microsoft.UI.Xaml.Application.Current.Resources["EstiTextSecondary"]
    };

    private static TextBlock Heading(string text, double size) =>
        new() { Text = text, FontSize = size, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };

    private static double Size(string key) => (double)Microsoft.UI.Xaml.Application.Current.Resources[key];
}

/// <summary>
/// How what is in use is marked, everywhere: bold and blue, never a blue fill. The colours come from Marked.xaml; the
/// weight follows the button here.
/// </summary>
internal static class Marked
{
    public static T Bold<T>(T button) where T : Microsoft.UI.Xaml.Controls.Primitives.ToggleButton
    {
        // First, so that a button with a look of its own, such as a tab, keeps it.
        button.Resources.MergedDictionaries.Insert(0, new Microsoft.UI.Xaml.ResourceDictionary { Source = new Uri("ms-appx:///Marked.xaml") });
        void Show() => button.FontWeight = button.IsChecked == true ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal;
        button.RegisterPropertyChangedCallback(Microsoft.UI.Xaml.Controls.Primitives.ToggleButton.IsCheckedProperty, (_, _) => Show());
        Show();
        return button;
    }
}
