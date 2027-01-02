using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Arto.Cad;

/// <summary>The drafting settings at the end of the bottom bar: ortho, object snap and its points, line weights and units.</summary>
internal sealed partial class Settings : UserControl
{
    private readonly Session session;
    private readonly ToggleButton ortho = Toggle("ortho", "Ortho", "Ortho (F8)");
    private readonly ToggleButton snap = Toggle("snap", "Snap", "Object snap (F3)");
    private readonly ToggleButton weights = Toggle("weights", "Weights", "Show line weights");
    private readonly ToggleButton polar = Toggle("cross", "Polar", "Polar tracking (F10)");
    private readonly ToggleButton track = Toggle("link", "Track", "Object snap tracking (F11)");
    private readonly DropDownButton units = new() { Height = 24, MinWidth = 0, Padding = new(8, 0, 8, 0) };
    private readonly List<(ToggleMenuFlyoutItem Item, string Mode)> points = [];
    private readonly List<(ToggleMenuFlyoutItem Item, string Unit)> unitItems = [];

    /// <param name="changed">Redraws the window after a setting.</param>
    public Settings(Session session, Action changed)
    {
        this.session = session;
        FontSize = TextSizes.Body;
        // Ortho and polar tracking are two ways to hold a direction, so one puts the other off.
        ortho.Click += (_, _) => { session.Ortho = ortho.IsChecked == true; if (session.Ortho) session.Polar = false; changed(); };
        polar.Click += (_, _) => { session.Polar = polar.IsChecked == true; if (session.Polar) session.Ortho = false; changed(); };
        track.Click += (_, _) => { session.ObjectTracking = track.IsChecked == true; changed(); };
        snap.Click += (_, _) => { session.OSnap = snap.IsChecked == true; changed(); };
        weights.Click += (_, _) => { session.ShowWeights = weights.IsChecked == true; changed(); };

        var snaps = new MenuFlyout { Placement = FlyoutPlacementMode.Top };
        string[] names = ["Endpoint", "Midpoint", "Centre", "Quadrant", "Intersection", "Insertion", "Perpendicular", "Nearest"];
        foreach (var (mode, name) in SnapModes.All.Zip(names))
        {
            var item = new ToggleMenuFlyoutItem { Text = name };
            item.Click += (_, _) =>
            {
                session.Snaps = SnapModes.All.Where(m => m == mode ? item.IsChecked : session.Snaps.Contains(m)).ToArray();
                if (item.IsChecked) session.OSnap = true;
                changed();
            };
            snaps.Items.Add(item);
            points.Add((item, mode));
        }
        var more = new MenuFlyoutItem { Text = "Snap settings…" };
        more.Click += (_, _) => { session.Submit("OSNAP"); changed(); };
        snaps.Items.Add(new MenuFlyoutSeparator());
        snaps.Items.Add(more);
        var choose = new DropDownButton { Content = Icons.Get("settings"), Height = 24, MinWidth = 0, Padding = new(8, 0, 8, 0), Flyout = snaps };
        Named(choose, "Object snap points");

        // What a typed number means; the choices are those of the project's system.
        var chosen = new MenuFlyout { Placement = FlyoutPlacementMode.Top };
        string[] words = ["Millimetres", "Centimetres", "Metres", "Inches", "Feet"];
        foreach (var (unit, word) in Drawing.UnitNames.Zip(words))
        {
            var item = new ToggleMenuFlyoutItem { Text = $"{word} ({unit})" };
            item.Click += (_, _) =>
            {
                session.Change(drawing =>
                {
                    if (drawing.DraftUnit == unit) return;
                    drawing.SetDraftUnit(unit);
                    session.Say($"A typed number is now {unit}. What is drawn does not change.");
                });
                changed();
            };
            chosen.Items.Add(item);
            unitItems.Add((item, unit));
        }
        units.Flyout = chosen;

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (var control in new FrameworkElement[] { run, ortho, polar, snap, choose, track, weights, units }) row.Children.Add(control);
        Content = row;
    }

