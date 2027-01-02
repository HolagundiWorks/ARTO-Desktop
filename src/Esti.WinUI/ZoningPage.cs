using Esti.Domain;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Esti.WinUI;

/// <summary>One Resources page for zoning: pick the planning authority, then read its reference or run its calculator.</summary>
internal static class ZoningPage
{
    internal static Grid CreateContent(WindowId owner, out PageTabs tabs)
    {
        var sets = ZoningReference.All;
        var calculators = new Dictionary<string, Func<FrameworkElement>>
        {
            ["hospet"] = () => HospetZoningWindow.CreateContent(owner),
            ["hampi"] = () => HampiZoningWindow.CreateContent(owner),
            ["bbmp"] = () => BengaluruZoningWindow.CreateContent(owner),
            ["belagavi"] = () => RegionalZoningWindow.CreateContent(owner, RegionalPlanningArea.Belagavi),
            ["hubballi-dharwad"] = () => RegionalZoningWindow.CreateContent(owner, RegionalPlanningArea.HubballiDharwad),
            ["kalaburagi"] = () => KalaburagiZoningForm.Create(owner),
            ["karnataka-general"] = () => KarnatakaZoningWindow.CreateContent(owner)
        };
        // Pages are built once per authority so typed inputs survive switching tabs or areas.
        var references = new Dictionary<string, FrameworkElement>();
        var forms = new Dictionary<string, FrameworkElement>();

        var selector = RegionalZoningWindow.Choice("Zoning area", sets.Select(set => set.Name).ToArray());
        static ContentControl Host() => new() { HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch, IsTabStop = false };
        var (referenceHost, calculatorHost) = (Host(), Host());
        tabs = new PageTabs("Zoning sections");
        tabs.Add("Reference", referenceHost);
        tabs.Add("Calculator", calculatorHost);
        var sections = tabs;
        var header = new StackPanel { Spacing = WorkspaceSpacing.Related,
            Children = { selector } };
        var layout = new Grid { Padding = ToolWindows.PagePadding };
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new());
        Grid.SetRow(tabs, 1);
        layout.Children.Add(header);
        layout.Children.Add(tabs);

        void Refresh()
        {
            if (selector.SelectedIndex < 0) return;
            var set = sets[selector.SelectedIndex];
            if (sections.SelectedIndex == 1)
            {
                if (!forms.TryGetValue(set.Id, out var form))
                    forms[set.Id] = form = calculators[set.Id]();
                calculatorHost.Content = form;
            }
            else
            {
                if (!references.TryGetValue(set.Id, out var reference))
                    references[set.Id] = reference = ZoningReferencePage.Create(set);
                referenceHost.Content = reference;
            }
        }

        selector.SelectionChanged += (_, _) => Refresh();
        tabs.Changed += Refresh;
        selector.SelectedIndex = 0;
        return layout;
    }
}
