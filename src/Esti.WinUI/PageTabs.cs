using Arto.Cad;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Esti.WinUI;

/// <summary>The sections of a page, one in view at a time, under the same tabs as the drawing's.</summary>
internal sealed class PageTabs : Grid
{
    private readonly StackPanel row = ViewTabs.Row();
    private readonly ContentControl view = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, IsTabStop = false
    };
    private readonly Border shelf = ViewTabs.Shelf("0,0,0,0");
    private readonly List<UIElement> sections = [];
    private int selected = -1;

    public PageTabs(string name)
    {
        AutomationProperties.SetName(this, name);
        RowDefinitions.Add(new() { Height = GridLength.Auto });
        RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        shelf.Child = ViewTabs.Scroll(row);
        Children.Add(shelf);
        var surface = new Border { Style = (Style)CarbonDesktop.Resources["ToolWindowSurface"], Child = view };
        SetRow(surface, 1);
        Children.Add(surface);
    }

    /// <summary>Gives the row of tabs to the window, which shows it at the top of the page instead of here.</summary>
    public StackPanel TakeRow()
    {
        if (shelf.Child is ScrollViewer scroll)
        {
            scroll.Content = null;
            shelf.Child = null;
        }
        return row;
    }

    public IReadOnlyList<UIElement> Sections => sections;
    public event Action? Changed;

    public int SelectedIndex
    {
        get => selected;
        set
        {
            if (value < 0 || value >= sections.Count) return;
            selected = value;
            view.Content = sections[value];
            ViewTabs.Open(row, value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Changed?.Invoke();
        }
    }

    /// <summary>Adds a section. The first one added is in view. Returns what renames its tab.</summary>
    public Action<string> Add(string title, UIElement content)
    {
        var index = sections.Count;
        sections.Add(content);
        var holder = ViewTabs.ViewTab(title, index.ToString(System.Globalization.CultureInfo.InvariantCulture), true, () => SelectedIndex = index);
        row.Children.Add(holder);
        SelectedIndex = Math.Max(selected, 0);
        return text =>
        {
            var tab = holder.Children.OfType<ToggleButton>().Single();
            tab.Content = text;
            AutomationProperties.SetName(tab, text);
        };
    }
}
