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
            session.Problem($"The company logo could not be read. {exception.Message}");
            return null;
        }
    }

    /// <summary>
    /// The window for the details that go on the title plate. Those of the project, client and company are the project's,
    /// shown here and changed on the project's pages; only the drawing's own are changed here.
    /// </summary>
    private async void ProjectDetails()
    {
        if (dialog) return;
        dialog = true;
        try
        {
            var editing = !Project.Fields.Any(f => f.Group == "Drawing" && Project.Get(session.Drawing, f.Key).Length > 0);
            var boxes = new List<(TextBox Box, ProjectField Field)>();
            var steps = new List<(string Title, StackPanel Page)>();
            foreach (var group in Project.Fields.GroupBy(f => f.Group == "Firm" ? "Company" : f.Group).OrderBy(g => g.Key != "Drawing"))
            {
                var page = new StackPanel { Spacing = 4 };
                var shown = group.Key != "Drawing";
                if (shown)
                    page.Children.Add(new TextBlock
                    {
                        Text = group.Key == "Company" ? "From ARTO Office → Company." : "From Project details.",
                        TextWrapping = TextWrapping.Wrap
                    });
                foreach (var field in group)
                {
                    if (field.Key == Cad.Project.System)
                    {
                        page.Children.Add(Row("Units", new TextBlock
                        {
                            Text = session.Drawing.Imperial ? "Imperial (feet and inches)" : "Metric", VerticalAlignment = VerticalAlignment.Center
                        }));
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

            var heading = TextSizes.SectionText("");
            heading.VerticalAlignment = VerticalAlignment.Center;
            var previous = new Button { Content = "Previous", Height = 24, MinHeight = 24, Padding = new(8, 0, 8, 0) };
            var next = new Button { Content = "Next", Height = 24, MinHeight = 24, Padding = new(8, 0, 8, 0) };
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
            Show(Math.Max(0, steps.FindIndex(s => s.Title == "Drawing")));

            var content = new StackPanel { Spacing = 8, Width = 420 };
            content.Children.Add(bar);
            content.Children.Add(pages);
            var window = new ContentDialog
            {
                Title = TextSizes.TitleText("Title block details"), PrimaryButtonText = editing ? "Save" : "Edit",
                CloseButtonText = editing ? "Cancel" : "Close", SecondaryButtonText = "Change project details…", DefaultButton = ContentDialogButton.Primary,
                XamlRoot = root.XamlRoot, RequestedTheme = ElementTheme.Light,
                Content = new ScrollViewer { Content = content, FontSize = TextSizes.Body }
            };
            window.PrimaryButtonClick += (_, args) =>
            {
                if (editing) return;
                // Edit opens the boxes and leaves the window up.
                args.Cancel = true;
                editing = true;
                foreach (var (box, _) in boxes) box.IsReadOnly = false;
                window.PrimaryButtonText = "Save";
                window.CloseButtonText = "Cancel";
            };
            var answer = await window.ShowAsync();
            if (answer == ContentDialogResult.Secondary)
            {
                // The way to the project's page saves the drawing, which an open window would hold up.
                dialog = false;
                editProject("details");
                return;
            }
            if (answer != ContentDialogResult.Primary) return;

            var changed = boxes.Where(b => b.Box.Text.Trim() != Project.Get(session.Drawing, b.Field.Key)).ToList();
            // One step to undo.
            if (changed.Count > 0)
                session.Change(drawing =>
                {
                    foreach (var (box, field) in changed) Project.Set(drawing, field.Key, box.Text);
                });
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            session.Problem($"Project details: {exception.Message}");
            Refresh();
        }
        finally { dialog = false; }

        static Grid Row(string label, FrameworkElement value)
        {
            var row = new Grid { ColumnSpacing = 8, MinHeight = 24 };
            row.ColumnDefinitions.Add(new() { Width = new(112) });
            row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            return row;
        }
    }
}
