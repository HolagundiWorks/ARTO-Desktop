using Esti.Domain;

namespace Esti.Infrastructure;

/// <summary>
/// A project as ARTO Launcher keeps it: a folder for the drawings, and the drawing database in it that ARTO, ARTO Draft
/// and ARTO Sheets share. The project file is linked to that database when it is made, so nobody links it by hand.
/// </summary>
public static class ProjectFolders
{
    public const string Drawings = "Drawings";

    /// <summary>The folders every new project is given. ARTO Draft and ARTO Sheets work in the first.</summary>
    public static readonly string[] Subfolders = [Drawings, "Documents", "Estimates", "Site", "Visualisation", "Correspondence"];

    /// <summary>Where the project's drawings belong: beside its database. Null until the project is linked to one.</summary>
    public static string? DrawingFolder(Project project) =>
        project.Details.Profile.Sync is { File: { Length: > 0 } file } ? Path.GetDirectoryName(file) : null;

    /// <summary>A name for the project's folder and files that Windows accepts.</summary>
    public static string SafeName(params string[] parts)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string(string.Join(" ", parts.Where(part => !string.IsNullOrWhiteSpace(part)))
            .Select(c => invalid.Contains(c) ? '-' : c).Take(80).ToArray()).Trim().TrimEnd('.');
        return name.Length == 0 ? "Project" : name;
    }

    /// <summary>
    /// Makes a project folder under <paramref name="parent"/>: the project file, its subfolders, and the drawing database
    /// in the drawings folder.
    /// </summary>
    public static (Project Project, string File) Create(SqliteProjectWorkbook workbook, string parent, ProjectDetails details)
    {
        details = details.Validated();
        var name = SafeName(details.Number, details.Name);
        var folder = Path.Combine(parent, name);
        // A folder that already holds something is never taken over.
        for (var number = 2; Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any(); number++)
            folder = Path.Combine(parent, $"{name} ({number})");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name + ".esti");
        foreach (var subfolder in Subfolders) Directory.CreateDirectory(Path.Combine(folder, subfolder));
        var project = workbook.Create(file, details);
        return (Link(workbook, file, project, Path.Combine(folder, Drawings)), file);
    }

    /// <summary>Copy the workbook and drawing data to a fresh project with its own identity and database.</summary>
    public static (Project Project, string File) Duplicate(SqliteProjectWorkbook workbook, string source, string parent, ProjectDetails details)
    {
        var original = workbook.Open(source);
        var name = SafeName(details.Number, details.Name);
        var folder = Path.Combine(parent, name);
        for (var n = 2; Directory.Exists(folder); n++) folder = Path.Combine(parent, $"{name} ({n})");
        Directory.CreateDirectory(folder);
        foreach (var subfolder in Subfolders) Directory.CreateDirectory(Path.Combine(folder, subfolder));
        var file = Path.Combine(folder, name + ".esti");
        var drawings = Path.Combine(folder, Drawings);
        var database = Path.Combine(drawings, name + ProjectSync.Extension);
        var link = original.Details.Profile.Sync;
        if (link is not null)
        {
            using var from = DrawingDatabase.Connect(link.File);
            DrawingDatabase.Create(database);
            using var to = DrawingDatabase.Connect(database);
            from.BackupDatabase(to);
            using var transaction = to.BeginTransaction();
            DrawingDatabase.Put(to, transaction, "project/project.name", System.Text.Json.JsonSerializer.Serialize(details.Name));
            DrawingDatabase.Put(to, transaction, "project/project.number", System.Text.Json.JsonSerializer.Serialize(details.Number));
            transaction.Commit();
            foreach (var item in Directory.EnumerateFiles(Path.GetDirectoryName(link.File)!))
            {
                if (Path.GetExtension(item).Equals(".dxf", StringComparison.OrdinalIgnoreCase)
                    || item.EndsWith("-Model.json", StringComparison.OrdinalIgnoreCase))
                    File.Copy(item, Path.Combine(drawings, Path.GetFileName(item)));
            }
        }
        else DrawingDatabase.Create(database);
        var sync = link is null ? new ProjectSync(database) : link with { File = database };
        var copy = original with { Details = details with { Profile = original.Details.Profile with { Sync = sync } } };
        workbook.Duplicate(source, file, copy);
        return (workbook.SyncProject(file, workbook.Open(file)).Project, file);
    }

    /// <summary>
    /// Makes a project of a folder of drawings that has a database and no project file yet, taking the details from the
    /// database. The drawings stay where they are. A folder that has its one project file already gives that one back.
    /// </summary>
    public static (Project Project, string File) Adopt(SqliteProjectWorkbook workbook, string database)
    {
        database = Path.GetFullPath(database);
        var folder = Path.GetDirectoryName(database)!;
        var existing = Directory.GetFiles(folder, "*.esti").Where(file => Path.GetExtension(file).Equals(".esti", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (existing.Length > 1) throw new InvalidOperationException("The folder holds more than one project file; add the one you want.");
        if (existing.Length == 1) return (workbook.Open(existing[0]), existing[0]);
        if (Directory.GetFiles(folder, "*" + ProjectSync.Extension).Length > 1)
            throw new InvalidOperationException("The folder holds more than one drawing database.");

        DrawingDatabase.UseRollbackJournal(database);
        Dictionary<string, string> rows;
        using (var db = DrawingDatabase.Connect(database))
        using (var transaction = db.BeginTransaction())
            rows = DrawingDatabase.Read(db, transaction);
        string Said(string key) => rows.TryGetValue("project/" + key, out var json)
            && System.Text.Json.JsonDocument.Parse(json).RootElement is { ValueKind: System.Text.Json.JsonValueKind.String } value
            ? value.GetString()!.Trim() : "";

        var name = Said("project.name") is { Length: > 0 } said ? said : Path.GetFileNameWithoutExtension(database);
        var units = Said("project.system") is ProjectProfile.Imperial ? ProjectProfile.Imperial : ProjectProfile.Metric;
        var details = new ProjectDetails(Said("project.number"), name, Said("project.location"), Said("client.name"))
        {
            Profile = new ProjectProfile(ClientAddress: Said("client.address"))
            { UnitSystem = units, DrawingUnit = units == ProjectProfile.Imperial ? "ft" : "mm" }
        };
        var file = Path.Combine(folder, Path.GetFileNameWithoutExtension(database) + ".esti");
        var project = workbook.Create(file, details.Validated());
        return (Link(workbook, file, project, folder), file);
    }

    /// <summary>
    /// The drawing folder of a project file, giving one to a project that has none. A folder that is plainly this
    /// project's drawing folder already is used. Otherwise the project gets a folder of its own, so that a file lying in
    /// a general folder never takes over the drawings there.
    /// </summary>
    public static string Ensure(Esti.Application.IProjectWorkbook workbook, string file)
    {
        var project = workbook.OpenReadOnly(file).Project;
        // An already linked project is left to ARTO to keep in step, since ARTO may have it open.
        if (project.Details.Profile.Sync is { File: var database } && System.IO.File.Exists(database))
        {
            DrawingDatabase.UseRollbackJournal(database);
            return Path.GetDirectoryName(database)!;
        }
        var beside = Path.GetDirectoryName(Path.GetFullPath(file))!;
        var folder = Directory.GetFiles(beside, "*.esti").Length == 1
            && Directory.GetFiles(beside, "*" + ProjectSync.Extension).Length == 1
            ? beside : Path.Combine(beside, SafeName(project.Details.Number, project.Details.Name));
        return DrawingFolder(Link(workbook, file, workbook.Open(file), folder))!;
    }

    /// <summary>
    /// Links a project to the drawing database of a folder, making the database when there is none, and writes the
    /// project's details into it. A project that is already linked to a database that is there is only brought up to date.
    /// </summary>
    public static Project Link(Esti.Application.IProjectWorkbook workbook, string file, Project project, string folder)
    {
        if (project.Details.Profile.Sync is not { File: var linked } || !System.IO.File.Exists(linked))
        {
            Directory.CreateDirectory(folder);
            var found = Directory.GetFiles(folder, "*" + ProjectSync.Extension);
            if (found.Length > 1)
                throw new InvalidOperationException("The folder holds more than one drawing database; choose another folder.");
            var database = found.Length == 1 ? found[0]
                : Path.Combine(Path.GetFullPath(folder), SafeName(project.Details.Number, project.Details.Name) + ProjectSync.Extension);
            if (found.Length == 0) DrawingDatabase.Create(database);
            var sync = new ProjectSync(database)
            { Standards = project.Details.Profile.Sync?.Standards, Drawings = project.Details.Profile.Sync?.Drawings };
            project = workbook.Save(file, project with
            { Details = project.Details with { Profile = project.Details.Profile with { Sync = sync } } });
        }
        return workbook.SyncProject(file, project).Project;
    }
}
