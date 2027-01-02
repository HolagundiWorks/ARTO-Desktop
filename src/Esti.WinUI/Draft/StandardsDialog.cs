using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Cad;

/// <summary>The sizes and specifications the project is built to, one table to a kind of component.</summary>
internal static class StandardsDialog
{
    internal sealed record Column(string Title, double Width);

    internal sealed class Table
    {
        private readonly Column[] columns;
        public readonly StackPanel View = new() { Spacing = 4 };
        private readonly StackPanel rows = new() { Spacing = 4 };
        private readonly List<TextBox[]> boxes = [];

        public Table(string title, Column[] columns, IEnumerable<string[]> values)
        {
            this.columns = columns;
            View.Children.Add(new TextBlock { Text = title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            var heads = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            foreach (var column in columns) heads.Children.Add(new TextBlock { Text = column.Title, Width = column.Width });
            View.Children.Add(heads);
            View.Children.Add(rows);
            var add = new Button { Content = "Add", Height = 24, Padding = new(8, 0, 8, 0) };
            AutomationProperties.SetName(add, "Add to " + title);
            add.Click += (_, _) => Add(new string[columns.Length]);
            View.Children.Add(add);
            foreach (var row in values) Add(row);
        }

        private void Add(string?[] values)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            var made = columns.Select((column, i) =>
            {
                var box = new TextBox { Text = values[i] ?? "", Width = column.Width, MinWidth = 0, IsSpellCheckEnabled = false };
                AutomationProperties.SetName(box, column.Title);
                line.Children.Add(box);
                return box;
            }).ToArray();
            boxes.Add(made);
            rows.Children.Add(line);
        }

        // A row whose code is cleared is taken out.
        public IEnumerable<string[]> Values => boxes.Select(row => row.Select(b => b.Text.Trim()).ToArray()).Where(row => row[0].Length > 0);
    }

