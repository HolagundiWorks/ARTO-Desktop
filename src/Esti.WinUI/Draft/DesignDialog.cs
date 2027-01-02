using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using SkiaSharp;

namespace Arto.Cad;

/// <summary>The sizes of a staircase, lift, escalator or balustrade, with a picture of what they come to.</summary>
internal static class DesignDialog
{
    private const int PictureWidth = 460, PictureHeight = 400;

    /// <returns>The sizes, or nothing when the form was closed.</returns>
    public static async Task<(Answers Answers, bool Fit)?> Show(Session session, Answers start, bool change, SKTypeface? font, XamlRoot root)
    {
        var (design, drawing) = (start.Design, session.Drawing);
        var answers = start.Copy();
        var boxes = new List<(Input Input, Control Box)>();
        var summary = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var remarks = TextSizes.LabelText("");
        var picture = new Image { Width = PictureWidth, Height = PictureHeight };
        AutomationProperties.SetName(picture, "Preview");
        var filling = false;

        // What is typed, or the reason it cannot be drawn.
        (Answers? Read, string Problem) Read()
        {
            var read = new Answers(design, start.Imperial);
            try
            {
                foreach (var (input, box) in boxes)
                {
                    if (box is ComboBox choice) read.Set(input.Key, (string)choice.SelectedItem);
                    else
                    {
                        var text = ((TextBox)box).Text.Trim();
                        if (input.Text) read.Set(input.Key, text.Length > 0 ? text : design.FreeMark(drawing));
                        else if (input.Plain) read.Set(input.Key, double.TryParse(text, System.Globalization.CultureInfo.CurrentCulture, out var n) ? n
                            : double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out n) ? n : throw new InvalidOperationException($"{input.Label}: give a number."));
                        else read.Set(input.Key, Standards.Read(drawing, text) ?? throw new InvalidOperationException($"{input.Label}: {(text.Length > 0 ? text + " is not a size." : "give a size.")}"));
                    }
                }
                design.Summary(read);
                return (read, "");
            }
            catch (InvalidOperationException problem) { return (null, problem.Message); }
        }

        // The picture is drawn off the interface thread, and an older one never replaces a newer one.
        var turn = 0;
        async void Update()
        {
            if (filling) return;
            var (read, problem) = Read();
            summary.Text = read is null ? problem : design.Summary(read);
            remarks.Text = read is null ? "" : string.Join('\n', design.Remarks(read));
            if (read is null) return;
            foreach (var (input, box) in boxes) box.IsEnabled = design.Uses(read, input.Key);
            var mine = ++turn;
            try
            {
                var from = drawing.Snapshot();
                await Task.Delay(120);
                if (mine != turn) return;
                var bytes = await Task.Run(() => design.Picture(from, read, PictureWidth * 2, PictureHeight * 2, font));
                if (mine != turn) return;
                var image = new BitmapImage();
                using var stream = new MemoryStream(bytes);
                await image.SetSourceAsync(stream.AsRandomAccessStream());
                if (mine == turn) picture.Source = image;
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException) { remarks.Text = exception.Message; }
        }

        var form = new Grid { ColumnSpacing = 12, RowSpacing = 4, Padding = new(0, 0, 12, 0) };
        form.ColumnDefinitions.Add(new() { Width = new(190) });
        form.ColumnDefinitions.Add(new() { Width = new(110) });
        // The mark first, as it names what is made.
        filling = true;
        foreach (var input in design.Inputs.OrderByDescending(i => i.Text))
        {
            var label = new TextBlock { Text = input.Label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            Control control;
            if (input.Choices is { } choices)
            {
                var box = new ComboBox { ItemsSource = choices, SelectedItem = answers[input.Key], MinHeight = 24, Height = 24, MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
                box.SelectionChanged += (_, _) => Update();
                control = box;
            }
            else
            {
                var box = new TextBox { Text = input.Length ? Standards.Show(drawing, answers.Number(input.Key)) : answers[input.Key], MinWidth = 0, IsSpellCheckEnabled = false };
                box.TextChanged += (_, _) => Update();
                control = box;
            }
            AutomationProperties.SetName(control, input.Label);
            form.RowDefinitions.Add(new() { Height = GridLength.Auto });
            Grid.SetRow(label, boxes.Count);
            Grid.SetRow(control, boxes.Count);
            Grid.SetColumn(control, 1);
            form.Children.Add(label);
            form.Children.Add(control);
            boxes.Add((input, control));
        }
        filling = false;

        var side = new StackPanel { Spacing = 8, Width = PictureWidth };
        side.Children.Add(picture);
        side.Children.Add(summary);
        side.Children.Add(remarks);
        var page = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        page.Children.Add(new ScrollViewer { Content = form, MaxHeight = 520 });
        page.Children.Add(side);
        var title = design.Name[..1] + design.Name[1..].ToLowerInvariant();
        var window = new ContentDialog
        {
            Title = TextSizes.TitleText($"{title} ({(drawing.Imperial ? "feet and inches" : "sizes in mm")})"), Content = page,
            PrimaryButtonText = change ? "Draw again" : "Place", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
            SecondaryButtonText = !change && design is StairDesign ? "Fit to area" : "",
            XamlRoot = root, RequestedTheme = ElementTheme.Light
        };
        window.Resources["ContentDialogMaxWidth"] = 900.0;
        void Accept(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
            // A mistake keeps the form open with what was typed.
            if (Read() is { Read: { } read }) answers = read;
            else args.Cancel = true;
        }
        window.PrimaryButtonClick += Accept;
        window.SecondaryButtonClick += Accept;
        Update();
        var action = await window.ShowAsync();
        return action == ContentDialogResult.None ? null : (answers, action == ContentDialogResult.Secondary);
    }
}
