using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Arto.Cad;

/// <summary>The parts both side panes are made of: a ruled edge, and sections that open when they are needed.</summary>
internal static partial class Pane
{

    public static Button Tool(string icon, string text, Action run, string tip = "")
    {
        var button = new Button
        {
            Content = Icons.Label(icon, text), Height = 24, Padding = new(8, 0, 8, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left
        };
        AutomationProperties.SetName(button, text);
        ToolTipService.SetToolTip(button, tip.Length > 0 ? tip : text);
        button.Click += (_, _) => run();
        return button;
    }

    /// <summary>Buttons two to a row.</summary>
    public static Grid Tools(IEnumerable<(string Icon, string Text, Action Run)> tools)
    {
        var grid = new Grid { ColumnSpacing = 4, RowSpacing = 4 };
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var i = 0;
        foreach (var (icon, text, run) in tools)
        {
            if (i % 2 == 0) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var button = Tool(icon, text, run);
            // Narrower at the sides than a button on a row of its own, so that the longest name fits.
            button.Padding = new(4, 0, 4, 0);
            Grid.SetRow(button, i / 2);
            Grid.SetColumn(button, i % 2);
            grid.Children.Add(button);
            i++;
        }
        return grid;
    }
}

/// <summary>The left pane: the properties of what is selected, hatching under them, and the building elements to draw.</summary>
internal sealed partial class LeftPane : UserControl
{
    private readonly Session session;
    private readonly StackPanel properties = new() { Spacing = 4 };
    private readonly List<Action<Property>> update = [];
    private string shown = "";

    public TextBox TreeFilter { get; } = new() { PlaceholderText = "Filter project tree" };
    public TreeView ProjectTree { get; } = new() { SelectionMode = TreeViewSelectionMode.Single };
    public IReadOnlyList<PaneSection> Sections { get; }

