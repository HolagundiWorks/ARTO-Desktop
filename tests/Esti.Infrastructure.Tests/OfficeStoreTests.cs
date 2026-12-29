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
