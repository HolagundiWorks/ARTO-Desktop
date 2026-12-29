using System.Globalization;
using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Esti.Infrastructure;

public enum OfficeFieldKind { Text, Long, Date, Money, Days, Choice, Party }

public sealed record OfficeField(string Key, string Label, OfficeFieldKind Kind = OfficeFieldKind.Text, bool Required = false,
    params string[] Choices);

/// <summary>A sort of record the office keeps. A kind with a prefix is numbered by year as it is first saved.</summary>
public sealed record OfficeKind(string Name, string Title, string Prefix, IReadOnlyList<OfficeField> Fields);

public sealed record OfficeRecord(string Id, string Kind, string Number, IReadOnlyDictionary<string, string> Values)
{
    public string this[string key] => Values.TryGetValue(key, out var value) ? value : "";
}

public sealed record OfficeNotice(DateOnly Due, string Kind, string Id, string Text);

/// <summary>
/// The firm's own records: its details, the people it deals with, its contracts and the register of what came in and went
/// out. Kept in the company folder's Office folder, which is not one of the folders shared with client PCs.
/// </summary>
public sealed class OfficeStore
{
    private const string Profile = "company";

    public static readonly OfficeKind Company = new("company", "Company", "",
    [
        new("name", "Trading name", Required: true), new("legal", "Legal name"), new("address", "Address", OfficeFieldKind.Long),
        new("phone", "Phone"), new("email", "Email"), new("website", "Website"), new("gstin", "GSTIN"), new("pan", "PAN"),
        new("tan", "TAN"), new("bank", "Bank and branch"), new("account", "Account number"), new("ifsc", "IFSC"),
        new("notes", "Registrations and notes", OfficeFieldKind.Long)
    ]);

    public static readonly OfficeKind Parties = new("party", "Third parties", "",
    [
        new("name", "Name", Required: true),
        new("type", "Type", OfficeFieldKind.Choice, true, "Client", "Consultant", "Contractor", "Vendor", "Authority", "Other"),
        new("contact", "Contact person"), new("phone", "Phone"), new("email", "Email"), new("gstin", "GSTIN"), new("pan", "PAN"),
        new("address", "Address", OfficeFieldKind.Long)
    ]);

    public static readonly OfficeKind Contracts = new("contract", "Contracts", "CT",
    [
        new("title", "Title", Required: true), new("party", "Third party", OfficeFieldKind.Party, true),
        new("status", "Status", OfficeFieldKind.Choice, true, "Draft", "Active", "Completed", "Terminated"),
        new("project", "Project"), new("value", "Value (₹)", OfficeFieldKind.Money), new("start", "Start date", OfficeFieldKind.Date),
        new("end", "End date", OfficeFieldKind.Date), new("notice", "Remind this many days before it ends", OfficeFieldKind.Days),
        new("terms", "Scope and terms", OfficeFieldKind.Long)
    ]);

    public static readonly OfficeKind Incoming = new("in", "Received", "IN", LetterFields("From"));
    public static readonly OfficeKind Outgoing = new("out", "Sent", "OUT", LetterFields("To"));

    private static OfficeField[] LetterFields(string party) =>
    [
        new("date", "Date", OfficeFieldKind.Date, true), new("subject", "Subject", Required: true),
        new("party", party, OfficeFieldKind.Party, true),
        new("channel", "By", OfficeFieldKind.Choice, true, "Letter", "Email", "Courier", "By hand", "Other"),
        new("reference", "Their reference"), new("project", "Project"), new("contract", "Contract number"),
        new("followup", "Follow up by", OfficeFieldKind.Date),
        new("state", "State", OfficeFieldKind.Choice, true, "Open", "Closed", "Cancelled"), new("notes", "Notes", OfficeFieldKind.Long)
    ];

    public static readonly IReadOnlyList<OfficeKind> Kinds = [Company, Parties, Contracts, Incoming, Outgoing];

    private readonly string database;
    public string Folder { get; }

    public OfficeStore(string companyFolder)
    {
        Folder = Path.Combine(Path.GetFullPath(companyFolder), "Office");
        Directory.CreateDirectory(Folder);
        database = Path.Combine(Folder, "office.db");
        using var db = Connect();
        db.Execute("""
            CREATE TABLE IF NOT EXISTS record (id TEXT PRIMARY KEY, kind TEXT NOT NULL, number TEXT NOT NULL, fields TEXT NOT NULL, changed TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS counter (name TEXT PRIMARY KEY, last INTEGER NOT NULL);
            """);
    }

