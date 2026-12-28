using System.Net;
using Esti.Domain;
using Esti.Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Esti.Infrastructure.Tests;

/// <summary>The launcher's server and client, talking over this PC's own network address.</summary>
public sealed class DeskServerTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("esti-desk-").FullName;
    private readonly SqliteProjectWorkbook workbook = new();
    private readonly CompanyWorkspace company;
    private readonly OfficeServer server;

    public DeskServerTests()
    {
        company = new CompanyWorkspace(directory, Path.Combine(directory, "Projects"));
        company.Create();
        var accounts = new CompanyAccounts(directory);
        accounts.Add("admin", "made-up-pass-1", UserRole.Administrator);
        accounts.Add("viewer", "made-up-pass-2", UserRole.Viewer);
        server = new OfficeServer(company, workbook, IPAddress.Loopback, 0);
    }

    public void Dispose()
    {
        server.Dispose();
        SqliteConnection.ClearAllPools();
        Directory.Delete(directory, true);
    }

    private Task<OfficeClient> SignIn(string name, string password) =>
        OfficeClient.SignIn("127.0.0.1", server.Port, server.Fingerprint, name, password);

    private static ProjectDetails House => new("", "Test house", "Sample town", "Sample Client")
    { Profile = new ProjectProfile(ClientAddress: "1 Road") { UnitSystem = "metric", DrawingUnit = "mm" } };

    [Fact]
    public async Task A_client_creates_reads_and_edits_a_project()
    {
        var client = await SignIn("admin", "made-up-pass-1");

        var name = await client.CreateProject(House);
        var listed = Assert.Single((await client.Desk()).Projects);

        Assert.Equal(name, listed.Key);
        Assert.Equal("", listed.Problem);
        Assert.False(Path.IsPathRooted(listed.File));
        Assert.Equal("Sample Client", listed.Project!.Details.Client);
        Assert.Equal("metric", listed.Project.Details.Profile.UnitSystem);
        Assert.Equal(Path.Combine(name, "Drawings"), await client.DrawingFolder(name));

        await client.SaveProject(name, listed.Project.Details with { Client = "Another" });
        Assert.Equal("Another", (await client.Desk()).Projects[0].Project!.Details.Client);
    }

    [Fact]
    public async Task A_project_open_in_ARTO_is_not_edited()
    {
        var client = await SignIn("admin", "made-up-pass-1");
        var name = await client.CreateProject(House);
        using var open = ProjectUse.Take(Path.Combine(company.ProjectsFolder, name), SuiteApp.Arto, "Asha on PC-2", out _);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => client.SaveProject(name, House));

        Assert.Contains("Asha on PC-2", refused.Message);
    }

    [Fact]
    public async Task A_viewer_reads_but_does_not_change()
    {
        var name = await (await SignIn("admin", "made-up-pass-1")).CreateProject(House);
        var viewer = await SignIn("viewer", "made-up-pass-2");

        Assert.Single((await viewer.Desk()).Projects);
        Assert.Equal("viewer", Assert.Single((await viewer.Desk()).Users).Name);
        await Assert.ThrowsAsync<InvalidOperationException>(() => viewer.CreateProject(House));
        await Assert.ThrowsAsync<InvalidOperationException>(() => viewer.SaveProject(name, House));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            viewer.ChangeUser(new(DeskUserChange.Add, "other", "made-up-pass-3", UserRole.Administrator)));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            viewer.ChangeUser(new(DeskUserChange.SetPassword, "admin", "made-up-pass-3")));

        await viewer.ChangeUser(new(DeskUserChange.SetPassword, "viewer", "made-up-pass-4"));
        await SignIn("viewer", "made-up-pass-4");
    }

    [Fact]
    public async Task An_administrator_manages_users_from_a_client()
    {
        var client = await SignIn("admin", "made-up-pass-1");

        await client.ChangeUser(new(DeskUserChange.Add, "ravi", "made-up-pass-5", UserRole.Estimator));
        await client.ChangeUser(new(DeskUserChange.SetRole, "ravi", Role: UserRole.Manager));
        Assert.Contains((await client.Desk()).Users, user => user is { Name: "ravi", Role: UserRole.Manager });
        await client.ChangeUser(new(DeskUserChange.Remove, "ravi"));
        Assert.DoesNotContain((await client.Desk()).Users, user => user.Name == "ravi");
    }
}
