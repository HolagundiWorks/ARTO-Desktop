using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Pickers;

namespace Arto.Cad;

internal sealed partial class DraftWorkspace
{
    private static readonly string LogoFile = Path.Combine(AgentSettings.Folder, "logo.png");

    /// <summary>
    /// The window for the details that go on the title plate, a step each for the project, the drawing and the firm.
    /// Details already entered open read only, with Edit to change them.
    /// </summary>
    private async void ProjectDetails(string start)
    {
        if (dialog) return;
        dialog = true;
        try
        {
            // The firm's details fill in by themselves, so they alone do not make the window read only.
            // Opened from the level tabs, it is to name or add levels.
            var editing = start == "Levels" || session.Drawing.Levels.Count == 0
                && !Project.Fields.Any(f => f.Group != "Firm" && Project.Get(session.Drawing, f.Key).Length > 0);
            var boxes = new List<(TextBox Box, ProjectField Field)>();
            // Metric or imperial is chosen once: after that, or once something is drawn, the switch is fixed.
            var locked = Cad.Project.SystemLocked(session.Drawing);
            var system = new ToggleSwitch
            {
                OffContent = "Metric", OnContent = "Imperial (feet and inches)", IsOn = session.Drawing.Imperial,
                IsEnabled = editing && !locked, MinWidth = 0
            };
            AutomationProperties.SetName(system, "Imperial units");
            var steps = new List<(string Title, StackPanel Page)>();
            foreach (var group in Project.Fields.GroupBy(f => f.Group))
            {
                var page = new StackPanel { Spacing = 4 };
                foreach (var field in group)
                {
                    if (field.Key == Cad.Project.System)
                    {
                        page.Children.Add(Row("Units", system));
                        continue;
                    }
                    var box = new TextBox
                    {
                        Text = Project.Get(session.Drawing, field.Key), IsReadOnly = !editing,
                        IsSpellCheckEnabled = false, MaxLength = Project.MaxLength
                    };
                    AutomationProperties.SetName(box, field.Label);
                    page.Children.Add(Row(field.Label, box));
                    boxes.Add((box, field));
                }
                steps.Add((group.Key, page));
            }

            // The logo, on the firm's step. A choice is kept only when the window is saved.
            byte[]? logo = File.Exists(LogoFile) ? await File.ReadAllBytesAsync(LogoFile) : null;
            var logoChanged = false;
            var picture = new Image { Height = 48, MaxWidth = 160, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(picture, "Firm logo");
            var choose = new Button { Content = "Choose logo…", IsEnabled = editing };
            var remove = new Button { Content = "Remove", IsEnabled = editing && logo is not null };
            var problem = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            async Task Preview()
            {
                picture.Visibility = logo is null ? Visibility.Collapsed : Visibility.Visible;
                if (logo is null) return;
                var image = new BitmapImage();
                using var stream = new MemoryStream(logo);
                await image.SetSourceAsync(stream.AsRandomAccessStream());
                picture.Source = image;
            }
            choose.Click += async (_, _) =>
            {
                var picker = Owned(new FileOpenPicker());
                foreach (var type in new[] { ".png", ".jpg", ".jpeg" }) picker.FileTypeFilter.Add(type);
                if (await picker.PickSingleFileAsync() is not { } file) return;
                problem.Visibility = Visibility.Collapsed;
                try
                {
                    logo = Cad.Project.Logo(file.Path);
                    logoChanged = true;
                    remove.IsEnabled = true;
                    await Preview();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    problem.Text = exception.Message;
                    problem.Visibility = Visibility.Visible;
                }
            };
            remove.Click += async (_, _) =>
            {
                logo = null;
                logoChanged = true;
                remove.IsEnabled = false;
                await Preview();
            };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            buttons.Children.Add(choose);
            buttons.Children.Add(remove);
            var block = new StackPanel { Spacing = 4 };
            block.Children.Add(picture);
            block.Children.Add(buttons);
            block.Children.Add(problem);
            steps[^1].Page.Children.Add(Row("Logo", block));
            await Preview();

            var levels = new LevelRows(session, editing);
            steps.Add(("Levels", levels.Page));
            var heading = TextSizes.SectionText("");
            heading.VerticalAlignment = VerticalAlignment.Center;
            var previous = new Button { Content = "Previous" };
            var next = new Button { Content = "Next" };
            var move = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
            move.Children.Add(previous);
            move.Children.Add(next);
            var bar = new Grid();
            bar.Children.Add(heading);
            bar.Children.Add(move);
            // Room for the longest step, so the window does not change size from step to step.
            var pages = new Grid { MinHeight = 280 };
            foreach (var (_, page) in steps) pages.Children.Add(page);
            var step = 0;
            void Show(int to)
            {
                step = Math.Clamp(to, 0, steps.Count - 1);
                for (var i = 0; i < steps.Count; i++)
                    steps[i].Page.Visibility = i == step ? Visibility.Visible : Visibility.Collapsed;
                heading.Text = $"{steps[step].Title} · step {step + 1} of {steps.Count}";
                previous.IsEnabled = step > 0;
                next.IsEnabled = step < steps.Count - 1;
            }
            previous.Click += (_, _) => Show(step - 1);
            next.Click += (_, _) => Show(step + 1);
            Show(Math.Max(0, steps.FindIndex(s => s.Title == start)));

            var content = new StackPanel { Spacing = 8, Width = 420 };
            content.Children.Add(bar);
            content.Children.Add(pages);
            var wrong = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            content.Children.Add(wrong);
            var window = new ContentDialog
            {
                Title = TextSizes.TitleText("Project details"), PrimaryButtonText = editing ? "Save" : "Edit",
                CloseButtonText = editing ? "Cancel" : "Close", DefaultButton = ContentDialogButton.Primary,
                XamlRoot = root.XamlRoot, RequestedTheme = ElementTheme.Light,
                Content = new ScrollViewer { Content = content, FontSize = TextSizes.Body }
            };
            window.PrimaryButtonClick += (_, args) =>
            {
                if (editing)
                {
                    // The window stays up while the levels cannot be taken as entered.
                    if (levels.Problem() is { } message)
                    {
                        args.Cancel = true;
                        wrong.Text = message;
                        wrong.Visibility = Visibility.Visible;
                    }
                    return;
                }
                // Edit opens the boxes and leaves the window up.
                args.Cancel = true;
                editing = true;
                foreach (var (box, _) in boxes) box.IsReadOnly = false;
                system.IsEnabled = !locked;
                choose.IsEnabled = true;
                remove.IsEnabled = logo is not null;
                levels.Edit();
                window.PrimaryButtonText = "Save";
                window.CloseButtonText = "Cancel";
            };
            if (await window.ShowAsync() != ContentDialogResult.Primary) return;

            var changed = boxes.Where(b => b.Box.Text.Trim() != Project.Get(session.Drawing, b.Field.Key)).ToList();
            // One step to undo.
            var entries = levels.Changed();
            var chosenSystem = !locked && editing ? system.IsOn ? "imperial" : "metric" : null;
            if (changed.Count > 0 || entries is not null || chosenSystem is not null)
                session.Change(drawing =>
                {
                    if (chosenSystem is not null) Project.Set(drawing, Cad.Project.System, chosenSystem);
                    foreach (var (box, field) in changed) Project.Set(drawing, field.Key, box.Text);
                    if (entries is not null) Levels.Apply(drawing, entries);
                });
            if (entries is not null) canvas.Fit();
            if (changed.Any(b => b.Field.Group == "Firm")) KeepFirm();
            if (!logoChanged) return;
            if (logo is null) File.Delete(LogoFile);
            else
            {
                Directory.CreateDirectory(AgentSettings.Folder);
                await File.WriteAllBytesAsync(LogoFile, logo);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            session.Say($"Project details: {exception.Message}");
            Refresh();
        }
        finally { dialog = false; }

        static Grid Row(string label, FrameworkElement value)
        {
            var row = new Grid { ColumnSpacing = 12, MinHeight = 24 };
            row.ColumnDefinitions.Add(new() { Width = new(112) });
            row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            return row;
        }
    }
}
