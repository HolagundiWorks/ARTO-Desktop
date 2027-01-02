namespace Arto.Cad;

public static partial class Commands
{
    private static IEnumerable<Prompt> WallStyle(Session s)
    {
        var types = WallTypes.All(s.Drawing);
        s.Say(string.Join("  ·  ", types.Select(t => $"{t.Code} {t.Material} {t.Core:0}{(t.Finish > 0 ? $" + {t.Finish:0} each face" : "")}")));
        var code = new Prompt(Ask.Text, "Wall type to add or change (code)");
        yield return code;
        if (code.Entered) yield break;
        var name = code.Text.Trim().ToUpperInvariant();
        var was = types.FirstOrDefault(t => t.Code == name) ?? new WallType(name, "Brick", 230, 0, 3000);
        var material = new Prompt(Ask.Text, $"Material <{was.Material}>") { Rest = !s.Scripting };
        yield return material;
        var values = new[] { was.Core, was.Finish, was.Height };
        var asked = new[] { "Core thickness", "Finish on each face", "Height" };
        for (var i = 0; i < values.Length; i++)
        {
            var size = new Prompt(Ask.Distance, $"{asked[i]} <{Standards.Show(s.Drawing, values[i])}>");
            yield return size;
            if (!size.Entered) values[i] = Millimetres(s, size.Value);
        }
        (values[0], values[1]) = (WallStandards.Rounded(s.Drawing, values[0]), WallStandards.Rounded(s.Drawing, values[1]) * Math.Sign(values[1]));
        if (values[0] <= 0 || values[1] < 0) throw new ArgumentException("A wall needs a core, and a finish cannot be negative.");
        WallTypes.Set(s.Drawing, new(name, material.Entered ? was.Material : material.Text, values[0], values[1], values[2], was.Spec));
        s.WallType = name;
        // Walls already drawn of this type take its new make-up.
        var mm = 0.001 / s.Drawing.MetresPerUnit;
        foreach (var wall in s.Drawing.Entities.OfType<WallEntity>().Where(w => w.Type == name && s.Drawing.Editable(w)).ToArray())
            wall.Remake(s.Drawing, values[0] * mm, values[1] * mm, name);
    }

    /// <summary>Typed form, for scripts: STANDARDS Door D3 Sliding 1800 2100 0, or STANDARDS Height lintel 2100.</summary>
    private static IEnumerable<Prompt> StandardSizes(Session s)
    {
        var group = new Prompt(Ask.Word, "Which standard <list>", "Door", "Window", "Column", "Beam", "Height");
        yield return group;
        if (group.Entered)
        {
            foreach (var key in Standards.Groups)
                s.Say($"{key}: " + string.Join(", ", Standards.All(s.Drawing, key).Select(t => $"{t.Code} {Standards.Show(s.Drawing, t.Width)} x {Standards.Show(s.Drawing, t.Height)} {t.Kind}".TrimEnd())));
            s.Say(string.Join(", ", Standards.Levels.Select(l => $"{l.Key} {Standards.Show(s.Drawing, Standards.Height(s.Drawing, l.Key))}")));
            yield break;
        }
        if (group.Keyword == "Height")
        {
            var which = new Prompt(Ask.Word, "Height", [.. Standards.Levels.Select(l => l.Key)]);
            yield return which;
            var value = new Prompt(Ask.Distance, "Size");
            yield return value;
            if (!which.Entered && !value.Entered) Standards.SetHeight(s.Drawing, which.Keyword, Millimetres(s, value.Value));
            yield break;
        }
        var name = group.Keyword.ToLowerInvariant();
        var code = new Prompt(Ask.Text, "Code, such as D1");
        yield return code;
        if (code.Entered) yield break;
        var id = code.Text.Trim().ToUpperInvariant();
        var was = Standards.Find(s.Drawing, name, id);
        var kinds = name == Standards.Door ? Standards.DoorKinds : name == Standards.Window ? Standards.WindowKinds : [];
        var kind = was?.Kind ?? (kinds.Length > 0 ? kinds[0] : "");
        if (kinds.Length > 0)
        {
            var pick = new Prompt(Ask.Word, $"Kind <{kind}>", kinds);
            yield return pick;
            if (!pick.Entered) kind = pick.Keyword;
        }
        double[] sizes = [was?.Width ?? 0, was?.Height ?? 0, was?.Sill ?? (name == Standards.Window ? Standards.Height(s.Drawing, "sill") : 0)];
        var asked = new[] { "Width", name is Standards.Column or Standards.Beam ? "Depth" : "Height", "Sill height" };
        for (var i = 0; i < (name == Standards.Window ? 3 : 2); i++)
        {
            var size = new Prompt(Ask.Distance, $"{asked[i]} <{Standards.Show(s.Drawing, sizes[i])}>");
            yield return size;
            if (!size.Entered) sizes[i] = Millimetres(s, size.Value);
        }
        Standards.Set(s.Drawing, name, new(id, kind, sizes[0], sizes[1], sizes[2], was?.Spec ?? ""));
        s.Say($"{id} saved. {Placing.Refresh(s.Drawing)} objects brought up to date.");
    }

