using Arto.Cad;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Esti.WinUI;

/// <summary>
/// The fixed rows at the top of every page: its tabs, then one line with the way back, the title and the page's actions.
/// They keep their place and height whatever the page has, so that changing page or tab moves nothing.
/// </summary>
public sealed partial class ProjectWindow
{
    // Under this the line holds the title and the nearest step back only.
    private const double WholeTrail = 672;

    private void ShowHeading(string title, string tab, BreadcrumbStep[] parents)
    {
        PageTitle.Text = title;
        PageActions.Content = null;
        HeadBand.Height = carbonDesktop.ControlHeight + WorkspaceSpacing.Related;
        PageTrail.Children.Clear();
        foreach (var step in parents)
        {
            var link = new Button { Content = new TextBlock { Text = step.Label, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 200 } };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(link, step.Label);
            CarbonButtons.Apply(link, CarbonButtons.Kind.Ghost);
            CarbonButtons.Size(link);
            link.Padding = new Thickness(WorkspaceSpacing.Micro, 0, WorkspaceSpacing.Micro, 0);
            link.Click += async (_, _) => await Run(async () => { if (await CanLeave()) step.Navigate(); });
            var after = new TextBlock
            {
                Text = "\u203A", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(WorkspaceSpacing.Micro, 0, WorkspaceSpacing.Micro, 0),
                Foreground = (Brush)Microsoft.UI.Xaml.Application.Current.Resources["TextFillColorSecondaryBrush"]
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(after, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            // The title has no padding of its own, as the links have.
            if (step == parents[^1]) after.Margin = new Thickness(WorkspaceSpacing.Micro, 0, WorkspaceSpacing.Related, 0);
            PageTrail.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { link, after } });
        }
        FitTrail(HeadBand.ActualWidth);
        // A page without sections is its own tab.
        var row = ViewTabs.Row();
        // Choosing it again leaves it open.
        row.Children.Add(ViewTabs.ViewTab(tab, tab, true, () => ViewTabs.Open(row, tab)));
        ViewTabs.Open(row, tab);
        SetTabs(row);
    }

    private void FitHeading(object sender, SizeChangedEventArgs args) => FitTrail(args.NewSize.Width);

    private void FitTrail(double width)
    {
        for (var i = 0; i < PageTrail.Children.Count; i++)
            PageTrail.Children[i].Visibility = width >= WholeTrail || i == PageTrail.Children.Count - 1 ? Visibility.Visible : Visibility.Collapsed;
        HeadBand.ColumnSpacing = 0;
    }

    /// <summary>A page's sections take the tab row, unless the open estimate has it.</summary>
    private void ShowTabs(PageTabs tabs)
    {
        if (EstimateSection is null) SetTabs(tabs.TakeRow());
    }

    private void SetTabs(StackPanel row)
    {
        if (TabBand.Child is ScrollViewer { Content: var shown } && ReferenceEquals(shown, row)) return;
        if (TabBand.Child is ScrollViewer old) old.Content = null;
        TabBand.Child = ViewTabs.Scroll(row);
    }
}
