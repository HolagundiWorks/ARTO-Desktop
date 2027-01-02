namespace Arto.Cad;

public static partial class Commands
{
    private static IEnumerable<Prompt> Wall(Session s)
    {
        var mm = 0.001 / s.Drawing.MetresPerUnit;
        var justify = "Centre";
        Prompt first;
        // A typed thickness is a plain wall of that size; otherwise the wall is of its type.
        WallType Kind() => WallTypes.All(s.Drawing).FirstOrDefault(k => k.Code.Equals(s.WallType, StringComparison.OrdinalIgnoreCase))
            ?? WallTypes.All(s.Drawing)[0];
        double Whole() => (Kind().Core + 2 * Kind().Finish) * mm;
        void Use(string code) => s.WallType = code.ToUpperInvariant();
        while (true)
        {
            first = new Prompt(Ask.Point, $"Specify start point ({Kind().Code} {Kind().Material}, thickness {s.Drawing.Format(Whole())}, "
                + $"{PlasterName(s.WallPlaster).ToLowerInvariant()}, {justify.ToLowerInvariant()})",
                "Style", "Thickness", "Material", "Plaster", "Centre", "Left", "Right");
            yield return first;
            if (first.Entered) yield break;
            if (first.Keyword.Length == 0) break;
            if (first.Keyword == "Style")
            {
                var code = new Prompt(Ask.Text, $"Wall type ({string.Join(", ", WallTypes.All(s.Drawing).Select(k => k.Code))}) <{s.WallType}>");
                yield return code;
                if (code.Entered) continue;
                if (!WallTypes.All(s.Drawing).Any(k => k.Code.Equals(code.Text.Trim(), StringComparison.OrdinalIgnoreCase)))
                {
                    s.Say($"No wall type {code.Text}. WALLTYPE makes one.");
                    continue;
                }
                Use(code.Text.Trim());
                continue;
            }
            if (first.Keyword == "Material")
            {
                var material = new Prompt(Ask.Text, $"Material ({string.Join(", ", WallStandards.Materials.Select(m => m.Word))})");
                yield return material;
                if (material.Entered) continue;
                if (WallStandards.Find(material.Text) is not { } chosen)
                {
                    if (s.Scripting) throw new InvalidOperationException($"No walling material {material.Text}.");
                    s.Say($"No walling material {material.Text}.");
                    continue;
                }
                Use(WallStandards.Matching(s.Drawing, s.Drawing.Imperial ? chosen.Inches[System.Array.IndexOf(chosen.Metric, chosen.Usual)] * 25.4 : chosen.Usual, chosen.Name)!.Code);
                continue;
            }
            if (first.Keyword == "Plaster")
            {
                var coats = new Prompt(Ask.Word, "Plaster <None>", "None", "Single", "Double", "Mixed");
                yield return coats;
                s.WallPlaster = PlasterOf(coats.Entered ? "None" : coats.Keyword);
                continue;
            }
            if (first.Keyword != "Thickness") { justify = first.Keyword; continue; }
            var sizes = WallStandards.Find(Kind().Material) is { } now ? WallStandards.Sizes(now, s.Drawing.Imperial) : [];
            var enter = new Prompt(Ask.Distance, sizes.Length > 0
                ? $"Thickness of {Kind().Material} ({string.Join(", ", sizes.Select(x => s.Drawing.Format(x * mm)))})" : "Specify a standard wall thickness");
            yield return enter;
            if (enter.Entered || enter.Value <= 0) continue;
            if (WallStandards.Matching(s.Drawing, enter.Value / mm, Kind().Material) is not { } standard)
            {
                var said = $"{s.Drawing.Format(enter.Value)} is not a size any walling is made in. {Kind().Material}: "
                    + $"{string.Join(", ", sizes.Select(x => s.Drawing.Format(x * mm)))}. WALLTYPE makes a wall of your own.";
                if (s.Scripting) throw new InvalidOperationException(said);
                s.Say(said);
                continue;
            }
            if (!standard.Material.Equals(Kind().Material, StringComparison.OrdinalIgnoreCase))
                s.Say($"{Kind().Material} is not made {s.Drawing.Format(enter.Value)} thick: drawing {standard.Material}.");
            Use(standard.Code);
        }
        var t = Whole();
        var (finish, type) = (Kind().Finish * mm, Kind().Code);
        // The picked points are the wall's centre, or the face that keeps the wall on their left or right.
        var (left, right) = justify switch { "Left" => (t, 0.0), "Right" => (0.0, t), _ => (t / 2, t / 2) };
        var layer = LayerFor(s, "A-WALL");
        if (finish > 0) EnsureLayer(s, "A-WALL-FNSH", 8);
        var path = new List<Pt> { first.Point };
        var made = 0;
        WallEntity Run(IReadOnlyList<Pt> along, bool closed)
        {
            // The wall is held by its centre, whichever face was picked.
            var centre = Walls.Beside(along, closed, (left - right) / 2);
            return new(centre, closed, t - 2 * finish, finish, type) { Layer = layer, Level = s.Drawing.CurrentLevel, Plaster = s.WallPlaster };
        }
        void Show()
        {
            if (made > 0) s.Drawing.Remove([made]);
            made = path.Count > 1 ? s.Drawing.Add(Run(path, false)).Id : 0;
        }
        // An end drawn into another wall runs to that wall's centre, so that the two join.
        void Done(bool closed)
        {
            if (made > 0) s.Drawing.Remove([made]);
            made = 0;
            if (path.Count < 2) return;
            var centre = Walls.Beside(path, closed, (left - right) / 2);
            // Against walls drawn as two face lines, as an imported plan has them, the new one is drawn the same way.
            if (centre.Any(p => Walls.Find(s.Drawing, p) is { First: not WallEntity }))
            {
                Walls.Build(s.Drawing, path, closed, left, right, layer);
                return;
            }
            if (!closed)
                foreach (var (end, next) in new[] { (0, 1), (centre.Count - 1, centre.Count - 2) })
                {
                    if (Walls.Find(s.Drawing, centre[end]) is not { } wall) continue;
                    var along = (centre[end] - centre[next]).Unit;
                    var across = Pt.Cross(wall.Along, along);
                    if (Math.Abs(across) < 0.1 || Math.Abs(Pt.Cross(wall.Along, centre[end] - wall.Middle)) > wall.Thickness / 2 + Geo.Eps) continue;
                    centre[end] = centre[next] + along * (Pt.Cross(wall.Along, wall.Middle - centre[next]) / across);
                }
            s.Drawing.Add(new WallEntity(centre, closed, t - 2 * finish, finish, type) { Layer = layer, Plaster = s.WallPlaster });
        }
        while (true)
        {
            var next = new Prompt(Ask.Point, "Specify next point", "Close", "Undo")
            {
                From = path[^1], Preview = p => p.DistanceTo(path[^1]) > Geo.Eps ? [Run([path[^1], p], false)] : []
            };
            yield return next;
            if (next.Entered)
            {
                Done(false);
                yield break;
            }
            if (next.Keyword == "Undo")
            {
                if (path.Count > 1) path.RemoveAt(path.Count - 1);
                Show();
                continue;
            }
            if (next.Keyword == "Close")
            {
                if (path.Count < 3) continue;
                Done(true);
                yield break;
            }
            if (next.Point.DistanceTo(path[^1]) <= Geo.Eps) continue;
            path.Add(next.Point);
            Show();
        }
    }

