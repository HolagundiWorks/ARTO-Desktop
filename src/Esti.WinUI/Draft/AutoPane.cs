using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace Arto.Cad;

/// <summary>A section of a side pane: an icon on the strip and a part of the pane that opens and closes.</summary>
internal sealed record PaneSection(string Icon, string Title, Expander Body);

/// <summary>
/// A side pane of the window: a strip with its sections' icons stacked on it, which is always there, and the sections,
/// which open over the drawing while the pointer is on the pane and collapse by themselves, so the drawing does not move.
/// The sections work as tabs: one is open at a time, and its icon is marked.
/// </summary>
internal sealed partial class AutoPane : UserControl
{
    public const double Strip = 32;
    private readonly FrameworkElement body;
    private readonly StackPanel strip;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer timer;
    private bool inside, held;

    public static StackPanel NewStrip() => new() { Spacing = 2, Padding = new(4), Width = Strip };

    /// <summary>An icon of the strip, which stays marked while what it stands for is in use.</summary>
    public static ToggleButton StripButton(string icon, string title)
    {
        var button = Marked.Bold(new ToggleButton
        {
            Content = Icons.Get(icon), Width = 24, Height = 24, MinWidth = 0, MinHeight = 0, Padding = new(0), BorderThickness = new(0)
        });
        AutomationProperties.SetName(button, title);
        ToolTipService.SetToolTip(button, title);
        return button;
    }

    /// <param name="left">On the left of the window, so the strip is the outer edge.</param>
    public AutoPane(FrameworkElement pane, IReadOnlyList<PaneSection> sections, bool left) : this(pane, NewStrip(), left)
    {
        foreach (var section in sections)
        {
            var button = StripButton(section.Icon, section.Title);
            button.IsChecked = section.Body.IsExpanded;
            // A press on the open tab leaves it open.
            button.Click += (_, _) => { button.IsChecked = true; Open(section); };
            // Only the section in use is in the pane; the strip is the way to the others.
            void Show() => section.Body.Visibility = section.Body.IsExpanded ? Visibility.Visible : Visibility.Collapsed;
            section.Body.RegisterPropertyChangedCallback(Expander.IsExpandedProperty, (_, _) =>
            {
                button.IsChecked = section.Body.IsExpanded;
                Show();
                if (section.Body.IsExpanded)
                {
                    foreach (var other in sections)
                        if (other != section) other.Body.IsExpanded = false;
                }
                // A press on its heading does not empty the pane.
                else DispatcherQueue.TryEnqueue(() =>
                {
                    if (section.Body.IsEnabled && sections.All(x => !x.Body.IsExpanded)) section.Body.IsExpanded = true;
                });
            });
            Show();
            // A section that is not on offer has no tab.
            section.Body.RegisterPropertyChangedCallback(Control.IsEnabledProperty, (_, _) =>
                button.Visibility = section.Body.IsEnabled ? Visibility.Visible : Visibility.Collapsed);
            strip.Children.Add(button);
        }
    }

    /// <param name="strip">The icons, which their owner fills and answers for.</param>
    public AutoPane(FrameworkElement pane, StackPanel strip, bool left)
    {
        this.strip = strip;
        body = pane;
        // Clear of the tabs over and under the drawing, and as tall as what it holds.
        body.Margin = new(0, 36, 0, 36);
        body.VerticalAlignment = VerticalAlignment.Top;
        body.Visibility = Visibility.Collapsed;
        // The strip floats just inside the drawing's side.
        var edge = Pane.Floating(strip);
        edge.VerticalAlignment = VerticalAlignment.Top;
        edge.Margin = new(left ? 8 : 4, 36, left ? 4 : 8, 36);

        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch };
        foreach (var part in left ? new[] { edge, body } : [body, edge]) row.Children.Add(part);
        Content = row;
        HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;

        timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(400);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => Collapse();
        PointerEntered += (_, _) => { inside = true; timer.Stop(); body.Visibility = Visibility.Visible; };
        PointerExited += (_, _) => { inside = false; timer.Start(); };
        LostFocus += (_, _) => { if (!inside) timer.Start(); };
    }

    /// <summary>Told whether the pane lies open over the drawing, each time that changes.</summary>
    public void OnShown(Action<bool> tell) =>
        body.RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => tell(body.Visibility == Visibility.Visible));

    public void Open()
    {
        timer.Stop();
        body.Visibility = Visibility.Visible;
    }

    /// <summary>Opens the pane at a section.</summary>
    public void Open(PaneSection section)
    {
        Visibility = Visibility.Visible;
        Open();
        section.Body.IsExpanded = true;
        // After the pane has been laid out, so that there is somewhere to scroll to.
        DispatcherQueue.TryEnqueue(() => section.Body.StartBringIntoView());
    }

    /// <summary>Opens at a section and stays open until released with null, wherever the pointer is.</summary>
    public void Hold(PaneSection? section)
    {
        if (section is not null)
        {
            held = true;
            Open(section);
        }
        else if (held)
        {
            held = false;
            if (!inside) timer.Start();
        }
    }

    private void Collapse()
    {
        if (inside || held || XamlRoot is null) return;
        // It waits while a list it opened is up, a size or name is being typed in it, or the keyboard is working in it.
        if (VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Count > 0 || InUse())
        {
            timer.Start();
            return;
        }
        body.Visibility = Visibility.Collapsed;
    }

    private bool InUse()
    {
        if (Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot) is not Control focused
            || focused is not TextBox && focused.FocusState != FocusState.Keyboard) return false;
        for (DependencyObject? at = focused; at is not null; at = VisualTreeHelper.GetParent(at))
            if (ReferenceEquals(at, this)) return true;
        return false;
    }
}
