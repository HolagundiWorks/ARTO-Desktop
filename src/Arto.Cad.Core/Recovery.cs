namespace Arto.Cad;

/// <summary>
/// A copy of unsaved work, so that a crash or a power cut does not lose it. Each window holds a lock on its own copy; a
/// copy that nothing holds was left behind and can be recovered.
/// </summary>
public sealed class Recovery : IDisposable
{
    private readonly string folder;
    private readonly string own;
    private readonly FileStream held;
    private string? project;

    public Recovery(string folder)
    {
        this.folder = folder;
        Directory.CreateDirectory(folder);
        own = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".dxf");
        held = Lock(own);
    }

    private static FileStream Lock(string copy) =>
        new(Path.ChangeExtension(copy, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

    // One writer at a time, and a copy no longer wanted is not written after all.
    private readonly object writing = new();
    private int wanted;

    public void Keep(Drawing drawing)
    {
        lock (writing)
        {
            if (project is not null) File.WriteAllText(own + ".project", project);
            Dxf.Save(drawing, own);
        }
    }

    /// <summary>
    /// Keeps the drawing as it is now without holding up the window: the copy of it is taken at once and written on
    /// another thread.
    /// </summary>
    public Task KeepLater(Drawing drawing)
    {
        var copy = drawing.Snapshot();
        var asked = Volatile.Read(ref wanted);
        return Task.Run(() =>
        {
            lock (writing)
                if (asked == wanted) Keep(copy);
        });
    }

    /// <summary>The work is saved or given up, so the copy is not needed.</summary>
    public void Clear()
    {
        lock (writing)
        {
            wanted++;
            Delete(own);
        }
    }

    /// <summary>Recovery copies belong to the specific drawing selected by the launcher.</summary>
    public void Scope(string path)
    {
        lock (writing)
        {
            wanted++;
            project = Path.GetFullPath(path);
        }
    }

    /// <summary>The newest copy left behind by a window that did not close, or null.</summary>
    public string? Left() => new DirectoryInfo(folder).GetFiles("*.dxf")
        .Where(f => !f.FullName.Equals(own, StringComparison.OrdinalIgnoreCase) && !Held(f.FullName)
            && (project is null ? !File.Exists(f.FullName + ".project")
                : File.Exists(f.FullName + ".project") && File.ReadAllText(f.FullName + ".project").Equals(project, StringComparison.OrdinalIgnoreCase)))
        .OrderByDescending(f => f.LastWriteTimeUtc)
        .Select(f => f.FullName).FirstOrDefault();

    public static void Delete(string copy)
    {
        File.Delete(copy);
        File.Delete(copy + ".project");
        File.Delete(copy + ".bak");
    }

    private static bool Held(string copy)
    {
        try
        {
            using var probe = Lock(copy);
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>Releases the lock. A copy not cleared stays to be recovered.</summary>
    public void Dispose() => held.Dispose();
}