    private SqliteConnection Connect()
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false }.ConnectionString);
        db.Open();
        return db;
    }

    private sealed class Row
    {
        public string Id { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Number { get; set; } = "";
        public string Fields { get; set; } = "";
        public OfficeRecord Record() => new(Id, Kind, Number, JsonSerializer.Deserialize<Dictionary<string, string>>(Fields) ?? []);
    }

    public IReadOnlyList<OfficeRecord> All(OfficeKind kind)
    {
        using var db = Connect();
        return db.Query<Row>("SELECT id, kind, number, fields FROM record WHERE kind = @Name ORDER BY number DESC, changed DESC", new { kind.Name })
            .Select(row => row.Record()).ToList();
    }

    public OfficeRecord CompanyProfile() => All(Company).FirstOrDefault() ?? new(Profile, Company.Name, "", new Dictionary<string, string>());

    /// <summary>Checks and keeps a record. An empty id makes a new one; a number, once given, never changes.</summary>
    public OfficeRecord Save(OfficeKind kind, string id, IReadOnlyDictionary<string, string> values)
    {
        var kept = new Dictionary<string, string>();
        foreach (var field in kind.Fields)
        {
            var text = values.TryGetValue(field.Key, out var value) ? value.Trim() : "";
            if (text.Length == 0)
            {
                if (field.Required) throw new ArgumentException($"{field.Label} is needed.");
                continue;
            }
            kept[field.Key] = Checked(field, text);
        }
        if (kept.TryGetValue("start", out var start) && kept.TryGetValue("end", out var end) && string.CompareOrdinal(end, start) < 0)
            throw new ArgumentException("The end date is before the start date.");
        if (kind == Company) id = Profile;

        using var db = Connect();
        using var transaction = db.BeginTransaction(deferred: false);
        var number = db.QueryFirstOrDefault<string>("SELECT number FROM record WHERE id = @id", new { id }, transaction);
        if (number is null)
        {
            if (id.Length == 0) id = Guid.NewGuid().ToString("N");
            number = "";
            if (kind.Prefix.Length > 0)
            {
                // By the year of the record's own date, so that a late entry keeps its year's run.
                var year = (kept.TryGetValue("date", out var date) || kept.TryGetValue("start", out date) ? date[..4]
                    : DateTime.Today.Year.ToString(CultureInfo.InvariantCulture));
                var counter = $"{kind.Prefix}-{year}";
                var next = db.ExecuteScalar<long>(
                    "INSERT INTO counter (name, last) VALUES (@counter, 1) ON CONFLICT(name) DO UPDATE SET last = last + 1 RETURNING last",
                    new { counter }, transaction);
                number = $"{counter}-{next:0000}";
            }
        }
        db.Execute("""
            INSERT INTO record (id, kind, number, fields, changed) VALUES (@id, @kind, @number, @fields, @changed)
            ON CONFLICT(id) DO UPDATE SET fields = @fields, changed = @changed
            """, new { id, kind = kind.Name, number, fields = JsonSerializer.Serialize(kept), changed = DateTime.UtcNow.ToString("O") }, transaction);
        transaction.Commit();
        return new(id, kind.Name, number, kept);
    }

    private static string Checked(OfficeField field, string text)
    {
        switch (field.Kind)
        {
            case OfficeFieldKind.Date:
                if (DateOnly.TryParseExact(text, ["yyyy-MM-dd", "d-M-yyyy", "d/M/yyyy", "d.M.yyyy"], CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var date))
                    return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                throw new ArgumentException($"{field.Label}: write the date as day-month-year, such as 05-04-2027.");
            case OfficeFieldKind.Money:
                if (decimal.TryParse(text.Replace(",", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var money))
                    return money.ToString("0.00", CultureInfo.InvariantCulture);
                throw new ArgumentException($"{field.Label}: give an amount of zero or more.");
            case OfficeFieldKind.Days:
                if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days <= 3650)
                    return days.ToString(CultureInfo.InvariantCulture);
                throw new ArgumentException($"{field.Label}: give a whole number of days.");
            case OfficeFieldKind.Choice:
                return field.Choices.FirstOrDefault(choice => choice.Equals(text, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException($"{field.Label}: choose one of {string.Join(", ", field.Choices)}.");
            default:
                return text.Length <= 4000 ? text : throw new ArgumentException($"{field.Label} is too long.");
        }
    }

    /// <summary>Copies a file beside the records, so that it stays with them wherever the original goes.</summary>
    public string Attach(OfficeRecord record, string file)
    {
        var folder = FilesOf(record);
        Directory.CreateDirectory(folder);
        var name = Path.GetFileNameWithoutExtension(file);
        var target = Path.Combine(folder, Path.GetFileName(file));
        // Nothing already filed is written over.
        for (var number = 2; File.Exists(target); number++)
            target = Path.Combine(folder, $"{name} ({number}){Path.GetExtension(file)}");
        File.Copy(file, target);
        return target;
    }

    public IReadOnlyList<string> Attachments(OfficeRecord record) =>
        Directory.Exists(FilesOf(record)) ? Directory.GetFiles(FilesOf(record)).Order().ToList() : [];

    private string FilesOf(OfficeRecord record) => Path.Combine(Folder, "Files", record.Id);

    /// <summary>Contracts coming to an end within their notice, and letters whose follow-up is due within a week.</summary>
    public IReadOnlyList<OfficeNotice> Attention(DateOnly today)
    {
        static DateOnly? Day(string text) => DateOnly.TryParseExact(text, "yyyy-MM-dd", out var day) ? day : null;
        var found = new List<OfficeNotice>();
        foreach (var contract in All(Contracts).Where(c => c["status"] == "Active"))
            if (Day(contract["end"]) is { } end && end <= today.AddDays(int.TryParse(contract["notice"], out var days) ? days : 30))
                found.Add(new(end, Contracts.Name, contract.Id,
                    $"{contract.Number} {contract["title"]} ({contract["party"]}) {(end < today ? "ended" : "ends")}"));
        foreach (var kind in new[] { Incoming, Outgoing })
            foreach (var letter in All(kind).Where(l => l["state"] == "Open"))
                if (Day(letter["followup"]) is { } due && due <= today.AddDays(7))
                    found.Add(new(due, kind.Name, letter.Id, $"Follow up {letter.Number} {letter["subject"]} ({letter["party"]})"));
        return found.OrderBy(notice => notice.Due).ToList();
    }
}
