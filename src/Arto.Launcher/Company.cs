using Esti.Domain;
using Esti.Infrastructure;

namespace Arto.Launcher;

/// <summary>One project of the company's list. <see cref="Problem"/> says why it could not be read.</summary>
internal sealed record Entry(string File, Project? Project, string Problem)
{
    public string Title => Project is null ? Path.GetFileNameWithoutExtension(File)
        : $"{Project.Details.Number}  {Project.Details.Name}".Trim();

    public override string ToString() => Title;
}

/// <summary>The company ARTO works in, read and written exactly where ARTO keeps it, so both show the same projects.</summary>
internal sealed class Company
{
    private readonly string data;
    private readonly bool portable;
    private readonly SqliteProjectWorkbook workbook = new();
    private CompanyWorkspace workspace;

    /// <param name="artoFolder">Where ARTO is installed, or null. A portable ARTO keeps its data beside itself.</param>
    public Company(string? artoFolder)
    {
        portable = artoFolder is not null && System.IO.File.Exists(Path.Combine(artoFolder, "ESTI.portable"));
        data = portable ? Path.Combine(artoFolder!, "Data")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ESTI");
        var folder = data;
        var last = Path.Combine(data, "company.txt");
        if (System.IO.File.Exists(last) && System.IO.File.ReadAllText(last).Trim() is { Length: > 0 } kept
            && CompanyWorkspace.IsCompany(kept)) folder = kept;
        workspace = Open(folder);
    }

    public string Folder => workspace.Folder;
    public string ProjectsFolder => workspace.ProjectsFolder;
    public CompanyAccounts Accounts => new(Folder);
    private OfficeDirectory Office => new(Path.Combine(Folder, "office.json"));

    public string Name => Office.Read().Company.Name;

    private CompanyWorkspace Open(string folder)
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
        return opened;
    }

    /// <summary>Changes to the company in <paramref name="folder"/>, making one there when <paramref name="create"/> is set.</summary>
    public void Use(string folder, bool create)
    {
        if (create) Open(folder).Create();
        workspace = Open(folder);
        Directory.CreateDirectory(data);
        System.IO.File.WriteAllText(Path.Combine(data, "company.txt"), workspace.Folder);
    }

    public IReadOnlyList<Entry> Projects() => workspace.Projects().Select(Read)
        .OrderByDescending(entry => entry.Title, StringComparer.OrdinalIgnoreCase).ToList();

    private Entry Read(string file)
    {
        if (!System.IO.File.Exists(file)) return new(file, null, "The project file is not there.");
        try { return new(file, workbook.OpenReadOnly(file).Project, ""); }
        catch (Exception error) when (Expected(error)) { return new(file, null, error.Message); }
    }

    internal static bool Expected(Exception error) => error is IOException or UnauthorizedAccessException or InvalidDataException
        or InvalidOperationException or ArgumentException or System.Data.Common.DbException or System.Text.Json.JsonException
        or System.ComponentModel.Win32Exception;

    /// <summary>The next project code, the company's name and details, a folder and a linked drawing database.</summary>
    public string Create(ProjectDetails details, string parent)
    {
        details = details.Validated();
        var numbering = new EntityNumbering(Path.Combine(Folder, "numbering.sqlite"));
        if (details.Number.Length == 0)
            details = details with { Number = numbering.Reserve(NumberedEntity.Project, DateOnly.FromDateTime(DateTime.Now)) };
        var office = Office;
        var own = office.Read().Company;
        if (own.Name.Length > 0)
            details = details with
            {
                Profile = details.Profile with
                { Company = own.Name, CompanyAddress = own.Address ?? "", CompanyDirectoryDetails = office.Snapshot(own) }
            };
        var (project, file) = ProjectFolders.Create(workbook, parent, details);
        if (project.Details.Number.StartsWith("PRJ-", StringComparison.OrdinalIgnoreCase))
            numbering.RecordCommitted(NumberedEntity.Project, project.Details.Number, project.Id);
        workspace.Add(file);
        return file;
    }

    /// <summary>Saves changed details, and sends them to the drawings.</summary>
    public void Save(string file, ProjectDetails details)
    {
        var project = workbook.Open(file);
        project = workbook.Save(file, project with { Details = details.Validated() });
        if (project.Details.Profile.Sync is { File: var database } && System.IO.File.Exists(database))
            workbook.SyncProject(file, project);
    }

    /// <summary>The project's drawing folder. A project made before the launcher is given one first.</summary>
    public string DrawingFolder(string file) => ProjectFolders.Ensure(workbook, file);

    /// <summary>Lists a project file, or makes one for a folder of drawings given by its database. Returns the file.</summary>
    public string Add(string file)
    {
        if (Path.GetExtension(file).Equals(ProjectSync.Extension, StringComparison.OrdinalIgnoreCase))
        {
            (var project, file) = ProjectFolders.Adopt(workbook, file);
            if (project.Details.Number.StartsWith("PRJ-", StringComparison.OrdinalIgnoreCase))
                new EntityNumbering(Path.Combine(Folder, "numbering.sqlite"))
                    .RecordCommitted(NumberedEntity.Project, project.Details.Number, project.Id);
        }
        // Read first, so only a project file joins the list.
        workbook.OpenReadOnly(file);
        workspace.Add(file);
        return file;
    }

    public void Remove(string file) => workspace.Remove(file);

    /// <summary>Whether other PCs reach the company folder by a network path, as far as this PC can tell.</summary>
    public bool OnNetwork => Folder.StartsWith(@"\\", StringComparison.Ordinal)
        || Path.GetPathRoot(Folder) is { Length: > 0 } root && new DriveInfo(root) is { DriveType: DriveType.Network };
}
