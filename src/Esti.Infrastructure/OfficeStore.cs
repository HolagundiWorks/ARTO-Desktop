using System.Globalization;
using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Esti.Infrastructure;

public enum OfficeFieldKind { Text, Long, Date, Money, Days, Choice, Party, Project, Logo }

public sealed record OfficeField(string Key, string Label, OfficeFieldKind Kind = OfficeFieldKind.Text, bool Required = false,
    params string[] Choices)
{
    /// <summary>The type this field is for, or empty when it is for all.</summary>
    public string For { get; init; } = "";
}

/// <summary>A sort of record the office keeps. A kind with a prefix is numbered by year as it is first saved.</summary>
public sealed record OfficeKind(string Name, string Title, string Prefix, IReadOnlyList<OfficeField> Fields);

public sealed record OfficeRecord(string Id, string Kind, string Number, IReadOnlyDictionary<string, string> Values)
{
    public string this[string key] => Values.TryGetValue(key, out var value) ? value : "";
}

public sealed record OfficeNotice(DateOnly Due, string Kind, string Id, string Text);

/// <summary>
/// The firm's own records: its details, the people it deals with, its contracts, the register of what came in and went
/// out, the filings it owes and the work still to be billed. Kept in the company folder's Office folder, which is not one of the folders shared with client PCs.
/// </summary>
public sealed partial class OfficeStore
{
    private const string Profile = "company";

    public static readonly OfficeKind Company = new("company", "Company", "",
    [
        new("name", "Trading name", Required: true), new("legal", "Legal name"), new("branch", "Branch or office"),
        new("contact", "Contact person"), new("designation", "Designation"), new("address", "Address", OfficeFieldKind.Long),
        new("phone", "Phone"), new("email", "Email"), new("website", "Website"), new("gstin", "GSTIN"), new("pan", "PAN"),
        new("registration", "Registration number"), new("logo", "Logo", OfficeFieldKind.Logo), new("tan", "TAN"), new("bank", "Bank and branch"), new("account", "Account number"), new("ifsc", "IFSC"),
        new("notes", "Registrations and notes", OfficeFieldKind.Long)
    ]);

    public static readonly OfficeKind Parties = new("party", "Clients and third parties", "",
    [
        new("name", "Name", Required: true),
        new("type", "Type", OfficeFieldKind.Choice, true, "Client", "Consultant", "Contractor", "Vendor", "Authority", "Other"),
        new("contact", "Contact person"), new("designation", "Designation"), new("phone", "Phone"), new("email", "Email"),
        new("address", "Address", OfficeFieldKind.Long), new("gstin", "GSTIN"), new("pan", "PAN"), new("reference", "Reference"),
        new("registration", "Registration number"),
        new("class", "Registration class or category") { For = Contractor }, new("with", "Registered with") { For = Contractor },
        new("until", "Registration valid until", OfficeFieldKind.Date) { For = Contractor }, new("logo", "Logo", OfficeFieldKind.Logo)
    ]);

    /// <summary>Those who can be named as having prepared or checked a project.</summary>
    public static readonly OfficeKind Engineers = new("engineer", "Engineers", "",
    [
        new("name", "Name", Required: true), new("designation", "Designation"), new("discipline", "Discipline"),
        new("registration", "Registration number"), new("credentials", "Credentials")
    ]);

