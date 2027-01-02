using System.Globalization;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using SkiaSharp;
using Windows.Storage.Pickers;
using Windows.System;

namespace Arto.Cad;

/// <summary>The whole app: a menu bar, model space with the history and command bar floating on it, and one line of status. No tool bars.</summary>
internal sealed partial class DraftWorkspace
{
    private readonly Session session = new(Drawing.New()) { MaterialHatch = true };
    private readonly DrawingCanvas canvas;
    private readonly Agent agent;
    private readonly LeftPane leftPane;
    private readonly Settings settingsBar;
    private readonly RightPane rightPane;
    private AutoPane leftHost = null!, rightHost = null!;
    private string selected = "";
    private readonly Grid root = new();
    private readonly TextBlock history = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
    private readonly ScrollViewer historyScroll = new();
    private readonly TextBlock prompt = new() { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 560, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBox input = new() { IsSpellCheckEnabled = false };
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock zoom = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly List<string> typed = [];
    private int recall;
    private bool asking, expanded, dialog;
    private string? path;
    private string suggested = "Drawing";
    private long savedVersion;
    private int skipped;
    private string? workingPath;
    private string? workingSource, workingRevision;
    private static string Fingerprint(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
    }
    private Pt at;
    private string hint = "";
    private readonly SKTypeface? plotFont;
    private readonly Recovery recovery = new(Path.Combine(AgentSettings.Folder, "recovery"));
    private long keptVersion;
    private static readonly string SnapFile = Path.Combine(AgentSettings.Folder, "snaps.txt");
    private IReadOnlyList<string> keptSnaps = [];

    private readonly Window owner;
    private readonly Action returnToProject, openPricedBoq;
    private readonly Action openSheets, editProject;
    private readonly Func<byte[]?> companyLogo;
    private Grid foot = null!;
    private Microsoft.UI.Dispatching.DispatcherQueue DispatcherQueue => root.DispatcherQueue;
    internal Grid View => root;
    internal bool Dirty => session.Drawing.Version != savedVersion;
    internal Task<bool> ConfirmClose() => Discard();
    internal void FocusCommand() => input.Focus(FocusState.Programmatic);
    internal async Task<bool> SaveForSwitch()
    {
        if (dialog) return false;
        // A measurement under way changes nothing, so it is simply ended.
        if (session.MeasureOnly) session.Cancel();
        if (session.Busy || agent.Busy)
        {
            session.Say("Finish the active command or press Esc before switching.");
            Refresh();
            FocusCommand();
            return false;
        }
        if (Dirty && !await Save(false)) return false;
        KeepInStep(true);
        return true;
    }

    private Microsoft.UI.Dispatching.DispatcherQueueTimer? keepTimer;
    private Windows.Foundation.TypedEventHandler<object, WindowEventArgs>? closing;
    private Windows.Foundation.TypedEventHandler<object, WindowActivatedEventArgs>? clipboardWatch;
    private bool closed;

    /// <summary>
    /// Lets go of everything the workspace holds, so that another project can be opened in the same window: its timers,
    /// its hold on the window and the AI connection. Unsaved changes are the caller's to ask about first.
    /// </summary>
    internal void Close()
    {
        if (closed) return;
        closed = true;
        keepTimer?.Stop();
        syncTimer?.Stop();
        if (closing is not null) owner.Closed -= closing;
        if (clipboardWatch is not null) owner.Activated -= clipboardWatch;
        designer?.Close();
        agent.Close();
        recovery.Clear();
        recovery.Dispose();
    }

    public DraftWorkspace(Window owner, string open, Action returnToProject, Action openPricedBoq, Action openSheets,
        Action editProject, Func<byte[]?> companyLogo)
    {
        this.owner = owner;
        this.returnToProject = returnToProject;
        this.openPricedBoq = openPricedBoq;
        this.openSheets = openSheets;
        this.editProject = editProject;
        this.companyLogo = companyLogo;
        var fontFile = Path.Combine(AppContext.BaseDirectory, "Assets", "NotoSans-Regular.ttf");
        var font = File.Exists(fontFile) ? SKTypeface.FromFile(fontFile) : null;
        canvas = new(session, font);
        session.DrawingFile = () => path;
        var mcp = new Mcp(() => session, font, () => path, attachments);
        mcp.Started += () => canvas.Fit();
        agent = new(mcp, DispatcherQueue);
        plotFont = font;
        leftPane = new(session, Run);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(leftPane.ProjectTree, "Project tree");
        leftPane.TreeFilter.TextChanged += (_, _) => RefreshProjectTree();
        leftPane.ProjectTree.ItemInvoked += (_, args) =>
        {
            if (args.InvokedItem is TreeViewNode { Parent: { } parent, Content: string name } && parent.Content is string branch)
            {
                if (branch == "Schedules") Run(["SCHEDULE", name]);
                else ShowLevel(name);
            }
        };
        rightPane = new(session, Run);
        settingsBar = new(session, () => { Refresh(); input.Focus(FocusState.Programmatic); });
        session.Snaps = keptSnaps = SnapModes.Load(SnapFile);
        Build();
        savedVersion = session.Drawing.Version;

        session.Updated += Refresh;
        session.HostRequested += Host;
        session.DetailsFrom = "Project details and Company profile, in Estimation";
        canvas.CursorMoved += point => { at = point; Status(); };
        canvas.ZoomChanged += () => zoom.Text = $"Zoom {canvas.ZoomLabel}";
        canvas.Used += () => input.Focus(FocusState.Programmatic);
        canvas.Menu += TraceMenu;

        keepTimer = DispatcherQueue.CreateTimer();
        var timer = keepTimer;
        timer.Interval = TimeSpan.FromSeconds(30);
        timer.Tick += (_, _) => Keep();
        timer.Start();
        // A window that closes normally has nothing to recover.
        closing = (_, _) => Close();
        owner.Closed += closing;
        session.Say("ARTO. Type a command (HELP lists them). Start with / to ask the AI.");
        if (!agent.Listen()) session.Say("Another ARTO drawing holds the agent connection.");
        root.Loaded += async (_, _) => { if (projectDatabase is null) await OpenFolder(open); };
        Refresh();
        root.Loaded += (_, _) => { canvas.Fit(); input.Focus(FocusState.Programmatic); };
        StartSync();
    }

    private void Build()
    {
        var resources = Microsoft.UI.Xaml.Application.Current.Resources;
        var font = (FontFamily)resources["EstiFont"];
        var body = (double)resources["EstiBodySize"];
        var caption = (double)resources["EstiLabelSize"];
        foreach (var block in new[] { history, prompt, status })
        {
            block.FontFamily = font;
            block.FontSize = body;
        }
        status.FontSize = caption;
        zoom.FontFamily = font;
        zoom.FontSize = caption;
        input.FontFamily = font;
        // Named, so that assistive technology has one container that stays the parent of all this as the drawing moves between modes.
        AutomationProperties.SetName(root, "Drawing workspace");
        AutomationProperties.SetName(input, "Command");
        AutomationProperties.SetName(history, "Command history");
        AutomationProperties.SetLiveSetting(prompt, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);

        // The history and the command line float over the foot of the drawing, which shows through them.
        var bar = (Border)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
            <Border xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    BorderBrush="{ThemeResource EstiBorder}" BorderThickness="1" CornerRadius="8" Padding="8"
                    Margin="8" MaxWidth="800" VerticalAlignment="Bottom" />
            """);
        // Half clear, except under a contrast theme, where text needs its ground.
        if (Pane.SeeThrough)
        {
            bar.Background = Pane.Veil();
            foreach (var state in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused" })
                input.Resources[state] = Pane.Veil();
        }
        else bar.Background = (Brush)resources["EstiBackground"];
        var line = new Grid { ColumnSpacing = 8 };
        line.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        line.Children.Add(prompt);
        Grid.SetColumn(input, 1);
        line.Children.Add(input);
        attach = AttachButton();
        Grid.SetColumn(attach, 2);
        line.Children.Add(attach);
        historyScroll.Content = history;
        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(historyScroll);
        stack.Children.Add(attachedRow);
        stack.Children.Add(line);
        status.VerticalAlignment = VerticalAlignment.Center;
        foot = new Grid { ColumnSpacing = 8, MinHeight = 24 };
        foot.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        foot.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        foot.Children.Add(status);
        Grid.SetColumn(zoom, 1);
        foot.Children.Add(zoom);
        Grid.SetColumn(settingsBar, 2);
        foot.Children.Add(settingsBar);
        foot.SizeChanged += (_, change) => settingsBar.Compact(change.NewSize.Width < 900);
        bar.Child = stack;
        canvas.Covered = () => bar.ActualHeight + bar.Margin.Bottom;

        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        root.RowDefinitions.Add(new() { Height = GridLength.Auto });
        // One rounded frame holds the drawing, its tabs above and below, and the panes at its sides. Its corners are
        // filled by the parts inside, which are rounded to match.
        var frame = (Grid)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
            <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Margin="4,0,4,0" CornerRadius="8"
                  BorderBrush="{ThemeResource EstiBorder}" BorderThickness="1" />
            """);
        leftHost = new(leftPane, leftPane.Sections, true);
        rightHost = new(rightPane, rightPane.Sections, false);
        menu = Menu();
        root.Children.Add(menu);
        var tabs = new ScrollViewer
        {
            Content = disciplineTabs, HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled, VerticalAlignment = VerticalAlignment.Bottom
        };
        // The same quiet strip as under the drawing, with the tabs standing on the drawing's upper edge.
        var head = Shelf("0,4,0,0");
        head.CornerRadius = new(7, 7, 0, 0);
        var header = new Grid();
        header.ColumnDefinitions.Add(new());
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        header.Children.Add(tabs);
        var wand = WandPicker();
        Grid.SetColumn(wand, 1);
        header.Children.Add(wand);
        head.Child = header;
        // The level tabs hang from the drawing's lower edge, with no gap or rule between them.
        var drawing = new Grid();
        drawing.RowDefinitions.Add(new() { Height = GridLength.Auto });
        drawing.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        drawing.RowDefinitions.Add(new() { Height = GridLength.Auto });
        drawing.Children.Add(head);
        Grid.SetRow(canvas, 1);
        drawing.Children.Add(canvas);
        // At the top right, as AutoCAD has its view cube, clear of the pane's strip.
        northDial = new NorthDial(session, Run) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 8, 56, 0) };
        // The pane is half clear and opens over it, so it goes while the pane is open. The arrow itself follows the level.
        var corner = new Grid { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        corner.Children.Add(northDial);
        rightHost.OnShown(open => corner.Visibility = open ? Visibility.Collapsed : Visibility.Visible);
        Grid.SetRow(corner, 1);
        drawing.Children.Add(corner);
        Grid.SetRow(bar, 1);
        drawing.Children.Add(bar);
        var levels = new ScrollViewer
        {
            Content = levelTabs, HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled
        };
        // A quiet strip, against which the tab in view stands out as part of the drawing.
        var shelf = Shelf("0,0,0,4");
        shelf.CornerRadius = new(0, 0, 7, 7);
        shelf.Child = levels;
        Grid.SetRow(shelf, 2);
        drawing.Children.Add(shelf);
        frame.Children.Add(drawing);
        // After the canvas, so that the panes float over the drawing.
        foreach (var host in new[] { leftHost, rightHost }) frame.Children.Add(host);
        Grid.SetRow(frame, 1);
        root.Children.Add(frame);
        foot.Margin = new(8, 2, 8, 2);
        measureTools = MeasureTools();
        Grid.SetRow(measureTools, 2);
        root.Children.Add(measureTools);
        Grid.SetRow(foot, 3);
        root.Children.Add(foot);
        root.RequestedTheme = ElementTheme.Light;


        input.TextChanged += (_, _) => Typed();
        root.PreviewKeyDown += Key;
        input.TextChanged += (_, _) => canvas.Typed = input.Text;
        canvas.EditText += async id => { await TextDialog.Show(session, id, root.XamlRoot); Refresh(); };
        StartClipboard();
        StartDrop(drawing);
    }

    private static Border Shelf(string padding) => (Border)Microsoft.UI.Xaml.Markup.XamlReader.Load(
        $"<Border xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Background=\"{{ThemeResource EstiLayer}}\" Padding=\"{padding}\" />");

    /// <summary>Starts a command chosen from a menu or a pane, ending whatever was running.</summary>
    private NorthDial northDial = null!;

    private void Run(string[] words)
    {
        session.Cancel();
        foreach (var word in words) session.Submit(word);
        input.Focus(FocusState.Programmatic);
    }

    // The command bar.

    private static string FirstWord(string text) => text.Split(' ', 2)[0];

    /// <summary>Space is Enter, as in AutoCAD, except while writing text or a sentence.</summary>
    private void Typed()
    {
        var text = input.Text;
        hint = !session.Busy && !asking && text.Length > 0 && !text.Contains(' ')
            ? string.Join("   ", Commands.Matching(text).Where(session.Allows).Take(6).Select(c => c.Aliases.Length > 0 ? $"{c.Name} ({c.Aliases[0]})" : c.Name))
            : "";
        Status();
        // A sentence for the AI keeps its spaces.
        if (asking || ForAgent(text) || !text.EndsWith(' ') || session.Current?.Kind == Ask.Text) return;
        var word = text[..^1];
        if (session.Busy ? !word.Contains(' ') : word.Length == 0 || !word.Contains(' ') && Session.IsCommand(word)) Enter();
    }

    private void Enter()
    {
        var text = input.Text.Trim();
        input.Text = "";
        if (text.Length > 0 && (typed.Count == 0 || typed[^1] != text)) typed.Add(text);
        recall = typed.Count;
        canvas.CancelWindow();
        canvas.Compare(null, null);
        if (session.Current?.Kind == Ask.Text) session.Submit(text);
        else if (ForAgent(text) && text.Length > 1) AskAgent(text[1..].Trim());
        else if (asking && text.Length > 0) AskAgent(text);
        else if (!text.Contains(' ')) session.Submit(text);
        // Several words that do not begin with a command are a request to the AI.
        else if (!session.Busy && !Session.IsCommand(FirstWord(text))) AskAgent(text);
        else
            foreach (var token in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (!session.Submit(token)) break;
    }

    // A line that begins with / or ? is for the AI, whatever words follow.
    private static bool ForAgent(string text) => text.StartsWith('/') || text.StartsWith('?');

    private async void AskAgent(string sentence)
    {
        var settings = AgentSettings.Load();
        session.Say($"You: {sentence}");
        if (!settings.Enabled) session.Say("The AI agent is off. Type AGENT to set it up.");
        else if (agent.Busy) session.Say("The agent is still working. Esc stops it.");
        else if (session.Busy) session.Say("Finish or cancel the command first.");
        else
        {
            session.Say($"{settings.Name} is working… (Esc stops it)");
            Refresh();
            try { session.Say($"AI: {PlainWords.Of(await agent.Ask(settings, sentence, attachments.Items.ToArray()))}"); }
            catch (Exception exception) when (exception is InvalidOperationException or IOException
                or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
            {
                session.Say(exception.Message);
            }
        }
        Refresh();
    }

    private static bool Down(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private void Key(object sender, KeyRoutedEventArgs args)
    {
        if (dialog) return;
        var control = Down(VirtualKey.Control);
        // In a box of a pane, undo belongs to what is being typed there.
        if (control && args.Key is VirtualKey.Z or VirtualKey.Y
            && FocusManager.GetFocusedElement(root.XamlRoot) is TextBox box && box != input) return;
        // In the menu or the layer panel, keys do what they do there; only Esc and shortcuts reach the drawing.
        if (!ReferenceEquals(FocusManager.GetFocusedElement(root.XamlRoot), input) && !control
            && args.Key is not (VirtualKey.Escape or VirtualKey.F2 or VirtualKey.F3 or VirtualKey.F8 or VirtualKey.F10 or VirtualKey.F11)) return;
        var handled = true;
        switch (args.Key)
        {
            case VirtualKey.Enter: Enter(); break;
            case VirtualKey.Escape:
                input.Text = "";
                asking = false;
                canvas.CancelWindow();
                canvas.Compare(null, null);
                if (agent.Busy) { agent.Stop(); session.Say("AI stopped."); }
                session.Cancel();
                break;
            // After a length, Tab goes on to the angle.
            case VirtualKey.Tab when !control && session.Current is { From: not null, Kind: Ask.Point } && input.Text.Length > 0 && !input.Text.Contains('<'):
                input.Text += "<";
                input.SelectionStart = input.Text.Length;
                break;
            case VirtualKey.Tab when !control && !Down(VirtualKey.Shift):
                if (input.Text.Length == 0) asking = !asking;
                else if (Commands.Matching(input.Text).FirstOrDefault(session.Allows) is { } match)
                {
                    input.Text = match.Name;
                    input.SelectionStart = input.Text.Length;
                }
                Refresh();
                break;
            case VirtualKey.F2: expanded = !expanded; Refresh(); break;
            case VirtualKey.F3: session.OSnap = !session.OSnap; Refresh(); break;
            case VirtualKey.F8: session.Ortho = !session.Ortho; Refresh(); break;
            case VirtualKey.F10: session.Polar = !session.Polar; if (session.Polar) session.Ortho = false; Refresh(); break;
            case VirtualKey.F11: session.ObjectTracking = !session.ObjectTracking; Refresh(); break;
            case VirtualKey.Up or VirtualKey.Down when typed.Count > 0:
                recall = Math.Clamp(recall + (args.Key == VirtualKey.Up ? -1 : 1), 0, typed.Count);
                input.Text = recall < typed.Count ? typed[recall] : "";
                input.SelectionStart = input.Text.Length;
                break;
            case VirtualKey.Delete when input.Text.Length == 0 && !session.Busy && session.Selection.Count > 0:
                session.Submit("ERASE");
                break;
            case VirtualKey.C or VirtualKey.X or VirtualKey.V or VirtualKey.A when control: handled = ClipboardKey(args.Key); break;
            case VirtualKey.Z when control: session.Cancel(); session.Undo(); break;
            case VirtualKey.Y when control: session.Cancel(); session.Redo(); break;
            case VirtualKey.S when control && !Down(VirtualKey.Shift): _ = Save(false); break;
            case VirtualKey.O when control && !session.MeasureOnly: _ = Import(); break;
            case VirtualKey.P when control: session.Cancel(); session.Submit("PLOT"); break;
            default: handled = false; break;
        }
        args.Handled = handled;
    }

    private void KeepSnaps()
    {
        if (ReferenceEquals(session.Snaps, keptSnaps)) return;
        keptSnaps = session.Snaps;
        try { SnapModes.Save(SnapFile, keptSnaps); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            session.Say($"Could not keep the snap settings. {exception.Message}");
        }
    }

    private void Refresh()
    {
        KeepSnaps();
        var lines = expanded ? session.Log.TakeLast(200) : session.Log.TakeLast(3);
        history.Text = string.Join('\n', lines);
        historyScroll.MaxHeight = expanded ? 320 : 56;
        historyScroll.UpdateLayout();
        historyScroll.ChangeView(null, historyScroll.ScrollableHeight, null, true);
        prompt.Text = asking ? "Ask AI:" : session.Current?.WandType is not null ? session.Current.Message : session.PromptText;
        RefreshWand();
        input.PlaceholderText = asking ? "Say what to draw or change"
            : session.MeasureOnly ? "Choose a tool below. Type a name or a length when asked" : "Command, or / and a request for the AI";
        leftPane.Refresh();
        ShowProperties();
        settingsBar.Refresh();
        northDial.Refresh();
        rightPane.Refresh();
        RefreshViews();
        Status();
        canvas.Redraw();
    }

    /// <summary>Selecting objects opens their properties; they stay while the selection does.</summary>
    private void ShowProperties()
    {
        // Objects picked for a running command are its business, not a selection to look at.
        var now = session.Busy ? "" : string.Join(',', session.Selection);
        if (now == selected) return;
        selected = now;
        // Not when the pane has been switched off in the View menu.
        if (leftHost.Visibility == Visibility.Visible) leftHost.Hold(now.Length > 0 ? leftPane.Sections[0] : null);
    }

    private void Status()
    {
        if (hint.Length > 0) { status.Text = hint; return; }
        var drawing = session.Drawing;
        status.Text = string.Create(CultureInfo.InvariantCulture,
            $"{drawing.Format(at.X)}, {drawing.Format(at.Y)}    {drawing.CurrentLayer}    ") +
            $"{(drawing.CurrentLevel.Length > 0 ? $"Level {drawing.CurrentLevel}    " : "")}" +
            $"{(session.Selection.Count > 0 ? $"{session.Selection.Count} selected    " : "")}{(agent.Busy ? "AI working" : "")}";
    }

    // Files and the other commands the window carries out.

    private void Host(string command, string argument)
    {
        if (command == "HISTORY") { expanded = argument == "show" || !expanded; return; }
        if (command == "ZOOM") { canvas.Zoom(argument); return; }
        if (command == "PROJECTTREE") { leftHost.Open(leftPane.Sections.Single(section => section.Title == "Project tree")); DispatcherQueue.TryEnqueue(() => leftPane.ProjectTree.Focus(FocusState.Programmatic)); return; }
        if (command == "FLOORS" && !DialogOpen()) { ProjectDetails("Levels"); return; }
        if (command == "LAYERS") { rightHost.Open(rightPane.Sections[0]); return; }
        if (command == "PROJECT" && !DialogOpen()) { ProjectDetails(""); return; }
        // After the command has ended, so that a dialog or picker does not open inside it.
        DispatcherQueue.TryEnqueue(async () =>
        {
            // Windows allows one dialog at a time, and a second one ends the program.
            if (DialogOpen())
            {
                session.Say("Close the open window first.");
                Refresh();
                return;
            }
            switch (command)
            {
                case "SAVE": await Save(false); break;
                case "IMPORT": await Import(); break;
                case "XREF": await Underlay(argument); break;
                case "SPECS": await StandardsDialog.Specs(session, root.XamlRoot); Refresh(); break;
                case "STANDARDS": await StandardsDialog.Show(session, root.XamlRoot); Refresh(); break;
                case "SYNC": SyncProject(); break;
                case "VERSIONS": await VersionHistory(); break;
                case "NOTES": await NotesWindow(); break;
                case "SHEETS": OpenSheets(); break;
                case "OSNAP": await SnapDialog.Show(session, root.XamlRoot); Refresh(); break;
                case "RECOVER": await Recover(); break;
                case "PLOT": await PlotSheet(argument); break;
                case "TITLEBLOCK": DesignTitleBlocks(); break;
                case "DRAWING": await DrawingFiles(argument); break;
                case "VIEW": await MakeView(argument); break;
                case "AGENT": await SetUpAgent(); break;
                case "DESIGN": await NewDesign(argument); break;
                case "DESIGNEDIT": await ChangeDesign(argument); break;
                case "EXPORTSCHEDULE": await ExportSchedule(argument); break;
                case "PERMIT": await PermitCopy(); break;
                case "ATTACH": await PickAttachments(); break;
                case "DETACH": Detach(); break;
            }
        });
    }

    private bool DialogOpen() =>
        VisualTreeHelper.GetOpenPopupsForXamlRoot(root.XamlRoot).Any(popup => popup.Child is ContentDialog);

    private async Task<ContentDialogResult> Show(string title, string text, string primary, string? secondary = null)
    {
        if (dialog) return ContentDialogResult.None;
        dialog = true;
        try
        {
            var box = new ContentDialog
            {
                Title = TextSizes.TitleText(title), PrimaryButtonText = primary, SecondaryButtonText = secondary ?? "", CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close, XamlRoot = root.XamlRoot, RequestedTheme = ElementTheme.Light,
                Content = new ScrollViewer
                {
                    Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true }
                }
            };
            return await box.ShowAsync();
        }
        finally
        {
            dialog = false;
            input.Focus(FocusState.Programmatic);
        }
    }

    private async Task<bool> Discard()
    {
        if (session.Drawing.Version == savedVersion) return true;
        var answer = await Show("Unsaved drawing", $"Save the changes to {(path is null ? "this drawing" : Path.GetFileName(path))}? " +
            "Changes that are not saved are lost.", "Save", "Don't save");
        return answer == ContentDialogResult.Secondary || answer == ContentDialogResult.Primary && await Save(false);
    }

    private bool keeping;

    private async void Keep()
    {
        if (keeping) return;
        keeping = true;
        var version = session.Drawing.Version;
        try
        {
            if (version == savedVersion) recovery.Clear();
            else if (version != keptVersion) await recovery.KeepLater(session.Drawing);
            keptVersion = version;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            session.Say($"Could not keep a recovery copy. {exception.Message}");
            Refresh();
        }
        finally { keeping = false; }
    }

    private async Task Recover()
    {
        if (recovery.Left() is not { } left)
        {
            session.Say("There is no unsaved work to recover.");
            Refresh();
            return;
        }
        if (!await Discard()) return;
        try
        {
            var loaded = Read(left);
            session.Load(loaded.Drawing);
            // The recovered changes belong to this project's drawing.
            (skipped, savedVersion, keptVersion) = (0, -1, -1);
            suggested = "Recovered";
            // The old copy goes only when this window has its own.
            recovery.Keep(session.Drawing);
            Recovery.Delete(left);
            session.Say($"Recovered {loaded.Drawing.Entities.Count} objects. Save the drawing to keep it.");
            canvas.Fit();
        }
        catch (Exception exception) when (Unreadable(exception))
        {
            session.Say($"Could not recover. {exception.Message}");
        }
        Refresh();
    }

    private T Owned<T>(T picker)
    {
        WinRT.Interop.InitializeWithWindow.Initialize(picker!, WinRT.Interop.WindowNative.GetWindowHandle(owner));
        return picker;
    }

    private static DxfLoad Read(string file) =>
        Path.GetExtension(file).Equals(".dxf", StringComparison.OrdinalIgnoreCase)
            ? Dxf.Read(File.ReadAllBytes(file)) : throw new InvalidDataException("Choose a DXF drawing.");
    private static bool Unreadable(Exception exception) =>
        exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException;

    private void Load(string file)
    {
        try
        {
            var loaded = Read(file);
            string? copy = null;
            string? source = null;
            if (loaded.Skipped > 0 && projectDatabase is not null)
            {
                source = Fingerprint(file);
                copy = Path.Combine(Path.GetDirectoryName(file)!, "Draft working", Path.GetFileName(file));
                if (File.Exists(copy))
                {
                    loaded = Read(copy);
                    if (loaded.Drawing.Info.GetValueOrDefault("draft.source") != source || loaded.Skipped != 0)
                        throw new InvalidDataException("The source or working drawing changed. Review both copies before reopening.");
                }
            }
            workingPath = copy;
            workingSource = source;
            workingRevision = copy is not null && File.Exists(copy) ? Fingerprint(copy) : null;
            session.Load(loaded.Drawing);
            LayUnder(Path.GetFullPath(file));
            (path, skipped, savedVersion) = (Path.GetFullPath(file), loaded.Skipped, session.Drawing.Version);
            if (path is not null) recovery.Scope(path);
            suggested = Path.GetFileNameWithoutExtension(file);
            session.Say($"Opened {Path.GetFileName(file)}: {loaded.Drawing.Entities.Count} objects.");
            NoticeProject();
            if (recovery.Left() is { } left)
                session.Say($"Unsaved work from {File.GetLastWriteTime(left):dd MMM HH:mm} was found. Type RECOVER to open it.");
            SuggestLayerMap();
            if (skipped > 0) session.Say($"{skipped} objects of kinds ARTO does not read are left out. " +
                "Save creates a separate working drawing. The original stays intact.");
            canvas.Fit();
        }
        catch (Exception exception) when (Unreadable(exception))
        {
            session.Say($"Could not open {Path.GetFileName(file)}. {exception.Message}");
        }
        Refresh();
    }

    private void SuggestLayerMap()
    {
        if (LayerMap.Foreign(session.Drawing).Count is var count and > 0)
            session.Say($"{count} {(count == 1 ? "layer is" : "layers are")} not in the standard set. LAYMAP suggests where they go.");
    }

    /// <summary>"A3 100 Mono", with the two corners of a window after it.</summary>
    private async Task PlotSheet(string argument)
    {
        var words = argument.Split(' ');
        double Number(int i) => double.Parse(words[i], CultureInfo.InvariantCulture);
        var settings = new PlotSettings(words[0], Number(1), words[2] == "Mono",
            words.Length == 7 ? new Pt(Number(3), Number(4)) : null, words.Length == 7 ? new Pt(Number(5), Number(6)) : null);
        if (session.Drawing.Info.GetValueOrDefault(Cad.Plot.BlockKey) is { Length: > 0 } chosen && chosen != "Usual")
        {
            var block = PlateLibrary.For(path).FirstOrDefault(t => t.Name.Equals(chosen, StringComparison.OrdinalIgnoreCase));
            if (block is null) session.Say($"The title block {chosen} was not found, so the usual one is used.");
            settings = settings with { Block = block };
        }
        var name = path is null ? suggested : Path.GetFileNameWithoutExtension(path);
        if (await Target("PDF sheet", ".pdf", name) is not { } target) return;
        try
        {
            string note;
            using (var sheet = new MemoryStream())
            {
                note = Cad.Plot.Pdf(session.Drawing, sheet, settings, plotFont, name,
                    Logo());
                await File.WriteAllBytesAsync(target, sheet.ToArray());
            }
            session.Say($"Plotted {Path.GetFileName(target)}: {note}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            session.Say($"Could not plot. {exception.Message}");
        }
        Refresh();
    }

    private TitleBlockWindow? designer;

    private void DesignTitleBlocks()
    {
        if (designer is not null) { designer.Activate(); return; }
        var font = Path.Combine(AppContext.BaseDirectory, "Assets", "NotoSans-Regular.ttf");
        designer = new TitleBlockWindow(session.Drawing.Snapshot(), path, File.Exists(font) ? SKTypeface.FromFile(font) : null,
            Logo(), name =>
            {
                session.Change(drawing =>
                {
                    drawing.Info[Cad.Plot.BlockKey] = name;
                    drawing.Changed();
                });
                Refresh();
            });
        designer.Closed += (_, _) => designer = null;
        designer.Activate();
    }

    private async Task<string?> Target(string type, string extension, string name)
    {
        var picker = Owned(new FileSavePicker { SuggestedFileName = name });
        picker.FileTypeChoices.Add(type, [extension]);
        return (await picker.PickSaveFileAsync())?.Path;
    }

    private async Task<bool> Save(bool under)
    {
        var target = path;
        if (target is null || (skipped > 0 && workingPath is null))
        {
            session.Say(target is null ? "Open a project first." : "This drawing has unsupported objects. Import it into a new project.");
            Refresh();
            return false;
        }
        try
        {
            if (workingPath is { } copy && workingSource is { } source)
            {
                if (skipped > 0 && await Show("Save working drawing?",
                    $"The original will stay intact. The working drawing excludes {skipped} unsupported objects. Review all takeoff before pricing.",
                    "Save working drawing") != ContentDialogResult.Primary) return false;
                if (Fingerprint(target) != source || workingRevision != (File.Exists(copy) ? Fingerprint(copy) : null))
                    throw new IOException("The source or working drawing changed. Open the project again.");
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                session.Drawing.Info["draft.source"] = source;
                target = copy;
            }
            // A save that cannot keep the earlier version does not replace it.
            Backup.Keep(target, DateTime.UtcNow);
            Dxf.Save(session.Drawing, target);
            if (workingPath is not null) workingRevision = Fingerprint(target);
            (skipped, savedVersion) = (0, session.Drawing.Version);
            session.Say($"Saved {Path.GetFileName(target)}");
            RedrawViews();
            WriteModel();
            Refresh();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            session.Say($"Could not save. {exception.Message}");
            Refresh();
            return false;
        }
    }
}
