using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Arto.Cad;

internal sealed partial class DraftWorkspace
{
    private const double Flare = 8;
    private static readonly string[] Offered = ["Ground"];

    // Neighbours share the room their curves take.
    private readonly StackPanel disciplineTabs = new() { Orientation = Orientation.Horizontal, Spacing = -Flare };
    private readonly StackPanel levelTabs = new() { Orientation = Orientation.Horizontal, Spacing = -Flare };
    private readonly ToggleButton trace = Marked.Bold(new ToggleButton { Height = 24, MinHeight = 24, MinWidth = 0, Padding = new(8, 0, 8, 0) });
    private Button? notesTab, editLevels;
    private string levelsShown = "-";
    // What the Trace button brings back: the floor and the discipline last chosen.
    private string traceFloor = "", traceDiscipline = "";

    /// <param name="above">Over the drawing, standing on its upper edge; otherwise hanging from its lower edge.</param>
    private static T Shaped<T>(T tab, bool above) where T : Control
    {
        tab.CornerRadius = above ? new(8, 8, 0, 0) : new(0, 0, 8, 8);
        tab.BorderThickness = new(0);
        tab.FontSize = TextSizes.Body;
        tab.VerticalAlignment = above ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        tab.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("ms-appx:///LevelTab.xaml") });
        return tab;
    }

    /// <summary>A tab between the two curves that carry the drawing's surface into it, as on a browser's tabs.</summary>
    private static Grid ViewTab(string text, string name, bool above, Action run)
    {
        var tab = Marked.Bold(Shaped(new ToggleButton { Content = text, Tag = name, Height = 24, MinHeight = 24, Padding = new(8, 0, 8, 0) }, above));
        AutomationProperties.SetName(tab, text);
        tab.Click += (_, _) => run();

        var holder = new Grid();
        foreach (var width in new[] { new GridLength(Flare), GridLength.Auto, new GridLength(Flare) })
            holder.ColumnDefinitions.Add(new() { Width = width });
        string[] curves = above
            ? ["M 0,8 L 8,8 L 8,0 A 8,8 0 0 1 0,8 Z", "M 8,8 L 0,8 L 0,0 A 8,8 0 0 0 8,8 Z"]
            : ["M 0,0 L 8,0 L 8,8 A 8,8 0 0 0 0,0 Z", "M 8,0 L 0,0 L 0,8 A 8,8 0 0 1 8,0 Z"];
        for (var i = 0; i < 2; i++)
        {
            var curve = (Microsoft.UI.Xaml.Shapes.Path)Microsoft.UI.Xaml.Markup.XamlReader.Load(
                $"<Path xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Data=\"{curves[i]}\" " +
                $"Fill=\"{{ThemeResource EstiBackground}}\" VerticalAlignment=\"{(above ? "Bottom" : "Top")}\" />");
            Grid.SetColumn(curve, i * 2);
            holder.Children.Add(curve);
        }
        Grid.SetColumn(tab, 1);
        holder.Children.Add(tab);
        return holder;
    }

    private static void Open(StackPanel tabs, string name)
    {
        foreach (var holder in tabs.Children.OfType<Grid>())
        {
            var tab = holder.Children.OfType<ToggleButton>().Single();
            var open = ((string)tab.Tag).Equals(name, StringComparison.OrdinalIgnoreCase);
            tab.IsChecked = open;
            foreach (var curve in holder.Children.OfType<Microsoft.UI.Xaml.Shapes.Path>())
                curve.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            Canvas.SetZIndex(holder, open ? 1 : 0);
        }
    }

    /// <summary>The discipline tabs over the drawing and the level tabs under it, as the drawing now stands.</summary>
    private void RefreshViews()
    {
        var drawing = session.Drawing;
        if (disciplineTabs.Children.Count == 0)
        {
            foreach (var tab in Disciplines.Tabs)
                disciplineTabs.Children.Add(ViewTab(tab.Title, tab.Name, true, () => { Run(["TAB", tab.Name]); Refresh(); }));
            // Not a view of the drawing: it opens the notes and legends.
            notesTab = Shaped(new Button { Content = "Notes", Height = 24, MinHeight = 24, Padding = new(8, 0, 8, 0), Margin = new(Flare, 0, 0, 0) }, true);
            AutomationProperties.SetName(notesTab, "Notes");
            notesTab.Click += (_, _) => { Run(["NOTES"]); Refresh(); };
            disciplineTabs.Children.Add(notesTab);
            trace.FontSize = TextSizes.Body;
            trace.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(trace, "Trace");
            ToolTipService.SetToolTip(trace, "Show another floor or discipline underneath. Right-click the drawing to choose which.");
            trace.Click += (_, _) => ToggleTrace();
            settingsBar.Lead(trace);
        }
        Open(disciplineTabs, drawing.Tab);
        var under = new[] { drawing.TraceLevel, drawing.TraceTab }.Where(t => t.Length > 0).ToArray();
        trace.IsChecked = under.Length > 0;
        trace.Content = Icons.Label("layers", under.Length == 0 ? "Trace" : $"Trace: {string.Join(" + ", under)}");

        // Floors from the lowest up, then the sections and elevations in the order they were made.
        var levels = drawing.Levels.Where(l => Levels.IsFloor(l.Name)).OrderBy(l => l.Elevation)
            .Concat(drawing.Levels.Where(l => Levels.IsView(l.Name))).ToList();
        // Before any level is defined, the usual ones are offered; choosing one defines it.
        var names = levels.Count > 0 ? levels.Select(l => l.Name).ToArray() : Offered;
        if (SetFolder() is { } folder && Directory.Exists(folder))
        {
            var views = DrawingSet.List(folder, DrawingSet.Get(drawing, DrawingSet.NameKey))
                .Where(n => n.StartsWith("Section-", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Elevation-", StringComparison.OrdinalIgnoreCase));
            names = names.Concat(views).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        var state = $"{levels.Count > 0}|{string.Join('|', names)}";
        if (state != levelsShown)
        {
            levelsShown = state;
            projectNames = names;
            RefreshProjectTree();
            levelTabs.Children.Clear();
            levelTabs.Children.Add(ViewTab("Centre lines", Levels.Centre, false, () => ShowLevel(Levels.Centre)));
            foreach (var name in names.Where(Levels.IsFloor)) levelTabs.Children.Add(ViewTab(name, name, false, () => ShowLevel(name)));
            editLevels = Shaped(new Button { Content = "Edit levels…", Height = 24, MinHeight = 24, Padding = new(8, 0, 8, 0), Margin = new(Flare, 0, 0, 0) }, false);
            editLevels.Click += (_, _) => ProjectDetails("Levels");
            levelTabs.Children.Add(editLevels);
            foreach (var name in names.Where(Levels.IsView)) levelTabs.Children.Add(ViewTab(name, name, false, () => ShowLevel(name)));
        }
        notesTab!.Visibility = editLevels!.Visibility = Drafting;
        // A drawing without levels is its ground floor.
        Open(levelTabs, drawing.Levels.Count > 0 ? drawing.CurrentLevel : "Ground");
    }

    private string[] projectNames = [];
    private readonly HashSet<string> expandedBranches = ["Floors"];
    private bool filteringTree;

    private void RefreshProjectTree()
    {
        var roots = leftPane.ProjectTree.RootNodes;
        if (!filteringTree && roots.Count > 0)
        {
            expandedBranches.Clear();
            foreach (var node in roots.Where(n => n.IsExpanded)) expandedBranches.Add((string)node.Content);
        }
        var filter = leftPane.TreeFilter.Text.Trim();
        filteringTree = filter.Length > 0;
        roots.Clear();
        void Branch(string title, IEnumerable<string> children)
        {
            var node = new TreeViewNode { Content = title, IsExpanded = filteringTree || expandedBranches.Contains(title) };
            var match = title.Contains(filter, StringComparison.OrdinalIgnoreCase);
            foreach (var child in children.Where(c => match || c.Contains(filter, StringComparison.OrdinalIgnoreCase)))
                node.Children.Add(new TreeViewNode { Content = child });
            if (match || node.Children.Count > 0) roots.Add(node);
        }
        Branch("Floors", projectNames.Where(Levels.IsFloor));
        Branch("Sections", projectNames.Where(n => Levels.IsView(n) && !IsElevation(n) && !IsStairDetail(n)));
        Branch("Elevations", projectNames.Where(IsElevation));
        Branch("Stair details", projectNames.Where(IsStairDetail));
        Branch("Foundations", [Levels.Centre]);
        Branch("Schedules", Schedules.Names);
    }

    private static bool IsElevation(string name) => name.Contains("Elevation", StringComparison.OrdinalIgnoreCase);
    private static bool IsStairDetail(string name) => name.StartsWith("ST", StringComparison.OrdinalIgnoreCase)
        && name.EndsWith("-Section", StringComparison.OrdinalIgnoreCase);

    private void ShowLevel(string name)
    {
        if (Levels.IsCentre(name))
        {
            Run(["LEVEL", "Centre"]);
            canvas.Fit();
            return;
        }
        if (session.Drawing.Levels.Count == 0) { Refresh(); return; }
        var from = session.Drawing.CurrentLevel;
        if (!name.Equals(from, StringComparison.OrdinalIgnoreCase))
        {
            if (DrawingSet.Is(session.Drawing) && Levels.IsView(name) && session.Drawing.Levels.All(l => l.Name != name))
            {
                _ = DrawingFiles($"{DrawingSet.View} {name}");
                return;
            }
            Run(["LEVEL", "Set", name]);
            // A section or elevation is a space of its own, so it is brought into sight.
            if (Levels.IsView(name) || Levels.IsView(from)) canvas.Fit();
        }
        Refresh();
    }

    /// <summary>The floors that can be shown under the current one, the nearest below first.</summary>
    private IEnumerable<string> OtherFloors()
    {
        var drawing = session.Drawing;
        var here = drawing.Levels.FirstOrDefault(l => l.Name.Equals(drawing.CurrentLevel, StringComparison.OrdinalIgnoreCase))?.Elevation ?? 0;
        return drawing.Levels.Where(l => Levels.IsFloor(l.Name) && !l.Name.Equals(drawing.CurrentLevel, StringComparison.OrdinalIgnoreCase))
            .OrderBy(l => l.Elevation > here).ThenBy(l => Math.Abs(l.Elevation - here)).Select(l => l.Name);
    }

    private void Trace(string floor, string discipline)
    {
        var drawing = session.Drawing;
        if (floor != drawing.TraceLevel) Run(["LEVEL", "Trace", floor.Length == 0 ? "Off" : floor]);
        if (discipline != drawing.TraceTab) Run(["TRACE", discipline.Length == 0 ? "Off" : discipline]);
        if (floor.Length > 0 || discipline.Length > 0) (traceFloor, traceDiscipline) = (floor, discipline);
        Refresh();
    }

    private void ToggleTrace()
    {
        var drawing = session.Drawing;
        if (drawing.TraceLevel.Length > 0 || drawing.TraceTab.Length > 0)
        {
            (traceFloor, traceDiscipline) = (drawing.TraceLevel, drawing.TraceTab);
            Trace("", "");
            return;
        }
        // The last choice, or else the floor below.
        var floors = OtherFloors().ToList();
        var floor = floors.FirstOrDefault(f => f.Equals(traceFloor, StringComparison.OrdinalIgnoreCase))
            ?? (traceDiscipline.Length == 0 ? floors.FirstOrDefault() ?? "" : "");
        if (floor.Length == 0 && traceDiscipline.Length == 0) session.Say("Right-click the drawing to choose what to trace.");
        Trace(floor, traceDiscipline);
    }

    /// <summary>The right-click menu of the drawing: which floor and which discipline to show underneath.</summary>
    private void TraceMenu(Windows.Foundation.Point at)
    {
        var drawing = session.Drawing;
        var menu = new MenuFlyout();
        void Choice(string group, string text, bool chosen, Action pick)
        {
            var item = new RadioMenuFlyoutItem { Text = text, GroupName = group, IsChecked = chosen, MinHeight = 24 };
            item.Click += (_, _) => pick();
            menu.Items.Add(item);
        }
        menu.Items.Add(new MenuFlyoutItem { Text = "Trace floor", IsEnabled = false });
        Choice("floor", "None", drawing.TraceLevel.Length == 0, () => Trace("", drawing.TraceTab));
        foreach (var name in OtherFloors())
            Choice("floor", name, name.Equals(drawing.TraceLevel, StringComparison.OrdinalIgnoreCase), () => Trace(name, drawing.TraceTab));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(new MenuFlyoutItem { Text = "Trace discipline", IsEnabled = false });
        Choice("discipline", "None", drawing.TraceTab.Length == 0, () => Trace(drawing.TraceLevel, ""));
        foreach (var tab in Disciplines.Tabs.Where(t => t.Name != drawing.Tab))
            Choice("discipline", tab.Title, tab.Name == drawing.TraceTab, () => Trace(drawing.TraceLevel, tab.Name));
        menu.ShowAt(canvas, new FlyoutShowOptions { Position = at });
    }
}