    public void Refresh()
    {
        ShowRun();
        units.IsEnabled = !session.MeasureOnly;
        ortho.IsChecked = session.Ortho;
        polar.IsChecked = session.Polar && !session.Ortho;
        track.IsChecked = session.ObjectTracking;
        snap.IsChecked = session.OSnap;
        weights.IsChecked = session.ShowWeights;
        foreach (var (item, mode) in points) item.IsChecked = session.Snaps.Contains(mode);
        foreach (var (item, unit) in unitItems)
        {
            item.IsChecked = session.Drawing.DraftUnit == unit;
            item.Visibility = session.Drawing.SystemUnits.Contains(unit) ? Visibility.Visible : Visibility.Collapsed;
        }
        if (units.Tag as string == session.Drawing.DraftUnit) return;
        units.Tag = session.Drawing.DraftUnit;
        units.Content = Icons.Label("ruler", session.Drawing.DraftUnit);
        Named(units, $"Drawing units: {session.Drawing.Units}");
    }

    /// <summary>A setting of the window's own, put before the others.</summary>
    private readonly StackPanel run = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private string runShown = "-";

    /// <summary>
    /// The Run button, which makes walls of what is drawn. While it asks, or a room or a finish is being given, the
    /// answers stand beside it, so that nothing needs typing.
    /// </summary>
    private void ShowRun()
    {
        var asking = (session.MeasureOnly || session.Active is "RUN" or "ROOM" or "FINISH") && session.Current is not null;
        var state = session.MeasureOnly + (asking ? $"{session.PromptText}{string.Join('|', session.Current!.Offers)}" : "");
        if (state == runShown) return;
        runShown = state;
        run.Children.Clear();
        void Add(object content, string name, Action act, bool on = true)
        {
            var button = new Button { Content = content, Height = 24, MinHeight = 24, MinWidth = 0, Padding = new(8, 0, 8, 0), IsEnabled = on };
            Named(button, name);
            button.Click += (_, _) => act();
            run.Children.Add(button);
        }
        if (asking)
        {
            if (session.Current!.Offers is { Count: > 0 } offers)
            {
                // A name that is not in the list is typed in the command bar.
                var list = new ComboBox { ItemsSource = offers.Select(o => o.Text).ToArray(), Height = 24, MinHeight = 24, MinWidth = 200, PlaceholderText = "Choose a finish" };
                Named(list, session.PromptText);
                list.SelectionChanged += (_, _) => { if (list.SelectedIndex >= 0) session.Submit(offers[list.SelectedIndex].Value); };
                list.Loaded += (_, _) => list.IsDropDownOpen = true;
                run.Children.Add(list);
            }
            foreach (var keyword in session.Current!.Keywords) Add(keyword, keyword, () => session.Submit(keyword));
            Add("Cancel", "Cancel", session.Cancel);
        }
        // Run draws walls, which Estimation does not.
        if (session.MeasureOnly) return;
        // The bar ends at the right, so Run keeps its place there and no answer comes up under the pointer.
        // What is selected is kept, so that a part can be run alone.
        Add(Icons.Label("wall", "Run"), "Run: make walls, doors and windows of what you drew", () =>
        {
            if (session.Busy) session.Cancel();
            session.Submit("RUN");
        }, !asking);
        Shorten(run);
    }

    private bool compact;

    /// <summary>In a narrow window the settings are icons alone; their names stay in the tooltips and for screen readers.</summary>
    public void Compact(bool on)
    {
        if (compact == on) return;
        compact = on;
        Shorten((Panel)Content);
    }

    private void Shorten(Panel panel)
    {
        foreach (var child in panel.Children)
            // The unit has no other sign of which one it is, so it stays.
            if (child is Panel inner) Shorten(inner);
            else if (child is ContentControl { Content: StackPanel label } && child != units && label.Children.OfType<TextBlock>().FirstOrDefault() is { } text)
                text.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
    }

    public void Lead(FrameworkElement control) => ((StackPanel)Content).Children.Insert(0, control);

    private static ToggleButton Toggle(string icon, string text, string name)
    {
        var button = Marked.Bold(new ToggleButton { Content = Icons.Label(icon, text), Height = 24, MinWidth = 0, Padding = new(8, 0, 8, 0) });
        Named(button, name);
        return button;
    }

    private static void Named(Control control, string label)
    {
        AutomationProperties.SetName(control, label);
        ToolTipService.SetToolTip(control, label);
    }
}
