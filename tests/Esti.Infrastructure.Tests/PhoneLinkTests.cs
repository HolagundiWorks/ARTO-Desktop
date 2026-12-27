using System.Text.Json;
using Esti.Domain;
using Esti.Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Esti.Infrastructure.Tests;

/// <summary>The company's side of a sync with the contractor's phone, against a synthetic phone.</summary>
public sealed class PhoneLinkTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("esti-phone-test-").FullName;
    private readonly SqliteProjectWorkbook workbook = new();
    private readonly CompanyWorkspace company;
    private readonly OfficeDirectory office;
    private readonly List<JsonElement> taken = [];
    private int answers;

    public PhoneLinkTests()
    {
        company = new(Path.Combine(folder, "company"), Path.Combine(folder, "company", "Projects"));
        company.Create();
        office = new(Path.Combine(company.Folder, "office.json"));
        office.Update(profile => profile with { Company = new("Synthetic Builders") });
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(folder, recursive: true);
    }

    private Task<PhoneSynced> Sync(PhoneProject[] projects, PhoneClient[] clients, string[]? linked = null, Func<JsonElement, SiteRecord[]>? bills = null) =>
        new PhoneLink(company, workbook).Exchange((step, body) =>
        {
            if (step == "begin") return Task.FromResult(JsonSerializer.Serialize(new { Since = 0, Linked = linked ?? [], Projects = projects, Clients = clients }));
            if (step == "answer")
            {
                answers++;
                return Task.FromResult("{}");
            }
            var got = JsonDocument.Parse(body).RootElement;
            taken.Add(got);
            return Task.FromResult(JsonSerializer.Serialize(new SiteExchange(0, bills?.Invoke(got) ?? [])));
        }, "site");

    private static PhoneProject Mill(string id = "p-1") => new(id, "P26001", "Mill", "T-9", "Client One", "Hampi", "Plot 9");

    [Fact]
    public async Task A_project_from_the_phone_is_made_once_and_named_back()
    {
        Assert.Equal(new PhoneSynced(1, 0, 0), await Sync([Mill()], []));
        var project = workbook.OpenReadOnly(Assert.Single(company.Projects())).Project;
        Assert.Equal(("Mill", "T-9", "Client One", "Hampi"), (project.Details.Name, project.Details.Number, project.Details.Client, project.Details.Location));
        Assert.Equal(("P26001", "Plot 9", "Synthetic Builders"), (project.Details.Profile.BuilderCode, project.Details.Profile.SiteAddress, project.Details.Profile.Contractor));
        Assert.Equal(project.Id, taken[0].GetProperty("Links").GetProperty("p-1").GetString());

        // The phone lost the answer and asks again.
        Assert.Equal(new PhoneSynced(0, 0, 0), await Sync([Mill()], []));
        Assert.Single(company.Projects());
        // Another project of the same name is one of its own.
        Assert.Equal(1, (await Sync([Mill("p-2")], [], [project.Id])).Projects);
    }

    [Fact]
    public async Task Clients_are_added_and_only_empty_details_filled()
    {
        office.Update(profile => profile with { Clients = [new("client one", "Asha") { Id = "c-1", Pan = "ABCDE1234F" }] });
        var done = await Sync([], [new("Client One", "Ravi", "29ABCDE1234F1Z5", "100", "", ""), new("Client Two", "", "no number", "", "", "", true),
            new("Deleted here", "", "", "", "", "")]);

        Assert.Equal(2, done.Clients);
        var clients = office.Read().Clients;
        Assert.Equal(["client one", "Client Two"], clients.Select(client => client.Name));
        Assert.Equal(("Asha", "100", "ABCDE1234F", ""), (clients[0].Contact, clients[0].Phone, clients[0].Pan, clients[0].Gstin));
        Assert.Equal("", clients[1].Gstin + clients[1].Pan);
        Assert.Equal(2, taken[0].GetProperty("Clients").GetArrayLength());
    }

    [Fact]
    public async Task A_bill_waits_with_the_site_records_and_the_phone_hears_back()
    {
        await Sync([Mill()], []);
        var id = workbook.OpenReadOnly(company.Projects()[0]).Project.Id;
        var payload = JsonSerializer.Serialize(new { Title = "RA bill 1", Status = "Sent", Date = "2026-12-27", Source = new { } });

        Assert.Equal(1, (await Sync([], [], [id], _ => [new("bill-1", id, SiteProjects.BillKind, 1000, "", false, 0, payload)])).Bills);
        Assert.Equal("site", Assert.Single(new SiteRecords(company.Folder).For(id)).By);
        Assert.Equal(1, answers);
        await Assert.ThrowsAsync<InvalidDataException>(() => Sync([], [], [id], _ => [new("bill-2", "elsewhere", SiteProjects.BillKind, 1000, "", false, 0, payload)]));
    }

    [Theory]
    [InlineData("https://192.168.1.10:8081/", "192.168.1.10:8081")]
    [InlineData(" 192.168.1.10 ", "192.168.1.10:8080")]
    public void The_address_can_be_copied_from_the_phone_or_a_browser(string typed, string expected) => Assert.Equal(expected, PhoneLink.Address(typed));

    [Theory]
    [InlineData("")]
    [InlineData("example.com:8080")]
    [InlineData("192.168.1.10:99999")]
    [InlineData("192.168.1.10:80:80")]
    public void Anything_else_is_refused(string typed) => Assert.Throws<ArgumentException>(() => PhoneLink.Address(typed));

    [Fact]
    public void A_damaged_list_of_phones_is_left_as_it_is()
    {
        File.WriteAllText(Path.Combine(company.Folder, PhoneLink.FileName), "{");
        Assert.Throws<InvalidDataException>(() => new PhoneLink(company, workbook).List());
    }
}
