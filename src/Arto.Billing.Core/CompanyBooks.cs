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

    /// <summary>
    /// Adds the company's clients that the books do not have, and fills what is empty. What billing already says stands, as
    /// bills were raised with it. Does nothing while the books are open elsewhere or locked with a password.
    /// </summary>
    public static int Fill(string folder, Action<Practice> details, IEnumerable<Client> clients)
    {
        if (!File.Exists(Path.Combine(folder, Companies.FileName)) || Store.IsLocked(folder)) return 0;
        IDisposable held;
        try { held = Take(folder); }
        catch (IOException) { return 0; }
        using (held)
        {
            var store = new Store(folder);
            var (own, given) = (store.Db.Practice, new Practice());
            details(given);
            var changed = false;
            string Or(string value, string other)
            {
                if (value.Trim().Length > 0 || other.Trim().Length == 0) return value;
                changed = true;
                return other.Trim();
            }
            // The state follows a GSTIN, so it is taken only with one.
            if (own.Gstin.Length == 0 && given.Gstin.Length > 0) own.StateCode = given.StateCode;
            (own.Name, own.Address, own.Phone, own.Email) = (Or(own.Name, given.Name), Or(own.Address, given.Address), Or(own.Phone, given.Phone), Or(own.Email, given.Email));
            (own.Pan, own.Gstin) = (Or(own.Pan, given.Pan), Or(own.Gstin, given.Gstin));
            var added = 0;
            foreach (var client in clients)
            {
                if (store.Db.Clients.FirstOrDefault(c => c.Name.Trim().Equals(client.Name.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } kept)
                {
                    store.Db.Clients.Add(client);
                    added++;
                    continue;
                }
                if (kept.Gstin.Length == 0 && client.Gstin.Length > 0) kept.StateCode = client.StateCode;
                (kept.ContactPerson, kept.Address, kept.Phone) = (Or(kept.ContactPerson, client.ContactPerson), Or(kept.Address, client.Address), Or(kept.Phone, client.Phone));
                (kept.Email, kept.Pan, kept.Gstin) = (Or(kept.Email, client.Email), Or(kept.Pan, client.Pan), Or(kept.Gstin, client.Gstin));
            }
            if (changed || added > 0) store.Save();
            return added;
        }
    }
}
