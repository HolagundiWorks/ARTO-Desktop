using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Arto.Cad;

/// <summary>
/// The database ARTO Draft makes beside its drawings, which ARTO and ARTO Draft both read and write while they are open.
/// Each shared thing is one row, "section/key" with its value as JSON, and every change raises the revision.
/// ARTO reads the same form, so a change here is a change there (the Esti repository's ADR 0053).
/// </summary>
public static class SharedDatabase
{
    public const string Extension = ".artodb";
    private const int ApplicationId = 0x4152544F;
    private const int Version = 1;

    public static void Create(string path)
    {
        if (File.Exists(path)) throw new InvalidOperationException($"{Path.GetFileName(path)} is there already.");
        using var db = Open(path, SqliteOpenMode.ReadWriteCreate);
        // SQLite's default rollback journal stays: write-ahead logging does not work when other PCs reach the file
        // through a shared folder.
        using var transaction = db.BeginTransaction();
        Run(db, transaction, $"""
            PRAGMA application_id = {ApplicationId};
            PRAGMA user_version = {Version};
            CREATE TABLE item (section TEXT NOT NULL, key TEXT NOT NULL, payload TEXT NOT NULL CHECK(json_valid(payload)),
                PRIMARY KEY (section, key)) STRICT;
            CREATE TABLE revision (value INTEGER NOT NULL) STRICT;
            INSERT INTO revision VALUES (0);
            CREATE TRIGGER item_added AFTER INSERT ON item BEGIN UPDATE revision SET value = value + 1; END;
            CREATE TRIGGER item_changed AFTER UPDATE ON item BEGIN UPDATE revision SET value = value + 1; END;
            CREATE TRIGGER item_removed AFTER DELETE ON item BEGIN UPDATE revision SET value = value + 1; END;
            """);
        transaction.Commit();
    }

    public static SqliteConnection Connect(string path)
    {
        if (!File.Exists(path)) throw new InvalidDataException($"{Path.GetFileName(path)} is not there.");
        var db = Open(path, SqliteOpenMode.ReadWrite);
        try
        {
            if (Number(db, null, "PRAGMA application_id") != ApplicationId)
                throw new InvalidDataException("That is not an ARTO drawing database.");
            if (Number(db, null, "PRAGMA user_version") != Version)
                throw new InvalidDataException("That drawing database was made by a newer version of ARTO.");
            return db;
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = Path.GetFullPath(path), Mode = mode, Pooling = false, DefaultTimeout = 3 }.ToString());
        db.Open();
        return db;
    }

    private static SqliteCommand Command(SqliteConnection db, SqliteTransaction? transaction, string sql)
    {
        var command = db.CreateCommand();
        (command.CommandText, command.Transaction) = (sql, transaction);
        return command;
    }

    private static void Run(SqliteConnection db, SqliteTransaction? transaction, string sql)
    {
        using var command = Command(db, transaction, sql);
        command.ExecuteNonQuery();
    }

    private static long Number(SqliteConnection db, SqliteTransaction? transaction, string sql)
    {
        using var command = Command(db, transaction, sql);
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    public static long Revision(string path)
    {
        using var db = Connect(path);
        return Number(db, null, "SELECT value FROM revision");
    }

    public static Dictionary<string, string> Read(SqliteConnection db, SqliteTransaction transaction)
    {
        if (Number(db, transaction, "SELECT COALESCE(SUM(length(payload)),0) FROM item") > 8 * 1024 * 1024)
            throw new InvalidDataException("The drawing database is too large to read.");
        using var command = Command(db, transaction, "SELECT section, key, payload FROM item");
        using var rows = command.ExecuteReader();
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        while (rows.Read()) found[rows.GetString(0) + "/" + rows.GetString(1)] = rows.GetString(2);
        return found;
    }

    public static void Put(SqliteConnection db, SqliteTransaction transaction, string id, string? payload)
    {
        var cut = id.IndexOf('/', StringComparison.Ordinal);
        using var command = Command(db, transaction, payload is null ? "DELETE FROM item WHERE section=$section AND key=$key"
            : "INSERT INTO item VALUES ($section,$key,$payload) ON CONFLICT(section,key) DO UPDATE SET payload=excluded.payload");
        command.Parameters.AddWithValue("$section", id[..cut]);
        command.Parameters.AddWithValue("$key", id[(cut + 1)..]);
        if (payload is not null) command.Parameters.AddWithValue("$payload", payload);
        command.ExecuteNonQuery();
    }
}

