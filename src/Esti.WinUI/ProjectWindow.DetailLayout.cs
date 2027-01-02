using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Esti.WinUI;

public sealed partial class ProjectWindow
{
    private static ScrollViewer WorkspacePage(out StackPanel page)
    {
        page = new StackPanel { Spacing = WorkspaceSpacing.Padding, Padding = new Thickness(WorkspaceSpacing.Padding) };
        return new ScrollViewer { Content = page };
    }

    private static PageTabs WorkspaceTabs(string name, params (string Header, UIElement Content)[] sections)
    {
        var tabs = new PageTabs(name);
        foreach (var (header, content) in sections) tabs.Add(header, content);
        return tabs;
    }

    private StackPanel DetailCard(string heading, out Border card)
    {
        var body = WorkspaceSection(heading);
        // The bordered card supplies the surface and padding here.
        body.Style = null;
        card = new Border { Child = body, Padding = new Thickness(WorkspaceSpacing.Padding),
            Style = (Style)ShellRoot.Resources["DetailCardStyle"] };
        return body;
    }

    private static StackPanel WorkspaceSection(string heading) =>
        new()
        {
            Spacing = WorkspaceSpacing.Related, Tag = CardTag, Style = (Style)CarbonDesktop.Resources["WorkspaceTile"],
            Children = { SectionHeading(heading), WorkspaceDivider() }
        };

    private static Border WorkspaceDivider() => new() { Style = (Style)CarbonDesktop.Resources["WorkspaceDivider"] };

    private static WorkspaceGrid FormFields(Panel section, WorkspaceComposition composition = WorkspaceComposition.Paired)
    {
        var grid = new WorkspaceGrid(composition, WorkspaceSpacing.Gutter);
        section.Children.Add(grid);
        return grid;
    }

    private static WorkspaceGrid SectionLayout(params FrameworkElement[] sections) =>
        Compose(sections.Length == 1 ? WorkspaceComposition.FullWidth : WorkspaceComposition.Paired, sections);

    private static WorkspaceGrid Compose(WorkspaceComposition composition, params FrameworkElement[] content)
    {
        var grid = new WorkspaceGrid(composition)
            { Margin = new Thickness(0, 0, 0, WorkspaceSpacing.Micro) };
        foreach (var item in content) grid.Children.Add(item);
        return grid;
    }
}
