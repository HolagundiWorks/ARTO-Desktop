using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Esti.WinUI;

/// <summary>
/// Every page is laid out the same way, so buttons have three places only: page actions in the top bar beside the
/// heading, form actions in the bottom bar, and actions on particular content inside its card (dialogs keep their own).
/// </summary>
public sealed partial class ProjectWindow
{
    private const string CardTag = "card";

    private static StackPanel Card() => new()
    {
        Spacing = WorkspaceSpacing.Related, Tag = CardTag, Style = (Style)CarbonDesktop.Resources["WorkspaceTile"]
    };

    /// <summary>Runs once a page has been built: groups loose content into cards and moves page actions to the top bar.</summary>
    private void LayoutPage(StackPanel page)
    {
        // The page may have been left before its turn came.
        if (!ReferenceEquals((Workspace.Content as ScrollViewer)?.Content, page)) return;
        var content = page.Children.ToList();
        page.Children.Clear();
        var top = new List<Button>();
        var segment = new List<UIElement>();

        foreach (var element in content)
        {
            if (element is Button or ActionRow)
            {
                var buttons = element is ActionRow row ? row.Children.OfType<Button>().ToList() : [(Button)element];
                // A way out beside a primary is a form, so it belongs in the bottom bar.
                if (FormCommandBand.Visibility != Visibility.Visible && buttons.Count > 1 && buttons.Any(IsCancel))
                {
                    (element as ActionRow)?.Children.Clear();
                    SetFormActions([.. buttons]);
                }
                else if (segment.Any(item => item is not TextBlock) && !buttons.All(IsBack)) segment.Add(element);
                else
                {
                    (element as ActionRow)?.Children.Clear();
                    top.AddRange(buttons);
                }
            }
            // Cards, column layouts, expanders and tabs already group their own content.
            else if (element is Panel { Tag: CardTag } or Border { Tag: AlertView.NoticeTag } or WorkspaceGrid or Expander or PageTabs)
            {
                Flush();
                if (element is Expander { Margin: var margin } expander && margin == default)
                    expander.Margin = new Thickness(WorkspaceSpacing.Related, 0, WorkspaceSpacing.Related, 0);
                page.Children.Add(element);
            }
            else
            {
                if (element is TextBlock heading && heading.Style == (Style)CarbonDesktop.Resources["WorkspaceSectionHeading"]) Flush();
                segment.Add(element);
            }
        }
        Flush();
        AddTopBar(top);
        CarbonActionIcons.TellApart(new object?[] { page, PageActions.Content, FormCommands.Content }.SelectMany(Buttons));
        if (page.Children.OfType<PageTabs>().FirstOrDefault() is { } tabs) ShowTabs(tabs);

        static IEnumerable<Button> Buttons(object? element) => element switch
        {
            Button button => [button],
            Panel panel => panel.Children.SelectMany(Buttons),
            Border border => Buttons(border.Child),
            Expander expander => Buttons(expander.Content),
            ScrollViewer scroll => Buttons(scroll.Content),
            _ => []
        };

        void Flush()
        {
            if (segment.Count == 0) return;
            // Plain sentences describe the page; anything with a control or a heading is a card. The measurement book
            // keeps the full width it needs.
            var card = activeSection != "draft" && (segment.Any(item => item is not TextBlock) || segment.Count > 1) ? Card() : null;
            if (card is not null) page.Children.Add(card);
            foreach (var item in segment)
            {
                // In line with the text of the cards under it.
                if (card is null && item is TextBlock line) line.Margin = new Thickness(WorkspaceSpacing.Related, 0, WorkspaceSpacing.Related, 0);
                (card ?? page).Children.Add(item);
            }
            segment.Clear();
        }

        static bool IsCancel(Button button) => Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button) == "Cancel"
            || button.Content as string == "Cancel";
        static bool IsBack(Button button) => (Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button)
            is { Length: > 0 } name ? name : button.Content as string ?? "").StartsWith("Back", StringComparison.Ordinal);
    }

    /// <summary>
    /// Puts page actions beside the heading with the primary at the far right. Carbon groups at most three, so further
    /// actions go into a "More actions" menu.
    /// </summary>
    private void AddTopBar(List<Button> buttons)
    {
        if (buttons.Count == 0) return;
        var ordered = CarbonButtons.Ordered(buttons, primaryLast: true).ToList();
        var bar = new ActionRow { HorizontalAlignment = HorizontalAlignment.Right };
        if (ordered.Count > 3)
        {
            // The last two stay in view (the primary is last); the rest keep their handlers inside the menu.
            var menu = new StackPanel { Spacing = WorkspaceSpacing.Micro };
            foreach (var button in ordered.Take(ordered.Count - 2))
            {
                CarbonButtons.Ghost(button);
                button.HorizontalAlignment = HorizontalAlignment.Stretch;
                menu.Children.Add(button);
            }
            var flyout = new Flyout { Content = menu };
            foreach (var button in menu.Children.OfType<Button>()) button.Click += (_, _) => flyout.Hide();
            var more = new DropDownButton { Content = "More actions", Flyout = flyout };
            carbonDesktop.StyleButton(more);
            CarbonButtons.Apply(more, CarbonButtons.Kind.Ghost);
            bar.Children.Add(more);
            ordered = ordered.Skip(ordered.Count - 2).ToList();
        }
        foreach (var button in ordered) bar.Children.Add(button);
        PageActions.Content = bar;
    }
}
