using System.Text.Json;
using Esti.Domain;

namespace Esti.Infrastructure;

/// <summary>A project as ARTO Launcher shows it. <see cref="File"/> is where this PC opens it, or empty when it cannot.</summary>
public sealed record DeskProject(string Key, string File, Project? Project, string Problem)
{
    public string Title => Project is null ? Key : $"{Project.Details.Number}  {Project.Details.Name}".Trim();

    public override string ToString() => Title;
}

public sealed record DeskUser(string Name, UserRole Role);

public sealed record DeskState(string Company, DeskProject[] Projects, DeskUser[] Users, string Share = "");

/// <summary>How the launcher serves its company to other PCs: kept in the company folder.</summary>
/// <param name="Share">The network path of the company's projects folder, as other PCs open it.</param>
public sealed record LauncherServer(bool On = false, int Port = OfficeServer.DefaultPort, string Share = "")
{
    public const string FileName = "launcher-server.json";

    public static LauncherServer Read(string companyFolder)
    {
        var path = Path.Combine(companyFolder, FileName);
        return File.Exists(path) ? JsonData.Read<LauncherServer>(path, "launcher server settings") : new();
    }

    public void Write(string companyFolder) => File.WriteAllText(Path.Combine(companyFolder, FileName), JsonSerializer.Serialize(this));

    /// <summary>Whether a network path leads to the projects folder, shown by a marker made in one and seen in the other.</summary>
    public static bool Reaches(string share, string projectsFolder)
    {
        Directory.CreateDirectory(projectsFolder);
        var marker = $".share-check-{Guid.NewGuid():N}";
        var made = Path.Combine(projectsFolder, marker);
        File.WriteAllText(made, "");
        try { return File.Exists(Path.Combine(share, marker)); }
        finally { File.Delete(made); }
    }
}

/// <summary>A change to the company's accounts.</summary>
public sealed record DeskUserChange(string Action, string Name, string Password = "", UserRole Role = UserRole.Viewer)
{
    public const string Add = "add", SetRole = "role", SetPassword = "password", Remove = "remove";

    /// <summary>Makes the change for <paramref name="by"/>: an administrator changes anyone, others their own password.</summary>
    public void Apply(CompanyAccounts accounts, CompanyUser? by)
    {
        var own = Action == SetPassword && by is not null && by.Name.Equals(Name, StringComparison.OrdinalIgnoreCase);
        if (!own && by is { Administrator: false }) throw new InvalidOperationException("Only an administrator can manage users.");
        switch (Action)
        {
            case Add: accounts.Add(Name, Password, Role); break;
            case SetRole: accounts.SetRole(Name, Role); break;
            case SetPassword: accounts.SetPassword(Name, Password); break;
            case Remove: accounts.Remove(Name); break;
            default: throw new InvalidOperationException("That change is not known.");
        }
    }
}

/// <summary>The work on a company's projects that the launcher does, on the PC that holds the company.</summary>
public sealed class CompanyDesk(CompanyWorkspace workspace, SqliteProjectWorkbook workbook)
{
    public CompanyWorkspace Workspace => workspace;
    private OfficeDirectory Office => new(Path.Combine(workspace.Folder, "office.json"));
    private EntityNumbering Numbering => new(Path.Combine(workspace.Folder, "numbering.sqlite"));

    public string Name => Office.Read().Company.Name;

    public DeskProject Read(string key, string file)
    {
        if (!File.Exists(file)) return new(key, file, null, "The project file is not there.");
        try { return new(key, file, workbook.OpenReadOnly(file).Project, ""); }
        catch (Exception error) when (Expected(error)) { return new(key, file, null, error.Message); }
    }

    public static bool Expected(Exception error) => error is IOException or UnauthorizedAccessException or InvalidDataException
        or InvalidOperationException or ArgumentException or System.Data.Common.DbException or JsonException
        or System.ComponentModel.Win32Exception;

    /// <summary>The next project code, the company's name and details, a folder and a linked drawing database.</summary>
    public string Create(ProjectDetails details, string parent)
    {
        details = details.Validated();
        if (details.Number.Length == 0)
            details = details with { Number = Numbering.Reserve(NumberedEntity.Project, DateOnly.FromDateTime(DateTime.Now)) };
        var office = Office;
        var own = office.Read().Company;
        if (own.Name.Length > 0)
            details = details with
            {
                Profile = details.Profile with
                { Company = own.Name, CompanyAddress = own.Address ?? "", CompanyDirectoryDetails = office.Snapshot(own) }
            };
        var (project, file) = ProjectFolders.Create(workbook, parent, details);
        Committed(project);
        workspace.Add(file);
        return file;
    }

    public string Duplicate(string file, string name)
    {
        var source = workbook.Open(file);
        var number = Numbering.Reserve(NumberedEntity.Project, DateOnly.FromDateTime(DateTime.Now));
        var details = (source.Details with { Number = number, Name = name }).Validated();
        var (project, copy) = ProjectFolders.Duplicate(workbook, file, workspace.ProjectsFolder, details);
        Committed(project);
        workspace.Add(copy);
        return copy;
    }

    private void Committed(Project project)
    {
        if (project.Details.Number.StartsWith("PRJ-", StringComparison.OrdinalIgnoreCase))
            Numbering.RecordCommitted(NumberedEntity.Project, project.Details.Number, project.Id);
    }

    /// <summary>Saves changed details, and sends them to the drawings. Refused while someone has the project open in ARTO.</summary>
    public void Save(string file, ProjectDetails details)
    {
        using var free = ProjectUse.Take(Path.GetDirectoryName(Path.GetFullPath(file))!, SuiteApp.Arto, "Editing in ARTO Launcher", out var holder)
            // ARTO holds the project's version while it has it open, so a change from here would make its next save fail.
            ?? throw new InvalidOperationException($"{holder} has this project open in ARTO. Close it there before editing its details.");
        var project = workbook.Open(file);
        project = workbook.Save(file, project with { Details = details.Validated() });
        if (project.Details.Profile.Sync is { File: var database } && File.Exists(database))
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
            Committed(project);
        }
        // Read first, so only a project file joins the list.
        workbook.OpenReadOnly(file);
        workspace.Add(file);
        return file;
    }
}
