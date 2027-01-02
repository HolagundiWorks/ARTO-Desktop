using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Esti.Infrastructure;

/// <summary>
/// The company, its clients and its contractors are the ones ARTO keeps in the company directory: ARTO Office shows and
/// changes that one record. What only the office needs (bank, TAN) and everybody else it deals with stay in its own database.
/// </summary>
public sealed partial class OfficeStore
{
    private const string Client = "Client", Contractor = "Contractor", Before = "-before";
    private static readonly string[] Shared = ["name", "legal", "address", "phone", "email", "website", "gstin", "pan"];

    private readonly string company;
    private OfficeDirectory People => new(Path.Combine(company, "office.json"));

    /// <summary>The company's projects by file name, to choose from where a record names a project.</summary>
    public IReadOnlyList<string> Projects() => new CompanyWorkspace(company, Path.Combine(company, "Projects")).Projects()
        .Select(file => Path.GetFileNameWithoutExtension(file)!).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The clients of the company directory.</summary>
    public IReadOnlyList<OfficeContact> Clients() => People.Read().Clients;

    public OfficeRecord CompanyProfile()
    {
        var values = new Dictionary<string, string>(Kept(Company).FirstOrDefault()?.Values ?? new Dictionary<string, string>());
        foreach (var (key, value) in Of(People.Read().Company)) values[key] = value;
        return new(Profile, Company.Name, "", values);
    }

    // Only what is filled in.
    private static IEnumerable<(string Key, string Value)> Of(OfficeContact c) => new[]
    {
        ("name", c.Name), ("legal", c.LegalName), ("address", c.Address), ("phone", c.Phone), ("email", c.Email),
        ("website", c.Website), ("gstin", c.Gstin), ("pan", c.Pan), ("contact", c.Contact)
    }.Where(pair => !string.IsNullOrEmpty(pair.Item2));

    private static OfficeRecord Party(string type, OfficeContact contact)
    {
        var values = Of(contact).Where(pair => pair.Key is not ("legal" or "website")).ToDictionary(pair => pair.Key, pair => pair.Value);
        values["type"] = type;
        return new(Key(type, contact), Parties.Name, "", values);
    }

    private static string Key(string type, OfficeContact contact) => $"{type}:{(contact.Id.Length > 0 ? contact.Id : contact.Name)}";

