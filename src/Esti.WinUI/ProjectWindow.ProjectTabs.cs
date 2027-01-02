using Esti.Domain;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Esti.WinUI;

public sealed partial class ProjectWindow
{
    private bool projectTabsEnabled = true;
    private Estimate? tabEstimate;
    private BreadcrumbStep[] MeasuredElementBreadcrumbs() =>
        [.. ProjectBreadcrumbs(), new("Measured elements", ShowMeasuredElements)];

    private static string? ProjectTab(string? section) => section switch
    {
        "dashboard" => "dashboard", "measure" => "measure", "draft-boq" => "levels",
        "details" => "details", "project-zoning" => "project-zoning",
        "levels" or "standards" or "elements" or "specifications" or "level-specifications" or "measured-elements" or "room-finishes" => "levels",
        "estimates" or "links" or "mapper" or "mapped-use" or "estimate-edit" or "draft" or "assembly" or "measurement-edit" or "price" or "rate-analysis" => "estimates",
        "agreement" or "site" or "billing" or "bill" or "received-bill" or "tenders" or "bid" or "transmittals" or "transmittal-edit" or "drawing-tree" or "schedule" or "task-edit" or "work-calendar" or "material-needs" or "additional-work" or "additional-work-edit" => "agreement",
        _ => null
    };

    private string? EstimateTab => tabEstimate is null ? null :
        activeSection is "price" or "rate-analysis" ? "price" : "draft";

    private readonly StackPanel EstimateTabs = Arto.Cad.ViewTabs.Row();
    private string? EstimateSection => HasWorkbook && projectTabsEnabled && ProjectTab(activeSection) == "estimates" ? EstimateTab : null;

    // The open estimate keeps tabs on the page; every other destination is in the side panel.
    private void SyncProjectTabs(bool? enabled = null)
    {
        RefreshMenus();
        WorkspaceSwitch.Visibility = CanMeasure ? Visibility.Visible : Visibility.Collapsed;
        if (enabled is { } show) projectTabsEnabled = show;
        if (EstimateSection is not { } section) return;
        if (EstimateTabs.Children.Count == 0)
            foreach (var (title, tag) in new[] { ("Estimate register", "estimates"), ("Measurements", "draft"), ("Pricing and issue", "price") })
                EstimateTabs.Children.Add(Arto.Cad.ViewTabs.ViewTab(title, tag, true, () => SelectEstimateTab(tag)));
        Arto.Cad.ViewTabs.Open(EstimateTabs, section);
        SetTabs(EstimateTabs);
    }

    private async void SelectEstimateTab(string section)
    {
        // A tab is shown as open only once its page is.
        if (tabEstimate is not { } estimate || section == EstimateTab || busy) { SyncProjectTabs(); return; }
        await Run(async () =>
        {
            if (!await CanLeave()) { SyncProjectTabs(); return; }
            if (section == "estimates") ShowEstimates(estimate.Id);
            else if (section == "draft") ShowDraft(estimate);
            else ShowPrice(estimate);
        });
    }
}
