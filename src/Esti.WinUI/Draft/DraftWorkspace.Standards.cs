using Microsoft.UI.Xaml;
using Windows.Storage.Pickers;

namespace Arto.Cad;

internal sealed partial class DraftWorkspace
{
    // Where the drawing's shared database is.
    private const string LinkKey = "arto.db";

    private SharedSync? shared;
    private (string? Path, long Version, long Revision) inStep;
    private DispatcherTimer? syncTimer;

    private string? projectDatabase;
    private string? LinkedDatabase() => projectDatabase;

    /// <summary>SYNC: connects the drawing to the database beside it, making one when there is none.</summary>
    private void SyncProject()
    {
        try
        {
            if (path is null)
            {
                session.Problem("Save the drawing first; its database is made beside it.");
                return;
            }
            var file = projectDatabase ?? throw new InvalidOperationException("Open a project first.");
            var link = ProjectFile.Remember(path, file);
            if (session.Drawing.Info.GetValueOrDefault(LinkKey, "") != link)
                session.Change(drawing =>
                {
                    drawing.Info[LinkKey] = link;
                    drawing.Changed();
                });
            (shared, inStep) = (null, default);
            KeepInStep(true);
            session.Say($"Sharing with ARTO through {System.IO.Path.GetFileName(file)}. Changes now go both ways as you work.");
        }
        catch (Exception exception) when (SyncFailure(exception))
        {
            session.Problem($"Could not sync. {exception.Message}");
        }
        finally { Refresh(); }
    }

    private static bool SyncFailure(Exception exception) => exception is IOException or UnauthorizedAccessException or InvalidDataException
        or InvalidOperationException or ArgumentException or System.Data.Common.DbException or System.Text.Json.JsonException;

    // Looked at once a second: cheap until the drawing or the database has changed.
    private void StartSync()
    {
        syncTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        var said = "";
        syncTimer.Tick += (_, _) =>
        {
            // A command under way keeps the drawing it started with.
            if (session.Busy) return;
            try
            {
                if (KeepInStep(false)) Refresh();
                said = "";
            }
            catch (Exception exception) when (SyncFailure(exception))
            {
                // Said once, not every second.
                if (said != exception.Message) { session.Problem($"Could not sync. {exception.Message}"); Refresh(); }
                said = exception.Message;
            }
        };
        syncTimer.Start();
    }

    private bool KeepInStep(bool always)
    {
        if (LinkedDatabase() is not { } file) return false;
        if (shared?.File != file) (shared, inStep) = (new SharedSync(file, projectLevels: true), default);
        if (!always && inStep == (path, session.Drawing.Version, SharedDatabase.Revision(file))) return false;
        var floors = Storeys();
        var took = shared.Sync(session.Drawing, path is null ? null : System.IO.Path.GetFileName(path), session.Apply);
        if (took && Storeys() != floors) RedrawLevels();
        inStep = (path, session.Drawing.Version, SharedDatabase.Revision(file));
        if (took) session.Say("Updated from ARTO.");
        return took;
    }

    private string Storeys() => string.Join('|', session.Drawing.Levels.Where(l => Levels.IsFloor(l.Name)).Select(l => $"{l.Name} {l.Elevation:R}"));

    /// <summary>The project's levels have changed: every section and elevation is drawn to them, open or not.</summary>
    private void RedrawLevels()
    {
        if (SetFolder() is not { } folder) return;
        try
        {
            if (DrawingSet.Get(session.Drawing, DrawingSet.KindKey) == DrawingSet.View)
                session.Apply(drawing => DrawingSet.RedrawOpen(folder, drawing));
            foreach (var said in DrawingSet.Redraw(folder, session.Drawing, path)) session.Say(said);
        }
        catch (Exception exception) when (SetFailure(exception))
        {
            session.Problem($"Sections and elevations could not be drawn again. {exception.Message}");
        }
    }

    /// <summary>A drawing opened or first saved in a project folder joins the database there, without being asked.</summary>
    private void NoticeProject()
    {
        if (projectDatabase is not null) SyncProject();
    }

    /// <summary>Only the open project's folder may supply the drawing and its database.</summary>
    private async Task OpenFolder(string folder)
    {
        try
        {
            folder = System.IO.Path.GetFullPath(folder);
            var databases = Directory.GetFiles(folder, "*" + SharedDatabase.Extension);
            if (databases.Length != 1) throw new InvalidOperationException("The project must have one drawing database. Check the project folder.");
            projectDatabase = databases[0];
            var name = Path.GetFileNameWithoutExtension(projectDatabase);
            var plan = DrawingSet.ProjectPlan(folder, name);
            if (plan is not null)
            {
                Load(plan);
                return;
            }
            var fresh = session.Drawing.Snapshot();
            shared = new SharedSync(projectDatabase, projectLevels: true);
            shared.Sync(fresh, null, change => change(fresh));
            var floor = DrawingSet.LowestFloor(fresh);
            session.Load(DrawingSet.Part(fresh, name, DrawingSet.Architecture, floor));
            (path, suggested) = (System.IO.Path.Combine(folder, DrawingSet.FileName(name, DrawingSet.Architecture, floor)), name);
            recovery.Scope(path);
            session.Drawing.Info[LinkKey] = Path.GetFileName(projectDatabase);
            await Save(false);
            KeepInStep(true);
            Refresh();
        }
        catch (Exception exception) when (SyncFailure(exception))
        {
            session.Problem($"Could not open the project folder. {exception.Message}");
            Refresh();
        }
    }

    private async Task Underlay(string action)
    {
        var files = new List<(string Name, string File)>();
        if (action == "Reload")
        {
            foreach (var (name, kept) in References.All(session.Drawing))
                if (ProjectFile.Beside(path, kept) is { } found && !found.EndsWith(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) files.Add((name, found));
                else session.Say($"{kept} is not there.");
        }
        else
        {
            var picker = Owned(new FileOpenPicker());
            picker.FileTypeFilter.Add(".dxf");
            if (await picker.PickSingleFileAsync() is not { } picked) return;
            files.Add((References.Name(picked.Path), picked.Path));
        }
        foreach (var (name, file) in files)
        {
            try
            {
                var other = Read(file).Drawing;
                session.Change(drawing => References.Attach(drawing, other, name, ProjectFile.Remember(path, file)));
                session.Say($"{Path.GetFileName(file)} is underneath.");
            }
            catch (Exception exception) when (Unreadable(exception) || exception is InvalidOperationException)
            {
                session.Problem($"Could not read {Path.GetFileName(file)}. {exception.Message}");
            }
        }
        if (action != "Reload" && files.Count > 0) canvas.Fit();
        Refresh();
    }

}
