using Esti.Infrastructure;
using Xunit;

namespace Esti.Infrastructure.Tests;

public sealed class OfficeStoreTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("arto-office-").FullName;
    private OfficeStore Store() => new(folder);
    public void Dispose() => Directory.Delete(folder, true);

    private static Dictionary<string, string> Letter(string date, string followup = "") => new()
    {
        ["date"] = date, ["subject"] = "Drawings", ["party"] = "Sample Consultant", ["channel"] = "email", ["state"] = "Open",
        ["followup"] = followup
    };

    [Fact]
    public void Letters_are_numbered_by_year_and_keep_their_number()
    {
        var store = Store();
        var first = store.Save(OfficeStore.Incoming, "", Letter("05-04-2027"));
        var second = store.Save(OfficeStore.Incoming, "", Letter("2027-04-06"));
        Assert.Equal(("IN-2027-0001", "IN-2027-0002"), (first.Number, second.Number));
        Assert.Equal("OUT-2027-0001", store.Save(OfficeStore.Outgoing, "", Letter("2027-04-06")).Number);
        Assert.Equal("Email", first["channel"]);
        var again = Store().Save(OfficeStore.Incoming, first.Id, Letter("2028-01-01"));
        Assert.Equal("IN-2027-0001", again.Number);
        Assert.Equal(2, store.All(OfficeStore.Incoming).Count);
    }

    [Fact]
    public void A_record_that_is_not_complete_or_not_sensible_is_refused()
    {
        var store = Store();
        var contract = new Dictionary<string, string> { ["title"] = "Structure design", ["party"] = "Sample", ["status"] = "Active" };
        Assert.Throws<ArgumentException>(() => store.Save(OfficeStore.Contracts, "", new Dictionary<string, string>()));
        Assert.Throws<ArgumentException>(() => store.Save(OfficeStore.Contracts, "", new Dictionary<string, string>(contract) { ["value"] = "-5" }));
        Assert.Throws<ArgumentException>(() => store.Save(OfficeStore.Contracts, "",
            new Dictionary<string, string>(contract) { ["start"] = "2027-05-01", ["end"] = "2027-04-01" }));
        Assert.Empty(store.All(OfficeStore.Contracts));
        Assert.Equal("125000.50", store.Save(OfficeStore.Contracts, "", new Dictionary<string, string>(contract) { ["value"] = "1,25,000.5" })["value"]);
    }

    [Fact]
    public void Ending_contracts_and_due_follow_ups_ask_for_attention()
    {
        var store = Store();
        var today = new DateOnly(2027, 4, 1);
        Dictionary<string, string> Contract(string end, string status) => new()
        {
            ["title"] = "T", ["party"] = "P", ["status"] = status, ["end"] = end, ["notice"] = "60"
        };
        store.Save(OfficeStore.Contracts, "", Contract("2027-05-15", "Active"));
        store.Save(OfficeStore.Contracts, "", Contract("2027-09-01", "Active"));
        store.Save(OfficeStore.Contracts, "", Contract("2027-04-02", "Completed"));
        store.Save(OfficeStore.Incoming, "", Letter("2027-03-01", "2027-04-05"));
        store.Save(OfficeStore.Incoming, "", Letter("2027-03-01", "2027-06-05"));
        Assert.Equal([new DateOnly(2027, 4, 5), new DateOnly(2027, 5, 15)], store.Attention(today).Select(n => n.Due));
    }

    [Fact]
    public void A_repeating_filing_brings_up_the_next_one_once()
    {
        var store = Store();
        var values = new Dictionary<string, string> { ["title"] = "Return", ["due"] = "2027-01-31", ["repeats"] = "Monthly", ["state"] = "Due" };
        var first = store.Save(OfficeStore.Filings, "", values);
        Assert.Equal("FL-2027-0001", first.Number);
        Assert.Single(store.Attention(new DateOnly(2027, 1, 25)));
        Assert.Empty(store.Attention(new DateOnly(2027, 1, 20)));

        var filed = new Dictionary<string, string>(values) { ["state"] = "Filed" };
        Assert.NotEqual("", store.Save(OfficeStore.Filings, first.Id, filed)["filed"]);
        store.Save(OfficeStore.Filings, first.Id, values);
        store.Save(OfficeStore.Filings, first.Id, filed);
        var second = Assert.Single(store.All(OfficeStore.Filings), f => f["state"] == "Due");
        Assert.Equal("2027-02-28", second["due"]);

        store.Save(OfficeStore.Filings, second.Id, new Dictionary<string, string>(filed) { ["due"] = second["due"] });
        Assert.Equal("2027-03-31", Assert.Single(store.All(OfficeStore.Filings), f => f["state"] == "Due")["due"]);
    }

    [Fact]
    public void A_billable_item_asks_to_be_billed_until_it_is()
    {
        var store = Store();
        var item = new Dictionary<string, string>
        {
            ["date"] = "2027-04-01", ["title"] = "Extra site visit", ["party"] = "Sample", ["amount"] = "5000", ["state"] = "To bill"
        };
        var saved = store.Save(OfficeStore.Billables, "", item);
        Assert.Empty(store.Attention(new DateOnly(2027, 4, 10)));
        Assert.Equal(new DateOnly(2027, 5, 1), Assert.Single(store.Attention(new DateOnly(2027, 4, 25))).Due);
        store.Save(OfficeStore.Billables, saved.Id, new Dictionary<string, string>(item) { ["state"] = "Billed" });
        Assert.Empty(store.Attention(new DateOnly(2027, 6, 1)));
    }

    [Fact]
    public void An_attachment_is_copied_and_never_written_over()
    {
        var store = Store();
        var letter = store.Save(OfficeStore.Incoming, "", Letter("2027-04-05"));
        var source = Path.Combine(folder, "scan.txt");
        File.WriteAllText(source, "one");
        store.Attach(letter, source);
        File.WriteAllText(source, "two");
        store.Attach(letter, source);
        Assert.Equal(["one", "two"], store.Attachments(letter).Select(File.ReadAllText).Order());
    }

    private OfficeDirectory People() => new(Path.Combine(folder, "office.json"));

    [Fact]
    public void The_company_and_its_clients_are_the_ones_arto_keeps()
    {
        People().Save(new(new("Sample Studio", Phone: "100") { Branch = "Hosapete" }, [], [new("A client", Reference: "REF") { Id = "c1", Number = "CLI-1" }], []));
        var store = Store();
        Assert.Equal("Sample Studio", store.CompanyProfile()["name"]);
        var company = store.Save(OfficeStore.Company, "", new Dictionary<string, string>(store.CompanyProfile().Values) { ["phone"] = "200", ["tan"] = "SAMPLETAN" });
        Assert.Equal(("200", "SAMPLETAN"), (company["phone"], company["tan"]));
        Assert.Equal(("200", "Hosapete"), (People().Read().Company.Phone, People().Read().Company.Branch));
        Assert.DoesNotContain("SAMPLETAN", File.ReadAllText(Path.Combine(folder, "office.json")));

        var client = Assert.Single(store.All(OfficeStore.Parties));
        store.Save(OfficeStore.Parties, client.Id, new Dictionary<string, string>(client.Values) { ["phone"] = "300" });
        var held = Assert.Single(People().Read().Clients);
        Assert.Equal(("300", "REF", "CLI-1"), (held.Phone, held.Reference, held.Number));
        store.Save(OfficeStore.Parties, "", new Dictionary<string, string> { ["name"] = "A builder", ["type"] = "Contractor" });
        store.Save(OfficeStore.Parties, "", new Dictionary<string, string> { ["name"] = "A consultant", ["type"] = "Consultant" });
        Assert.NotEqual("", Assert.Single(People().Read().Contractors).Number);
        Assert.Equal(["A builder", "A client", "A consultant"], store.All(OfficeStore.Parties).Select(p => p["name"]));
        Assert.Throws<ArgumentException>(() => store.Save(OfficeStore.Parties, "", new Dictionary<string, string> { ["name"] = "a CLIENT", ["type"] = "Client" }));
        Assert.Throws<ArgumentException>(() => store.Save(OfficeStore.Parties, client.Id, new Dictionary<string, string>(client.Values) { ["type"] = "Vendor" }));
    }

    [Fact]
    public void What_the_office_kept_for_itself_is_brought_in_once_and_nothing_is_lost()
    {
        Store();
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(folder, "Office", "office.db")};Pooling=False"))
        {
            db.Open();
            void Old(string id, string kind, string fields)
            {
                using var insert = db.CreateCommand();
                insert.CommandText = "INSERT INTO record VALUES ($id, $kind, '', $fields, '2027-01-01')";
                insert.Parameters.AddWithValue("$id", id); insert.Parameters.AddWithValue("$kind", kind); insert.Parameters.AddWithValue("$fields", fields);
                insert.ExecuteNonQuery();
            }
            Old("company", "company", """{"name":"Old name","email":"studio@example.com","bank":"A bank"}""");
            Old("p1", "party", """{"name":"A client","type":"Client","phone":"1","email":"client@example.com"}""");
            Old("p2", "party", """{"name":"New client","type":"Client"}""");
            Old("p3", "party", """{"name":"Wrong GSTIN","type":"Client","gstin":"123"}""");
            Old("p4", "party", """{"name":"A vendor","type":"Vendor"}""");
        }
        People().Save(new(new("Sample Studio"), [], [new("A client", Phone: "9") { Id = "c1", Number = "CLI-1" }], []));

        var store = Store();
        var profile = People().Read();
        Assert.Equal(("Sample Studio", "studio@example.com"), (profile.Company.Name, profile.Company.Email));
        Assert.Equal("A bank", store.CompanyProfile()["bank"]);
        Assert.Equal(["A client", "New client"], profile.Clients.Select(c => c.Name));
        Assert.Equal(("9", "client@example.com"), (profile.Clients[0].Phone, profile.Clients[0].Email));
        Assert.Equal(["A client", "A vendor", "New client", "Wrong GSTIN"], store.All(OfficeStore.Parties).Select(p => p["name"]));
        // A second opening brings nothing in again.
        People().Update(p => p with { Clients = [p.Clients[0]] });
        Assert.Equal(["A client", "A vendor", "Wrong GSTIN"], Store().All(OfficeStore.Parties).Select(p => p["name"]));
    }
}
