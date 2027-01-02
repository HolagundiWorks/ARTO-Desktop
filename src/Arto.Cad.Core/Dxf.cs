using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Arto.Cad;

public sealed record DxfLoad(Drawing Drawing, int Skipped, bool UnitsGiven = true);

/// <summary>
/// ASCII DXF, ARTO Draft's only drawing file. It writes the R12 form, which other CAD programs read. Dimensions and
/// hatches are written as blocks with extended data, so they show elsewhere and come back here as they were.
/// </summary>
public static partial class Dxf
{
    private const string App = "ARTOCAD";
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Write(Drawing drawing)
    {
        var text = new StringBuilder();
        void Pair(int code, object value) => text.Append(code).Append("\r\n").Append(value switch
        {
            double number => number.ToString("0.0#########", Invariant),
            string s => Escape(s),
            _ => Convert.ToString(value, Invariant)
        }).Append("\r\n");
        void Point(Pt p, int x = 10) { Pair(x, p.X); Pair(x + 10, p.Y); Pair(x + 20, 0.0); }
        void Section(string name) { Pair(0, "SECTION"); Pair(2, name); }
        void Table(string name, int count) { Pair(0, "TABLE"); Pair(2, name); Pair(70, count); }

        // Blocks that stand for the objects R12 has no record for.
        var made = new List<(string Name, Entity Source, List<Entity> Parts)>();
        var standing = new Dictionary<Entity, string>(ReferenceEqualityComparer.Instance);
        foreach (var entity in drawing.Entities.Concat(drawing.Blocks.Values.SelectMany(b => b.Entities)).Where(e => e is IComposite))
        {
            var name = $"ARTO_{entity.Kind}_{made.Count + 1}";
            if (standing.TryAdd(entity, name)) made.Add((name, entity, ((IComposite)entity).Parts(drawing).ToList()));
        }
        var layers = drawing.Layers.ToList();
        foreach (var name in drawing.Entities.Select(e => e.Layer).Concat(drawing.Blocks.Values.SelectMany(b => b.Entities.Select(e => e.Layer))).Distinct())
            if (!layers.Any(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) layers.Add(new(name, 7));

        Section("HEADER");
        Pair(9, "$ACADVER"); Pair(1, "AC1009");
        Pair(9, "$INSUNITS"); Pair(70, drawing.Units switch { "in" => 1, "ft" => 2, "mm" => 4, "cm" => 5, "m" => 6, _ => 0 });
        Pair(9, "$CLAYER"); Pair(8, drawing.CurrentLayer);
        Pair(9, "$TEXTSIZE"); Pair(40, drawing.TextHeight);
        Pair(9, "$LTSCALE"); Pair(40, drawing.LineTypeScale);
        Pair(0, "ENDSEC");
        Section("TABLES");
        Table("LTYPE", 1 + LineTypes.Patterns.Count);
        Pair(0, "LTYPE"); Pair(2, "CONTINUOUS"); Pair(70, 0); Pair(3, "Solid line"); Pair(72, 65); Pair(73, 0); Pair(40, 0.0);
        foreach (var (name, parts) in LineTypes.Patterns)
        {
            var units = parts.Select(p => p / drawing.MetresPerUnit).ToArray();
            Pair(0, "LTYPE"); Pair(2, name); Pair(70, 0); Pair(3, name); Pair(72, 65); Pair(73, units.Length); Pair(40, units.Sum());
            // A dash is positive and a gap negative.
            for (var i = 0; i < units.Length; i++) Pair(49, i % 2 == 0 ? units[i] : -units[i]);
        }
        Pair(0, "ENDTAB");
        Table("LAYER", layers.Count);
        foreach (var layer in layers)
        {
            Pair(0, "LAYER"); Pair(2, layer.Name); Pair(70, layer.Locked ? 4 : 0);
            Pair(62, layer.Visible ? layer.Color : -layer.Color); Pair(6, layer.LineType);
            // R12 has no line weight of its own, so it travels as extended data.
            var extra = new List<string>();
            if (layer.Weight > 0) extra.Add(string.Create(Invariant, $"LINEWEIGHT|{layer.Weight:R}"));
            // R12 has nowhere for the list of levels, so the first layer carries it.
            if (layer == layers[0])
            {
                // The title plate's words, cut into pieces as extended data strings are short.
                extra.AddRange(drawing.Info.OrderBy(i => i.Key, StringComparer.Ordinal)
                    .SelectMany(i => i.Value.Chunk(30).Select(piece => $"INFO|{i.Key}|{new string(piece)}")));
                extra.AddRange(drawing.Levels.Select(l => string.Create(Invariant,
                    $"LEVEL|{l.Name}|{l.Elevation:R}|{(l.Name == drawing.CurrentLevel ? "C" : l.Name == drawing.TraceLevel ? "T" : "")}")));
            }
            if (extra.Count > 0) Pair(1001, App);
            foreach (var line in extra) Pair(1000, line);
        }
        Pair(0, "ENDTAB");
        Table("STYLE", 1);
        Pair(0, "STYLE"); Pair(2, "STANDARD"); Pair(70, 0); Pair(40, 0.0); Pair(41, 1.0); Pair(50, 0.0); Pair(71, 0); Pair(42, drawing.TextHeight);
        Pair(3, "txt"); Pair(4, "");
        Pair(0, "ENDTAB");
        Table("APPID", 1);
        Pair(0, "APPID"); Pair(2, App); Pair(70, 0);
        Pair(0, "ENDTAB");
        Pair(0, "ENDSEC");

        Section("BLOCKS");
        foreach (var (name, block) in drawing.Blocks.Select(b => (b.Key, b.Value)).Concat(made.Select(m => (m.Name, new Block(default, m.Parts)))))
        {
            Pair(0, "BLOCK"); Pair(8, "0"); Pair(2, name); Pair(70, name.StartsWith('*') ? 1 : 0); Point(block.Base); Pair(3, name);
            foreach (var entity in block.Entities) Write(entity);
            Pair(0, "ENDBLK"); Pair(8, "0");
        }
        Pair(0, "ENDSEC");
        Section("ENTITIES");
        foreach (var entity in drawing.Entities) Write(entity);
        Pair(0, "ENDSEC");
        Pair(0, "EOF");
        return text.ToString();

        void Write(Entity entity)
        {
            switch (entity)
            {
                case LineEntity line:
                    Pair(0, "LINE"); Pair(8, line.Layer); Point(line.A); Point(line.B, 11);
                    break;
                case XLineEntity guide:
                    Pair(0, "LINE"); Pair(8, guide.Layer);
                    Point(guide.At - Pt.Polar(guide.Angle, guide.Reach)); Point(guide.At + Pt.Polar(guide.Angle, guide.Reach), 11);
                    break;
                case CircleEntity circle:
                    Pair(0, "CIRCLE"); Pair(8, circle.Layer); Point(circle.Center); Pair(40, circle.Radius);
                    break;
                case ArcEntity arc:
                    Pair(0, "ARC"); Pair(8, arc.Layer); Point(arc.Center); Pair(40, arc.Radius);
                    Pair(50, Degrees(arc.From)); Pair(51, Degrees(arc.From + arc.Sweep));
                    break;
                case PolyEntity poly:
                    Pair(0, "POLYLINE"); Pair(8, poly.Layer); Pair(66, 1); Point(default); Pair(70, poly.Closed ? 1 : 0);
                    Data(poly);
                    foreach (var vertex in poly.Vertices)
                    {
                        Pair(0, "VERTEX"); Pair(8, poly.Layer); Point(vertex.P);
                        if (vertex.Bulge != 0) Pair(42, vertex.Bulge);
                    }
                    Pair(0, "SEQEND"); Pair(8, poly.Layer);
                    return;
                case TextEntity t:
                    Pair(0, "TEXT"); Pair(8, t.Layer); Point(t.At); Pair(40, t.Height); Pair(1, t.Text);
                    if (t.Rotation != 0) Pair(50, Degrees(t.Rotation));
                    if (t.Align == 1) { Pair(72, 1); Point(t.At, 11); }
                    break;
                case InsertEntity insert:
                    Pair(0, "INSERT"); Pair(8, insert.Layer); Pair(2, insert.Block); Point(insert.At);
                    Pair(41, insert.ScaleX); Pair(42, insert.ScaleY); Pair(50, Degrees(insert.Rotation));
                    break;
                case WipeoutEntity wipe:
                    // R12 has no wipeout: other programs see its outline.
                    Pair(0, "POLYLINE"); Pair(8, wipe.Layer); Pair(66, 1); Point(default); Pair(70, 1);
                    Data(wipe);
                    foreach (var corner in wipe.Outline) { Pair(0, "VERTEX"); Pair(8, wipe.Layer); Point(corner); }
                    Pair(0, "SEQEND"); Pair(8, wipe.Layer);
                    return;
                case IComposite composite:
                    // Kept whole in blocks as well as on the drawing.
                    if (standing.TryGetValue(entity, out var stand)) { Pair(0, "INSERT"); Pair(8, entity.Layer); Pair(2, stand); Point(default); break; }
                    foreach (var part in composite.Parts(drawing)) Write(part);
                    return;
            }
            Data(entity);
        }

        void Data(Entity entity)
        {
            var lines = new List<string>();
            if (entity is DimEntity d)
                lines.Add(string.Create(Invariant, $"DIM|{d.Mode}|{d.Height:R}|{d.A.X:R}|{d.A.Y:R}|{d.B.X:R}|{d.B.Y:R}|{d.Line.X:R}|{d.Line.Y:R}"));
            if (entity is XLineEntity x)
                lines.Add(string.Create(Invariant, $"XLINE|{x.At.X:R}|{x.At.Y:R}|{x.Angle:R}|{x.Reach:R}"));
            if (entity is HatchEntity h)
            {
                lines.Add(string.Create(Invariant, $"HATCH|{h.Pattern}|{h.Spacing:R}|{h.Angle:R}"));
                lines.AddRange(h.Outline.Select(p => string.Create(Invariant, $"P|{p.X:R}|{p.Y:R}")));
            }
            if (entity is MTextEntity m)
            {
                lines.Add(string.Create(Invariant, $"MTEXT|{m.Height:R}|{m.Rotation:R}|{m.Width:R}|{m.At.X:R}|{m.At.Y:R}"));
                Words(m.Text);
            }
            if (entity is EllipseEntity e)
                lines.Add(string.Create(Invariant, $"ELLIPSE|{e.Center.X:R}|{e.Center.Y:R}|{e.Major.X:R}|{e.Major.Y:R}|{e.Ratio:R}|{e.From:R}|{e.Sweep:R}"));
            if (entity is RadialDimEntity r)
                lines.Add(string.Create(Invariant, $"RADIAL|{r.Height:R}|{r.Center.X:R}|{r.Center.Y:R}|{r.Radius:R}|{r.Line.X:R}|{r.Line.Y:R}|{(r.Diameter ? 1 : 0)}"));
            if (entity is AngleDimEntity g)
                lines.Add(string.Create(Invariant, $"ANGLE|{g.Height:R}|{g.Center.X:R}|{g.Center.Y:R}|{g.A.X:R}|{g.A.Y:R}|{g.B.X:R}|{g.B.Y:R}|{g.Line.X:R}|{g.Line.Y:R}"));
            if (entity is LeaderEntity leader)
            {
                lines.Add(string.Create(Invariant, $"LEADER|{leader.Height:R}"));
                lines.AddRange(leader.Points.Select(p => string.Create(Invariant, $"P|{p.X:R}|{p.Y:R}")));
                Words(leader.Text);
            }
            if (entity is WallEntity wall)
            {
                lines.Add(string.Create(Invariant, $"WALL|{wall.Core:R}|{wall.Finish:R}|{(wall.Closed ? 1 : 0)}|{wall.Type}"));
                // A line of its own, so that a wall is still read by a version that knows nothing of plaster.
                if (wall.Plaster != 0) lines.Add(string.Create(Invariant, $"PLASTER|{wall.Plaster}"));
                lines.AddRange(wall.Path.Select(p => string.Create(Invariant, $"P|{p.X:R}|{p.Y:R}")));
            }
            if (entity is RoomEntity room)
            {
                lines.Add(string.Create(Invariant, $"ROOM|{room.Number}|{room.Height:R}|{room.CeilingHeight:R}|{room.At.X:R}|{room.At.Y:R}"));
                lines.AddRange(room.Outline.Select(p => string.Create(Invariant, $"P|{p.X:R}|{p.Y:R}")));
                lines.Add("RNAME|" + room.Name);
                lines.Add("RFLOOR|" + room.FloorFinish);
                lines.Add("RWALL|" + room.WallFinish);
                lines.Add("RCEIL|" + room.CeilingFinish);
                // A line of its own, so that a room is still read by a version that knows nothing of it.
                if (room.Outlined || room.Sized) lines.Add($"RSHOW|{(room.Outlined ? 1 : 0)}|{(room.Sized ? 1 : 0)}");
            }
            if (entity is WipeoutEntity blank)
            {
                lines.Add("WIPEOUT");
                lines.AddRange(blank.Outline.Select(p => string.Create(Invariant, $"P|{p.X:R}|{p.Y:R}")));
            }
            if (entity is ElementEntity part)
            {
                lines.Add(string.Create(Invariant, $"ELEMENT|{part.Element}|{part.Size:R}|{part.Height:R}|{part.Angle:R}"));
                lines.AddRange(part.Points.Select(p => string.Create(Invariant, $"P|{p.X:R}|{p.Y:R}")));
                lines.Add("NOTE|" + part.Note);
            }
            if (entity.Key.Length > 0) lines.Add("KEY|" + entity.Key);
            if (entity is TagEntity tag)
            {
                lines.Add(string.Create(Invariant, $"TAG|{tag.Height:R}|{tag.Target}"));
                lines.AddRange(tag.Points.Select(p => string.Create(Invariant, $"P|{p.X:R}|{p.Y:R}")));
            }
            if (entity is FinishEntity finish)
            {
                lines.Add(string.Create(Invariant, $"FINISH|{finish.Height:R}|{finish.Target}|{finish.Surface}|{finish.WallHeight:R}"));
                lines.Add("FNAME|" + finish.Own);
                lines.AddRange(finish.Points.Select(p => string.Create(Invariant, $"P|{p.X:R}|{p.Y:R}")));
            }
            if (entity.Group.Length > 0) lines.Add("GROUP|" + entity.Group);
            if (entity is DimEntity { Ends: not "Tick" } ended) lines.Add("DIMENDS|" + ended.Ends);
            if (entity is DimEntity { Override.Length: > 0 } worded)
                foreach (var piece in worded.Override.Chunk(30)) lines.Add("DIMTEXT|" + new string(piece));
            // Extended data strings are short, so writing is cut into pieces. A line break is written as AutoCAD writes it.
            void Words(string value)
            {
                foreach (var piece in value.Replace("\n", @"\P").Chunk(30)) lines.Add("T|" + new string(piece));
            }
            if (entity.Reinforcement is { } detail)
                foreach (var chunk in System.Text.Json.JsonSerializer.Serialize(detail).Chunk(30)) lines.Add("BBS1|" + new string(chunk));
            lines.AddRange(entity.Tags.Select(t => string.Join('|', "TAKEOFF", t.Item, t.Mode,
                string.Join(' ', t.Factors.Select(f => f.ToString("R", Invariant))), t.Deduct ? "1" : "0")));
            if (entity.Level.Length > 0) lines.Add("LEVEL|" + entity.Level);
            if (entity is InsertEntity { Code.Length: > 0 } opening)
                lines.Add(string.Create(Invariant, $"MARK|{opening.Code}|{opening.Number}|{opening.Height:R}|{opening.Sill:R}"));
            if (entity.TypeCode.Length > 0) lines.Add("TYPE|" + entity.TypeCode);
            if (entity.Source.Length > 0)
                foreach (var piece in entity.Source.Chunk(30)) lines.Add("SOURCE|" + new string(piece));
            if (lines.Count == 0) return;
            Pair(1001, App);
            foreach (var line in lines) Pair(1000, line);
        }
    }

    [GeneratedRegex(@"^ARTO_(DIMENSION|DIM|HATCH|MTEXT|LEADER|ELLIPSE|RADIAL|ANGLE)_\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex Made();

    /// <summary>Another program's ellipse: its end angles are already the ellipse's own, counter-clockwise.</summary>
    private static EllipseEntity? Oval(Raw record)
    {
        var (major, ratio) = (record.Point(11), record.Number(40));
        if (major.Length <= Geo.Eps || ratio <= 0) return null;
        var from = record.Number(41);
        var sweep = Geo.Positive(record.Number(42, Math.Tau) - from);
        // Seen from below, the ellipse runs the other way.
        var below = record.Number(230, 1) < 0;
        if (below && sweep != 0) from = -(from + sweep);
        return new(record.Point(), major, ratio, Geo.Positive(from), sweep == 0 ? Math.Tau : sweep);
    }

    /// <summary>Another program's paragraph, placed from whichever of its nine attachment points it uses.</summary>
    private static MTextEntity Paragraph(Raw record)
    {
        var raw = string.Concat(record.Values.Where(v => v.Code == 3).Select(v => v.Value)) + record.Text(1);
        var plain = Regex.Replace(Unescape(raw).Replace(@"\P", "\n"), @"\\[A-Za-z][^;\\{}]*;|[{}]", "");
        var angle = record.Values.Any(v => v.Code == 11) ? record.Point(11).Angle : record.Number(50) * Math.PI / 180;
        var text = new MTextEntity(record.Point(), Math.Max(record.Number(40), 1e-6), angle, Math.Max(record.Number(41), 0), plain);
        var attached = Math.Clamp((int)record.Number(71, 1), 1, 9) - 1;
        var (width, height) = text.Size();
        var along = Pt.Polar(angle, 1);
        return text with { At = text.At - along * (width * (attached % 3) / 2) + along.Left * (height * (attached / 3) / 2) };
    }

    private static double Degrees(double radians) => Geo.Positive(radians) * 180 / Math.PI;

    private static string Escape(string value)
    {
        var text = new StringBuilder();
        foreach (var c in value)
            if (c is '\r' or '\n') text.Append(' ');
            else if (c < 128) text.Append(c);
            else text.Append(@"\U+").Append(((int)c).ToString("X4", Invariant));
        return text.ToString();
    }

    private static string Unescape(string value) =>
        Regex.Replace(value, @"\\U\+([0-9A-Fa-f]{4})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());

    private sealed record Raw(string Kind, List<(int Code, string Value)> Values)
    {
        public List<Raw> Vertices { get; } = [];
        public string Text(int code, string fallback = "") => Values.FirstOrDefault(v => v.Code == code).Value ?? fallback;
        public double Number(int code, double fallback = 0) => Values.Any(v => v.Code == code) ? Parse(Text(code)) : fallback;
        public Pt Point(int x = 10) => new(Number(x), Number(x + 10));
    }

    private static double Parse(string value) =>
        double.TryParse(value, NumberStyles.Float, Invariant, out var number) && double.IsFinite(number) && Math.Abs(number) <= 1e12
            ? number : throw new InvalidDataException("DXF contains an unsupported number.");

    public static DxfLoad Read(byte[] bytes)
    {
        if (bytes.Length > MaxBytes) throw new InvalidDataException("The DXF is larger than 160 MiB.");
        if (bytes.AsSpan().StartsWith("AutoCAD Binary DXF"u8)) throw new InvalidDataException("Save the drawing as ASCII DXF; binary DXF is not read.");
        using var reader = new StreamReader(new MemoryStream(bytes, writable: false), Encoding.UTF8, true);
        var records = new List<Raw>();
        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        string? header = null;
        var eof = false;
        while (reader.ReadLine() is { } line)
        {
            if (!int.TryParse(line.Trim(), NumberStyles.Integer, Invariant, out var code) || reader.ReadLine() is not { } value)
                throw new InvalidDataException("DXF contains a malformed group.");
            value = code is 1 or 2 or 3 or 8 or 1000 ? value : value.Trim();
            if (code == 0)
            {
                header = null;
                records.Add(new(value.Trim(), []));
                if (value.Trim() == "EOF") { eof = true; break; }
                if (records.Count > MaxRecords) throw new InvalidDataException("The DXF has too many objects.");
            }
            else if (code == 9) header = value.Trim();
            else
            {
                if (header is not null) headers.TryAdd(header, value.Trim());
                else if (records.Count > 0) records[^1].Values.Add((code, value));
            }
        }
        if (!eof || !records.Any(r => r.Kind == "SECTION")) throw new InvalidDataException("This is not a complete DXF file.");

        var drawing = new Drawing();
        if (headers.TryGetValue("$INSUNITS", out var units))
            drawing.Units = units switch { "1" => "in", "2" => "ft", "5" => "cm", "6" => "m", _ => "mm" };
        if (headers.TryGetValue("$TEXTSIZE", out var size) && Parse(size) > 0) drawing.TextHeight = Parse(size);
        if (headers.TryGetValue("$LTSCALE", out var scale) && Parse(scale) > 0) drawing.LineTypeScale = Parse(scale);
        var skipped = 0;
        var written = records.Any(r => r.Kind == "APPID" && r.Text(2) == App);
        var section = "";
        var blocks = new Dictionary<string, (Pt Base, List<Raw> Items)>(StringComparer.OrdinalIgnoreCase);
        var entities = new List<Raw>();
        List<Raw>? block = null;
        var (currentLevel, traceLevel) = ("", "");
        Raw? polyline = null;
        foreach (var record in records)
        {
            if (record.Kind == "SECTION") { section = record.Text(2).Trim(); continue; }
            if (record.Kind == "ENDSEC") { section = ""; continue; }
            if (section == "TABLES" && record.Kind == "LAYER")
            {
                var color = (int)record.Number(62, 7);
                // Later DXF forms give the weight in hundredths of a millimetre.
                var extra = record.Values.Where(v => v.Code == 1000).Select(v => Unescape(v.Value).Split('|')).ToList();
                var weight = extra.FirstOrDefault(f => f is ["LINEWEIGHT", _]) is [_, var own] ? Parse(own) : record.Number(370) / 100;
                // The value may itself hold the dividing mark, as a standard size does.
                foreach (var info in record.Values.Where(v => v.Code == 1000).Select(v => Unescape(v.Value).Split('|', 3)).Where(f => f is ["INFO", _, _]))
                {
                    var key = Project.Field(info[1])?.Key
                        ?? (new[] { "std.", "walltype.", "spec.", "arto.", "xref.", "draft." }.Any(p => info[1].StartsWith(p, StringComparison.Ordinal)) ? info[1] : null);
                    if (key is not null) drawing.Info[key] = drawing.Info.GetValueOrDefault(key, "") + info[2];
                }
                foreach (var level in extra.Where(f => f is ["LEVEL", _, _, _]))
                {
                    drawing.Levels.Add(new(level[1], Parse(level[2])));
                    if (level[3] == "C") currentLevel = level[1];
                    if (level[3] == "T") traceLevel = level[1];
                }
                drawing.SetLayer(new(Unescape(record.Text(2)), Math.Clamp(Math.Abs(color), 1, 255), color >= 0, ((int)record.Number(70) & 4) != 0,
                    LineTypes.Known(record.Text(6).Trim()), LineWeights.Known(weight)));
                continue;
            }
            if (section is not ("BLOCKS" or "ENTITIES")) continue;
            if (record.Kind == "BLOCK")
            {
                block = [];
                blocks[Unescape(record.Text(2))] = (record.Point(), block);
                continue;
            }
            if (record.Kind == "ENDBLK") { block = null; continue; }
            if (record.Kind == "VERTEX") { polyline?.Vertices.Add(record); continue; }
            if (record.Kind == "SEQEND") { polyline = null; continue; }
            polyline = record.Kind == "POLYLINE" ? record : null;
            (section == "BLOCKS" ? block : entities)?.Add(record);
        }

        foreach (var (name, content) in blocks)
        {
            if (Made().IsMatch(name)
                || name.StartsWith("*Model_Space", StringComparison.OrdinalIgnoreCase) || name.StartsWith("*Paper_Space", StringComparison.OrdinalIgnoreCase))
                continue;
            var list = new List<Entity>();
            foreach (var record in content.Items)
                if (Convert(record) is { } entity) list.Add(entity with { Id = -list.Count - 1 });
            drawing.Blocks[name] = new(content.Base, list);
        }
        foreach (var record in entities)
            if (Convert(record) is { } entity) drawing.Add(entity);
        (drawing.CurrentLevel, drawing.TraceLevel) = (currentLevel.Length > 0 ? currentLevel : drawing.Levels.FirstOrDefault()?.Name ?? "", traceLevel);
        if (headers.TryGetValue("$CLAYER", out var current) && drawing.Layers.Any(l => l.Name == Unescape(current)))
            drawing.CurrentLayer = Unescape(current);
        if (drawing.Layers.Count == 0) drawing.SetLayer(new("0", 7));
        foreach (var name in drawing.Entities.Select(e => e.Layer).Distinct().ToArray())
            if (!drawing.Layers.Any(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) drawing.SetLayer(new(name, 7));
        // Only ARTO's own drawings: a layer of the same name from another program is the user's to map.
        if (written) LayerMap.Modernise(drawing);
        return new(drawing, skipped, headers.GetValueOrDefault("$INSUNITS") is "1" or "2" or "4" or "5" or "6");

        Entity? Convert(Raw record)
        {
            // Paper space is a sheet layout, which ARTO Draft does not have.
            if (record.Text(67) == "1") { skipped++; return null; }
            var layer = Unescape(record.Text(8, "0"));
            var own = new List<string>();
            var ours = false;
            foreach (var (code, value) in record.Values)
                if (code == 1001) ours = value == App;
                else if (ours && code == 1000) own.Add(Unescape(value));
            var tags = own.Select(l => l.Split('|')).Where(f => f is ["TAKEOFF", _, "Length" or "Area" or "Count", _, _])
                .Select(f => new TakeTag(f[1], f[2], f[3].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToArray(), f[4] == "1"))
                .ToArray();
            var dim = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["DIM", _, _, _, _, _, _, _, _]);
            var hatch = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["HATCH", _, _, _]);
            var mtext = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["MTEXT", _, _, _, _, _]);
            string Words() => string.Concat(own.Where(l => l.StartsWith("T|", StringComparison.Ordinal)).Select(l => l[2..])).Replace(@"\P", "\n");
            Pt[] Points() => own.Select(l => l.Split('|')).Where(f => f is ["P", _, _]).Select(f => new Pt(Parse(f[1]), Parse(f[2]))).ToArray();
            var leader = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["LEADER", _]);
            var oval = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["ELLIPSE", _, _, _, _, _, _, _]);
            var radial = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["RADIAL", _, _, _, _, _, _, _]);
            var turned = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["ANGLE", _, _, _, _, _, _, _, _, _]);
            var guide = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["XLINE", _, _, _, _]);
            var flipped = record.Number(230, 1) < 0;
            if (Math.Abs(record.Number(210)) > 1e-9 || Math.Abs(record.Number(220)) > 1e-9) { skipped++; return null; }
            Entity? entity = null;
            var wall = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["WALL", _, _, _, _]);
            var room = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["ROOM", _, _, _, _, _]);
            string Value(string key) => own.FirstOrDefault(l => l.StartsWith(key + "|", StringComparison.Ordinal))?[(key.Length + 1)..] ?? "";
            var element = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["ELEMENT", _, _, _, _]);
            var pointer = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["TAG", _, _]);
            if (pointer is not null)
            {
                if (Points() is { Length: > 1 } path) entity = new TagEntity(pointer[2], path, Parse(pointer[1]));
            }
            else if (own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["FINISH", _, _, _, _]) is { } applied)
            {
                if (Points() is { Length: > 1 } path)
                    entity = new FinishEntity(applied[2], path, Parse(applied[1]), applied[3], Value("FNAME")) { WallHeight = Parse(applied[4]) };
            }
            else if (element is not null)
            {
                if (Points() is { Length: > 1 } shape)
                    entity = new ElementEntity(element[1], shape, Parse(element[2]), Parse(element[3])) { Angle = Parse(element[4]), Note = Value("NOTE") };
            }
            else if (own.Contains("WIPEOUT"))
            {
                if (Points() is { Length: > 2 } blank) entity = new WipeoutEntity(blank);
            }
            else if (wall is not null)
            {
                if (Points() is { Length: > 1 } run) entity = new WallEntity(run, wall[3] == "1", Parse(wall[1]), Parse(wall[2]), wall[4])
                    { Plaster = own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["PLASTER", _]) is [_, var plaster]
                        && int.TryParse(plaster, out var coats) ? coats : 0 };
            }
            else if (room is not null)
            {
                if (Points() is { Length: > 2 } outline)
                    entity = new RoomEntity(outline, new(Parse(room[4]), Parse(room[5])), Value("RNAME"), Parse(room[2]))
                    {
                        Number = (int)Parse(room[1]), CeilingHeight = Parse(room[3]),
                        FloorFinish = Value("RFLOOR"), WallFinish = Value("RWALL"), CeilingFinish = Value("RCEIL"),
                        Outlined = Value("RSHOW").StartsWith('1'), Sized = Value("RSHOW").EndsWith('1')
                    };
            }
            else if (dim is not null)
                entity = new DimEntity(new(Parse(dim[3]), Parse(dim[4])), new(Parse(dim[5]), Parse(dim[6])),
                    new(Parse(dim[7]), Parse(dim[8])), dim[1], Parse(dim[2]));
            else if (guide is not null)
                entity = new XLineEntity(new(Parse(guide[1]), Parse(guide[2])), Parse(guide[3]), Parse(guide[4]));
            else if (leader is not null)
            {
                if (Points() is { Length: > 1 } path) entity = new LeaderEntity(path, Words(), Parse(leader[1]));
            }
            else if (oval is not null)
                entity = new EllipseEntity(new(Parse(oval[1]), Parse(oval[2])), new(Parse(oval[3]), Parse(oval[4])), Parse(oval[5]),
                    Parse(oval[6]), Parse(oval[7]));
            else if (radial is not null)
                entity = new RadialDimEntity(new(Parse(radial[2]), Parse(radial[3])), Parse(radial[4]), new(Parse(radial[5]), Parse(radial[6])),
                    radial[7] == "1", Parse(radial[1]));
            else if (turned is not null)
                entity = new AngleDimEntity(new(Parse(turned[2]), Parse(turned[3])), new(Parse(turned[4]), Parse(turned[5])),
                    new(Parse(turned[6]), Parse(turned[7])), new(Parse(turned[8]), Parse(turned[9])), Parse(turned[1]));
            else if (mtext is not null)
                entity = new MTextEntity(new(Parse(mtext[4]), Parse(mtext[5])), Parse(mtext[1]), Parse(mtext[2]), Parse(mtext[3]), Words());
            else if (hatch is not null)
            {
                var outline = Points();
                if (outline.Length >= 3 && Parse(hatch[2]) > 0)
                    entity = new HatchEntity(outline, hatch[1], Parse(hatch[2]), Parse(hatch[3]));
            }
            else
                switch (record.Kind)
                {
                    case "LINE": entity = new LineEntity(record.Point(), record.Point(11)); break;
                    case "CIRCLE" when record.Number(40) > 0: entity = new CircleEntity(record.Point(), record.Number(40)); break;
                    case "ARC" when record.Number(40) > 0:
                        var from = record.Number(50) * Math.PI / 180;
                        var sweep = Geo.Positive(record.Number(51) * Math.PI / 180 - from);
                        entity = new ArcEntity(record.Point(), record.Number(40), from, sweep == 0 ? Math.Tau : sweep);
                        break;
                    case "LEADER" when record.Number(72)==0:
                    {
                        var points=new List<Pt>();
                        double? x=null;
                        foreach(var (code,value) in record.Values)
                        {
                            if(code==10) x=Parse(value);
                            if(code==20 && x.HasValue) { points.Add(new(x.Value,Parse(value))); x=null; }
                        }
                        if(points.Count>=2 && points[0].DistanceTo(points[1])>Geo.Eps)
                            entity=record.Number(71)==1 ? new LeaderEntity(points,"",Math.Min(drawing.TextHeight,points[0].DistanceTo(points[1])/3))
                                : new PolyEntity(points.Select(p=>new Vertex(p)).ToArray(),false);
                        break;
                    }
                    case "HATCH" when record.Number(70)==1 && record.Number(91)==1 && ((int)record.Number(92)&2)!=0 && record.Number(73)==1:
                    {
                        // The elevation point precedes the boundary. Only read one closed polyline loop.
                        var loop=new List<Vertex>();
                        foreach(var (code,value) in record.Values.SkipWhile(pair=>pair.Item1!=93).Skip(1).TakeWhile(pair=>pair.Item1!=97))
                        {
                            if(code==10) loop.Add(new(new(Parse(value),0)));
                            else if(code==20 && loop.Count>0) loop[^1]=loop[^1] with {P=loop[^1].P with {Y=Parse(value)}};
                            else if(code==42 && loop.Count>0) loop[^1]=loop[^1] with {Bulge=Parse(value)};
                        }
                        if(loop.Count==record.Number(93) && loop.Count>=2)
                        {
                            var boundary=Geo.Flatten(new PolyEntity(loop,true).Edges());
                            if(boundary.Count>=3) entity=new HatchEntity(boundary,"FILL",drawing.TextHeight/2,0);
                        }
                        break;
                    }
                    case "LWPOLYLINE":
                        var vertices = new List<Vertex>();
                        foreach (var (code, value) in record.Values)
                            if (code == 10) vertices.Add(new(new(Parse(value), 0)));
                            else if (vertices.Count > 0 && code == 20) vertices[^1] = vertices[^1] with { P = vertices[^1].P with { Y = Parse(value) } };
                            else if (vertices.Count > 0 && code == 42) vertices[^1] = vertices[^1] with { Bulge = Parse(value) };
                        if (vertices.Count > 1) entity = new PolyEntity(vertices, ((int)record.Number(70) & 1) != 0);
                        break;
                    case "POLYLINE" when ((int)record.Number(70) & (8 | 16 | 64)) == 0 && record.Vertices.Count > 1:
                        entity = new PolyEntity(record.Vertices.Select(v => new Vertex(v.Point(), v.Number(42))).ToArray(),
                            ((int)record.Number(70) & 1) != 0);
                        break;
                    case "TEXT":
                        var align = record.Number(72) is 1 or 4 ? 1 : 0;
                        entity = new TextEntity(align == 1 ? record.Point(11) : record.Point(), Math.Max(record.Number(40), 1e-6),
                            record.Number(50) * Math.PI / 180, Unescape(record.Text(1)), align);
                        break;
                    case "ELLIPSE":
                        entity = Oval(record);
                        break;
                    case "MTEXT":
                        entity = Paragraph(record);
                        break;
                    case "INSERT" when blocks.ContainsKey(Unescape(record.Text(2))):
                        entity = new InsertEntity(Unescape(record.Text(2)), record.Point(), record.Number(41, 1), record.Number(42, 1),
                            record.Number(50) * Math.PI / 180);
                        break;
                    // Another program's dimension: its drawn form comes through as a block.
                    case "DIMENSION" when blocks.ContainsKey(Unescape(record.Text(2))):
                        entity = new InsertEntity(Unescape(record.Text(2)), blocks[Unescape(record.Text(2))].Base);
                        break;
                }
            if (entity is null) { skipped++; return null; }
            var source = string.Concat(own.Where(l => l.StartsWith("SOURCE|", StringComparison.Ordinal)).Select(l => l[7..]));
            var floor = own.FirstOrDefault(l => l.StartsWith("LEVEL|", StringComparison.Ordinal))?[6..] ?? "";
            entity = entity with { Layer = layer, Tags = tags, Source = source, Level = floor };
            if (entity is DimEntity dimension)
                entity = dimension with
                {
                    Override = string.Concat(own.Where(l => l.StartsWith("DIMTEXT|", StringComparison.Ordinal)).Select(l => l[8..])),
                    Ends = own.Contains("DIMENDS|Arrow") ? "Arrow" : own.Contains("DIMENDS|Dot") ? "Dot" : "Tick"
                };
            var bbs = string.Concat(own.Where(l => l.StartsWith("BBS1|",StringComparison.Ordinal)).Select(l=>l[5..]));
            if (bbs.Length>0) entity=entity with { Reinforcement=System.Text.Json.JsonSerializer.Deserialize<Rebar>(bbs) };
            if (own.FirstOrDefault(l => l.StartsWith("GROUP|", StringComparison.Ordinal)) is { } grouped) entity = entity with { Group = grouped[6..] };
            if (own.FirstOrDefault(l => l.StartsWith("KEY|", StringComparison.Ordinal)) is { } named) entity = entity with { Key = named[4..] };
            if (entity is InsertEntity placed && own.Select(l => l.Split('|')).FirstOrDefault(f => f is ["MARK", _, _, ..]) is { } mark)
                entity = placed with
                {
                    Code = mark[1], Number = (int)Parse(mark[2]),
                    Height = mark.Length > 3 ? Parse(mark[3]) : 0, Sill = mark.Length > 4 ? Parse(mark[4]) : 0
                };
            if (own.FirstOrDefault(l => l.StartsWith("TYPE|", StringComparison.Ordinal)) is { } typed) entity = entity with { TypeCode = typed[5..] };
            // A downward extrusion stores the object mirrored in X.
            if (flipped && entity is CircleEntity or ArcEntity or PolyEntity or TextEntity or InsertEntity)
                entity = entity.Apply(Xf.Mirror(default, new(0, 1)));
            return entity;
        }
    }

    // Each dense hatch is written as thousands of lines.
    private const int MaxBytes = 160 * 1024 * 1024;
    private const int MaxRecords = 1_200_000;

    /// <summary>Writes beside the target and then swaps, keeping the earlier file as .bak.</summary>
    public static void Save(Drawing drawing, string path)
    {
        var temporary = path + ".tmp";
        var text = Write(drawing);
        // A file that could not be opened again is never put in place of one that can.
        if (text.Length > MaxBytes || Records(text) > MaxRecords)
            throw new IOException("The drawing is too large to be opened again. Erase some hatches or space them wider.");
        File.WriteAllText(temporary, text, new UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
        else File.Move(temporary, path);
    }

    // As the reader counts them: the groups with code 0.
    private static int Records(string text)
    {
        var (count, code) = (0, true);
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            if (code && line is "0") count++;
            code = !code;
        }
        return count;
    }
}
