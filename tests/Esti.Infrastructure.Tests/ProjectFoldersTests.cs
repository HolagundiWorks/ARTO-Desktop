using Esti.Domain;
using Esti.Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Esti.Infrastructure.Tests;

public sealed class ProjectFoldersTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("esti-folders-").FullName;
    private readonly SqliteProjectWorkbook workbook = new();

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(directory, true);
    }

    private static Dictionary<string, string> Rows(string file)
    {
        using var db = DrawingDatabase.Connect(file);
        using var transaction = db.BeginTransaction();
        return DrawingDatabase.Read(db, transaction);
    }

    private static ProjectDetails House(string name = "Test house") =>
        new("PRJ-1", name, "Hospet", "A Client") { Profile = new ProjectProfile(ClientAddress: "1 Road") { UnitSystem = "metric", DrawingUnit = "mm" } };

    [Fact]
    public void A_new_project_has_its_folder_and_linked_database()
    {
        var (project, file) = ProjectFolders.Create(workbook, directory, House());

        var folder = Path.GetDirectoryName(file)!;
        Assert.Equal(Path.Combine(directory, "PRJ-1 Test house"), folder);
        Assert.All(ProjectFolders.Subfolders, name => Assert.True(Directory.Exists(Path.Combine(folder, name))));
        Assert.Equal(Path.Combine(folder, "Drawings"), ProjectFolders.DrawingFolder(project));
        var rows = Rows(project.Details.Profile.Sync!.File);
        Assert.Contains("Test house", rows["project/project.name"]);
        Assert.Contains("A Client", rows["project/client.name"]);
        Assert.Contains("metric", rows["project/project.system"]);
        Assert.Equal(project.Version, workbook.Open(file).Version);
    }

    [Fact]
    public void Duplicate_has_an_independent_workbook_database_and_drawings()
    {
        var (source, original) = ProjectFolders.Create(workbook, directory, House());
        var drawings = ProjectFolders.DrawingFolder(source)!;
        File.WriteAllText(Path.Combine(drawings, "Ground.dxf"), "0\nEOF\n");
        var (copy, file) = ProjectFolders.Duplicate(workbook, original, directory,
            source.Details with { Number = "PRJ-2", Name = "New house" });
        Assert.NotEqual(source.Id, copy.Id);
        Assert.NotEqual(source.Details.Profile.Sync!.File, copy.Details.Profile.Sync!.File);
        Assert.Equal(copy.Details.Profile.Sync.File, workbook.Open(file).Details.Profile.Sync!.File);
        Assert.True(File.Exists(Path.Combine(ProjectFolders.DrawingFolder(copy)!, "Ground.dxf")));
        Assert.Contains("New house", Rows(copy.Details.Profile.Sync.File)["project/project.name"]);
        Assert.Contains("Test house", Rows(source.Details.Profile.Sync.File)["project/project.name"]);
    }

    [Fact]
    public void A_second_project_of_the_same_name_gets_its_own_folder()
    {
        var first = ProjectFolders.Create(workbook, directory, House()).File;
        var second = ProjectFolders.Create(workbook, directory, House()).File;

        Assert.NotEqual(Path.GetDirectoryName(first), Path.GetDirectoryName(second));
    }

    [Fact]
    public void Linking_uses_the_database_a_folder_already_has()
    {
        var drawings = Path.Combine(directory, "drawings");
        Directory.CreateDirectory(drawings);
        var database = Path.Combine(drawings, "Old.artodb");
        DrawingDatabase.Create(database);
        var file = Path.Combine(directory, "old.esti");

        var project = ProjectFolders.Link(workbook, file, workbook.Create(file, House("Old")), drawings);

        Assert.Equal(database, project.Details.Profile.Sync!.File);
        Assert.Contains("Old", Rows(database)["project/project.name"]);
    }

    [Fact]
    public void Editing_the_details_reaches_the_drawings()
    {
        var (project, file) = ProjectFolders.Create(workbook, directory, House());

        project = workbook.Save(file, project with { Details = project.Details with { Client = "Another" } });
        project = ProjectFolders.Link(workbook, file, project, directory);

        Assert.Equal("Another", project.Details.Client);
        Assert.Contains("Another", Rows(project.Details.Profile.Sync!.File)["project/client.name"]);
    }

    [Fact]
    public void An_older_project_gets_a_folder_of_its_own_once()
    {
        File.WriteAllText(Path.Combine(directory, "someone-elses.dxf"), "");
        var file = Path.Combine(directory, "old.esti");
        workbook.Create(file, House("Old"));

        var folder = ProjectFolders.Ensure(workbook, file);
        var version = workbook.Open(file).Version;

        Assert.Equal(Path.Combine(directory, "PRJ-1 Old"), folder);
        Assert.Empty(Directory.GetFiles(folder, "*.dxf"));
        Assert.Equal(folder, ProjectFolders.Ensure(workbook, file));
        Assert.Equal(version, workbook.Open(file).Version);
    }

    [Fact]
    public void A_project_folder_reached_by_another_path_finds_its_drawings()
    {
        var file = ProjectFolders.Create(workbook, directory, House()).File;
        var moved = Path.Combine(directory, "elsewhere");
        SqliteConnection.ClearAllPools();
        Directory.Move(Path.GetDirectoryName(file)!, moved);
        var there = Path.Combine(moved, Path.GetFileName(file));

        var project = workbook.Open(there);

        Assert.Equal(Path.Combine(moved, "Drawings"), ProjectFolders.DrawingFolder(project));
        Assert.Contains("Test house", Rows(workbook.SyncProject(there, project).Project.Details.Profile.Sync!.File)["project/project.name"]);
    }

    [Fact]
    public void New_drawing_databases_work_on_a_shared_drive()
    {
        var (project, _) = ProjectFolders.Create(workbook, directory, House());

        using var db = DrawingDatabase.Connect(project.Details.Profile.Sync!.File);
        using var command = db.CreateCommand();
        command.CommandText = "PRAGMA journal_mode";
        Assert.Equal("delete", command.ExecuteScalar());
    }

    [Fact]
    public void An_open_project_says_who_has_it()
    {
        using (var mine = ProjectUse.Take(directory, SuiteApp.Sheets, "Asha on PC-1", out _))
        {
            Assert.NotNull(mine);
            Assert.Null(ProjectUse.Take(directory, SuiteApp.Sheets, "Ravi on PC-2", out var holder));
            Assert.Equal("Asha on PC-1", holder);
            using var other = ProjectUse.Take(directory, SuiteApp.Arto, "Ravi on PC-2", out _);
            Assert.NotNull(other);
        }

        Assert.Empty(Directory.GetFiles(directory, ".open-in-*", new EnumerationOptions { AttributesToSkip = 0, MatchType = MatchType.Win32 }));
        using var again = ProjectUse.Take(directory, SuiteApp.Sheets, "Ravi on PC-2", out _);
        Assert.NotNull(again);
    }

    [Fact]
    public void A_folder_of_drawings_becomes_a_project_once()
    {
        var source = ProjectFolders.Create(workbook, directory, House()).Project.Details.Profile.Sync!.File;
        var drawings = Path.Combine(directory, "drawings");
        Directory.CreateDirectory(drawings);
        SqliteConnection.ClearAllPools();
        var database = Path.Combine(drawings, "Old.artodb");
        File.Copy(source, database);

        var (project, file) = ProjectFolders.Adopt(workbook, database);

        Assert.Equal(Path.Combine(drawings, "Old.esti"), file);
        Assert.Equal(("Test house", "A Client", "Hospet"), (project.Details.Name, project.Details.Client, project.Details.Location));
        Assert.Equal("metric", project.Details.Profile.UnitSystem);
        Assert.Equal(drawings, ProjectFolders.DrawingFolder(project));
        Assert.Equal(file, ProjectFolders.Adopt(workbook, database).File);
    }

    [Fact]
    public void Names_are_made_safe_for_windows() => Assert.Equal("A-1 Block-C", ProjectFolders.SafeName("A/1", "Block:C."));
}
