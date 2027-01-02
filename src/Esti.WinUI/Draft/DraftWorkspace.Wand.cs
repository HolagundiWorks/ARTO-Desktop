using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Cad;

internal sealed partial class DraftWorkspace
{
    private readonly ComboBox wandType = new() { ItemsSource = Commands.WandTypes, FontSize = TextSizes.Body };
    private readonly StackPanel wandOptions = new() { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };

    private StackPanel WandPicker()
    {
        AutomationProperties.SetName(wandType, "Magic Wand item type");
        ToolTipService.SetToolTip(wandType, "Choose the item to pick");
        wandType.SelectionChanged += (_, _) =>
        {
            if (wandType.SelectedItem is string type && session.Current?.WandType is { } current && type != current)
                session.Submit(type);
        };
        wandType.DropDownClosed += (_, _) => input.Focus(FocusState.Programmatic);
        wandOptions.Children.Add(wandType);
        foreach (var (label, answer) in new[] { ("Select all", "All"), ("Done", "") })
        {
            var button = new Button { Content = label, Height = 24, MinHeight = 24, Padding = new(8, 0, 8, 0) };
            button.Click += (_, _) =>
            {
                if (session.Current?.WandType is null) return;
                session.Submit(answer);
                input.Focus(FocusState.Programmatic);
            };
            wandOptions.Children.Add(button);
        }
        return wandOptions;
    }

    private void RefreshWand()
    {
        if (session.Current?.WandType is not { } kind)
        {
            wandOptions.Visibility = Visibility.Collapsed;
            return;
        }
        wandType.SelectedItem = kind;
        wandOptions.Visibility = Visibility.Visible;
    }
}
