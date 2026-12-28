namespace Esti.Infrastructure;

/// <summary>
/// Says who has a project open in an app, so that someone else on a shared drive is told before opening it too. The
/// marker is held open, so Windows lets it go even when the PC or the program stops without closing it.
/// </summary>
public sealed class ProjectUse : IDisposable
{
    private readonly FileStream marker;

    private ProjectUse(FileStream marker) => this.marker = marker;

    /// <summary>
    /// Marks the project as open in <paramref name="app"/>. Null when someone already has it, and
    /// <paramref name="holder"/> then says who.
    /// </summary>
    public static ProjectUse? Take(string projectFolder, SuiteApp app, string who, out string holder)
    {
        var path = Path.Combine(projectFolder, $".open-in-{app.ToString().ToLowerInvariant()}");
        holder = "";
        try
        {
            var marker = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, 4096, FileOptions.DeleteOnClose);
            marker.SetLength(0);
            marker.Write(System.Text.Encoding.UTF8.GetBytes(who));
            marker.Flush();
            File.SetAttributes(path, FileAttributes.Hidden);
            return new(marker);
        }
        catch (IOException)
        {
            // Not readable only if it vanished or the drive is gone, which the caller's next step will report.
            using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(held);
            holder = reader.ReadToEnd();
            return null;
        }
    }

    public void Dispose() => marker.Dispose();
}