    private static IEnumerable<Prompt> Door(Session s) => Opening(s, true);
    private static IEnumerable<Prompt> WindowOpening(Session s) => Opening(s, false);

    private static IEnumerable<Prompt> Opening(Session s, bool door)
    {
        var mm = 0.001 / s.Drawing.MetresPerUnit;
        var word = door ? "door" : "window";
        while (true)
        {
            var group = door ? Standards.Door : Standards.Window;
            var type = Standards.Find(s.Drawing, group, door ? s.DoorType : s.WindowType);
            var width = type is not null ? type.Width * mm
                : (door ? s.DoorWidth : s.WindowWidth) is var kept and > 0 ? kept : (door ? 900 : 1200) * mm;
            var what = type is null ? "" : $"{type.Code} {type.Kind}, ";
            var pick = new Prompt(Ask.Point, $"Pick the middle of the {word} on a wall ({what}width {s.Drawing.Format(width)})",
                [.. Standards.All(s.Drawing, group).Select(t => t.Code), "Width", "Size"])
            {
                Preview = p => Walls.Find(s.Drawing, p) is { } at
                    ? [new LineEntity(at.Middle - at.Along * (width / 2), at.Middle + at.Along * (width / 2))] : []
            };
            yield return pick;
            if (pick.Entered) yield break;
            if (pick.Keyword == "Size")
            {
                var kinds = Components.Kinds.Where(k => k.Group == group).Select(k => k.Kind).ToArray();
                var kind = new Prompt(Ask.Word, $"Kind of {word}", kinds);
                yield return kind;
                if (kind.Entered) continue;
                var widths = Components.Widths(group, kind.Keyword, s.Drawing.Imperial);
                var size = new Prompt(Ask.Distance, $"Width, usually {string.Join(", ", widths.Select(w => Standards.Show(s.Drawing, w)))}");
                yield return size;
                if (size.Entered || size.Value <= 0) continue;
                var code = Components.Type(s.Drawing, group, kind.Keyword, Millimetres(s, size.Value)).Code;
                if (door) s.DoorType = code;
                else s.WindowType = code;
                continue;
            }
            if (pick.Keyword is not ("" or "Width"))
            {
                if (door) s.DoorType = pick.Keyword;
                else s.WindowType = pick.Keyword;
                continue;
            }
            if (pick.Keyword == "Width")
            {
                if (door) s.DoorType = "";
                else s.WindowType = "";
                var enter = new Prompt(Ask.Distance, $"Specify {word} width");
                yield return enter;
                if (!enter.Entered && enter.Value > 0)
                    if (door) s.DoorWidth = enter.Value;
                    else s.WindowWidth = enter.Value;
                continue;
            }
            if (Walls.Find(s.Drawing, pick.Point) is not { } place)
            {
                if (s.Scripting) throw new InvalidOperationException("No wall there: a wall is two parallel lines.");
                s.Say("No wall there: a wall is two parallel lines.");
                continue;
            }
            var layer = LayerFor(s, door ? "A-DOOR" : "A-GLAZ");
            var (scaleX, scaleY) = (1.0, 1.0);
            if (door)
            {
                var swing = new Prompt(Ask.Point, "Pick the side it opens to, nearer the hinge")
                {
                    From = place.Middle, Preview = p => [Leaf(p)]
                };
                yield return swing;
                if (swing.Entered) yield break;
                (scaleX, scaleY) = Turn(swing.Point);
            }
            if (place.First is WallEntity && (place.FirstFace.Param(place.Middle - place.Along * (width / 2)) < -1e-9
                || place.FirstFace.Param(place.Middle + place.Along * (width / 2)) > 1 + 1e-9))
            {
                if (s.Scripting) throw new InvalidOperationException("The wall is not long enough there.");
                s.Say("The wall is not long enough there.");
                continue;
            }
            // A wall object opens itself where a door or window stands; plain face lines are cut.
            if (place.First is not WallEntity) Walls.Cut(s.Drawing, place, width);
            if (type is not null) Placing.Use(s.Drawing, group, type.Code);
            var name = type is not null ? Placing.Block(s.Drawing, group, type, place.Thickness)
                : door ? Walls.Door(s.Drawing, width, place.Thickness) : Walls.Window(s.Drawing, width, place.Thickness);
            var placed = (InsertEntity)s.Drawing.Add(new InsertEntity(name, place.Middle, scaleX, scaleY, place.Angle) { Layer = layer, Code = type?.Code ?? "" });
            s.Say($"{(door ? "Door" : "Window")} {placed.Code}, {Openings.Number(placed)}.");

            (double, double) Turn(Pt towards) => (Pt.Dot(towards - place.Middle, place.Along) > 0 ? -1 : 1,
                Pt.Dot(towards - place.Middle, place.Along.Left) < 0 ? -1 : 1);
            Entity Leaf(Pt towards)
            {
                var (x, y) = Turn(towards);
                var hinge = place.Middle - place.Along * (x * width / 2) + place.Along.Left * (y * place.Thickness / 2);
                return new LineEntity(hinge, hinge + place.Along.Left * (y * width));
            }
        }
    }
}
