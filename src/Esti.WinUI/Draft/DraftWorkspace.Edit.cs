using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace Arto.Cad;

internal sealed partial class DraftWorkspace
{
    private const string ClipFormat = "ArtoCad.Dxf";

    // Whether what Windows holds was copied from a drawing; if not, Ctrl+V types its text as usual.
    private bool clipHeld;

    private void StartClipboard()
    {
        session.Copied += text =>
        {
            var package = new DataPackage();
            package.SetData(ClipFormat, text);
            try
            {
                Clipboard.SetContent(package);
                Clipboard.Flush();
                clipHeld = true;
            }
            catch (System.Runtime.InteropServices.COMException) { session.Problem("Windows did not take the copy; it can be pasted in this window."); clipHeld = true; }
        };
        clipboardWatch = async (_, _) => await ReadClipboard();
        owner.Activated += clipboardWatch;
    }

    // Another ARTO Draft window may have copied something.
    private async Task ReadClipboard()
    {
        try
        {
            var held = Clipboard.GetContent();
            clipHeld = held.Contains(ClipFormat);
            if (clipHeld && await held.GetDataAsync(ClipFormat) is string text) session.Clipboard = text;
        }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
    }

    /// <summary>An item of the Edit menu. The selection stays for the command to take.</summary>
    internal void EditCommand(string command)
    {
        if (session.Busy) session.Cancel();
        session.Submit(command);
        input.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
    }

    /// <summary>Ctrl with C, X, V or A. False leaves the key to the text box it was typed in.</summary>
    private bool ClipboardKey(VirtualKey key)
    {
        var focused = FocusManager.GetFocusedElement(root.XamlRoot);
        if (focused is TextBox box && box != input || input.SelectionLength > 0) return false;
        switch (key)
        {
            case VirtualKey.C: EditCommand("COPYCLIP"); return true;
            case VirtualKey.X: EditCommand("CUTCLIP"); return true;
            case VirtualKey.V when clipHeld: EditCommand("PASTECLIP"); return true;
            case VirtualKey.V when PasteAttachments(): return true;
            case VirtualKey.A when input.Text.Length == 0: session.SelectAll(); return true;
            default: return false;
        }
    }
}
