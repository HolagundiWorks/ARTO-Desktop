using System.Globalization;
using Microsoft.UI.Xaml.Controls;

namespace Arto.Cad;

// A project kept as a file for each floor and discipline.
internal sealed partial class DraftWorkspace
{
    private string? SetFolder() => DrawingSet.Is(session.Drawing) ? Path.GetDirectoryName(path) : null;

    private static bool SetFailure(Exception exception) =>
        SyncFailure(exception) || exception is FormatException or IndexOutOfRangeException;

    /// <summary>The plan underneath is read again as a file of a set opens.</summary>
    private void LayUnder(string file)
    {
        if (!DrawingSet.Is(session.Drawing)) return;
        var kind = DrawingSet.Get(session.Drawing, DrawingSet.KindKey);
        if (Disciplines.Tabs.FirstOrDefault(t => t.Name == DrawingSet.TabOfKind(kind)) is { } tab) Disciplines.Open(session.Drawing, tab);
        if (Levels.IsCentre(session.Drawing.CurrentLevel)) session.Drawing.CurrentLayer = Levels.CentreLayer;
        try { DrawingSet.LayUnder(session.Drawing, Path.GetDirectoryName(file)!); }
        catch (Exception exception) when (SetFailure(exception))
        {
            session.Problem($"The plan underneath could not be read. {exception.Message}");
        }
    }

    private void RedrawViews()
    {
        if (SetFolder() is not { } folder
            || DrawingSet.Get(session.Drawing, DrawingSet.KindKey) is not (DrawingSet.Architecture or DrawingSet.Structural)) return;
        try
        {
            foreach (var said in DrawingSet.Redraw(folder, session.Drawing)) session.Say(said);
        }
        catch (Exception exception) when (SetFailure(exception))
        {
            session.Problem($"Sections and elevations could not be drawn again. {exception.Message}");
        }
    }

    // The building file ARTO Model raises, kept up with the plans. The drawing is saved whether or not it can be written.
    private void WriteModel()
    {
        if (path is null || DrawingSet.Get(session.Drawing, DrawingSet.KindKey) is not ("" or DrawingSet.Architecture or DrawingSet.Structural)) return;
        try
        {
            if (ModelExport.Write(session.Drawing, path) is { } written) session.Say($"{Path.GetFileName(written)} is ready for ARTO Model.");
        }
        catch (Exception exception) when (SetFailure(exception))
        {
            session.Problem($"The file for ARTO Model could not be written. {exception.Message}");
        }
    }

    // Leaving one file of the set for another saves it, so that nothing is asked at every change of floor.
    private async Task<bool> Leave() => session.Drawing.Version == savedVersion || (path is not null && skipped == 0 ? await Save(false) : await Discard());

    private async Task DrawingFiles(string argument)
    {
        // The command that asked for this is finished first.
        await Task.Yield();
        var words = argument.Split(' ');
        try
        {
            if (words[0] == "Split") await Split();
            else if (words[0] == "List") await ChooseDrawing();
            else if (SetFolder() is { } folder)
            {
                var copy = words[0] == "Copy";
                var (kind, floor) = (words[copy ? 1 : 0], words[copy ? 2 : 1]);
                if (session.MeasureOnly && !DrawingSet.Exists(folder, session.Drawing, kind, floor))
                {
                    session.Problem($"There is no {kind.ToLowerInvariant()} drawing of {floor} yet. Switch to Draft to make it.");
                    Refresh();
                    return;
                }
                var copied = copy ? session.Drawing.Entities.Where(e => e.Level == session.Drawing.CurrentLevel
                    && e.Layer != References.Layer && e.Layer != Levels.Layer).ToList() : [];
                var blocks = session.Drawing.Blocks.ToList();
                var from = session.Drawing.Snapshot();
                if (!await Leave()) return;
                Load(DrawingSet.Open(folder, from, kind, floor));
                if (copied.Count > 0)
                    session.Change(drawing =>
                    {
                        foreach (var (name, block) in blocks) drawing.Blocks.TryAdd(name, block);
                        foreach (var entity in copied) drawing.Add(entity with { Level = floor });
                        drawing.Changed();
                    });
                if (copy) session.Say($"{copied.Count} objects copied to {floor}.");
            }
            else session.Problem("Save the drawing first; the files of the set are made beside it.");
        }
        catch (Exception exception) when (SetFailure(exception))
        {
            session.Problem($"Could not open the drawing. {exception.Message}");
        }
        Refresh();
    }

