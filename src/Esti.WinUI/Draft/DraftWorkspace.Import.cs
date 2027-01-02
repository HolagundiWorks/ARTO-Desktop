using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace Arto.Cad;

internal sealed partial class DraftWorkspace
{
    private static readonly (string Unit, string Name)[] ImportUnits =
        [("mm", "Millimetres (mm)"), ("cm", "Centimetres (cm)"), ("m", "Metres (m)"), ("in", "Inches (in)"), ("ft", "Feet (ft)")];

    /// <param name="Map">Layers of the file and the standard ones they go to.</param>
    private sealed record ImportChoice(string Units, bool Imperial, string? Block, IReadOnlyDictionary<string, string> Map);

    private async Task Import()
    {
        var picker = Owned(new FileOpenPicker());
        picker.FileTypeFilter.Add(".dxf");
        if (await picker.PickSingleFileAsync() is not { } file) return;
        try
        {
            var loaded = Read(file.Path);
            if (await ImportChoices(file.Name, loaded) is not { } choice) return;
            loaded.Drawing.Units = choice.Units;
            var count = loaded.Drawing.Entities.Count;
            var block = "";
            var before = session.Drawing.Entities.Select(e => e.Id).ToHashSet();
            session.Change(drawing =>
            {
                drawing.Tab = "Concept";
                drawing.Info[Drawing.ImportSystem] = choice.Imperial ? "imperial" : "metric";
                if (choice.Block is null) drawing.ImportAsConcept(loaded.Drawing, choice.Map);
                else
                {
                    block = drawing.ImportAsBlock(loaded.Drawing, choice.Block);
                    if (!drawing.Layers.Any(l => l.Name == Disciplines.SketchLayer)) drawing.SetLayer(new(Disciplines.SketchLayer, 8));
                    drawing.Replace(drawing.Entities[^1] with { Layer = Disciplines.SketchLayer, Source = drawing.Entities[^1].Layer });
                }
            });
            session.Say($"Imported {count} objects from {file.Name}{(block.Length > 0 ? $" as block {block}" : "")}." +
                (loaded.Skipped > 0 ? $" {loaded.Skipped} of kinds ARTO Draft does not read are left out." : "") +
                (session.Drawing.Tab == "Concept" ? " It is on the Concept tab: TOLEVEL places a part of it on a floor." : "") +
                " FINDWALLS finds its walls, doors and windows.");
            canvas.Fit();
            // The size is checked against a length the user knows before anything is measured by it. Enter keeps it.
            session.Selection.Clear();
            session.Selection.AddRange(session.Drawing.Entities.Where(e => !before.Contains(e.Id)).Select(e => e.Id));
            session.Submit("CALIBRATE");
        }
        catch (Exception exception) when (Unreadable(exception) || exception is InvalidOperationException)
        {
            session.Say($"Could not import {file.Name}. {exception.Message}");
        }
        Refresh();
    }

    private async Task<ImportChoice?> ImportChoices(string name, DxfLoad loaded)
    {
        var page = new StackPanel { Spacing = 8 };
        var size = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var extent = loaded.Drawing.Extent();
        var note = new TextBlock
        {
            Text = loaded.UnitsGiven ? "As the file says." : "The file does not say. Check the size below.",
            TextWrapping = TextWrapping.Wrap
        };
        var units = new ComboBox
        {
            Header = "Units of the file", Width = 320, HorizontalAlignment = HorizontalAlignment.Left,
            ItemsSource = ImportUnits.Select(u => u.Name).ToArray(),
            SelectedIndex = Math.Max(0, Array.FindIndex(ImportUnits, u => u.Unit == loaded.Drawing.Units))
        };
        AutomationProperties.SetName(units, "Units of the file");
        string Unit() => ImportUnits[units.SelectedIndex].Unit;
        void Measure()
        {
            if (extent is not var (min, max)) return;
            // In metres, so that a wrong unit shows at once.
            var metres = new Drawing { Units = Unit() }.MetresPerUnit;
            size.Text = FormattableString.Invariant($"Size: {(max.X - min.X) * metres:0.##} × {(max.Y - min.Y) * metres:0.##} m");
        }
        units.SelectionChanged += (_, _) =>
        {
            Measure();
        };
        Measure();
        page.Children.Add(units);
        page.Children.Add(note);
        page.Children.Add(size);

        // Layers with names say what is on them, so they are matched before anything comes in.
        const string leave = "Leave as sketch";
        var choices = LayerMap.Standard.Where(l => l.Name != "0" && !Disciplines.Sketch(l.Name)).Select(l => l.Name).Prepend(leave).ToArray();
        var boxes = new List<(string Layer, ComboBox Box)>();
        var layers = new StackPanel { Spacing = 4 };
        foreach (var layer in loaded.Drawing.Entities.GroupBy(e => e.Layer, StringComparer.OrdinalIgnoreCase)
                     .Where(g => g.Key != "0").OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new() { Width = new(152) });
            var label = new TextBlock { Text = $"{layer.Key} ({layer.Count()})", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            ToolTipService.SetToolTip(label, label.Text);
            var standard = LayerMap.IsStandard(layer.Key) ? LayerMap.Standard.First(l => l.Name.Equals(layer.Key, StringComparison.OrdinalIgnoreCase)).Name : LayerMap.Suggest(layer.Key);
            var box = new ComboBox { ItemsSource = choices, SelectedItem = standard is not null && choices.Contains(standard) ? standard : leave, HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(box, $"Standard layer for {layer.Key}");
            Grid.SetColumn(box, 1);
            row.Children.Add(label);
            row.Children.Add(box);
            layers.Children.Add(row);
            boxes.Add((layer.Key, box));
        }
        if (boxes.Count > 0)
        {
            page.Children.Add(new TextBlock { Text = "Layers of the file, and where they go", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            page.Children.Add(new ScrollViewer { Content = layers, MaxHeight = 240, Padding = new(0, 0, 12, 0) });
        }

        var asBlock = new CheckBox { Content = "Import as one block" };
        var block = new TextBox { Header = "Block name", Text = Path.GetFileNameWithoutExtension(name), Width = 320, HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = false, IsSpellCheckEnabled = false };
        AutomationProperties.SetName(block, "Block name");
        asBlock.Click += (_, _) =>
        {
            block.IsEnabled = asBlock.IsChecked == true;
            foreach (var (_, box) in boxes) box.IsEnabled = asBlock.IsChecked != true;
        };
        page.Children.Add(asBlock);
        page.Children.Add(block);
        var window = new ContentDialog
        {
            Title = $"Import {name}", Content = new ScrollViewer { Content = page }, PrimaryButtonText = "Import", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = root.XamlRoot, RequestedTheme = ElementTheme.Light
        };
        if (await window.ShowAsync() != ContentDialogResult.Primary) return null;
        var map = boxes.Where(b => b.Box.SelectedItem is string to && to != leave).ToDictionary(b => b.Layer, b => (string)b.Box.SelectedItem, StringComparer.OrdinalIgnoreCase);
        return new(Unit(), Unit() is "in" or "ft", asBlock.IsChecked == true ? block.Text : null, map);
    }
}
