using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Cad;

/// <summary>Opened by a double click on writing.</summary>
internal static class TextDialog
{
    public static async Task Show(Session session, int id, XamlRoot root)
    {
        var fields = TextEdit.Fields(session.Drawing, id);
        if (fields.Count == 0) return;
        var page = new StackPanel { Spacing = 8, Width = 360 };
        var boxes = fields.Select(field =>
        {
            var box = new TextBox { Header = field.Label, Text = field.Value.Replace("\n", "\r"), AcceptsReturn = field.Value.Contains('\n'), IsSpellCheckEnabled = false };
            AutomationProperties.SetName(box, field.Label);
            page.Children.Add(box);
            return (Field: field, Box: box);
        }).ToList();
        var window = new ContentDialog
        {
            Title = "Edit text", Content = page, PrimaryButtonText = "OK", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = root, RequestedTheme = ElementTheme.Light
        };
        if (await window.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            session.Change(drawing =>
            {
                foreach (var (field, box) in boxes)
                {
                    var text = box.Text.ReplaceLineEndings("\n");
                    // Fields are read again, since a changed symbol is another block.
                    if (text != field.Value) TextEdit.Fields(drawing, id).First(f => f.Label == field.Label).Set!(drawing, text);
                }
            });
        }
        catch (InvalidOperationException exception) { session.Problem(exception.Message); }
    }
}