    private IReadOnlyList<OfficeRecord> AllParties()
    {
        var profile = People.Read();
        return profile.Clients.Select(c => Party(Client, c)).Concat(profile.Contractors.Select(c => Party(Contractor, c)))
            .Concat(Kept(Parties)).OrderBy(p => p["name"], StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private void RequireOwnRecords()
    {
        if (OfficeRecords.Link(company) is { } link)
            throw new InvalidOperationException($"The company, its clients and contractors come from the office server {link.Server}. Change them on that PC.");
    }

    private static string Value(IReadOnlyDictionary<string, string> values, string key) => values.TryGetValue(key, out var value) ? value : "";

    private static OfficeContact Filled(OfficeContact contact, IReadOnlyDictionary<string, string> values) => (contact with
    {
        Name = Value(values, "name"), Address = Value(values, "address"), Phone = Value(values, "phone"), Email = Value(values, "email"),
        Gstin = Value(values, "gstin"), Pan = Value(values, "pan")
    }).Validated();

    private OfficeRecord SaveCompany(Dictionary<string, string> values)
    {
        var held = People.Read().Company;
        var wanted = Filled(held with { LegalName = Value(values, "legal"), Website = Value(values, "website") }, values);
        if (wanted != held)
        {
            RequireOwnRecords();
            People.Update(current => current.Company == held ? current with { Company = wanted }
                : throw new InvalidOperationException("The company details were changed in ARTO. Open this page again."));
        }
        using var db = Connect();
        using var transaction = db.BeginTransaction(deferred: false);
        Write(db, transaction, new(Profile, Company.Name, "", values.Where(v => !Shared.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value)));
        transaction.Commit();
        return CompanyProfile();
    }

    /// <summary>Saves a client or contractor where ARTO keeps it. Null when the party is neither.</summary>
    private OfficeRecord? SaveShared(string id, Dictionary<string, string> values)
    {
        var type = values["type"];
        var from = id.StartsWith(Client + ":", StringComparison.Ordinal) ? Client : id.StartsWith(Contractor + ":", StringComparison.Ordinal) ? Contractor : "";
        if (from.Length > 0 && from != type)
            throw new ArgumentException($"{values["name"]} is one of ARTO's {from.ToLowerInvariant()}s. Add a new record to list them as {type.ToLowerInvariant()} too.");
        if (type is not (Client or Contractor)) return null;
        RequireOwnRecords();
        var saved = Put(type, id, values, false);
        // One that was kept here before, as a consultant say, is now kept there.
        if (from.Length == 0 && id.Length > 0) Retire(id);
        return Party(type, saved);
    }

    private OfficeContact Put(string type, string id, IReadOnlyDictionary<string, string> values, bool fillOnly)
    {
        OfficeContact? saved = null;
        var made = false;
        var entity = type == Client ? NumberedEntity.Client : NumberedEntity.Contractor;
        var numbering = new EntityNumbering(Path.Combine(company, "numbering.sqlite"));
        People.Update(current =>
        {
            var list = (type == Client ? current.Clients : current.Contractors).ToList();
            var name = Value(values, "name").Trim();
            var same = list.FindIndex(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            var at = fillOnly ? same : list.FindIndex(c => Key(type, c) == id);
            if (!fillOnly && id.StartsWith(type + ":", StringComparison.Ordinal) && at < 0)
                throw new InvalidOperationException("This record was changed in ARTO. Choose it again.");
            if (!fillOnly && same >= 0 && same != at) throw new ArgumentException($"{type} {name} is already listed.");
            var held = at < 0 ? new OfficeContact(name) { Id = Guid.NewGuid().ToString("D") } : list[at];
            if (fillOnly)
            {
                // What ARTO already says stands; only gaps are filled.
                var gaps = new Dictionary<string, string>(values);
                foreach (var (key, value) in Of(held)) gaps[key] = value;
                saved = Filled(held with { Contact = Value(gaps, "contact") }, gaps);
            }
            else saved = Filled(held with { Contact = Value(values, "contact") }, values);
            if (at < 0)
            {
                saved = saved with { Number = numbering.Reserve(entity, DateOnly.FromDateTime(DateTime.Now)) };
                made = true;
                list.Add(saved);
            }
            else list[at] = saved;
            return type == Client ? current with { Clients = [.. list] } : current with { Contractors = [.. list] };
        });
        if (made) numbering.RecordCommitted(entity, saved!.Number, saved.Id);
        return saved!;
    }

    // Kept under another kind, so that nothing typed is lost, and no longer listed.
    private void Retire(string id)
    {
        using var db = Connect();
        db.Execute("UPDATE record SET kind = kind || @Before WHERE id = @id AND kind = @Name", new { Before, id, Parties.Name });
    }

    /// <summary>
    /// Brings in what ARTO Office kept for itself before it shared ARTO's records. ARTO's words win; gaps are filled. A
    /// record that ARTO would not accept, such as one with a wrong GSTIN, stays where it is until it is put right.
    /// </summary>
    private void Settle()
    {
        if (OfficeRecords.Link(company) is not null) return;
        if (Kept(Company).FirstOrDefault() is { } own && own["name"].Length > 0)
        {
            try
            {
                People.Update(current =>
                {
                    var values = new Dictionary<string, string>(own.Values);
                    foreach (var (key, value) in Of(current.Company)) values[key] = value;
                    return current with { Company = Filled(current.Company with { LegalName = Value(values, "legal"), Website = Value(values, "website") }, values) };
                });
                using var db = Connect();
                using var transaction = db.BeginTransaction(deferred: false);
                Write(db, transaction, own with { Id = Profile + Before, Kind = Company.Name + Before });
                db.Execute("UPDATE record SET fields = @fields WHERE id = @Profile", new
                {
                    fields = JsonSerializer.Serialize(own.Values.Where(v => !Shared.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value)), Profile
                }, transaction);
                transaction.Commit();
            }
            catch (ArgumentException) { }
        }
        foreach (var party in Kept(Parties).Where(p => p["type"] is Client or Contractor))
            try
            {
                Put(party["type"], "", party.Values, true);
                Retire(party.Id);
            }
            catch (ArgumentException) { }
    }
}
