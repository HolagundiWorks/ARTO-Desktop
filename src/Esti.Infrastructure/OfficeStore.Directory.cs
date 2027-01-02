using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Esti.Infrastructure;

/// <summary>
/// The company, its engineers, clients, contractors and other third parties are kept in the company directory, which ARTO
/// Office changes and ARTO chooses from. What only the office needs (bank, TAN) stays in its own database.
/// </summary>
public sealed partial class OfficeStore
{
    private const string Client = "Client", Contractor = "Contractor", Third = "Third", Before = "-before";
    private static readonly string[] Shared = ["name", "legal", "branch", "contact", "designation", "address", "phone", "email", "website", "gstin", "pan", "registration", "logo"];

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
        ("website", c.Website), ("gstin", c.Gstin), ("pan", c.Pan), ("contact", c.Contact),
        ("branch", c.Branch), ("designation", c.Designation), ("reference", c.Reference), ("registration", c.Registration), ("logo", c.Logo),
        ("class", c.RegistrationClass), ("with", c.RegisteredWith), ("until", c.RegistrationValidUntil)
    }.Where(pair => !string.IsNullOrEmpty(pair.Item2));

    private static OfficeRecord Party(string type, OfficeContact contact)
    {
        var values = Of(contact).Where(pair => pair.Key is not ("legal" or "website" or "branch")).ToDictionary(pair => pair.Key, pair => pair.Value);
        values["type"] = type == Third ? contact.Type : type;
        return new(Key(type, contact), Parties.Name, "", values);
    }

    private static string Key(string type, OfficeContact contact) => $"{type}:{(contact.Id.Length > 0 ? contact.Id : contact.Name)}";

    private IReadOnlyList<OfficeRecord> AllParties()
    {
        var profile = People.Read();
        return profile.Clients.Select(c => Party(Client, c)).Concat(profile.Contractors.Select(c => Party(Contractor, c)))
            .Concat(profile.ThirdParties.Select(c => Party(Third, c)))
            .Concat(Kept(Parties)).OrderBy(p => p["name"], StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private void RequireOwnRecords()
    {
        if (OfficeRecords.Link(company) is { } link)
            throw new InvalidOperationException($"The company, its clients and third parties come from the office server {link.Server}. Change them on that PC.");
    }

    private static string Value(IReadOnlyDictionary<string, string> values, string key) => values.TryGetValue(key, out var value) ? value : "";

    private static OfficeContact Filled(OfficeContact contact, IReadOnlyDictionary<string, string> values) => (contact with
    {
        Name = Value(values, "name"), Address = Value(values, "address"), Phone = Value(values, "phone"), Email = Value(values, "email"),
        Gstin = Value(values, "gstin"), Pan = Value(values, "pan"), Contact = Value(values, "contact"),
        Designation = Value(values, "designation"), Registration = Value(values, "registration"), Logo = Value(values, "logo")
    }).Validated();

    private static OfficeContact FilledCompany(OfficeContact held, IReadOnlyDictionary<string, string> values) =>
        Filled(held with { LegalName = Value(values, "legal"), Website = Value(values, "website"), Branch = Value(values, "branch") }, values);

    private static OfficeContact FilledParty(OfficeContact held, IReadOnlyDictionary<string, string> values) => Filled(held with
    {
        Reference = Value(values, "reference"), RegistrationClass = Value(values, "class"), RegisteredWith = Value(values, "with"),
        RegistrationValidUntil = Value(values, "until")
    }, values);

    /// <summary>Copies a picture into the company's logos and returns the name to keep.</summary>
    public string ImportLogo(string file) => People.ImportLogo(file);

    public string? LogoPath(string name) => People.LogoPath(name);

    private static OfficeRecord Engineer(OfficeEngineer engineer) => new("engineer:" + engineer.Name, Engineers.Name, "", new[]
    {
        ("name", engineer.Name), ("designation", engineer.Designation), ("discipline", engineer.Discipline),
        ("registration", engineer.Registration), ("credentials", engineer.Credentials)
    }.Where(pair => pair.Item2.Length > 0).ToDictionary(pair => pair.Item1, pair => pair.Item2));

    private IReadOnlyList<OfficeRecord> AllEngineers() => People.Read().EngineerDetails().Select(Engineer).ToList();

    private OfficeRecord SaveEngineer(string id, IReadOnlyDictionary<string, string> values)
    {
        RequireOwnRecords();
        var saved = new OfficeEngineer(Value(values, "name"), Value(values, "designation"), Value(values, "discipline"),
            Value(values, "registration"), Value(values, "credentials")).Validated();
        People.Update(current =>
        {
            var list = current.EngineerDetails().ToList();
            var at = list.FindIndex(engineer => "engineer:" + engineer.Name == id);
            if (id.Length > 0 && at < 0) throw new InvalidOperationException("This engineer was changed elsewhere. Choose them again.");
            if (at < 0) list.Add(saved);
            else list[at] = saved;
            return current.WithEngineers(list);
        });
        return Engineer(saved);
    }

    /// <summary>Takes an engineer off the list. Projects keep the details they saved.</summary>
    public void RemoveEngineer(string id)
    {
        RequireOwnRecords();
        People.Update(current => current.WithEngineers(current.EngineerDetails().Where(engineer => "engineer:" + engineer.Name != id)));
    }

    private OfficeRecord SaveCompany(Dictionary<string, string> values)
    {
        var held = People.Read().Company;
        var wanted = FilledCompany(held, values);
        if (wanted != held)
        {
            RequireOwnRecords();
            People.Update(current => current.Company == held ? current with { Company = wanted }
                : throw new InvalidOperationException("The company details were changed elsewhere. Open this page again."));
        }
        using var db = Connect();
        using var transaction = db.BeginTransaction(deferred: false);
        Write(db, transaction, new(Profile, Company.Name, "", values.Where(v => !Shared.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value)));
        transaction.Commit();
        return CompanyProfile();
    }

    private static string Group(string type) => type is Client or Contractor ? type : Third;

    private static string GroupOf(string id) => new[] { Client, Contractor, Third }.FirstOrDefault(group => id.StartsWith(group + ":", StringComparison.Ordinal)) ?? "";

    private OfficeRecord SaveParty(string id, Dictionary<string, string> values)
    {
        var (from, to) = (GroupOf(id), Group(values["type"]));
        if (from.Length > 0 && from != to)
            throw new ArgumentException($"Projects may already name {values["name"]}, so a client or contractor keeps that type and no other can become one. Add a new record for the other type.");
        RequireOwnRecords();
        var saved = Put(to, id, values, false);
        // One that was kept here before is now kept there.
        if (from.Length == 0 && id.Length > 0) Retire(id);
        return Party(to, saved);
    }

    private OfficeContact Put(string type, string id, IReadOnlyDictionary<string, string> values, bool fillOnly)
    {
        OfficeContact? saved = null;
        var made = false;
        var entity = type == Client ? NumberedEntity.Client : NumberedEntity.Contractor;
        var numbering = new EntityNumbering(Path.Combine(company, "numbering.sqlite"));
        People.Update(current =>
        {
            var list = (type == Client ? current.Clients : type == Contractor ? current.Contractors : current.ThirdParties).ToList();
            var name = Value(values, "name").Trim();
            var same = list.FindIndex(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            var at = fillOnly ? same : list.FindIndex(c => Key(type, c) == id);
            if (!fillOnly && id.StartsWith(type + ":", StringComparison.Ordinal) && at < 0)
                throw new InvalidOperationException("This record was changed elsewhere. Choose it again.");
            if (!fillOnly && same >= 0 && same != at) throw new ArgumentException($"{name} is already listed.");
            var held = at < 0 ? new OfficeContact(name) { Id = Guid.NewGuid().ToString("D") } : list[at];
            if (fillOnly)
            {
                // What is already there stands; only gaps are filled.
                var gaps = new Dictionary<string, string>(values);
                foreach (var (key, value) in Of(held)) gaps[key] = value;
                saved = FilledParty(held, gaps);
            }
            else saved = FilledParty(held, values);
            if (type == Third && !(fillOnly && held.Type.Length > 0)) saved = saved with { Type = Value(values, "type") };
            if (at < 0)
            {
                // Clients and contractors are numbered; the others are known by name.
                if (type != Third)
                {
                    saved = saved with { Number = numbering.Reserve(entity, DateOnly.FromDateTime(DateTime.Now)) };
                    made = true;
                }
                list.Add(saved);
            }
            else list[at] = saved;
            return type == Client ? current with { Clients = [.. list] } : type == Contractor ? current with { Contractors = [.. list] }
                : current with { ThirdParties = [.. list] };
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
    /// Brings in what ARTO Office kept for itself before the directory held it. The directory's words win; gaps are filled. A
    /// record that the directory would not accept, such as one with a wrong GSTIN, stays where it is until it is put right.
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
                    return current with { Company = FilledCompany(current.Company, values) };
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
        foreach (var party in Kept(Parties))
            try
            {
                Put(Group(party["type"]), "", party.Values, true);
                Retire(party.Id);
            }
            catch (ArgumentException) { }
    }
}