/// <summary>Keeps one open drawing and its database in step: what either side changed since the last sync goes to the other.</summary>
/// <param name="file">The project's database.</param>
/// <param name="projectLevels">The project declares the floor levels, so the drawing takes them whole and adds none.</param>
public sealed class SharedSync(string file, bool projectLevels = false)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };
    private static readonly string[] Sets = ["wall", "type", "spec"];
    private static readonly string[] Shared = ["project", "level", "height", "wall", "type", "spec"];
    private Dictionary<string, string> agreed = new(StringComparer.Ordinal);
    private bool met;
    private readonly Dictionary<string,string?> published = new();

    public string File { get; } = file;

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, Options);
    private static T From<T>(string payload) => JsonSerializer.Deserialize<T>(payload, Options) ?? throw new InvalidDataException("A row is empty.");
    private static string Section(string id) => id[..id.IndexOf('/', StringComparison.Ordinal)];

    // The same value written by either application compares equal.
    private static string Canonical(string id, string payload) => Section(id) switch
    {
        "project" => Json(From<string>(payload)),
        "level" => Json(From<Storey>(payload)),
        "height" => Json(From<double>(payload)),
        "wall" => Json(From<WallType>(payload)),
        "type" => Json(From<ComponentType>(payload)),
        "spec" => Json(From<Specification>(payload)),
        _ => payload
    };

    /// <summary>What a drawing holds, as rows.</summary>
    public static Dictionary<string, string> Rows(Drawing drawing)
    {
        var project = ProjectFile.Read(ProjectFile.Write(drawing));
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in project.Project) rows["project/" + key] = Json(value);
        foreach (var level in project.Levels) rows["level/" + level.Name] = Json(level);
        foreach (var (key, value) in project.Heights) rows["height/" + key] = Json(value);
        foreach (var wall in project.Walls) rows["wall/" + wall.Code] = Json(wall);
        foreach (var (group, types) in project.Types)
            foreach (var type in types) rows[$"type/{group}/{type.Code}"] = Json(type);
        foreach (var spec in project.Specifications ?? []) rows["spec/" + spec.Code] = Json(spec);
        return rows;
    }

    private static ProjectFile File_(IReadOnlyDictionary<string, string> rows)
    {
        IEnumerable<KeyValuePair<string, string>> Of(string section) => rows.Where(r => Section(r.Key) == section).OrderBy(r => r.Key, StringComparer.Ordinal);
        return new(ProjectFile.Kind, 1,
            Of("project").ToDictionary(r => r.Key[8..], r => From<string>(r.Value)),
            Of("level").Select(r => From<Storey>(r.Value)).OrderBy(l => l.Elevation).ToList(),
            Of("height").ToDictionary(r => r.Key[7..], r => From<double>(r.Value)),
            Of("wall").Select(r => From<WallType>(r.Value)).ToList(),
            Of("type").Where(r => r.Key.Split('/').Length == 3).GroupBy(r => r.Key.Split('/')[1])
                .ToDictionary(g => g.Key, g => g.Select(r => From<ComponentType>(r.Value)).ToList()),
            Of("spec").Select(r => From<Specification>(r.Value)).ToList());
    }

    /// <summary>The drawing's quantities, under a name that stays the same from one save to the next.</summary>
    public static (string Id, string Payload, int Count) Quantities(Drawing drawing, string drawingName)
    {
        var id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("artocad:" + drawingName.ToUpperInvariant())).AsSpan(0, 16)).ToString("D");
        var rows = Takeoff.Sheet(drawing, drawingName).Rows;
        return ("takeoff/" + id, Json(new { drawingId = id, drawing = drawingName, rows }), rows.Count);
    }

    /// <param name="drawing">The open drawing.</param>
    /// <param name="drawingName">Its file name, or null while it has none, when no quantities are written.</param>
    /// <param name="change">Makes a change to the drawing that can be undone.</param>
    /// <returns>Whether the drawing took anything from the database.</returns>
    public bool Sync(Drawing drawing, string? drawingName, Action<Action<Drawing>> change)
    {
        using var db = SharedDatabase.Connect(File);
        // Taken for writing at once, so that nothing changes between reading and writing.
        using var transaction = db.BeginTransaction(deferred: false);
        var rows = SharedDatabase.Read(db, transaction);
        // Sheets, issues and anything a newer app adds are left exactly as they are.
        var theirs = rows.Where(r => Shared.Contains(Section(r.Key))).ToDictionary(r => r.Key, r => Canonical(r.Key, r.Value), StringComparer.Ordinal);
        var mine = Rows(drawing);
        // On first meeting the database's lists of types and specifications are taken whole, not added to.
        if (!met)
            foreach (var id in mine.Keys.Where(k => Sets.Contains(Section(k)) && !theirs.ContainsKey(k) && theirs.Keys.Any(t => Section(t) == Section(k))).ToList())
                mine.Remove(id);

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var id in mine.Keys.Union(theirs.Keys).Union(agreed.Keys))
        {
            var (own, other, before) = (mine.GetValueOrDefault(id), theirs.GetValueOrDefault(id), agreed.GetValueOrDefault(id));
            var value = own == other ? own : before is null ? other ?? own : other != before ? other : own;
            if (value is not null) result[id] = value;
        }

        var held = Rows(drawing);
        if (projectLevels && theirs.Keys.Any(k => Section(k) == "level"))
            foreach (var id in mine.Keys.Where(k => Section(k) == "level" && !theirs.ContainsKey(k)))
            {
                result.Remove(id);
                // What is drawn on a level is never dropped with it. The level then stays in this drawing alone.
                if (Occupied(drawing, id[6..])) held.Remove(id);
            }
        var taken = result.Count != held.Count || result.Any(r => held.GetValueOrDefault(r.Key) != r.Value);
        if (taken)
        {
            var file = File_(result);
            // Tried first, so that a row that cannot be used changes nothing on either side.
            var trial = drawing.Snapshot();
            Take(trial, file, projectLevels);
            change(d => Take(d, file, projectLevels));
        }
        foreach (var id in result.Keys.Union(theirs.Keys))
            if (result.GetValueOrDefault(id) != theirs.GetValueOrDefault(id)) SharedDatabase.Put(db, transaction, id, result.GetValueOrDefault(id));

        (string Id,string? Payload)? nextSheet = null;
        if (drawingName is not null)
        {
            var (id, payload, count) = Quantities(drawing, drawingName);
            var there = rows.GetValueOrDefault(id);
            if (there != payload && published.TryGetValue(id, out var previous) && previous != there)
                throw new InvalidOperationException("Another window updated this takeoff. Reopen the drawing.");
            if (there != payload && (count > 0 || there is not null)) SharedDatabase.Put(db, transaction, id, payload);
            nextSheet = (id, count > 0 || there is not null ? payload : null);
        }
        transaction.Commit();
        if (nextSheet is { } sheet) published[sheet.Id] = sheet.Payload;
        (agreed, met) = (result, true);
        return taken;
    }

    private static bool Occupied(Drawing drawing, string level) => level.Equals(DrawingSet.Get(drawing, DrawingSet.FloorKey), StringComparison.OrdinalIgnoreCase)
        || drawing.Entities.Any(e => e.Level.Equals(level, StringComparison.OrdinalIgnoreCase));

    private static void Take(Drawing drawing, ProjectFile file, bool projectLevels)
    {
        var trial = drawing.Snapshot();
        if (projectLevels && file.Levels.Count > 0)
            trial.Levels.RemoveAll(l => Levels.IsFloor(l.Name) && !Occupied(trial, l.Name)
                && !file.Levels.Any(f => f.Name.Equals(l.Name, StringComparison.OrdinalIgnoreCase)));
        // Lists are replaced, so that what was removed elsewhere goes here too.
        foreach (var key in trial.Info.Keys.Where(k => k.StartsWith("spec.", StringComparison.Ordinal) && file.Specifications is not null
            || k.StartsWith("walltype.", StringComparison.Ordinal)).ToArray()) trial.Info.Remove(key);
        foreach (var field in Project.Fields.Where(f => !f.Key.StartsWith("sheet.", StringComparison.Ordinal) && !file.Project.ContainsKey(f.Key)))
            if (Project.Get(trial, field.Key).Length > 0) Project.Set(trial, field.Key, "");
        ProjectFile.Apply(trial, file);
        drawing.Restore(trial);
        drawing.Changed();
    }
}