    private async Task Split()
    {
        if (path is null || skipped > 0)
        {
            session.Problem("Save the drawing as a DXF first; the files of the set are made beside it.");
            return;
        }
        var original = path;
        var answer = await Show("Split into floor and discipline files",
            $"A file is made beside {Path.GetFileName(original)} for each floor, discipline, section and elevation, and " +
            $"{Path.GetFileName(original)} is moved into the folder \"{DrawingSet.Originals}\". In ARTO the quantities of the one " +
            "drawing are replaced by those of each file, so rates entered against the old items do not carry over.",
            "Split", "Cancel");
        if (answer != ContentDialogResult.Primary || !await Save(false)) return;
        // The database is linked from the drawing before it goes.
        var database = LinkedDatabase();
        var files = DrawingSet.Split(original, session.Drawing);
        savedVersion = session.Drawing.Version;
        Load(files[0]);
        session.Say($"Made {files.Count} files: {string.Join(", ", files.Select(Path.GetFileName))}.");
        if (database is null) return;
        try { DrawingSet.Publish(database, original, files); }
        catch (Exception exception) when (SetFailure(exception))
        {
            session.Problem($"ARTO was not told of the split. Open each file once to send its quantities. {exception.Message}");
        }
    }

    private async Task ChooseDrawing()
    {
        if (SetFolder() is not { } folder) return;
        var name = DrawingSet.Get(session.Drawing, DrawingSet.NameKey);
        var parts = DrawingSet.List(folder, name);
        var list = new ListView { ItemsSource = parts, SelectionMode = ListViewSelectionMode.Single, MaxHeight = 420 };
        list.SelectedItem = parts.FirstOrDefault(p => path is not null && Path.GetFileNameWithoutExtension(path) == $"{name}-{p}");
        var box = new ContentDialog
        {
            Title = $"Drawings of {name}", Content = list, PrimaryButtonText = "Open", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = root.XamlRoot
        };
        if (await box.ShowAsync() != ContentDialogResult.Primary || list.SelectedItem is not string part || !await Leave()) return;
        Load(Path.Combine(folder, $"{name}-{part}.dxf"));
    }

    private async Task MakeView(string argument)
    {
        await Task.Yield();
        var words = argument.Split(' ');
        double Number(int i) => double.Parse(words[i], CultureInfo.InvariantCulture);
        if (SetFolder() is not { } folder)
        {
            session.Problem("Save the drawing first; the view is made as a file beside it.");
            Refresh();
            return;
        }
        try
        {
            var from = session.Drawing.Snapshot();
            if (!await Leave()) return;
            var file = DrawingSet.CreateView(folder, from, words[0] == "cut",
                new(Number(1), Number(2)), new(Number(3), Number(4)), new(Number(5), Number(6)));
            Load(file);
            session.Say("It is drawn again when a plan is saved. Add your own notes on layers other than A-SECT and A-ELEV.");
        }
        catch (Exception exception) when (SetFailure(exception))
        {
            session.Problem($"Could not draw the view. {exception.Message}");
            // A copy saved under its own name still belongs to the set, but is not among the plans that are read.
            var set = DrawingSet.Get(session.Drawing, DrawingSet.NameKey);
            if (path is not null && !Path.GetFileName(path).StartsWith(set + "-", StringComparison.OrdinalIgnoreCase))
                session.Say($"Views are drawn from the files named {set}-Architecture-…; {Path.GetFileName(path)} is not one of them.");
        }
        Refresh();
    }
}
