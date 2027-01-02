using Arto.Cad;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Cad;

/// <summary>The notes and legends kept with the drawing, apart from the plan.</summary>
sealed partial class DraftWorkspace
{
    private async Task NotesWindow()
    {
        if (dialog) return;
        var list = new ListView { Width = 200, Height = 320, SelectionMode = ListViewSelectionMode.Single };
        AutomationProperties.SetName(list, "Notes");
        var title = new TextBox { Header = "Note title", MaxLength = Notes.TitleLength, IsSpellCheckEnabled = false };
        AutomationProperties.SetName(title, "Note title");
        var body = new TextBox { Header = "Note", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 260, MaxLength = Notes.BodyLength };
        AutomationProperties.SetName(body, "Note");
        ScrollViewer.SetVerticalScrollBarVisibility(body, ScrollBarVisibility.Auto);
        var said = new TextBlock { TextWrapping = TextWrapping.Wrap };
        // The note being written, by the title it was read with; null for a new one.
        string? shown = null;
        var filling = false;

        void Fill(string? choose)
        {
            filling = true;
            var titles = Notes.All(session.Drawing).Select(n => n.Title).ToList();
            list.ItemsSource = titles;
            list.SelectedIndex = choose is null ? -1 : titles.FindIndex(t => t.Equals(choose, StringComparison.OrdinalIgnoreCase));
            filling = false;
        }
        void Show(string? name)
        {
            var note = name is null ? null : Notes.Find(session.Drawing, name);
            (shown, title.Text, body.Text) = (note?.Title, note?.Title ?? "", note?.Body.Replace("\n", "\r") ?? "");
        }
        // Keeps what is written, when it differs from what was there. False when it cannot be kept.
        bool Keep()
        {
            var note = new Note(title.Text.Trim(), body.Text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd());
            if (shown is null && note.Title.Length == 0 && note.Body.Length == 0) return true;
            if (shown is not null && Notes.Find(session.Drawing, shown) == note) return true;
            try
            {
                session.Change(drawing => Notes.Keep(drawing, note, shown));
                shown = note.Title;
                said.Text = "";
                return true;
            }
            catch (ArgumentException exception)
            {
                said.Text = exception.Message;
                return false;
            }
        }

        list.SelectionChanged += (_, _) =>
        {
            if (filling || list.SelectedItem is not string chosen) return;
            if (!Keep()) { Fill(shown); return; }
            Fill(chosen);
            Show(chosen);
        };
        Button Action(string text, Action run)
        {
            var button = new Button { Content = text, Height = 24, MinHeight = 24, Padding = new(8, 0, 8, 0) };
            AutomationProperties.SetName(button, text);
            button.Click += (_, _) => run();
            return button;
        }
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        actions.Children.Add(Action("New note", () =>
        {
            if (!Keep()) return;
            Fill(null);
            Show(null);
            title.Focus(FocusState.Programmatic);
        }));
        actions.Children.Add(Action("Save note", () => { if (Keep()) Fill(shown); }));
        actions.Children.Add(Action("Delete note", () =>
        {
            if (shown is { } gone) session.Change(drawing => Notes.Delete(drawing, gone));
            Fill(null);
            Show(null);
        }));
        foreach (var (text, prefix, name) in new[] { ("Electrical legend", "E-", "Electrical legend"), ("Plumbing legend", "P-", "Plumbing legend") })
            actions.Children.Add(Action(text, () =>
            {
                if (!Keep()) return;
                var rows = Notes.Legend(session.Drawing, prefix);
                if (rows.Length == 0) { said.Text = "No such symbols are placed yet."; return; }
                session.Change(drawing => Notes.Keep(drawing, new(name, rows)));
                Fill(name);
                Show(name);
            }));

        var writing = new StackPanel { Spacing = 8, Width = 400 };
        writing.Children.Add(title);
        writing.Children.Add(body);
        var columns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        columns.Children.Add(list);
        columns.Children.Add(writing);
        var page = new StackPanel { Spacing = 8 };
        foreach (var child in new UIElement[] { columns, actions, said }) page.Children.Add(child);
        var window = new ContentDialog
        {
            Title = TextSizes.TitleText("Notes and legends"), Content = page, CloseButtonText = "Done",
            XamlRoot = root.XamlRoot, RequestedTheme = ElementTheme.Light
        };
        window.Resources["ContentDialogMaxWidth"] = 680.0;
        window.Closing += (_, args) => { if (!Keep()) args.Cancel = true; };
        var first = Notes.All(session.Drawing).FirstOrDefault()?.Title;
        Fill(first);
        Show(first);
        dialog = true;
        try { await window.ShowAsync(); }
        finally { dialog = false; }
        Refresh();
    }
}
