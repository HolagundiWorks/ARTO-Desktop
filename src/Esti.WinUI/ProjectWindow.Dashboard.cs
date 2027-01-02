using System.Globalization;
using Esti.Application;
using Esti.Infrastructure;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;

namespace Esti.WinUI;

public sealed partial class ProjectWindow
{
    private void ShowDashboard()
    {
        if (project is not { } owner || projectPath is not { } path) return;
        var saved = workbook.OpenReadOnly(path);
        var bills = workbook.ReadBills(path, owner.Id);
        var finalBills = bills.Where(bill => bill.Final).ToArray();
        var billAmounts = finalBills.Select(bill => Sum(bill.Lines, line => line.ThisAmount)).ToArray();
        decimal? certified = billAmounts.All(amount => amount.HasValue) ? billAmounts.Sum() : null;

        var page = Show("dashboard", "Project dashboard", ProjectBreadcrumbs());
        if (readOnly) page.Children.Add(AlertView.Notice(Alert.Information, "Read-only project"));

        var facts = ProjectOverview.Facts(workbook, path, saved, IsBuilder, TenderResult) with { Mapped = workbook.HasMappedQuantities(path) };
        var notices = ProjectOverview.NeedsAttention(workbook, path, saved, DateOnly.FromDateTime(DateTime.Today), IsBuilder, TenderResult);
        if (notices.Count > 0)
        {
            var attention = WorkspaceSection("Needs attention");
            foreach (var notice in notices)
            {
                var open = OpenArea("Open", () => ShowStage(notice.Section));
                AutomationProperties.SetName(open, $"Open: {notice.Text}");
                attention.Children.Add(AlertView.Notice(notice.Urgent ? Alert.Error : Alert.Warning, notice.Text, open));
            }
            page.Children.Add(attention);
        }
        page.Children.Add(WorkflowPanel(ProjectWorkflow.Stages(facts)));

        // The steps say how much there is of everything else, and lead to it.
        if (finalBills.Length == 0) return;
        var work = WorkspaceSection("Certified work");
        work.Children.Add(SummaryRow("Amount (₹)", certified is { } total ? MeasurementBook.Money(total) : "Incomplete bill amounts",
            certified is null ? Alert.Warning : Alert.None));
        page.Children.Add(work);
    }

    // The work in order, under the menus that hold it. The first incomplete stage is next and carries the primary command.
    private StackPanel WorkflowPanel(IReadOnlyList<WorkflowStage> stages)
    {
        var section = WorkspaceSection("Project workflow");
        var done = stages.Count(stage => stage.State == WorkflowState.Done);
        section.Children.Add(Label($"{done} of {stages.Count} stages complete."));
        var grid = new Grid { RowSpacing = WorkspaceSpacing.Micro, ColumnSpacing = WorkspaceSpacing.Gutter };
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(72) });
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 200 });
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var phase = "";
        for (var number = 0; number < stages.Count; number++)
        {
            var stage = stages[number];
            if (stage.Phase != phase)
            {
                phase = stage.Phase;
                var heading = Label(phase);
                heading.Style = (Style)CarbonDesktop.Resources["WorkspaceCaption"];
                heading.Margin = new Thickness(0, number == 0 ? 0 : WorkspaceSpacing.Related, 0, 0);
                AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
                Grid.SetRow(heading, grid.RowDefinitions.Count);
                Grid.SetColumnSpan(heading, 4);
                grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
                grid.Children.Add(heading);
            }
            var row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var said = stage.State switch { WorkflowState.Done => "Done", WorkflowState.Next => "Next", _ => stage.Optional ? "Optional" : "To do" };
            FrameworkElement state = Alerts.ForState(said) is var alert and not Alert.None ? AlertView.Tag(alert, said) : Label(said);
            var title = Label($"{number + 1}. {stage.Title}");
            var detail = Label(stage.Detail);
            var next = stage.State == WorkflowState.Next;
            var open = CreateCommandButton("Open", next);
            if (!next) CarbonButtons.Ghost(open);
            AutomationProperties.SetName(open, $"Open {stage.Title}");
            var target = stage.Section;
            open.Click += async (_, _) => await NavigateToSection(target);
            open.VerticalAlignment = VerticalAlignment.Center;
            foreach (var (cell, column) in new (UIElement, int)[] { (state, 0), (title, 1), (detail, 2), (open, 3) })
            {
                Grid.SetRow((FrameworkElement)cell, row);
                Grid.SetColumn((FrameworkElement)cell, column);
                grid.Children.Add(cell);
                if (cell is TextBlock text) text.VerticalAlignment = VerticalAlignment.Center;
            }
        }
        section.Children.Add(grid);
        return section;
    }

    private Button OpenArea(string label, System.Action open) => Action(label, () =>
    {
        open();
        return Task.CompletedTask;
    });

    private static string Number(int value) => value.ToString("N0", CultureInfo.CurrentCulture);
}
