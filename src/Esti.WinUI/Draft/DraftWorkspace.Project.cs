using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Cad;

internal sealed partial class DraftWorkspace
{
    // Chosen for this PC before the company profile's logo was used; still shown until that has one.
    private static readonly string EarlierLogo = Path.Combine(AgentSettings.Folder, "logo.png");

    private byte[]? Logo()
    {
        try
        {
            return companyLogo() is { } logo ? Cad.Project.Logo(logo) : File.Exists(EarlierLogo) ? File.ReadAllBytes(EarlierLogo) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or FormatException)
        {
            session.Say($"The company logo could not be read. {exception.Message}");
            return null;
        }
    }

    /// <summary>
    /// The window for the details that go on the title plate. Those of the project, client and company are the project's,
    /// shown here and changed in Estimation; the drawing's own, and its levels, are changed here.
    /// </summary>
    private async void ProjectDetails(string start)
    {
        if (dialog) return;
        dialog = true;
        try
        {
            // Opened from the level tabs, it is to name or add levels.
            var editing = start == "Levels" || session.Drawing.Levels.Count == 0
                && !Project.Fields.Any(f => f.Group == "Drawing" && Project.Get(session.Drawing, f.Key).Length > 0);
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
            foreach (var group in Project.Fields.GroupBy(f => f.Group == "Firm" ? "Company" : f.Group).OrderBy(g => g.Key != "Drawing"))
            {
                var page = new StackPanel { Spacing = 4 };
                var shown = group.Key != "Drawing";
                if (shown)
                    page.Children.Add(new TextBlock
                    {
                        Text = group.Key == "Company" ? "From Company → Company profile." : "From Project details.",
                        TextWrapping = TextWrapping.Wrap
                    });
                foreach (var field in group)
                {
                    if (field.Key == Cad.Project.System)
                    {
                        page.Children.Add(Row("Units", system));
                        continue;
                    }
                    if (shown)
                    {
                        var said = Project.Get(session.Drawing, field.Key);
                        page.Children.Add(Row(field.Label, new TextBlock
                        {
                            Text = said.Length > 0 ? said : "Not set", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
                        }));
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
                Title = TextSizes.TitleText("Title block details"), PrimaryButtonText = editing ? "Save" : "Edit",
                CloseButtonText = editing ? "Cancel" : "Close", SecondaryButtonText = "Change project details…", DefaultButton = ContentDialogButton.Primary,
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
                levels.Edit();
                window.PrimaryButtonText = "Save";
                window.CloseButtonText = "Cancel";
            };
            var answer = await window.ShowAsync();
            if (answer == ContentDialogResult.Secondary)
            {
                // The way to Estimation saves the drawing, which an open window would hold up.
                dialog = false;
                editProject();
                return;
            }
            if (answer != ContentDialogResult.Primary) return;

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