    public static async Task Show(Session session, XamlRoot root)
    {
        var drawing = session.Drawing;
        // Sizes are shown and read as the project writes them, and held in millimetres.
        string Text(double value) => Standards.Show(drawing, value);
        double Number(string text, string what) => text.Length == 0 ? 0 : Standards.Read(drawing, text)
            ?? throw new InvalidOperationException($"{what}: {text} is not a size.");

        var heights = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        var levels = Standards.Levels.Select(level =>
        {
            var box = new TextBox { Header = level.Label, Text = Text(Standards.Height(drawing, level.Key)), Width = 130, IsSpellCheckEnabled = false };
            heights.Children.Add(box);
            return (level.Key, level.Label, Box: box);
        }).ToList();

        var walls = new Table("Walls", [new("Code", 56), new("Material", 140), new("Core", 64), new("Finish", 64), new("Height", 64), new("Specification", 220)],
            WallTypes.All(drawing).Select(t => new[] { t.Code, t.Material, Text(t.Core), Text(t.Finish), Text(t.Height), t.Spec }));
        var tables = Standards.Groups.Select(group =>
        {
            var depth = group is Standards.Column or Standards.Beam;
            var kinds = group == Standards.Door ? Standards.DoorKinds : group == Standards.Window ? Standards.WindowKinds : [];
            Column[] columns =
            [
                new("Code", 56), new(kinds.Length > 0 ? "Kind" : "", kinds.Length > 0 ? 96 : 0), new("Width", 64),
                new(depth ? "Depth" : "Height", 64), new("Sill", group == Standards.Window ? 64 : 0), new("Specification", 220)
            ];
            var title = char.ToUpperInvariant(group[0]) + group[1..] + "s" + (kinds.Length > 0 ? $"  (kind: {string.Join(", ", kinds)})" : "");
            return (Group: group, Table: new Table(title, columns,
                Standards.All(drawing, group).Select(t => new[] { t.Code, t.Kind, Text(t.Width), Text(t.Height), Text(t.Sill), t.Spec })));
        }).ToList();

        var page = new StackPanel { Spacing = 12, Padding = new(0, 0, 12, 0) };
        page.Children.Add(heights);
        page.Children.Add(walls.View);
        foreach (var (_, table) in tables) page.Children.Add(table.View);
        var problem = new TextBlock { TextWrapping = TextWrapping.Wrap };
        page.Children.Insert(0, problem);
        var window = new ContentDialog
        {
            Title = drawing.Imperial ? "Project standards (feet and inches)" : "Project standards (sizes in mm)", Content = new ScrollViewer { Content = page, MaxHeight = 520, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto },
            PrimaryButtonText = "Save", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
            XamlRoot = root, RequestedTheme = ElementTheme.Light
        };
        window.Resources["ContentDialogMaxWidth"] = 760.0;

        // A mistake keeps the window open with what was typed.
        window.PrimaryButtonClick += (_, args) =>
        {
            try
            {
                var file = ProjectFile.Read(ProjectFile.Write(drawing)) with
                {
                    Heights = levels.ToDictionary(l => l.Key, l => Number(l.Box.Text.Trim(), l.Label)),
                    Walls = walls.Values.Select(r => new WallType(r[0].ToUpperInvariant(), r[1], Number(r[2], r[0]), Number(r[3], r[0]), Number(r[4], r[0]), r[5])).ToList(),
                    Types = tables.ToDictionary(t => t.Group, t => t.Table.Values.Select(r => new ComponentType(r[0].ToUpperInvariant(),
                        r[1].Length == 0 ? "" : char.ToUpperInvariant(r[1][0]) + r[1][1..].ToLowerInvariant(),
                        Number(r[2], r[0]), Number(r[3], r[0]), Number(r[4], r[0]), r[5])).ToList())
                };
                session.Change(d =>
                {
                    // A wall type whose row was taken out goes; the usual ones come back by themselves.
                    foreach (var key in d.Info.Keys.Where(k => k.StartsWith("walltype.", StringComparison.Ordinal)).ToArray()) d.Info.Remove(key);
                    ProjectFile.Apply(d, file with { Project = [], Levels = [] });
                });
            }
            catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException)
            {
                problem.Text = exception.Message;
                args.Cancel = true;
            }
        };
        await window.ShowAsync();
    }

    /// <summary>The specification list: what each code stands for.</summary>
    public static async Task Specs(Session session, XamlRoot root)
    {
        var all = Specifications.All(session.Drawing);
        var table = new Table("Specifications", [new("Code", 64), new("Description", 200), new("Material", 120), new("Finish", 120), new("Make", 120)],
            all.Select(s => new[] { s.Code, s.Description, s.Material, s.Finish, s.Make }));
        var problem = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var page = new StackPanel { Spacing = 8, Padding = new(0, 0, 12, 0) };
        page.Children.Add(problem);
        page.Children.Add(table.View);
        var window = new ContentDialog
        {
            Title = "Specifications", Content = new ScrollViewer { Content = page, MaxHeight = 520, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto },
            PrimaryButtonText = "Save", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
            XamlRoot = root, RequestedTheme = ElementTheme.Light
        };
        window.Resources["ContentDialogMaxWidth"] = 760.0;
        window.PrimaryButtonClick += (_, args) =>
        {
            try
            {
                session.Change(drawing =>
                {
                    var trial = drawing.Snapshot();
                    foreach (var key in trial.Info.Keys.Where(k => k.StartsWith("spec.", StringComparison.Ordinal)).ToArray()) trial.Info.Remove(key);
                    foreach (var r in table.Values) Specifications.Set(trial, new(r[0], r[1], r[2], r[3], r[4]));
                    drawing.Restore(trial);
                    drawing.Changed();
                });
            }
            catch (InvalidOperationException exception)
            {
                problem.Text = exception.Message;
                args.Cancel = true;
            }
        };
        await window.ShowAsync();
    }
}
