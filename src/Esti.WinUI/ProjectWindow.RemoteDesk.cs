using Esti.Domain;
using Esti.Infrastructure;

namespace Esti.WinUI;

/// <summary>A company on a server PC. Its projects and drawings are opened through the server's shared folder.</summary>
internal sealed class RemoteDesk(OfficeClient client)
{
    private OfficeClient client = client;
    private string share = "";

    public string User => client.User;
    public UserRole Role => client.Role;
    public string Address => client.Address;

    /// <summary>
    /// Brings the server's company records (name, rates, logos, mapped items) into the company ARTO uses on this PC, so
    /// estimates here use the same ones. <paramref name="ask"/> is asked before records of this PC's own are replaced.
    /// </summary>
    public async Task TakeRecords(string folder, Func<Task<bool>> ask)
    {
        // The PC that serves a company holds the originals.
        if (File.Exists(Path.Combine(folder, OfficeCertificate.FileName))) return;
        var link = OfficeRecords.Link(folder) is { } found && found.Fingerprint == client.Fingerprint ? found : null;
        if (await client.Records(link?.Version ?? "") is not { } content) return;
        if (link is null && new OfficeDirectory(Path.Combine(folder, "office.json")).Read().Company.Name.Length > 0 && !await ask()) return;
        OfficeRecords.Apply(folder, content, client.Fingerprint, client.Address);
    }

    public async Task<DeskState> Read()
    {
        var state = await client.Desk();
        share = state.Share;
        var projects = state.Projects.Select(entry => entry with { File = Reached(entry.File) }).ToArray();
        return state with { Projects = projects };
    }

    private string Reached(string place) => share.Length == 0 || place.Length == 0 ? "" : Path.Combine(share, place);

    public Task<string> Create(ProjectDetails details) => client.CreateProject(details);
    public Task<string> Duplicate(DeskProject project, string name) => client.DuplicateProject(project.Key, name);

    public Task Save(DeskProject project, ProjectDetails details) => client.SaveProject(project.Key, details);

    public async Task<string> DrawingFolder(DeskProject project)
    {
        var folder = Reached(await client.DrawingFolder(project.Key));
        return Directory.Exists(folder) ? folder
            : throw new InvalidOperationException($"The shared folder cannot be reached from this PC: {folder}");
    }

    public async Task ChangeUser(DeskUserChange change)
    {
        await client.ChangeUser(change);
        // A changed password ends the session, so this PC signs in again with the new one.
        if (change.Action == DeskUserChange.SetPassword && change.Name.Equals(client.User, StringComparison.OrdinalIgnoreCase))
        {
            var cut = client.Address.LastIndexOf(':');
            client = await OfficeClient.SignIn(client.Address[..cut], int.Parse(client.Address[(cut + 1)..],
                System.Globalization.CultureInfo.InvariantCulture), client.Fingerprint, client.User, change.Password);
        }
    }
}
