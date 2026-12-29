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
}
