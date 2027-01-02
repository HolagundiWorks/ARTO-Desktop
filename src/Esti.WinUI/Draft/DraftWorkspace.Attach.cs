using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Arto.Cad;

/// <summary>Text files and images given to the AI from the command bar: picked, pasted or dropped on the drawing.</summary>
internal sealed partial class DraftWorkspace
{
    private readonly Attachments attachments = new();
    private readonly StackPanel attachedNames = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly ScrollViewer attachedRow = new()
    {
        HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Visibility = Visibility.Collapsed
    };

    private Button AttachButton()
    {
        attachedRow.Content = attachedNames;
        var button = new Button { Content = Icons.Get("attachment"), Height = 24, MinWidth = 0, Padding = new(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, "Attach text or images for the AI");
        ToolTipService.SetToolTip(button, "Attach text or images for the AI (ATTACH)");
        // Beside a running command, not in place of it: attaching does not touch the drawing.
        button.Click += async (_, _) => { if (!DialogOpen()) await PickAttachments(); };
        return button;
    }

    private async Task PickAttachments()
    {
        var picker = Owned(new FileOpenPicker());
        foreach (var type in Attachments.TextTypes.Concat(Attachments.ImageTypes)) picker.FileTypeFilter.Add(type);
        await Attach(await picker.PickMultipleFilesAsync());
    }

    private async Task Attach(IEnumerable<IStorageItem> files)
    {
        foreach (var item in files)
        {
            if (item is not StorageFile file) { session.Say($"{item.Name} is a folder. Attach the files in it."); continue; }
            await Attach(file.Name, async () =>
            {
                // Looked at before it is opened, so that a huge file is not read to be refused.
                if (!Attachments.Takes(file.Name)) return [];
                if ((await file.GetBasicPropertiesAsync()).Size > (ulong)Attachments.LargestFile)
                    throw new ArgumentException($"{file.Name} is over {Attachments.LargestFile / 1_000_000} MB.");
                using var stream = await file.OpenStreamForReadAsync();
                return await Whole(stream);
            });
        }
        ShowAttached();
        input.Focus(FocusState.Programmatic);
    }

    private async Task Attach(string name, Func<Task<byte[]>> content)
    {
        try
        {
            var bytes = await content();
            var added = attachments.Add(await Task.Run(() => Attachments.Read(name, bytes)));
            session.Say($"Attached {added.Name} for the AI. Start a line with / to say what to do with it.");
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException
            or System.Runtime.InteropServices.COMException)
        {
            session.Problem(exception is ArgumentException ? exception.Message : $"Could not read {name}. {exception.Message}");
        }
    }

    private static async Task<byte[]> Whole(Stream stream)
    {
        using var held = new MemoryStream();
        await stream.CopyToAsync(held);
        return held.ToArray();
    }

    private void Detach()
    {
        session.Say(attachments.Items.Count == 0 ? "Nothing is attached." : "Removed what was attached.");
        attachments.Clear();
        ShowAttached();
    }

    /// <summary>One small button for each file; pressing it takes the file away.</summary>
    private void ShowAttached()
    {
        attachedNames.Children.Clear();
        foreach (var item in attachments.Items)
        {
            var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            words.Children.Add(new TextBlock { Text = item.Name, MaxWidth = 200, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            words.Children.Add(Icons.Get("close"));
            var chip = new Button { Content = words, Height = 24, MinWidth = 0, Padding = new(8, 0, 4, 0) };
            AutomationProperties.SetName(chip, $"Remove {item.Name}");
            ToolTipService.SetToolTip(chip, $"{item.Name}, {item.Size}. Press to remove.");
            chip.Click += (_, _) => { attachments.Remove(item); ShowAttached(); input.Focus(FocusState.Programmatic); };
            attachedNames.Children.Add(chip);
        }
        attachedRow.Visibility = attachments.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Refresh();
    }

    /// <summary>Takes files or a picture that Windows holds. False when it holds words, which are typed as usual.</summary>
    private bool PasteAttachments()
    {
        try
        {
            var held = Clipboard.GetContent();
            if (held.Contains(StandardDataFormats.StorageItems)) { _ = Received(held); return true; }
            // A word processor offers a picture of the words it copies.
            if (held.Contains(StandardDataFormats.Text) || !held.Contains(StandardDataFormats.Bitmap)) return false;
            _ = Received(held);
            return true;
        }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { return false; }
    }

    private async Task Received(DataPackageView held)
    {
        try
        {
            if (held.Contains(StandardDataFormats.StorageItems)) { await Attach(await held.GetStorageItemsAsync()); return; }
            var picture = await held.GetBitmapAsync();
            await Attach("Pasted image.png", async () =>
            {
                using var source = await picture.OpenReadAsync();
                using var stream = source.AsStreamForRead();
                return await Whole(stream);
            });
            ShowAttached();
        }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            session.Problem($"Windows did not hand over what was pasted or dropped. {exception.Message}");
            Refresh();
        }
    }

    private void StartDrop(UIElement over)
    {
        over.AllowDrop = true;
        over.DragOver += (_, args) =>
        {
            if (!args.DataView.Contains(StandardDataFormats.StorageItems)) return;
            args.AcceptedOperation = DataPackageOperation.Copy;
            args.DragUIOverride.Caption = "Attach for the AI";
        };
        over.Drop += async (_, args) =>
        {
            if (!args.DataView.Contains(StandardDataFormats.StorageItems)) return;
            var deferral = args.GetDeferral();
            try { await Received(args.DataView); }
            finally { deferral.Complete(); }
        };
    }
}
