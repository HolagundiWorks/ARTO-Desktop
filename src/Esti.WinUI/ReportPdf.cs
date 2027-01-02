using Esti.Infrastructure.Reports;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace Esti.WinUI;

/// <summary>Saves a zoning report as PDF. Every planning authority's form exports through here.</summary>
internal static class ReportPdf
{
    /// <param name="told">Says where the PDF went, or why there is none.</param>
    public static async Task Save(Microsoft.UI.WindowId owner, string name, ReportDocument report, TextBlock told)
    {
        try
        {
            var picker = new FileSavePicker(owner) { SuggestedFileName = name, DefaultFileExtension = ".pdf" };
            picker.FileTypeChoices.Add("PDF document", [".pdf"]);
            if (await picker.PickSaveFileAsync() is not { } file) return;
            await Task.Run(() => ReportWriter.Write(file.Path, report));
            ToolWindows.Tell(told, $"PDF saved to {file.Path}", Alert.Success);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or System.Runtime.InteropServices.COMException)
        {
            ToolWindows.Tell(told, $"PDF export failed. {error.Message}", Alert.Error);
        }
    }
}
