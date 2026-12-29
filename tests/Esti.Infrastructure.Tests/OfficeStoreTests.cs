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
}
