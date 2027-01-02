using Arto.Cad;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Esti.WinUI;

/// <summary>One line of a menu: a page or a command, or a group of them.</summary>
/// <param name="Page">The page it opens, which marks it while that page is shown. Empty for a command.</param>
/// <param name="First">It starts a new part of the menu.</param>
internal sealed record MenuEntry(string Text, string Icon, string Page, Action? Run, Func<bool>? Enabled = null, string? Shortcut = null,
    IReadOnlyList<MenuEntry>? Items = null, bool First = false)
{
    public bool Available => Enabled?.Invoke() != false;
}

/// <summary>
/// The side pane of Quantity surveying. It is Drafting's own floating pane (<see cref="AutoPane"/>): a strip of icons that is
/// always there, and over the page, while the pointer is on it, the open menu with its groups as folding sections.
/// </summary>
internal sealed partial class MenuPane : UserControl
{
    private readonly StackPanel strip = AutoPane.NewStrip();
    private readonly StackPanel list = new() { Spacing = 4, Padding = new(4) };
    private readonly AutoPane pane;
    private readonly List<(MenuEntry Entry, ToggleButton Button)> buttons = [];
    private readonly List<(MenuEntry Entry, Expander Section)> groups = [];
    private string page = "";

    public MenuPane()
    {
        FontSize = TextSizes.Body;
        // Solid, for it opens over text. Drafting's lies over a drawing and is half clear.
        pane = new(Pane.Edge(new ScrollViewer { Content = list }, solid: true), strip, true);
        Content = pane;
    }

    public void Show(IReadOnlyList<MenuEntry> entries)
    {
        strip.Children.Clear();
        list.Children.Clear();
        buttons.Clear();
        groups.Clear();
        foreach (var entry in entries)
        {
            if (entry.First && list.Children.Count > 0)
                foreach (var part in new[] { strip, list }) part.Children.Add(Rule());
            var button = AutoPane.StripButton(entry.Icon, entry.Text);
            strip.Children.Add(button);
            if (entry.Items is not { } items)
            {
                Add(entry, button);
                list.Children.Add(Line(entry));
                continue;
            }
            var content = new StackPanel { Spacing = 2 };
            foreach (var item in items) content.Children.Add(Line(item));
            var section = Pane.Section(entry.Icon, entry.Text, content, false);
            // One group at a time is open, as in Drafting.
            section.Expanding += (_, _) => { foreach (var (_, other) in groups) if (other != section) other.IsExpanded = false; };
            button.Click += (_, _) =>
            {
                Mark();
                section.IsExpanded = true;
                pane.Open();
                section.StartBringIntoView();
            };
            buttons.Add((entry, button));
            groups.Add((entry, section));
            list.Children.Add(section);
        }
        Mark();
    }

    /// <summary>Marks the page on show, and opens the group that holds it.</summary>
    public void Select(string shown)
    {
        page = shown;
        foreach (var (entry, section) in groups)
            if (Holds(entry)) section.IsExpanded = true;
        Mark();
    }

    public void Refresh() => Mark();

    private bool Holds(MenuEntry entry) => entry.Items?.Any(Holds) ?? (entry.Page.Length > 0 && entry.Page == page);

    private void Mark()
    {
        foreach (var (entry, button) in buttons)
        {
            button.IsChecked = Holds(entry);
            button.IsEnabled = entry.Items is not null || entry.Available;
        }
    }

    private ToggleButton Line(MenuEntry entry)
    {
        var button = Marked.Bold(new ToggleButton
        {
            Content = Icons.Label(entry.Icon, entry.Text), Height = 24, MinHeight = 24, Padding = new(8, 0, 8, 0), BorderThickness = new(0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left
        });
        AutomationProperties.SetName(button, entry.Text);
        ToolTipService.SetToolTip(button, Tip(entry));
        Add(entry, button);
        return button;
    }

    private void Add(MenuEntry entry, ToggleButton button)
    {
        ToolTipService.SetToolTip(button, Tip(entry));
        // A press marks nothing by itself: the page it opens does.
        button.Click += (_, _) => { Mark(); entry.Run!(); };
        buttons.Add((entry, button));
    }

    private static string Tip(MenuEntry entry) => entry.Shortcut is { } keys ? $"{entry.Text} ({keys})" : entry.Text;

    private static Border Rule() => (Border)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
        <Border xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Height="1" Margin="4,2" Background="{ThemeResource EstiBorder}" />
        """);
}
