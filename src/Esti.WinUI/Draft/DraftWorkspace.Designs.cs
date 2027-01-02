using System.Globalization;

namespace Arto.Cad;

internal sealed partial class DraftWorkspace
{
    /// <summary>Asks for the sizes in a form, then for the places at the command bar.</summary>
    private async Task NewDesign(string name)
    {
        if (await DesignDialog.Show(session, session.DesignAnswers(Design.Of(name)), false, plotFont, root.XamlRoot) is not { } result) return;
        session.Ready(result.Answers);
        Run(result.Fit ? ["-" + name, "Fit"] : ["-" + name]);
        Refresh();
    }

    private async Task ChangeDesign(string id)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || session.Drawing.Find(number) is not { } anchor
            || Design.Read(anchor) is not { } placed) return;
        if (await DesignDialog.Show(session, placed.Answers, true, plotFont, root.XamlRoot) is not { } result) return;
        var answers = result.Answers;
        try
        {
            var views = 0;
            session.Change(drawing => views = Design.Redraw(drawing, placed, answers));
            session.Say($"{answers["Mark"]}: {placed.Design.Summary(answers)} {views} view{(views == 1 ? "" : "s")} drawn again.");
        }
        catch (InvalidOperationException problem) { session.Problem(problem.Message); }
        Refresh();
    }

    /// <summary>One schedule, or all of them, as an Excel workbook. One alone may be a CSV file too.</summary>
    private async Task ExportSchedule(string which)
    {
        var picker = Owned(new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = $"{(path is null ? suggested : Path.GetFileNameWithoutExtension(path))}-{(which == "All" ? "schedules" : which.ToLowerInvariant())}" });
        picker.FileTypeChoices.Add("Excel workbook", [".xlsx"]);
        if (which != "All") picker.FileTypeChoices.Add("Comma separated text", [".csv"]);
        if ((await picker.PickSaveFileAsync())?.Path is not { } target) return;
        try
        {
            Workbook.Save(session.Drawing, which, target);
            session.Say($"Exported to {Path.GetFileName(target)}.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            session.Problem($"Could not export. {exception.Message}");
        }
        Refresh();
    }

    /// <summary>A copy for permit scrutiny, on its own layer names. This drawing stays as it is.</summary>
    private async Task PermitCopy()
    {
        if (await Target("DXF drawing", ".dxf", (path is null ? suggested : Path.GetFileNameWithoutExtension(path)) + "-permit") is not { } target) return;
        if (target.Equals(path, StringComparison.OrdinalIgnoreCase))
        {
            session.Problem("Choose another name; the permit copy never replaces the drawing.");
            Refresh();
            return;
        }
        try
        {
            var (copy, moved) = Permit.Copy(session.Drawing);
            Backup.Keep(target, DateTime.UtcNow);
            Dxf.Save(copy, target);
            session.Say($"Saved {Path.GetFileName(target)} with {moved.Values.Sum()} objects on {moved.Count} permit layers. Check the layer names against what your authority asks for.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            session.Problem($"Could not save the permit copy. {exception.Message}");
        }
        Refresh();
    }
}
