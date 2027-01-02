using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Cad;

/// <summary>Floor elevations and the equivalent heights from the floor below.</summary>
internal sealed class LevelRows
{
    private sealed record Row(string? Was, Grid Line, TextBox Name, TextBox Height, TextBlock Calculated, Button Remove);

    private readonly Session session;
    private readonly List<Row> rows = [];
    private readonly StackPanel list = new() { Spacing = 4 };
    private readonly StackPanel add = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly ComboBox mode = new() { ItemsSource = new[] { "Elevation", "Floor-to-floor height" }, SelectedIndex = 0 };
    private readonly TextBlock heading = new() { FontSize = TextSizes.Label };
    private readonly TextBlock calculatedHeading = new() { FontSize = TextSizes.Label };
    private readonly TextBlock error = new() { TextWrapping = TextWrapping.Wrap };
    private bool byHeight;
    private bool editing;

    public StackPanel Page { get; } = new() { Spacing = 4 };

    public LevelRows(Session session, bool editing)
    {
        this.session = session;
        this.editing = editing;
        mode.IsEnabled = editing;
        AutomationProperties.SetName(mode, "Level entry method");
        mode.SelectionChanged += (_, _) => ChangeMode();
        Page.Children.Add(mode);
        Page.Children.Add(error);
        var head = Columns();
        Put(head, new TextBlock { Text = "Name (one word)", FontSize = TextSizes.Label }, 0);
        Put(head, heading, 1);
        Put(head, calculatedHeading, 2);
        Page.Children.Add(head);
        Page.Children.Add(new ScrollViewer { Content = list, MaxHeight = 216 });
        add.Children.Add(Adder("Add floor", () => Free(["Ground", "First", "Second", "Third", "Fourth", "Fifth", "Terrace"], "Floor-")));
        Page.Children.Add(add);
        foreach (var level in session.Drawing.Levels.Where(l => Levels.IsFloor(l.Name)).OrderBy(l => l.Elevation))
            AddRow(level.Name, level.Name, Format(level.Elevation));
        UpdateLabels();
        add.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Edit()
    {
        editing = true;
        mode.IsEnabled = true;
        add.Visibility = Visibility.Visible;
        foreach (var row in rows)
        {
            row.Name.IsReadOnly = Levels.IsCentre(row.Name.Text);
            row.Height.IsReadOnly = !Levels.IsFloor(row.Name.Text);
            row.Remove.IsEnabled = true;
        }
    }

    private string Format(double value) => (value / session.Drawing.Typed).ToString("G15", CultureInfo.InvariantCulture);

    private void UpdateLabels()
    {
        var unit = session.Drawing.DraftUnit;
        heading.Text = $"{(byHeight ? "Floor to floor" : "Cumulative")} ({unit})";
        calculatedHeading.Text = $"{(byHeight ? "Cumulative" : "Floor to floor")} ({unit})";
        var first = true;
        foreach (var row in rows)
        {
            if (!Levels.IsFloor(row.Name.Text)) continue;
            var label = byHeight && !first ? "Height from below" : "Elevation";
            AutomationProperties.SetName(row.Height, $"{label} of {row.Name.Text}");
            row.Height.Header = first && byHeight ? "Base elevation" : null;
            first = false;
        }
        UpdateHeights();
    }

    private void UpdateHeights()
    {
        double? previous = null;
        var first = true;
        foreach (var row in rows)
        {
            row.Calculated.Text = "";
            if (!Levels.IsFloor(row.Name.Text)) continue;
            var value = session.ParseLength(row.Height.Text);
            if (byHeight && !first) value += previous;
            if (value is { } current)
                row.Calculated.Text = byHeight ? Format(current) : previous is { } lower ? Format(current - lower) : "Datum";
            AutomationProperties.SetName(row.Calculated, $"{(byHeight ? "Cumulative height" : "Floor-to-floor height")} of {row.Name.Text}");
            previous = value;
            first = false;
        }
    }

    private void ChangeMode()
    {
        if (byHeight == (mode.SelectedIndex == 1)) return;
        try
        {
            var entries = Read();
            var floors = entries.Where(e => Levels.IsFloor(e.Name)).ToList();
            if (mode.SelectedIndex == 1 && floors.Zip(floors.Skip(1)).Any(p => p.Second.Elevation <= p.First.Elevation))
                throw new InvalidOperationException("Enter increasing elevations before switching to floor-to-floor heights.");
            byHeight = mode.SelectedIndex == 1;
            double? previous = null;
            foreach (var (row, entry) in rows.Zip(entries))
            {
                if (!Levels.IsFloor(entry.Name)) continue;
                row.Height.Text = Format(byHeight && previous.HasValue ? entry.Elevation - previous.Value : entry.Elevation);
                previous = entry.Elevation;
            }
            error.Text = "";
            UpdateLabels();
        }
        catch (InvalidOperationException exception)
        {
            error.Text = exception.Message;
            mode.SelectedIndex = byHeight ? 1 : 0;
        }
    }

    /// <summary>Why the levels cannot be kept as entered, or null.</summary>
    public string? Problem()
    {
        try
        {
            if (Changed() is { } entries) Levels.Define(session.Drawing.Snapshot(), entries);
            return null;
        }
        catch (InvalidOperationException exception) { return exception.Message; }
    }

    private List<LevelEntry> Read()
    {
        double? previous = null;
        return rows.Select(row =>
        {
            var name = row.Name.Text.Trim().Replace(' ', '-');
            if (!Levels.IsFloor(name)) throw new InvalidOperationException("Enter a floor name. Sections, elevations and centre lines have their own tabs.");
            var text = row.Height.Text.Trim();
            var height = session.ParseLength(text)
                ?? throw new InvalidOperationException($"The height of {name} is a number, such as 3000 or -2400.");
            if (byHeight && previous.HasValue)
            {
                if (height <= 0) throw new InvalidOperationException($"Enter a positive height from the floor below {name}.");
                height += previous.Value;
            }
            previous = height;
            return new LevelEntry(row.Was, name, height);
        }).ToList();
    }

    /// <summary>The levels as entered, or null when they are as they were.</summary>
    public IReadOnlyList<LevelEntry>? Changed()
    {
        var entries = Read();
        var now = session.Drawing.Levels;
        entries.AddRange(now.Where(l => !Levels.IsFloor(l.Name)).Select(l => new LevelEntry(l.Name, l.Name, l.Elevation)));
        return entries.Count == now.Count && entries.All(e => now.Any(l => e.Was == l.Name && e.Name == l.Name
            && Math.Abs(e.Elevation - l.Elevation) < 1e-8)) ? null : entries;
    }

    private string Free(string[] usual, string prefix) =>
        usual.Concat(Enumerable.Range(1, 1000).Select(i => prefix + i))
            .First(n => rows.All(r => !r.Name.Text.Equals(n, StringComparison.OrdinalIgnoreCase)));

    private Button Adder(string text, Func<string> name)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) =>
        {
            var wanted = name();
            // A floor goes a usual storey above the highest one.
            var floors = rows.Where(r => Levels.IsFloor(r.Name.Text)).Select(r => session.ParseLength(r.Height.Text) ?? 0).ToList();
            var height = floors.Count == 0 ? 0 : (byHeight ? 0 : floors.Max()) + 3 / session.Drawing.MetresPerUnit;
            AddRow(null, wanted, Format(height));
            UpdateLabels();
        };
        return button;
    }

    private void AddRow(string? was, string name, string height)
    {
        var line = Columns();
        var view = !Levels.IsFloor(name);
        var named = new TextBox { Text = name, IsReadOnly = !editing || Levels.IsCentre(name), IsSpellCheckEnabled = false, MaxLength = 24 };
        var floor = new TextBox { Text = view ? "" : height, IsReadOnly = !editing || view, IsSpellCheckEnabled = false };
        var remove = new Button { Content = "✕", IsEnabled = editing, Height = 24, Padding = new(8, 0, 8, 0) };
        AutomationProperties.SetName(named, "Level name");
        AutomationProperties.SetName(floor, $"Floor height of {name}");
        AutomationProperties.SetName(remove, $"Remove {name}");
        ToolTipService.SetToolTip(remove, "Remove");
        Put(line, named, 0);
        Put(line, floor, 1);
        var calculated = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        Put(line, calculated, 2);
        Put(line, remove, 3);
        var row = new Row(was, line, named, floor, calculated, remove);
        floor.TextChanged += (_, _) => UpdateHeights();
        remove.Click += (_, _) =>
        {
            rows.Remove(row);
            list.Children.Remove(line);
            UpdateLabels();
        };
        rows.Add(row);
        list.Children.Add(line);
        named.TextChanged += (_, _) =>
        {
            floor.IsReadOnly = !editing || !Levels.IsFloor(named.Text);
            UpdateLabels();
        };
    }

    private static Grid Columns()
    {
        var grid = new Grid { ColumnSpacing = 8, MinHeight = 24 };
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(148) });
        grid.ColumnDefinitions.Add(new() { Width = new(148) });
        grid.ColumnDefinitions.Add(new() { Width = new(32) });
        return grid;
    }

    private static void Put(Grid grid, FrameworkElement element, int column)
    {
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }
}