    /// <param name="command">Starts a command from its words, as typed.</param>
    public LeftPane(Session session, Action<string[]> command)
    {
        this.session = session;
        FontSize = TextSizes.Body;
        // In the order of HatchEntity.Patterns.
        var hatches = new (string Icon, string Text)[]
        {
            ("hatch", "Diagonal"), ("cross", "Cross"), ("tiles", "Tiles"), ("wall", "Brick"),
            ("sand", "Sand"), ("concrete", "Concrete"), ("solid", "Solid")
        };
        var stack = new StackPanel { Spacing = 4, Padding = new(4) };
        var browser = new StackPanel();
        AutomationProperties.SetName(TreeFilter, "Filter project tree");
        browser.Children.Add(TreeFilter);
        browser.Children.Add(ProjectTree);
        PaneSection Elements(string icon, string title, ElementGroup[] groups)
        {
            var list = new StackPanel();
            foreach (var group in groups)
            {
                list.Children.Add(new TextBlock { Text = group.Title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
                foreach (var tool in group.Tools)
                    list.Children.Add(Pane.Tool(tool.Icon, tool.Title, () => command(tool.Command.Split(' ')), tool.Title + " (" + tool.Command + ")"));
            }
            return new(icon, title, Pane.Section(icon, title, list, false));
        }
        Sections =
        [
            new("list", "Properties", Pane.Section("list", "Properties", properties, true)),
            new("floorplan", "Project tree", Pane.Section("floorplan", "Project tree", browser, false)),
            Elements("building", "Building", ElementGroup.Building),
            Elements("column", "Structure", ElementGroup.Structure),
            new("door", "Doors", Pane.Section("door", "Doors", doors, false)),
            new("window", "Windows", Pane.Section("window", "Windows", windows, false)),
            new("hatch", "Hatch", Pane.Section("hatch", "Hatch", Pane.Tools(HatchEntity.Patterns.Zip(hatches)
                .Select(h => (h.Second.Icon, h.Second.Text, (Action)(() => command(["HATCH", h.First]))))), false)),
            new("annotation", "Annotation", Pane.Section("annotation", "Annotation", Symbols(command), false)),
            new("tiles", "Project types", Pane.Section("tiles", "Project types", types, false))
        ];
        this.command = command;
        foreach (var section in Sections) stack.Children.Add(section.Body);
        Content = Pane.Edge(new ScrollViewer { Content = stack });
    }

    private readonly Action<string[]> command;
    private readonly StackPanel types = new() { Spacing = 4 };
    private readonly StackPanel doors = new(), windows = new();
    private string listed = "";
    private bool? system;

    // A size as the command line takes it: in the units the project types in.
    private static string Typed(Drawing drawing, double millimetres) =>
        (millimetres * 0.001 / drawing.MetresPerUnit / drawing.Typed).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);

    // Doors and windows by kind, each opening the widths it is made in. A size chosen is drawn into a wall and becomes
    // one of the project's types.
    private void ListComponents()
    {
        var imperial = session.Drawing.Imperial;
        if (system == imperial) return;
        system = imperial;
        foreach (var (group, list) in new[] { (Standards.Door, doors), (Standards.Window, windows) })
        {
            var pictures = RightPane.Pictures(Components.Kinds.Where(k => k.Group == group).Select(k => ($"{group}:{k.Kind}", k.Kind)),
                (name, side) => Components.Preview(name.Split(':')[0], name.Split(':')[1], side));
            pictures.ItemClick += (_, args) =>
            {
                var item = (StackPanel)args.ClickedItem;
                var kind = ((string)item.Tag).Split(':')[1];
                var sizes = new MenuFlyout();
                foreach (var width in Components.Widths(group, kind, imperial))
                {
                    var size = new MenuFlyoutItem { Text = Standards.Show(session.Drawing, width) };
                    size.Click += (_, _) => command([group.ToUpperInvariant(), "Size", kind, Typed(session.Drawing, width)]);
                    sizes.Items.Add(size);
                }
                sizes.ShowAt(item);
            };
            list.Children.Clear();
            list.Children.Add(pictures);
        }
    }

    // The sizes the project is built to; choosing one starts drawing it.
    private void ListTypes()
    {
        var drawing = session.Drawing;
        var rows = Standards.Groups.SelectMany(group => Standards.All(drawing, group).Select(t =>
                (Icon: group, Text: $"{t.Code}  {Standards.Show(drawing, t.Width)} × {Standards.Show(drawing, t.Height)} {t.Kind}".TrimEnd(),
                    Words: new[] { group.ToUpperInvariant(), t.Code }, Tip: Standards.Basis(group, t.Width, t.Height))))
            .Concat(Standards.Slabs(drawing.Imperial).Select(t =>
                (Icon: "tiles", Text: $"Slab  {Standards.Show(drawing, t)}", Words: new[] { "SLAB", "Thickness", Typed(drawing, t) }, Tip: Standards.Basis("slab", t))))
            .ToList();
        var now = string.Join('|', rows.Select(r => r.Text));
        if (now == listed) return;
        listed = now;
        types.Children.Clear();
        types.Children.Add(Pane.Tool("list", "Edit standards…", () => command(["STANDARDS"])));
        foreach (var (icon, text, words, tip) in rows) types.Children.Add(Pane.Tool(icon, text, () => command(words), tip));
    }

    public void Refresh()
    {
        ListTypes();
        ListComponents();
        var (title, items) = Properties.Of(session.Drawing, session.Selection);
        // Controls are kept while the same things are selected, so that the one in use keeps the focus.
        var state = $"{title}|{string.Join(',', session.Selection)}|" +
            string.Join('|', items.Select(p => $"{p.Label}{p.Set is null}{string.Join(';', p.Choices ?? [])}"));
        if (state == shown)
        {
            for (var i = 0; i < items.Count; i++) update[i](items[i]);
            return;
        }
        shown = state;
        update.Clear();
        properties.Children.Clear();
        properties.Children.Add(new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        if (items.Count == 0)
            properties.Children.Add(TextSizes.LabelText("Pick an object to see and change its sizes."));
        foreach (var item in items) properties.Children.Add(Row(item));
    }

    // Text sizing, then a picture of each annotation symbol.
    private static StackPanel Symbols(Action<string[]> command)
    {
        var pictures = RightPane.Pictures(Commands.Annotations.Select(k => (k, Spaced().Replace(k, " "))), Commands.AnnotationPreview);
        pictures.ItemClick += (_, args) => command(["ANNOTATE", (string)((StackPanel)args.ClickedItem).Tag]);
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(Pane.Tool("weights", "Size text", () => command(["SIZING"])));
        stack.Children.Add(pictures);
        return stack;
    }

    [GeneratedRegex("(?<=[a-z])(?=[A-Z])")]
    private static partial Regex Spaced();

    private Grid Row(Property item)
    {
        var row = new Grid { ColumnSpacing = 8, MinHeight = 24 };
        row.ColumnDefinitions.Add(new() { Width = new(96) });
        row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        row.Children.Add(new TextBlock { Text = item.Label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        var current = item;
        FrameworkElement control;
        if (item.Choices is { } choices && item.Set is not null)
        {
            var box = new ComboBox { ItemsSource = choices, MinHeight = 24, Height = 24, MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
            box.SelectedItem = choices.FirstOrDefault(c => c == item.Value);
            box.SelectionChanged += (_, _) =>
            {
                if (box.SelectedItem is string picked && picked != current.Value) Apply(current, picked);
            };
            update.Add(p => { current = p; box.SelectedItem = choices.FirstOrDefault(c => c == p.Value); });
            control = box;
        }
        else
        {
            var box = new TextBox { Text = item.Value, IsReadOnly = item.Set is null, IsSpellCheckEnabled = false };
            void Commit()
            {
                if (current.Set is null || box.Text == current.Value || current.Value.Length == 0 && box.Text.Length == 0) return;
                var text = box.Text;
                current = current with { Value = text };
                Apply(current, text);
            }
            box.KeyDown += (_, args) => { if (args.Key == Windows.System.VirtualKey.Enter) { args.Handled = true; Commit(); } };
            box.LostFocus += (_, _) => Commit();
            update.Add(p => { current = p; box.Text = p.Value; });
            control = box;
        }
        AutomationProperties.SetName(control, item.Label);
        Grid.SetColumn(control, 1);
        row.Children.Add(control);
        return row;
    }

    // Applied after the event that asked for it, since applying redraws the pane.
    private void Apply(Property property, string value) => DispatcherQueue.TryEnqueue(() =>
    {
        try
        {
            var stair = session.Drawing.Find(session.Selection.FirstOrDefault()) is { } entity && Commands.DesignAt(session.Drawing, entity) is { Design: StairDesign } placed
                ? placed.Anchor.Id : 0;
            session.Change(drawing =>
            {
                var before = drawing.Snapshot();
                try { property.Set!(drawing, value); }
                catch (InvalidOperationException)
                {
                    if (drawing.Version != before.Version) drawing.Restore(before);
                    throw;
                }
            }, stair);
        }
        catch (InvalidOperationException exception)
        {
            session.Problem(exception.Message);
            // Puts the value that stands back in the box.
            shown = "";
            session.Change(_ => { });
        }
    });
}

/// <summary>The right pane: the layers, then the blocks that come with ARTO Draft by trade, each in its own section.</summary>
internal sealed partial class RightPane : UserControl
{
    private readonly LayerPanel layers;
    private readonly List<PaneSection> sections = [];
    private readonly Session session;
    private readonly List<Action> offer = [];
    private string tab = "";
    private bool imperial, measuring;

    public IReadOnlyList<PaneSection> Sections => sections;

    public RightPane(Session session, Action<string[]> command)
    {
        FontSize = TextSizes.Body;
        this.session = session;
        layers = new(session, command);
        var stack = new StackPanel { Spacing = 4, Padding = new(4) };
        sections.Add(new("layers", "Layers", Pane.Section("layers", "Layers", layers, true)));
        // Doors and windows are components, in the left pane; only their elevations are blocks.
        foreach (var (icon, title, groups) in new (string, string, string[])[]
        {
            ("electrical", "Electrical", ["ELEC"]), ("plumbing", "Plumbing", ["PLMB"]),
            ("furniture", "Furniture", ["FURN"]), ("map", "Vehicles", ["VEHC"]), ("landscape", "Landscape", ["TREE", "PALM", "SHRB", "PERN", "LAND"]),
            ("air", "Air conditioning", ["HVAC"]), ("interior", "Interior", ["INTR"]),
            ("people", "People", ["PEOP"]), ("elevation", "Elevation blocks", ["ELVN", "WIND"])
        })
        {
            var list = new StackPanel();
            var section = Pane.Section(icon, title, list, false);
            // The list is made when the section is opened, with the groups the discipline tab offers.
            void Fill()
            {
                if (!section.IsExpanded || list.Children.Count > 0) return;
                foreach (var group in groups.Where(g => Disciplines.Offers(session.Drawing.Tab, g)))
                {
                    if (groups.Length > 1) list.Children.Add(new TextBlock { Text = Library.Groups[group].Title, Margin = new(0, 4, 0, 4), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
                    list.Children.Add(Symbols(Library.Names.Where(n => Library.Group(n) == group && !Components.Replaces(n)), session.Drawing.Imperial, command));
                }
            }
            section.RegisterPropertyChangedCallback(Expander.IsExpandedProperty, (_, _) => Fill());
            offer.Add(() =>
            {
                // Only the layers are for looking; the blocks are for drawing.
                var offered = !session.MeasureOnly && groups.Any(g => Disciplines.Offers(session.Drawing.Tab, g));
                // The layers take the place of an open section that goes.
                if (!offered && section.IsExpanded) { sections[0].Body.IsExpanded = true; section.IsExpanded = false; }
                section.IsEnabled = offered;
                list.Children.Clear();
                Fill();
            });
            sections.Add(new(icon, title, section));
        }
        foreach (var section in sections) stack.Children.Add(section.Body);
        Content = Pane.Edge(new ScrollViewer { Content = stack });
    }

    public void Refresh()
    {
        if (tab != session.Drawing.Tab || imperial != session.Drawing.Imperial || measuring != session.MeasureOnly)
        {
            (tab, imperial, measuring) = (session.Drawing.Tab, session.Drawing.Imperial, session.MeasureOnly);
            foreach (var show in offer) show();
        }
        layers.Refresh();
    }

    private static readonly Dictionary<string, byte[]> Previews = [];

    /// <summary>
    /// Pictures, three across. A kind with several symbols is one picture, which opens them to choose from; a symbol
    /// is placed by a press.
    /// </summary>
    private static GridView Symbols(IEnumerable<string> names, bool imperial, Action<string[]> command)
    {
        var grid = Pictures(names.GroupBy(Library.Family).Select(kind => (kind.First(),
            Spaced().Replace(kind.Key[(kind.Key.IndexOf('-') + 1)..], " ") + (kind.Count() > 1 ? $" ({kind.Count()})" : ""))));
        grid.ItemClick += (_, args) =>
        {
            var item = (StackPanel)args.ClickedItem;
            var name = (string)item.Tag;
            var members = Library.Members(Library.Family(name)).ToList();
            if (members.Count < 2) { command(["LIBRARY", name]); return; }
            var choice = Pictures(members.Select(m => (m, Library.Label(m, imperial))));
            choice.MaxHeight = 360;
            choice.Width = 248;
            var flyout = new Flyout { Content = choice, Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Left };
            choice.ItemClick += (_, picked) =>
            {
                flyout.Hide();
                command(["LIBRARY", (string)((StackPanel)picked.ClickedItem).Tag]);
            };
            flyout.ShowAt(item);
        };
        return grid;
    }

    public static GridView Pictures(IEnumerable<(string Name, string Label)> symbols, Func<string, int, byte[]>? draw = null)
    {
        draw ??= Library.Preview;
        var grid = new GridView { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true };
        foreach (var (name, label) in symbols)
        {
            var picture = new Image { Width = 64, Height = 64 };
            var item = new StackPanel { Width = 72, Tag = name };
            item.Children.Add(picture);
            item.Children.Add(new TextBlock
            {
                Text = label, FontSize = TextSizes.Label, TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            AutomationProperties.SetName(item, label);
            ToolTipService.SetToolTip(item, label);
            picture.Loaded += async (_, _) =>
            {
                if (picture.Source is not null) return;
                // Drawn off the interface thread, and once.
                if (!Previews.TryGetValue(name, out var bytes)) Previews[name] = bytes = await Task.Run(() => draw(name, 128));
                var image = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
                using var stream = new MemoryStream(bytes);
                await image.SetSourceAsync(stream.AsRandomAccessStream());
                picture.Source = image;
            };
            grid.Items.Add(item);
        }
        return grid;
    }

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])")]
    private static partial Regex Spaced();
}
