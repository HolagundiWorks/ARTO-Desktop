using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Arto.Cad;

/// <summary>The floating surfaces and folding sections of the side panes, as ARTO Draft draws them.</summary>
internal static partial class Pane
{
    public const double Width = 248;

    /// <summary>A surface that floats on the drawing: ruled round and, half clear, showing what is under it.</summary>
    public static Border Floating(UIElement? child = null, bool solid = false)
    {
        var border = (Border)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
            <Border xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Background="{ThemeResource EstiBackground}"
                    BorderBrush="{ThemeResource EstiBorder}" BorderThickness="1" CornerRadius="8" />
            """);
        // Under a contrast theme text keeps its solid ground.
        if (SeeThrough && !solid) border.Background = Veil();
        border.Child = child;
        return border;
    }

    public static bool SeeThrough => !new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;

    public static SolidColorBrush Veil() => new(Microsoft.UI.Colors.White) { Opacity = 0.5 };

    public static Border Edge(UIElement child, bool solid = false)
    {
        var border = Floating(child, solid);
        border.Width = Width;
        return border;
    }

    public static Expander Section(string icon, string title, UIElement content, bool open)
    {
        var header = Icons.Label(icon, title);
        foreach (var text in header.Children.OfType<TextBlock>())
        {
            text.FontSize = TextSizes.Section;
            text.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        }
        var section = new Expander
        {
            Header = header, Content = content, IsExpanded = open,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(section, title);
        // The open section's heading is marked like any other choice in use.
        void Mark()
        {
            foreach (var part in header.Children)
            {
                var foreground = part is TextBlock ? TextBlock.ForegroundProperty : IconElement.ForegroundProperty;
                if (section.IsExpanded) part.SetValue(foreground, Application.Current.Resources["EstiInteractiveText"]);
                else part.ClearValue(foreground);
                if (part is TextBlock words) words.FontWeight = section.IsExpanded ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.SemiBold;
            }
        }
        section.RegisterPropertyChangedCallback(Expander.IsExpandedProperty, (_, _) => Mark());
        Mark();
        return section;
    }
}
