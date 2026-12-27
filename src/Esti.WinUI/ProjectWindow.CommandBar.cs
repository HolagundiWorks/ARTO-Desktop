using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Esti.WinUI;

/// <summary>The command bar under the workspace, and the side pane that floats over it as ARTO Draft's panes do.</summary>
public sealed partial class ProjectWindow
{
    private sealed record TypedCommand(string Label, Action Run, Func<bool>? Enabled);

    private void BuildCommandBar()
    {
        var search = new KeyboardAccelerator { Key = VirtualKey.K, Modifiers = VirtualKeyModifiers.Control };
        search.Invoked += (_, args) =>
        {
            if (dialogOpen || Sidebar.Visibility != Visibility.Visible) return;
            args.Handled = true;
            CommandBox.Focus(FocusState.Keyboard);
        };
        ShellRoot.KeyboardAccelerators.Add(search);
        FloatSidePane();
    }

    // The pane opens while the pointer is on its strip of icons and folds by itself once the pointer has left it.
    private void FloatSidePane()
    {
        var closing = DispatcherQueue.CreateTimer();
        closing.Interval = TimeSpan.FromMilliseconds(400);
        closing.IsRepeating = false;
        closing.Tick += (_, _) => Sidebar.IsPaneOpen = false;
        ShellRoot.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, args) =>
        {
            var at = args.GetCurrentPoint(Sidebar).Position;
            if (at.Y >= 0 && at.X >= 0 && at.X <= Sidebar.CompactPaneLength)
            {
                closing.Stop();
                Sidebar.IsPaneOpen = true;
            }
            else if (Sidebar.IsPaneOpen && at.X > Sidebar.OpenPaneLength)
            {
                if (!closing.IsRunning) closing.Start();
            }
            else closing.Stop();
        }), true);
    }

    // The project's name and the account have no room on the strip of icons.
    private void ShowPaneEnds(NavigationView sender, object args) => PaneTop.Visibility = AccountBar.Visibility = Visibility.Visible;

    private void HidePaneEnds(NavigationView sender, NavigationViewPaneClosingEventArgs args) =>
        PaneTop.Visibility = AccountBar.Visibility = Visibility.Collapsed;

    // Every page and command of every menu that may be used now, as "Menu: name".
    private List<TypedCommand> TypedCommands()
    {
        // Filling a menu records its commands, so those of the menu on show are put back afterwards.
        var states = menuStates.ToList();
        var commands = menuCommands.ToList();
        var found = new List<TypedCommand>();
        foreach (var menu in ShellMenu.Items.Where(item => item.Visibility == Visibility.Visible).Select(item => (string)item.Tag))
        {
            menuStates.Clear();
            menuCommands.Clear();
            var items = new List<object>();
            Fill(menu, items);
            Add(menu, items);
        }
        menuStates.Clear();
        menuStates.AddRange(states);
        menuCommands.Clear();
        foreach (var (tag, run) in commands) menuCommands[tag] = run;
        return found;

        void Add(string menu, IEnumerable<object> items)
        {
            foreach (var item in items.OfType<NavigationViewItem>())
            {
                if (item.Tag is string tag)
                {
                    var run = menuCommands.TryGetValue(tag, out var command) ? command : () => Go(tag);
                    var enabled = menuStates.FirstOrDefault(state => state.Item == item).Enabled;
                    if (enabled?.Invoke() != false) found.Add(new($"{menu}: {item.Content}", run, enabled));
                }
                Add(menu, item.MenuItems);
            }
        }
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
