using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace Arto.Cad;

internal sealed partial class DraftWorkspace
{
    /// <summary>Which AI the command bar uses, and how another AI app is connected to the open drawing.</summary>
    private async Task SetUpAgent()
    {
        if (dialog) return;
        var settings = AgentSettings.Load();
        var known = AiAgents.Known(settings.Command, settings.Arguments);
        // One set up by hand in agent.json is kept as a choice of its own.
        var choices = AiAgents.All.Select(a => (a.Name, Settings: settings with { Command = a.Command, Arguments = a.Arguments }, a.Install)).ToList();
        if (known is null) choices.Add(($"Your own ({settings.Command})", settings, $"The program set in {AgentSettings.File}"));

        var on = new ToggleSwitch { Header = "AI in the command bar", OnContent = "On", OffContent = "Off", IsOn = settings.Enabled };
        var which = new ComboBox { Header = "AI", MinWidth = 280, ItemsSource = choices.Select(c => c.Name).ToList() };
        var found = new TextBlock { TextWrapping = TextWrapping.Wrap };
        which.SelectionChanged += (_, _) =>
        {
            var choice = choices[which.SelectedIndex];
            found.Text = choice.Settings.Resolve() is { } program ? $"Found on this PC: {program}"
                : $"Not found on this PC. It needs {choice.Install}.";
        };
        which.SelectedIndex = known is null ? choices.Count - 1 : AiAgents.All.ToList().IndexOf(known);

        var app = new ComboBox { Header = "App", MinWidth = 280, ItemsSource = AiAgents.Clients.Select(c => c.Name).ToList() };
        var where = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        var setup = new TextBox { AcceptsReturn = true, IsReadOnly = true, IsSpellCheckEnabled = false, TextWrapping = TextWrapping.NoWrap };
        AutomationProperties.SetName(setup, "Setup text");
        var copy = new Button { Content = "Copy", Height = 24, MinHeight = 24, Padding = new(8, 0, 8, 0) };
        app.SelectionChanged += (_, _) =>
        {
            var client = AiAgents.Clients[app.SelectedIndex];
            where.Text = client.InFile ? $"{client.Where}. If the file holds other settings, add this to them and keep the rest." : $"{client.Where}.";
            setup.Text = client.Text(Environment.ProcessPath!);
            copy.Content = "Copy";
        };
        app.SelectedIndex = 0;
        copy.Click += (_, _) =>
        {
            var package = new DataPackage();
            package.SetText(setup.Text);
            try { Clipboard.SetContent(package); copy.Content = "Copied"; }
            catch (System.Runtime.InteropServices.COMException) { copy.Content = "Windows did not take the copy"; }
        };

        var panel = new StackPanel { Spacing = 8, MinWidth = 440 };
        foreach (var part in new UIElement[]
        {
            on, which, found,
            new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Text = "What you ask, what you attach and what the AI reads from the drawing go to that AI's online service. " +
                    "Commands and drawing work without it."
            },
            new TextBlock { Text = "Connect another AI app to the open drawing", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Margin = new(0, 8, 0, 0) },
            app, where, setup, copy
        }) panel.Children.Add(part);

        dialog = true;
        try
        {
            var answer = await new ContentDialog
            {
                Title = "AI agent", PrimaryButtonText = "Save", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
                XamlRoot = root.XamlRoot, RequestedTheme = ElementTheme.Light, Content = new ScrollViewer { Content = panel }
            }.ShowAsync();
            if (answer != ContentDialogResult.Primary) return;
            var chosen = choices[which.SelectedIndex].Settings with { Enabled = on.IsOn };
            chosen.Save();
            session.Say(chosen.Enabled ? $"AI on: {chosen.Name}. Start a line with / to ask it." : "AI off.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { session.Problem(exception.Message); }
        finally
        {
            dialog = false;
            Refresh();
            input.Focus(FocusState.Programmatic);
        }
    }
}