    public static readonly OfficeKind Contracts = new("contract", "Contracts", "CT",
    [
        new("title", "Title", Required: true), new("party", "Third party", OfficeFieldKind.Party, true),
        new("status", "Status", OfficeFieldKind.Choice, true, "Draft", "Active", "Completed", "Terminated"),
        new("project", "Project", OfficeFieldKind.Project), new("value", "Value (₹)", OfficeFieldKind.Money), new("start", "Start date", OfficeFieldKind.Date),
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
        new("reference", "Their reference"), new("project", "Project", OfficeFieldKind.Project), new("contract", "Contract number"),
        new("followup", "Follow up by", OfficeFieldKind.Date),
        new("state", "State", OfficeFieldKind.Choice, true, "Open", "Closed", "Cancelled"), new("notes", "Notes", OfficeFieldKind.Long)
    ];

    // The firm's accountant gives the due dates: none is assumed here.
    public static readonly OfficeKind Filings = new("filing", "Filings", "FL",
    [
        new("title", "Filing", Required: true), new("period", "Period"), new("due", "Due date", OfficeFieldKind.Date, true),
        new("repeats", "Repeats", OfficeFieldKind.Choice, true, "Once", "Monthly", "Quarterly", "Half-yearly", "Yearly"),
        new("notice", "Remind this many days before it is due", OfficeFieldKind.Days),
        new("state", "State", OfficeFieldKind.Choice, true, "Due", "Filed"), new("filed", "Filed on", OfficeFieldKind.Date),
        new("acknowledgement", "Acknowledgement number"), new("notes", "Notes", OfficeFieldKind.Long)
    ]);

    public static readonly OfficeKind Billables = new("billable", "Billable items", "BL",
    [
        new("date", "Date", OfficeFieldKind.Date, true), new("title", "Item", Required: true),
        new("party", "Client", OfficeFieldKind.Party, true), new("project", "Project", OfficeFieldKind.Project),
        new("amount", "Amount (₹)", OfficeFieldKind.Money, true),
        new("billby", "Bill by (30 days after the date if left empty)", OfficeFieldKind.Date),
        new("state", "State", OfficeFieldKind.Choice, true, "To bill", "Billed", "Dropped"), new("bill", "Bill number"),
        new("notes", "Notes", OfficeFieldKind.Long)
    ]);

    public static readonly IReadOnlyList<OfficeKind> Kinds = [Company, Engineers, Parties, Contracts, Incoming, Outgoing, Filings, Billables];

    private readonly string database;
    public string Folder { get; }

    public OfficeStore(string companyFolder)
    {
        company = Path.GetFullPath(companyFolder);
        Folder = Path.Combine(company, "Office");
        Directory.CreateDirectory(Folder);
        database = Path.Combine(Folder, "office.db");
        using var db = Connect();
        db.Execute("""
            CREATE TABLE IF NOT EXISTS record (id TEXT PRIMARY KEY, kind TEXT NOT NULL, number TEXT NOT NULL, fields TEXT NOT NULL, changed TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS counter (name TEXT PRIMARY KEY, last INTEGER NOT NULL);
            """);
        Settle();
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

    public IReadOnlyList<OfficeRecord> All(OfficeKind kind) => kind == Parties ? AllParties() : kind == Engineers ? AllEngineers() : Kept(kind);

    private IReadOnlyList<OfficeRecord> Kept(OfficeKind kind)
    {
        using var db = Connect();
        return db.Query<Row>("SELECT id, kind, number, fields FROM record WHERE kind = @Name ORDER BY number DESC, changed DESC", new { kind.Name })
            .Select(row => row.Record()).ToList();
    }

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
        if (kind == Company) return SaveCompany(kept);
        if (kind == Parties) return SaveParty(id, kept);
        if (kind == Engineers) return SaveEngineer(id, kept);
        if (kind == Filings && kept["state"] == "Filed" && !kept.ContainsKey("filed"))
            kept["filed"] = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var db = Connect();
        using var transaction = db.BeginTransaction(deferred: false);
        var before = db.QueryFirstOrDefault<Row>("SELECT id, kind, number, fields FROM record WHERE id = @id", new { id }, transaction)?.Record();
        if (kind == Filings)
        {
            // The day of the month the filing falls on, kept through short months.
            kept["day"] = before is not null && before["due"] == kept["due"] && before["day"].Length > 0 ? before["day"]
                : DateOnly.ParseExact(kept["due"], "yyyy-MM-dd", CultureInfo.InvariantCulture).Day.ToString(CultureInfo.InvariantCulture);
        }
        var number = before?.Number;
        if (number is null)
        {
            if (id.Length == 0) id = Guid.NewGuid().ToString("N");
            number = "";
            if (kind.Prefix.Length > 0)
            {
                // By the year of the record's own date, so that a late entry keeps its year's run.
                var year = (kept.TryGetValue("date", out var date) || kept.TryGetValue("start", out date) || kept.TryGetValue("due", out date) ? date[..4]
                    : DateTime.Today.Year.ToString(CultureInfo.InvariantCulture));
                number = NextNumber(db, transaction, kind, year);
            }
        }
        Write(db, transaction, new(id, kind.Name, number, kept));
        if (kind == Filings && kept["state"] == "Filed" && before?["state"] != "Filed" && kept["repeats"] != "Once")
            FollowOn(db, transaction, kept);
        transaction.Commit();
        return new(id, kind.Name, number, kept);
    }

    private static string NextNumber(SqliteConnection db, SqliteTransaction transaction, OfficeKind kind, string year)
    {
        var counter = $"{kind.Prefix}-{year}";
        var next = db.ExecuteScalar<long>(
            "INSERT INTO counter (name, last) VALUES (@counter, 1) ON CONFLICT(name) DO UPDATE SET last = last + 1 RETURNING last",
            new { counter }, transaction);
        return $"{counter}-{next:0000}";
    }

    private static void Write(SqliteConnection db, SqliteTransaction transaction, OfficeRecord record) => db.Execute("""
        INSERT INTO record (id, kind, number, fields, changed) VALUES (@Id, @Kind, @Number, @fields, @changed)
        ON CONFLICT(id) DO UPDATE SET fields = @fields, changed = @changed
        """, new { record.Id, record.Kind, record.Number, fields = JsonSerializer.Serialize(record.Values), changed = DateTime.UtcNow.ToString("O") },
        transaction);

    // A filing that repeats puts its next due date on the list as it is marked filed, once.
    private static void FollowOn(SqliteConnection db, SqliteTransaction transaction, Dictionary<string, string> filed)
    {
        var due = DateOnly.ParseExact(filed["due"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var month = due.AddMonths(filed["repeats"] switch { "Monthly" => 1, "Quarterly" => 3, "Half-yearly" => 6, _ => 12 });
        var day = Math.Min(int.Parse(filed["day"], CultureInfo.InvariantCulture), DateTime.DaysInMonth(month.Year, month.Month));
        var next = new DateOnly(month.Year, month.Month, day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var listed = db.Query<Row>("SELECT id, kind, number, fields FROM record WHERE kind = @Name", new { Filings.Name }, transaction)
            .Select(row => row.Record()).Any(r => r["title"] == filed["title"] && r["due"] == next);
        if (listed) return;
        var values = new Dictionary<string, string> { ["title"] = filed["title"], ["due"] = next, ["repeats"] = filed["repeats"], ["state"] = "Due", ["day"] = filed["day"] };
        if (filed.TryGetValue("notice", out var notice)) values["notice"] = notice;
        Write(db, transaction, new(Guid.NewGuid().ToString("N"), Filings.Name, NextNumber(db, transaction, Filings, next[..4]), values));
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

    /// <summary>
    /// Filings due within their notice (a week unless set), billable items past the day to bill them, contracts coming to
    /// an end within their notice, and letters whose follow-up is due within a week.
    /// </summary>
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
        foreach (var filing in All(Filings).Where(f => f["state"] == "Due"))
            if (Day(filing["due"]) is { } due && due <= today.AddDays(int.TryParse(filing["notice"], out var days) ? days : 7))
                found.Add(new(due, Filings.Name, filing.Id, $"{filing["title"]} {filing["period"]}".TrimEnd()));
        foreach (var item in All(Billables).Where(b => b["state"] == "To bill"))
            if ((Day(item["billby"]) ?? Day(item["date"])?.AddDays(30)) is { } by && by <= today.AddDays(7))
                found.Add(new(by, Billables.Name, item.Id, $"Bill {item.Number} {item["title"]} ({item["party"]})"));
        return found.OrderBy(notice => notice.Due).ToList();
    }
}
