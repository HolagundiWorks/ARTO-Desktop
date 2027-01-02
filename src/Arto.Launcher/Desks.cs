using Esti.Domain;
using Esti.Infrastructure;

namespace Arto.Launcher;

/// <summary>Where the launcher's projects and users are: in a company on this PC, or on a server.</summary>
internal interface IDesk
{
    /// <summary>The signed-in user's name; empty for a company that has no users.</summary>
    string User { get; }
    UserRole Role { get; }
    Task<DeskState> Read();
    /// <summary>Creates a project and returns its key.</summary>
    Task<string> Create(ProjectDetails details, string parent);
    Task<string> Duplicate(DeskProject project, string name);
    Task Save(DeskProject project, ProjectDetails details);
    /// <summary>The project's drawing folder as this PC opens it.</summary>
    Task<string> DrawingFolder(DeskProject project);
    Task ChangeUser(DeskUserChange change);
}

/// <summary>The company ARTO works in, read and written where ARTO keeps it, so both show the same projects.</summary>
internal sealed class LocalDesk : IDesk
{
    private readonly string data;
    private readonly bool portable;
    private CompanyUser? user;

    public SqliteProjectWorkbook Workbook { get; } = new(requireFrozenSpecifications: true);
    public CompanyDesk Company { get; private set; }

    /// <param name="artoFolder">Where ARTO is installed, or null. A portable ARTO keeps its data beside itself.</param>
    public LocalDesk(string? artoFolder)
    {
        portable = artoFolder is not null && File.Exists(Path.Combine(artoFolder, "ESTI.portable"));
        data = portable ? Path.Combine(artoFolder!, "Data")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ESTI");
        var folder = data;
        var last = Path.Combine(data, "company.txt");
        if (File.Exists(last) && File.ReadAllText(last).Trim() is { Length: > 0 } kept && CompanyWorkspace.IsCompany(kept)) folder = kept;
        Company = Open(folder);
    }

    public string Folder => Company.Workspace.Folder;
    public string ProjectsFolder => Company.Workspace.ProjectsFolder;
    public CompanyAccounts Accounts => new(Folder);
    public string User => user?.Name ?? "";
    public UserRole Role => user?.Role ?? UserRole.Administrator;

    /// <summary>Whether other PCs reach the company folder by a network path, as far as this PC can tell.</summary>
    public bool OnNetwork => Folder.StartsWith(@"\\", StringComparison.Ordinal)
        || Path.GetPathRoot(Folder) is { Length: > 0 } root && new DriveInfo(root) is { DriveType: DriveType.Network };

    private CompanyDesk Open(string folder)
    {
        var first = Path.GetFullPath(folder).Equals(Path.GetFullPath(data), StringComparison.OrdinalIgnoreCase);
        var projects = !first ? Path.Combine(folder, "Projects") : portable ? Path.Combine(data, "Projects")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ESTI Projects");
        var opened = new CompanyWorkspace(folder, projects);
        // As in ARTO: the first company's list starts with the projects opened before it existed.
        if (first)
        {
            Directory.CreateDirectory(data);
            opened.Create(new SqliteProjectHistory(Path.Combine(data, "preferences.sqlite")).ReadRecent().Select(item => item.Path));
        }
        return new(opened, Workbook);
    }

    public void SignedIn(CompanyUser? who) => user = who;

    /// <summary>Changes to the company in <paramref name="folder"/>, making one there when <paramref name="create"/> is set.</summary>
    public void Use(string folder, bool create)
    {
        if (create) Open(folder).Workspace.Create();
        Company = Open(folder);
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(data, "company.txt"), Folder);
    }

    public Task<DeskState> Read() => Task.FromResult(new DeskState(Company.Name,
        Company.Workspace.Projects().Select(file => Company.Read(file, file) is var entry && entry.Project is null
                ? entry with { Key = file } : entry)
            .OrderByDescending(entry => entry.Title, StringComparer.OrdinalIgnoreCase).ToArray(),
        Accounts.Users().Select(other => new DeskUser(other.Name, other.Role)).ToArray()));

    public Task<string> Create(ProjectDetails details, string parent) => Task.FromResult(Company.Create(details, parent));
    public Task<string> Duplicate(DeskProject project, string name) => Task.FromResult(Company.Duplicate(project.File, name));

    public Task Save(DeskProject project, ProjectDetails details)
    {
        Company.Save(project.File, details);
        return Task.CompletedTask;
    }

    public Task<string> DrawingFolder(DeskProject project)
    {
        var linked = project.Project is { } known && ProjectFolders.DrawingFolder(known) is { } there && Directory.Exists(there);
        if (!linked && Role == UserRole.Viewer)
            throw new InvalidOperationException("This project has no drawing folder yet, and a viewer cannot make one.");
        return Task.FromResult(Company.DrawingFolder(project.File));
    }

    public async Task ChangeUser(DeskUserChange change)
    {
        var (accounts, by) = (Accounts, user);
        await Task.Run(() => change.Apply(accounts, by));
        // Whoever turns sign-in on is its first administrator and stays signed in; a changed user is read again.
        if (by is null && change.Action == DeskUserChange.Add) user = accounts.Users()[0];
        else if (by is not null) user = accounts.Users().FirstOrDefault(other => other.Name == by.Name) ?? by;
    }
}

/// <summary>A company on a server PC. Its projects and drawings are opened through the server's shared folder.</summary>
internal sealed class RemoteDesk(OfficeClient client) : IDesk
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

    public async Task<string> Create(ProjectDetails details, string parent) => await client.CreateProject(details);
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
