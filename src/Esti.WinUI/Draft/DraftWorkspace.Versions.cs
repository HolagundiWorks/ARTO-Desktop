using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Cad;

/// <summary>Version history: save the chosen tabs, see what changed since, and restore or keep the current work.</summary>
sealed partial class DraftWorkspace
{
    private async Task VersionHistory()
    {
        if (dialog) return;
        if (path is null)
        {
            session.Problem("Save the drawing first; its versions are kept beside it.");
            Refresh();
            return;
        }
        var file = path;
        var name = new TextBox { PlaceholderText = "Name, such as Client review" };
        AutomationProperties.SetName(name, "Version name");
        var tabs = Disciplines.Tabs.Select(t => (t.Name, Box: new CheckBox
        {
            Content = t.Title, MinWidth = 160, IsChecked = t.Name == session.Drawing.Tab
        })).ToList();
        var ticks = new Grid { ColumnSpacing = 8 };
        ticks.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        ticks.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        for (var i = 0; i < tabs.Count; i++)
        {
            if (i % 2 == 0) ticks.RowDefinitions.Add(new() { Height = GridLength.Auto });
            Grid.SetRow(tabs[i].Box, i / 2);
            Grid.SetColumn(tabs[i].Box, i % 2);
            ticks.Children.Add(tabs[i].Box);
        }
        var list = new ListView { MaxHeight = 200, SelectionMode = ListViewSelectionMode.Single };
        AutomationProperties.SetName(list, "Saved versions");
        var said = new TextBlock { TextWrapping = TextWrapping.Wrap };
        IReadOnlyList<DrawingVersion> versions = [];
        string Line(DrawingVersion v) => string.Create(CultureInfo.InvariantCulture, $"{v.Saved:dd MMM yyyy HH:mm}")
            + (v.Name.Length > 0 ? $"   {v.Name}" : "")
            + "   " + string.Join(", ", v.Tabs.Select(t => Disciplines.Tabs.FirstOrDefault(d => d.Name == t)?.Title ?? t));
        void Fill()
        {
            versions = Versions.List(file);
            list.ItemsSource = versions.Select(Line).ToList();
            if (versions.Count > 0) list.SelectedIndex = 0;
        }
        var save = new Button { Content = "Save version", Height = 24, MinHeight = 24, Padding = new(8, 0, 8, 0) };
        save.Click += (_, _) =>
        {
            try
            {
                Versions.Save(session.Drawing, file, name.Text, tabs.Where(t => t.Box.IsChecked == true).Select(t => t.Name).ToList(), DateTime.Now);
                name.Text = "";
                said.Text = "Saved.";
                Fill();
            }
            catch (Exception exception) when (VersionFailure(exception)) { said.Text = exception.Message; }
        };
        var page = new StackPanel { Spacing = 8, MinWidth = 420 };
        foreach (var child in new UIElement[] { name, ticks, save, said, list }) page.Children.Add(child);
        var window = new ContentDialog
        {
            Title = TextSizes.TitleText("Version history"), Content = new ScrollViewer { Content = page },
            PrimaryButtonText = "Compare", SecondaryButtonText = "Restore", CloseButtonText = "Keep current",
            DefaultButton = ContentDialogButton.Close, XamlRoot = root.XamlRoot, RequestedTheme = ElementTheme.Light
        };
        ContentDialogResult answer;
        dialog = true;
        try
        {
            Fill();
            answer = await window.ShowAsync();
        }
        finally { dialog = false; }
        if (answer == ContentDialogResult.None || list.SelectedIndex < 0 || list.SelectedIndex >= versions.Count) return;
        var chosen = versions[list.SelectedIndex];
        try
        {
            var version = Versions.Load(chosen.File);
            var difference = Versions.Compare(session.Drawing, version, chosen.Tabs);
            if (difference.Same) session.Say($"Nothing on those tabs has changed since {Line(chosen)}.");
            else if (answer == ContentDialogResult.Primary)
            {
                canvas.Compare(session.Drawing, difference);
                session.Say($"Since {Line(chosen)}: green is new ({difference.Added.Count}), red is gone or was so before ({difference.Removed.Count}). "
                    + "VERSION restores it; Esc keeps the current drawing.");
            }
            else
            {
                // What is there now is kept as a version first, so a restore can itself be taken back.
                Versions.Save(session.Drawing, file, "Before restore", chosen.Tabs, DateTime.Now);
                session.Change(drawing => Versions.Restore(drawing, version, chosen.Tabs));
                canvas.Compare(null, null);
                session.Say($"Restored {Line(chosen)}. U takes it back.");
            }
        }
        catch (Exception exception) when (VersionFailure(exception)) { session.Problem($"That version could not be used. {exception.Message}"); }
        Refresh();
    }

    private static bool VersionFailure(Exception exception) => exception is IOException or UnauthorizedAccessException or InvalidDataException
        or InvalidOperationException or FormatException or ArgumentException;
}
