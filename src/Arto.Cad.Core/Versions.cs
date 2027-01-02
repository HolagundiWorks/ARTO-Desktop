using System.Collections;
using System.Globalization;
using System.Text;

namespace Arto.Cad;

/// <summary>A drawing as it was saved: its file, when, the name given and the tabs it is a version of.</summary>
public sealed record DrawingVersion(string File, DateTime Saved, string Name, IReadOnlyList<string> Tabs);

/// <summary>What the drawing has now that the version had not, and what the version had that is gone or changed.</summary>
public sealed record VersionDifference(IReadOnlyList<Entity> Added, IReadOnlyList<Entity> Removed)
{
    public bool Same => Added.Count == 0 && Removed.Count == 0;
}

/// <summary>
/// Saved versions of a drawing, each a whole DXF in a folder beside it (decision 0004). A version is of one or more
/// tabs: comparing and restoring touch only the work those tabs own, so the others stay as they are now.
/// </summary>
public static class Versions
{
    private const string NameKey = "draft.version.name", TabsKey = "draft.version.tabs", Stamp = "yyyyMMdd-HHmmssfff";

    public static string Folder(string drawingPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(drawingPath))!, Path.GetFileNameWithoutExtension(drawingPath) + ".versions");

    public static DrawingVersion Save(Drawing drawing, string drawingPath, string name, IReadOnlyList<string> tabs, DateTime now)
    {
        var known = Disciplines.Tabs.Select(t => t.Name).ToList();
        if (tabs.Count == 0 || tabs.Any(t => !known.Contains(t))) throw new InvalidOperationException("Choose the tabs the version is of.");
        if (tabs.Contains("All")) tabs = ["All"];
        name = name.Trim();
        if (name.Length > 80 || name.Any(c => char.IsControl(c) || c == '|')) throw new InvalidOperationException("Give a name of up to 80 characters, without |.");
        var folder = Folder(drawingPath);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, now.ToString(Stamp, CultureInfo.InvariantCulture) + ".dxf");
        var copy = drawing.Snapshot();
        copy.Info[NameKey] = name;
        copy.Info[TabsKey] = string.Join(',', tabs);
        // A version is never written over.
        using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write))
            stream.Write(Encoding.UTF8.GetBytes(Dxf.Write(copy)));
        return new(file, now, name, tabs);
    }

    /// <summary>The newest first. A file that cannot be read is left out, not deleted.</summary>
    public static IReadOnlyList<DrawingVersion> List(string drawingPath)
    {
        var folder = Folder(drawingPath);
        if (!Directory.Exists(folder)) return [];
        var found = new List<DrawingVersion>();
        foreach (var file in Directory.GetFiles(folder, "*.dxf"))
        {
            if (!DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var saved)) continue;
            try
            {
                var info = Load(file).Info;
                found.Add(new(file, saved, info.GetValueOrDefault(NameKey, ""), info.GetValueOrDefault(TabsKey, "All").Split(',')));
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or FormatException) { }
        }
        return found.OrderByDescending(v => v.Saved).ToList();
    }

    public static Drawing Load(string file) => Dxf.Read(System.IO.File.ReadAllBytes(file)).Drawing;

    private static bool Belongs(Entity entity, IReadOnlyList<string> tabs) => tabs.Contains("All") || tabs.Contains(Disciplines.Owner(entity.Layer));

    public static VersionDifference Compare(Drawing now, Drawing version, IReadOnlyList<string> tabs)
    {
        // Both sides read from DXF, so that what saving itself alters is not taken for a change.
        var current = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(now))).Drawing;
        var old = version.Entities.Where(e => Belongs(e, tabs)).ToLookup(Shape);
        var spare = old.ToDictionary(g => g.Key, g => g.Count());
        var added = new List<Entity>();
        var mine = current.Entities.Where(e => Belongs(e, tabs)).ToList();
        foreach (var entity in mine)
        {
            var shape = Shape(entity);
            if (spare.GetValueOrDefault(shape) > 0) spare[shape]--;
            else added.Add(entity);
        }
        var removed = old.SelectMany(g => g.Take(spare[g.Key])).ToList();
        return new(added, removed);
    }

    /// <summary>Puts the version's work for those tabs in place of the drawing's. Everything else stays.</summary>
    public static void Restore(Drawing drawing, Drawing version, IReadOnlyList<string> tabs)
    {
        drawing.Remove(drawing.Entities.Where(e => Belongs(e, tabs)).Select(e => e.Id).ToList());
        foreach (var layer in version.Layers.Where(l => !drawing.Layers.Any(m => m.Name.Equals(l.Name, StringComparison.OrdinalIgnoreCase))))
            drawing.SetLayer(layer);
        foreach (var level in version.Levels.Where(l => !drawing.Levels.Any(m => m.Name.Equals(l.Name, StringComparison.OrdinalIgnoreCase))))
            drawing.Levels.Add(level);
        foreach (var (name, block) in version.Blocks) drawing.Blocks.TryAdd(name, block);
        var (tab, level0) = (drawing.Tab, drawing.CurrentLevel);
        // Put back as they were saved: not onto the sketch layer, and not onto the level being looked at.
        (drawing.Tab, drawing.CurrentLevel) = ("All", "");
        foreach (var entity in version.Entities.Where(e => Belongs(e, tabs))) drawing.Add(entity);
        (drawing.Tab, drawing.CurrentLevel) = (tab, level0);
        drawing.Changed();
    }

    // What an object is, apart from the number it happens to have.
    private static string Shape(Entity entity)
    {
        var text = new StringBuilder();
        Write(entity with { Id = 0 });
        return text.ToString();

        void Write(object? value)
        {
            switch (value)
            {
                case null: break;
                case string s: text.Append(s); break;
                case double d: text.Append(Math.Round(d, 3).ToString(CultureInfo.InvariantCulture)); break;
                case Pt p: Write(p.X); text.Append(','); Write(p.Y); break;
                case IEnumerable list:
                    foreach (var item in list) { Write(item); text.Append(';'); }
                    break;
                case IFormattable f: text.Append(f.ToString(null, CultureInfo.InvariantCulture)); break;
                case bool b: text.Append(b); break;
                default:
                    text.Append(value.GetType().Name).Append('(');
                    // Only what is stored: what is worked out from it follows.
                    foreach (var property in value.GetType().GetProperties().Where(x => x.CanWrite && x.GetIndexParameters().Length == 0).OrderBy(x => x.Name, StringComparer.Ordinal))
                    {
                        Write(property.GetValue(value));
                        text.Append('|');
                    }
                    text.Append(')');
                    break;
            }
        }
    }
}
