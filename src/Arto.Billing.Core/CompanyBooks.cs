namespace ArBS.Core;

/// <summary>The books of an ARTO company, kept in its Office folder.</summary>
public static class CompanyBooks
{
    public static string Folder(string company) => Path.Combine(Path.GetFullPath(company), "Office", "Billing");

    /// <summary>
    /// Holds the books for one program at a time, on this PC or another sharing the folder, until disposed. The books
    /// are one file rewritten whole, so a second writer would lose the first one's entries.
    /// </summary>
    public static IDisposable Take(string folder)
    {
        Directory.CreateDirectory(folder);
        try
        {
            return new FileStream(Path.Combine(folder, "in-use.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException e)
        {
            throw new IOException("Billing is already open for this company, perhaps on another PC. Close it there first.", e);
        }
    }

    /// <summary>Gives new books the firm's details, so that they are typed once. Books already there are left alone.</summary>
    public static void Start(string folder, Action<Practice> details)
    {
        if (File.Exists(Path.Combine(folder, Companies.FileName))) return;
        using var held = Take(folder);
        var store = new Store(folder);
        details(store.Db.Practice);
        store.Save();
    }
}
