using System.Globalization;
using Esti.Domain;
using Esti.Infrastructure.Reports;
using Microsoft.UI.Xaml.Controls;

namespace Esti.WinUI;

public sealed partial class ProjectWindow
{
    private void ShowSteelComparison(MeasuredElement element, IReadOnlyList<ReinforcementQuantity> bars, ReinforcementQuantity selected)
    {
        var page = Show("measured-elements", "Bar cutting and wastage", MeasuredElementBreadcrumbs());
        page.Children.Add(Label($"{element.Name} · {selected.Bar.Mark} · {selected.TotalCount} × {selected.Bar.CuttingLengthMetres} m · {selected.TotalMassKg} kg"));
        page.Children.Add(Label("For procurement only. Use approved joint counts and allowances. Equal pieces per run, no mixing marks or scrap credit."));
        var fields = FormFields(page);
        var stock = AddText(fields, "Stock length (m)", "12");
        var joints = AddText(fields, "Joints per bar", "0");
        var included = AddText(fields, "Lap already included per bar (m)", "0");
        var lap = AddText(fields, "Lap per joint (m)", "0");
        var method = AddChoice(fields, "Coupling method", "Threaded", ["Threaded", "Swaged", "Grouted sleeve", "Bolted"]);
        var adjustment = AddText(fields, "Coupled adjustment per joint (±m)", "0");
        var steel = AddText(fields, "Steel (INR/kg)", "0");
        var installed = AddText(fields, "Installed coupler (INR/joint)", "0");
        var result = Label("");
        page.Children.Add(Actions(Action("Calculate", () => Run(), true), Action("Excel…", () => Run(".xlsx")),
            Action("PDF…", () => Run(".pdf")), Action("Back to schedule", () =>
            {
                ShowReinforcement(element);
                return Task.CompletedTask;
            })));
        page.Children.Add(result);
        foreach (var box in new[] { stock, joints, included, lap, adjustment, steel, installed })
            box.TextChanged += (_, _) => result.Text = "";
        method.SelectionChanged += (_, _) => result.Text = "";

        static decimal Number(TextBox box) => decimal.Parse(box.Text.Trim(),
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture);
        static string Summary(SteelCutPlan plan) =>
            $"{plan.Method} · {plan.Pieces} × {plan.PieceLength:0.####} m · {plan.CutMass:N2} kg cut · {plan.Joints} joints\n" +
            $"{plan.StockBars} stock bars · {plan.PurchasedMass:N2} kg purchased · {plan.Offcut:N2} m offcuts ({plan.WastePercent:N2}%) · INR {plan.Total:N2}";

        async Task Run(string? extension = null)
        {
            SteelComparison settings;
            try
            {
                settings = new(Number(stock), int.Parse(joints.Text, CultureInfo.CurrentCulture), Number(included),
                    Number(lap), (string)method.SelectedItem, Number(adjustment), Number(steel), Number(installed));
                var (a, b) = settings.Calculate(selected);
                result.Text = $"{Summary(a)}\n{Summary(b)}\nLapping minus coupling · INR {a.Total - b.Total:N2}";
            }
            catch (Exception error) when (error is FormatException or ArithmeticException or ArgumentException)
            {
                result.Text = error is ArgumentException ? error.Message : "Check the numbers and use a whole number of joints.";
                return;
            }
            if (extension != null)
                await ExportReport(() => ProjectReports.Steel(element.Name, bars, selected, settings),
                    $"{element.Name} - BBS - {selected.Bar.Mark}", extension);
        }
    }
}
