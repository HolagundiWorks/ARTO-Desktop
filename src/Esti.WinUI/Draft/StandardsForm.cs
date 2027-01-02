using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Cad;

/// <summary>
/// The sizes and specifications the project is built to, one table to a kind of component. It reads and writes a project
/// apart from any drawing; the drawings take them from the project.
/// </summary>
internal sealed class StandardsForm
{
    private sealed record Column(string Title, double Width);

    private sealed class Table
    {
        private readonly Column[] columns;
        private readonly bool editable;
        public readonly StackPanel View = new() { Spacing = 4 };
        private readonly StackPanel rows = new() { Spacing = 4 };
        private readonly List<TextBox[]> boxes = [];

        public Table(string title, Column[] columns, IEnumerable<string[]> values, bool editable)
        {
            this.columns = columns;
            View.Children.Add(new TextBlock { Text = title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            var heads = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            foreach (var column in columns) heads.Children.Add(new TextBlock { Text = column.Title, FontSize = TextSizes.Body, Width = column.Width });
            View.Children.Add(heads);
            View.Children.Add(rows);
            var add = new Button { Content = "Add", Height = 24, Padding = new(8, 0, 8, 0) };
            AutomationProperties.SetName(add, "Add to " + title);
            add.Click += (_, _) => Add(new string[columns.Length]);
            if (editable) View.Children.Add(add);
            this.editable = editable;
            foreach (var row in values) Add(row);
        }

        private void Add(string?[] values)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            var made = columns.Select((column, i) =>
            {
                var box = new TextBox { Text = values[i] ?? "", Width = column.Width, MinWidth = 0, IsSpellCheckEnabled = false, IsReadOnly = !editable };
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

    private readonly Drawing drawing = Drawing.New();
    private readonly List<(string Key, string Label, TextBox Box)> heights;
    private readonly Table walls, specifications;
    private readonly List<(string Group, Table Table)> types;

    public StackPanel Sizes { get; } = new() { Spacing = 8 };
    public StackPanel Specifications { get; } = new() { Spacing = 8 };

    /// <param name="elsewhere">Heights that another page declares.</param>
    public StandardsForm(ProjectFile file, bool imperial, bool editable, string[] elsewhere)
    {
        // A drawing of its own, never shown, which holds the usual sizes and knows how the project writes one.
        if (imperial) Cad.Project.Set(drawing, Cad.Project.System, "imperial");
        ProjectFile.Apply(drawing, file);
        string Text(double value) => Standards.Show(drawing, value);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        heights = Standards.Levels.Where(level => !elsewhere.Contains(level.Key)).Select(level =>
        {
            var box = new TextBox { Header = level.Label, Text = Text(Standards.Height(drawing, level.Key)), Width = 130, IsSpellCheckEnabled = false,
                IsReadOnly = !editable };
            row.Children.Add(box);
            return (level.Key, level.Label, box);
        }).ToList();
        walls = new Table("Walls", [new("Code", 56), new("Material", 140), new("Core", 64), new("Finish", 64), new("Height", 64), new("Specification", 220)],
            WallTypes.All(drawing).Select(t => new[] { t.Code, t.Material, Text(t.Core), Text(t.Finish), Text(t.Height), t.Spec }), editable);
        types = Standards.Groups.Select(group =>
        {
            var depth = group is Standards.Column or Standards.Beam;
            var kinds = group == Standards.Door ? Standards.DoorKinds : group == Standards.Window ? Standards.WindowKinds : [];
            Column[] columns =
            [
                new("Code", 56), new(kinds.Length > 0 ? "Kind" : "", kinds.Length > 0 ? 96 : 0), new("Width", 64),
                new(depth ? "Depth" : "Height", 64), new("Sill", group == Standards.Window ? 64 : 0), new("Specification", 220)
            ];
            var title = char.ToUpperInvariant(group[0]) + group[1..] + "s" + (kinds.Length > 0 ? $"  (kind: {string.Join(", ", kinds)})" : "");
            return (group, new Table(title, columns,
                Standards.All(drawing, group).Select(t => new[] { t.Code, t.Kind, Text(t.Width), Text(t.Height), Text(t.Sill), t.Spec }), editable));
        }).ToList();
        Sizes.Children.Add(row);
        Sizes.Children.Add(walls.View);
        foreach (var (_, table) in types) Sizes.Children.Add(table.View);
        specifications = new Table("What each code stands for",
            [new("Code", 64), new("Description", 200), new("Material", 120), new("Finish", 120), new("Make", 120)],
            Cad.Specifications.All(drawing).Select(s => new[] { s.Code, s.Description, s.Material, s.Finish, s.Make }), editable);
        Specifications.Children.Add(specifications.View);
    }

    /// <summary>Everything as typed, to tell whether it has changed.</summary>
    public string Typed => string.Join('\n', heights.Select(h => h.Box.Text).Concat(types.Select(t => t.Table).Prepend(walls).Append(specifications)
        .SelectMany(table => table.Values.Select(row => string.Join('|', row)))));

    /// <summary>The project as typed. A size that cannot be read, or a code given twice, is refused.</summary>
    public ProjectFile Read()
    {
        double Number(string text, string what) => text.Length == 0 ? 0 : Standards.Read(drawing, text)
            ?? throw new InvalidOperationException($"{what}: {text} is not a size.");
        foreach (var (name, table) in types.Select(t => (t.Group, t.Table)).Append(("wall", walls)).Append(("specification", specifications)))
            if (table.Values.GroupBy(r => r[0], StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
                throw new InvalidOperationException($"There are two {name} rows with the code {twice.Key}.");
        var read = ProjectFile.Read(ProjectFile.Write(drawing)) with
        {
            Project = [], Levels = [],
            Heights = heights.ToDictionary(h => h.Key, h => Number(h.Box.Text.Trim(), h.Label)),
            Walls = walls.Values.Select(r => new WallType(r[0].ToUpperInvariant(), r[1], Number(r[2], r[0]), Number(r[3], r[0]), Number(r[4], r[0]), r[5])).ToList(),
            Types = types.ToDictionary(t => t.Group, t => t.Table.Values.Select(r => new ComponentType(r[0].ToUpperInvariant(),
                r[1].Length == 0 ? "" : char.ToUpperInvariant(r[1][0]) + r[1][1..].ToLowerInvariant(),
                Number(r[2], r[0]), Number(r[3], r[0]), Number(r[4], r[0]), r[5])).ToList()),
            Specifications = specifications.Values.Select(r => new Specification(r[0].ToUpperInvariant(), r[1], r[2], r[3], r[4])).ToList()
        };
        // Tried as a drawing will take it, so that nothing is saved that one would refuse.
        ProjectFile.Apply(Drawing.New(), read);
        return read;
    }
}
