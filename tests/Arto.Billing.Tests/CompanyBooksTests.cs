using ArBS.Core;
using Xunit;

public class CompanyBooksTests : IDisposable
{
    private readonly string _company = Directory.CreateTempSubdirectory("arto-books-").FullName;

    public void Dispose() => Directory.Delete(_company, true);

    [Fact]
    public void Books_are_held_by_one_program_at_a_time()
    {
        var folder = CompanyBooks.Folder(_company);
        using (CompanyBooks.Take(folder))
            Assert.Throws<IOException>(() => CompanyBooks.Take(folder));
        using var again = CompanyBooks.Take(folder);
    }

    [Fact]
    public void New_books_take_the_firms_details_once()
    {
        var folder = CompanyBooks.Folder(_company);
        CompanyBooks.Start(folder, p => p.Name = "First");
        CompanyBooks.Start(folder, p => p.Name = "Second");
        Assert.Equal("First", new Store(folder).Db.Practice.Name);
        Assert.Equal(Path.Combine(_company, "Office", "Billing"), folder);
    }

    [Fact]
    public void Clients_of_the_company_are_added_and_gaps_filled_without_changing_what_billing_says()
    {
        var folder = Directory.CreateTempSubdirectory("arto-books-").FullName;
        try
        {
            CompanyBooks.Start(folder, p => p.Name = "Sample Studio");
            var store = new Store(folder);
            store.Db.Clients.Add(new Client { Name = "A client", Phone = "1" });
            store.Save();
            Client[] Listed() => [new() { Name = "a CLIENT", Phone = "2", Email = "client@example.com" }, new() { Name = "New client" }];
            void Details(Practice p) => (p.Name, p.Phone) = ("Other name", "9");
            Assert.Equal(1, CompanyBooks.Fill(folder, Details, Listed()));
            var books = new Store(folder).Db;
            Assert.Equal(("Sample Studio", "9"), (books.Practice.Name, books.Practice.Phone));
            Assert.Equal(["A client", "New client"], books.Clients.Select(c => c.Name));
            Assert.Equal(("1", "client@example.com"), (books.Clients[0].Phone, books.Clients[0].Email));
            Assert.Equal(0, CompanyBooks.Fill(folder, Details, Listed()));
            using (CompanyBooks.Take(folder)) Assert.Equal(0, CompanyBooks.Fill(folder, Details, [new() { Name = "Third" }]));
            Assert.Equal(2, new Store(folder).Db.Clients.Count);
        }
        finally { Directory.Delete(folder, true); }
    }
}