    // A length in drawing units as the standards hold it, to a tenth of a millimetre.
    private static double Millimetres(Session s, double length) => Math.Round(length * s.Drawing.MetresPerUnit * 1000, 1);

    private static IEnumerable<Prompt> Room(Session s)
    {
        while (true)
        {
            // Outline is the earlier name of Polyline, kept for scripts.
            var pick = new Prompt(Ask.Point, "Pick inside a room, or draw it", s.Scripting ? ["Rectangle", "Polyline", "Object", "Outline"] : ["Rectangle", "Polyline", "Object"]);
            yield return pick;
            if (pick.Entered) yield break;
            var outline = new List<Pt>();
            var at = pick.Point;
            var drawn = pick.Keyword is "Rectangle" or "Polyline" or "Outline";
            if (pick.Keyword == "Rectangle")
            {
                var first = new Prompt(Ask.Point, "Specify first corner of the room");
                yield return first;
                if (first.Entered) continue;
                Pt[] Box(Pt p) => [first.Point, new(p.X, first.Point.Y), p, new(first.Point.X, p.Y)];
                var second = new Prompt(Ask.Point, "Specify opposite corner of the room")
                {
                    From = first.Point, Preview = p => [new PolyEntity([.. Box(p).Select(q => new Vertex(q))], true)]
                };
                yield return second;
                if (second.Entered) continue;
                outline = [.. Box(second.Point)];
            }
            else if (pick.Keyword == "Object")
            {
                var shape = new Prompt(Ask.Object, "Select a closed polyline");
                yield return shape;
                if (shape.Entered || shape.Object is null) continue;
                if (shape.Object is WallEntity or ElementEntity || Edit.PathOf(shape.Object, s.Drawing) is not (var curves, true))
                {
                    if (s.Scripting) throw new InvalidOperationException("That is not a closed polyline.");
                    s.Say("That is not a closed polyline.");
                    continue;
                }
                outline = Geo.Flatten(curves);
                if (outline.Count > 1 && outline[^1].DistanceTo(outline[0]) <= Geo.Eps) outline.RemoveAt(outline.Count - 1);
            }
            else if (drawn)
            {
                while (true)
                {
                    var corner = new Prompt(Ask.Point, "Specify next corner of the room <close>")
                    {
                        From = outline.Count > 0 ? outline[^1] : null,
                        Preview = p => outline.Count > 0 ? [new PolyEntity([.. outline.Select(q => new Vertex(q)), new(p)], false)] : []
                    };
                    yield return corner;
                    if (corner.Entered) break;
                    outline.Add(corner.Point);
                }
            }
            else
            {
                if (Boundary.Room(s.Drawing, pick.Point) is not { } found)
                {
                    if (s.Scripting) throw new InvalidOperationException("No closed room there.");
                    s.Say("No closed room there. Choose Rectangle or Polyline to draw it.");
                    continue;
                }
                outline = found;
            }
            if (pick.Keyword.Length > 0)
            {
                var wrong = outline.Count < 3 || Geo.Area(outline.Select((p, i) => (Curve)new Seg(p, outline[(i + 1) % outline.Count])).ToList()) <= Geo.Eps
                    ? "A room needs three corners that are not in line."
                    : RoomSize.Crosses(outline) ? "The outline crosses itself, so it has no one area. Draw it again." : "";
                if (wrong.Length > 0)
                {
                    if (s.Scripting) throw new InvalidOperationException(wrong);
                    s.Say(wrong);
                    continue;
                }
                at = RoomSize.Middle(outline);
            }
            var name = new Prompt(Ask.Text, $"Room name <{s.RoomName}>") { Rest = true };
            yield return name;
            if (!name.Entered) s.RoomName = name.Text.Trim().ToUpperInvariant();
            var floor = Openings.Floor(s.Drawing.CurrentLevel);
            var number = s.Drawing.Entities.OfType<RoomEntity>().Where(r => Openings.Floor(r.Level) == floor).Select(r => r.Number).DefaultIfEmpty(0).Max() + 1;
            var room = (RoomEntity)Add(s, new RoomEntity(outline, at, s.RoomName, s.Drawing.TextHeight)
            {
                Number = number, CeilingHeight = 3 / s.Drawing.MetresPerUnit, Layer = EnsureLayer(s, "A-AREA-IDEN", 3),
                Outlined = drawn, Sized = true
            });
            s.Say($"{room.Label} {room.Name}, {room.SizeText(s.Drawing)}, {room.AreaText(s.Drawing)}.");
        }
    }
}

public sealed partial class Session
{
    public string WallType { get; set; } = "WT1";
    /// <summary>The plaster new walls get, as <see cref="WallEntity.Plaster"/>.</summary>
    public int WallPlaster { get; set; }
    public string RoomName { get; set; } = "ROOM";
    /// <summary>The project types now being drawn; empty while a size is given by hand.</summary>
    public string DoorType { get; set; } = "";
    public string WindowType { get; set; } = "";
    public string ColumnType { get; set; } = "";
    public string BeamType { get; set; } = "";
}
