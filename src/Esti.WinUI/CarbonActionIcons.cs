using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Esti.WinUI;

/// <summary>Places the Carbon icons and pictograms of <see cref="CarbonIcons"/> in buttons, menus and empty states.</summary>
internal static class CarbonActionIcons
{
    private static readonly Dictionary<string, DataTemplate> Templates = [];

    private static string? NameFor(string text) => text switch
    {
        "Save project as…" or "Create backup…" => "copy",
        "Open as read-only…" or "Open project read-only…" or "Read only" => "view",
        "Back up company…" => "save",
        "Choose backup folder…" => "folder--open",
        "Add existing project…" => "folder--open",
        // The folder is for a file or a project. What opens a page of ARTO or another app is named.
        "Open project" => "folder--open",
        // Not the cross that closes the page beside it.
        "Cancel order…" => "trash-can",
        "Set up agreement" => "add",
        "Quick start" => "help",
        "Excel…" => "xls",
        "PDF…" or "Export PDF…" => "document--pdf",
        "Blank template…" or "Blank worksheet…" => "download",
        "Quote request…" => "document",
        "Restore project package…" => "box",
        "Paste rows" => "copy",
        "Add assembly" or "Edit assembly" => "layers",
        "Calculate all" => "list--checked",
        "Work calendar" => "settings",
        "Specification library" or "Browse specifications" => "book",
        "Licences" => "license",
        "Report a problem" => "help",
        "Enter measurements" => "ruler",
        "Call for tender…" or "Call for tender" => "partnership",
        _ => text.Split(' ', 2)[0].TrimEnd('…') switch
        {
            "New" or "Create" or "Add" or "Generate" => "add",
            "Open" => text.EndsWith('…') ? "folder--open" : null,
            "Choose" or "Browse" => "catalog",
            "Save" => "save",
            "Close" or "Cancel" or "Clear" or "Disconnect" or "Stop" => "close",
            "Edit" or "Change" or "Adjust" or "Update" or "Set" => "edit",
            "Back" => "arrow--left",
            "Previous" => "chevron--left",
            "Next" => "chevron--right",
            "Undo" => "undo",
            "Redo" => "redo",
            "Export" => "download",
            "Import" or "Restore" or "Publish" => "upload",
            "Remove" or "Discard" or "Delete" => "trash-can",
            "Link" or "Unlink" => "link",
            "Apply" or "Approve" or "Confirm" or "Finalise" or "Freeze" or "Submit" or "Complete" or "Release" or "Receive" => "checkmark",
            "View" or "Review" or "Preview" => "view",
            "Duplicate" => "copy",
            "Calculate" or "Price" => "calculator",
            "Select" or "Assign" => "list--checked",
            "Manage" => "settings",
            "Lock" => "license",
            "Exit" => "logout",
            "Refresh" => "redo",
            _ => null
        }
    };

    /// <summary>
    /// A button with a known action shows its Carbon icon alone; the label stays as its accessible name and tooltip.
    /// Returns false, keeping the text, when no icon stands for the action.
    /// </summary>
    public static bool SetLabel(Button button, string text)
    {
        if (NameFor(text) is not { } name)
        {
            button.Content = text;
            return false;
        }

        button.Content = Create(name, button);
        Labels.AddOrUpdate(button, name + "\n" + text);
        button.MinWidth = 0;
        AutomationProperties.SetName(button, text);
        ToolTipService.SetToolTip(button, text);
        return true;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Button, string> Labels = [];

    /// <summary>
    /// Gives words to the icon buttons of a page that could be taken for one another: two that show the same icon and do
    /// different things. The one-word commands of a row keep the icon, as their place tells them apart.
    /// </summary>
    public static void TellApart(IEnumerable<Button> buttons)
    {
        var shown = buttons.Select(button => (Button: button, Label: Labels.TryGetValue(button, out var label) ? label.Split('\n') : null))
            .Where(item => item.Label is not null).ToList();
        foreach (var same in shown.GroupBy(item => item.Label![0]).Where(group => group.Select(item => item.Label![1]).Distinct().Count() > 1))
            foreach (var (button, label) in same.Where(item => item.Label![1].Contains(' ')))
            {
                button.Content = label![1];
                ToolTipService.SetToolTip(button, null);
            }
    }

    public static void SetMeasurementIcon(Button button, bool remove, string label)
    {
        button.Content = Create(remove ? "trash-can" : "edit", button);
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
    }

    /// <summary>A 16 epx path icon.</summary>
    public static PathIcon NavigationIcon(string name)
    {
        var (size, data) = CarbonIcons.Icons[name];
        var icon = (PathIcon)XamlReader.Load(
            $"<PathIcon xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Data=\"{data}\" />");
        icon.Data.Transform = new ScaleTransform { ScaleX = 16d / size, ScaleY = 16d / size };
        // Without a size of its own the icon takes that of its shape, and icons in a column do not line up.
        icon.Width = icon.Height = 16;
        return icon;
    }

    /// <summary>A 64 epx pictogram that follows the text colour of <paramref name="caption"/>.</summary>
    public static Viewbox Pictogram(string name, TextBlock caption) => Draw(CarbonIcons.Pictograms[name], "p:" + name, caption, 64);

    private static Viewbox Create(string name, DependencyObject foregroundSource) =>
        Draw(CarbonIcons.Icons[name], name, foregroundSource, 16);

    private static Viewbox Draw((int Size, string Data) source, string key, DependencyObject foregroundSource, double display)
    {
        if (!Templates.TryGetValue(key, out var template))
        {
            template = (DataTemplate)XamlReader.Load(
                $"<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><Path Data=\"{source.Data}\" /></DataTemplate>");
            Templates.Add(key, template);
        }
        var shape = (Microsoft.UI.Xaml.Shapes.Path)template.LoadContent();
        // Follow the inherited foreground so the glyph stays visible after theme and enabled-state changes.
        var (element, property) = foregroundSource is Control control
            ? ((FrameworkElement)control, Control.ForegroundProperty) : ((FrameworkElement)foregroundSource, TextBlock.ForegroundProperty);
        void Sync() => shape.Fill = foregroundSource is Control c ? c.Foreground : ((TextBlock)foregroundSource).Foreground;
        Sync();
        element.RegisterPropertyChangedCallback(property, (_, _) => Sync());
        element.Loaded += (_, _) => Sync();
        element.ActualThemeChanged += (_, _) => Sync();
        var icon = new Viewbox { Width = display, Height = display, VerticalAlignment = VerticalAlignment.Center,
            Child = new Canvas { Width = source.Size, Height = source.Size, Children = { shape } } };
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return icon;
    }
}
