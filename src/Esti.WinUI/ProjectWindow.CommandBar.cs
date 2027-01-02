using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Esti.WinUI;

/// <summary>The command bar under the workspace, and the side pane that floats over the page.</summary>
public sealed partial class ProjectWindow
{
    private sealed record TypedCommand(string Label, Action Run);

    private void BuildCommandBar()
    {
        var search = new KeyboardAccelerator { Key = VirtualKey.K, Modifiers = VirtualKeyModifiers.Control };
        search.Invoked += (_, args) =>
        {
            if (dialogOpen || MenuHost.Visibility != Visibility.Visible) return;
            args.Handled = true;
            CommandBox.Focus(FocusState.Keyboard);
        };
        ShellRoot.KeyboardAccelerators.Add(search);
        // In line with the strip of Drafting, which has the frame of the drawing outside it.
        sidebar.Margin = new Thickness(5, 0, 0, 0);
        MenuHost.Children.Add(sidebar);
    }

    // Every page and command of every menu that may be used now, as "Menu: name".
    private List<TypedCommand> TypedCommands()
    {
        return [.. PaneMenus.Where(menu => menu != "Administration" || CanAdminister)
            .SelectMany(menu => Lines(Entries(menu)).Where(entry => entry.Available).Select(entry => new TypedCommand($"{menu}: {entry.Text}", entry.Run!)))];

        static IEnumerable<MenuEntry> Lines(IEnumerable<MenuEntry> entries) =>
            entries.SelectMany(entry => entry.Items is { } items ? Lines(items) : [entry]);
    }

    // Commands whose words all start or stand somewhere in the label.
    private IEnumerable<TypedCommand> Matching(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? [] : TypedCommands().Where(c => words.All(w => c.Label.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
    }

    private void SuggestCommands(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            sender.ItemsSource = Matching(sender.Text).Select(c => c.Label).ToList();
    }

    private void RunTypedCommand(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (dialogOpen || busy) return;
        var text = args.ChosenSuggestion as string ?? args.QueryText;
        var matches = Matching(text).ToList();
        var command = matches.FirstOrDefault(c => c.Label == text) ?? matches.FirstOrDefault();
        if (command is null) return;
        sender.Text = "";
        sender.ItemsSource = null;
        command.Run();
    }
}
