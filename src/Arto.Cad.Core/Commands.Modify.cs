namespace Arto.Cad;

public static partial class Commands
{
    private static Prompt Objects() => new(Ask.Objects, "Select objects");
    private static List<Entity> Chosen(Session s, Prompt objects) =>
        WithOpenings(s, objects.Ids).Select(s.Drawing.Find).OfType<Entity>().ToList();

    // A wall's doors and windows go where the wall goes.
    private static IEnumerable<int> WithOpenings(Session s, IReadOnlyList<int> ids) => ids.Concat(ids.Select(s.Drawing.Find).OfType<WallEntity>()
        .SelectMany(w => w.Openings(s.Drawing)).Select(o => o.Opening.Id)).Distinct().ToList();

    private static IEnumerable<Prompt> Erase(Session s)
    {
        var objects = Objects();
        yield return objects;
        s.Drawing.Remove(WithOpenings(s, objects.Ids));
    }

    private static IEnumerable<Prompt> Move(Session s) => MoveOrCopy(s, false);
    private static IEnumerable<Prompt> Copy(Session s) => MoveOrCopy(s, true);

    private static IEnumerable<Prompt> MoveOrCopy(Session s, bool copy)
    {
        var objects = Objects();
        yield return objects;
        var chosen = Chosen(s, objects);
        if (chosen.Count == 0) yield break;
        var from = new Prompt(Ask.Point, "Specify base point");
        yield return from;
        if (from.Entered) yield break;
        while (true)
        {
            var to = new Prompt(Ask.Point, "Specify second point")
            {
                From = from.Point,
                Preview = p => chosen.Select(e => e.Apply(Xf.Move(p - from.Point)))
            };
            yield return to;
            if (to.Entered) yield break;
            var xf = Xf.Move(to.Point - from.Point);
            if (copy) AddCopies(s.Drawing, chosen.Select(e => e.Apply(xf)));
            else foreach (var entity in chosen) s.Drawing.Replace(entity.Apply(xf));
            if (!copy) yield break;
        }
    }

    private static IEnumerable<Prompt> Rotate(Session s)
    {
        var objects = Objects();
        yield return objects;
        var chosen = Chosen(s, objects);
        if (chosen.Count == 0) yield break;
        var about = new Prompt(Ask.Point, "Specify base point");
        yield return about;
        if (about.Entered) yield break;
        Prompt Angle(params string[] keywords) => new(Ask.Number, "Specify rotation angle (degrees)", keywords)
        {
            From = about.Point, Preview = p => chosen.Select(e => e.Apply(Xf.Rotate(about.Point, (p - about.Point).Angle)))
        };
        var degrees = Angle("Copy");
        yield return degrees;
        var copy = degrees.Keyword == "Copy";
        if (copy)
        {
            degrees = Angle();
            yield return degrees;
        }
        if (degrees.Entered) yield break;
        // A picked point gives the angle by its direction from the base point.
        var radians = degrees.Point != default ? (degrees.Point - about.Point).Angle : degrees.Value * Math.PI / 180;
        var turned = chosen.Select(e => e.Apply(Xf.Rotate(about.Point, radians))).ToList();
        if (copy) AddCopies(s.Drawing, turned);
        else foreach (var entity in turned) s.Drawing.Replace(entity);
    }

    private static IEnumerable<Prompt> Scale(Session s)
    {
        var objects = Objects();
        yield return objects;
        var chosen = Chosen(s, objects);
        if (chosen.Count == 0) yield break;
        var about = new Prompt(Ask.Point, "Specify base point");
        yield return about;
        if (about.Entered) yield break;
        var factor = new Prompt(Ask.Number, "Specify scale factor");
        yield return factor;
        if (factor.Entered) yield break;
        if (factor.Value <= 0) throw new ArgumentException("The scale factor must be greater than zero.");
        foreach (var entity in chosen) s.Drawing.Replace(entity.Apply(Xf.Scale(about.Point, factor.Value)));
    }

    private static IEnumerable<Prompt> Mirror(Session s)
    {
        var objects = Objects();
        yield return objects;
        var chosen = Chosen(s, objects);
        if (chosen.Count == 0) yield break;
        var a = new Prompt(Ask.Point, "Specify first point of mirror line");
        yield return a;
        if (a.Entered) yield break;
        var b = new Prompt(Ask.Point, "Specify second point of mirror line")
        {
            From = a.Point, Preview = p => chosen.Select(e => e.Apply(Xf.Mirror(a.Point, p)))
        };
        yield return b;
        if (b.Entered) yield break;
        if (a.Point.DistanceTo(b.Point) <= Geo.Eps) throw new ArgumentException("The mirror line needs two different points.");
        var erase = new Prompt(Ask.Word, "Erase source objects? <No>", "Yes", "No");
        yield return erase;
        var xf = Xf.Mirror(a.Point, b.Point);
        var turned = chosen.Select(e => e.Apply(xf)).ToList();
        if (erase.Keyword != "Yes") AddCopies(s.Drawing, turned);
        else foreach (var entity in turned) s.Drawing.Replace(entity);
    }

    private static IEnumerable<Prompt> Offset(Session s)
    {
        var distance = new Prompt(Ask.Distance, "Specify offset distance");
        yield return distance;
        if (distance.Entered) yield break;
        if (distance.Value <= 0) throw new ArgumentException("The offset distance must be greater than zero.");
        while (true)
        {
            var source = new Prompt(Ask.Object, "Select object to offset");
            yield return source;
            if (source.Entered) yield break;
            var side = new Prompt(Ask.Point, "Specify point on side to offset")
            {
                Preview = p => source.Object is not XLineEntity && Edit.PathOf(source.Object!, s.Drawing) is null ? [] : [Edit.Offset(s.Drawing, source.Object!, distance.Value, p)]
            };
            yield return side;
            if (side.Entered) yield break;
            s.Drawing.Add(Edit.Offset(s.Drawing, source.Object!, distance.Value, side.Point));
        }
    }

    private static IEnumerable<Prompt> Trim(Session s)
    {
        while (true)
        {
            var pick = new Prompt(Ask.Object, "Select object to trim");
            yield return pick;
            if (pick.Entered) yield break;
            var target = pick.Object!;
            List<Entity> kept;
            try { kept = Edit.Trim(s.Drawing, target, pick.Point); }
            catch (InvalidOperationException exception) { s.Say(exception.Message); continue; }
            if (kept.Count == 0) { s.Drawing.Remove([target.Id]); continue; }
            s.Drawing.Replace(kept[0]);
            foreach (var extra in kept.Skip(1)) s.Drawing.Add(extra);
        }
    }

    private static IEnumerable<Prompt> Extend(Session s)
    {
        while (true)
        {
            var pick = new Prompt(Ask.Object, "Select object to extend");
            yield return pick;
            if (pick.Entered) yield break;
            try { s.Drawing.Replace(Edit.Extend(s.Drawing, pick.Object!, pick.Point)); }
            catch (InvalidOperationException exception) { s.Say(exception.Message); }
        }
    }

    private static IEnumerable<Prompt> Fillet(Session s) => Corner(s, "radius", false);
    private static IEnumerable<Prompt> Chamfer(Session s) => Corner(s, "distance", true);

    private static IEnumerable<Prompt> Corner(Session s, string size, bool chamfer)
    {
        var value = 0.0;
        var word = chamfer ? "Distance" : "Radius";
        Prompt first;
        while (true)
        {
            first = new Prompt(Ask.Object, $"Select first line ({size} {s.Drawing.Format(value)})", word);
            yield return first;
            if (first.Entered) yield break;
            if (first.Keyword != word) break;
            var enter = new Prompt(Ask.Distance, $"Specify {size}");
            yield return enter;
            if (!enter.Entered) value = Math.Max(0, enter.Value);
        }
        var second = new Prompt(Ask.Object, "Select second line");
        yield return second;
        if (second.Entered) yield break;
        if (first.Object is not LineEntity a || second.Object is not LineEntity b || a.Id == b.Id)
            throw new ArgumentException("Select two different lines. Explode a polyline first.");
        if (!chamfer)
        {
            var (one, two, arc) = Edit.Fillet(a, first.Point, b, second.Point, value);
            s.Drawing.Replace(one);
            s.Drawing.Replace(two);
            if (arc is not null) s.Drawing.Add(arc);
            yield break;
        }
        var (corner, endA, endB) = Edit.Corner(a, first.Point, b, second.Point);
        var p = corner + (endA - corner).Unit * value;
        var q = corner + (endB - corner).Unit * value;
        s.Drawing.Replace(a with { A = p, B = endA });
        s.Drawing.Replace(b with { A = q, B = endB });
        if (value > 0) s.Drawing.Add(new LineEntity(p, q) { Layer = a.Layer });
    }

    private static IEnumerable<Prompt> Stretch(Session s)
    {
        var a = new Prompt(Ask.Point, "Crossing window: first corner");
        yield return a;
        if (a.Entered) yield break;
        var b = new Prompt(Ask.Point, "Opposite corner") { From = a.Point, Preview = p => [Box(a.Point, p)] };
        yield return b;
        if (b.Entered) yield break;
        double left = Math.Min(a.Point.X, b.Point.X), right = Math.Max(a.Point.X, b.Point.X),
            bottom = Math.Min(a.Point.Y, b.Point.Y), top = Math.Max(a.Point.Y, b.Point.Y);
        bool Inside(Pt p) => p.X >= left && p.X <= right && p.Y >= bottom && p.Y <= top;
        var chosen = s.InBox(a.Point, b.Point, true).ToList();
        s.Say($"{chosen.Count} found");
        var from = new Prompt(Ask.Point, "Specify base point");
        yield return from;
        if (from.Entered) yield break;
        var to = new Prompt(Ask.Point, "Specify second point")
        {
            From = from.Point, Preview = p => chosen.Select(e => e.Stretch(Inside, p - from.Point))
        };
        yield return to;
        if (to.Entered) yield break;
        foreach (var entity in chosen) s.Drawing.Replace(entity.Stretch(Inside, to.Point - from.Point));
    }

    private static IEnumerable<Prompt> Array(Session s)
    {
        var objects = Objects();
        yield return objects;
        var chosen = Chosen(s, objects);
        if (chosen.Count == 0) yield break;
        var kind = new Prompt(Ask.Word, "Array type <Rectangular>", "Rectangular", "Polar");
        yield return kind;
        var numbers = new List<double>();
        Pt centre = default;
        if (kind.Keyword == "Polar")
        {
            var about = new Prompt(Ask.Point, "Specify centre of array");
            yield return about;
            centre = about.Point;
        }
        string[] asks = kind.Keyword == "Polar"
            ? ["Number of items", "Angle to fill (degrees)"]
            : ["Number of rows", "Number of columns", "Row spacing", "Column spacing"];
        foreach (var ask in asks)
        {
            // Counts and angles are plain numbers; spacings are lengths.
            var number = new Prompt(ask.Contains("spacing", StringComparison.Ordinal) ? Ask.Distance : Ask.Number, ask);
            yield return number;
            if (number.Entered) yield break;
            numbers.Add(number.Value);
        }
        var copies = kind.Keyword == "Polar" ? numbers[0] : numbers[0] * numbers[1];
        if (copies is < 1 or > 10000 || numbers[0] != Math.Floor(numbers[0]) || kind.Keyword != "Polar" && numbers[1] != Math.Floor(numbers[1])
            || copies * chosen.Count > 20000)
            throw new ArgumentException("Use whole counts: up to 10,000 copies, and 20,000 objects in all.");
        if (kind.Keyword == "Polar")
        {
            var full = Math.Abs(numbers[1]) >= 360;
            var step = numbers[1] * Math.PI / 180 / Math.Max(1, full ? numbers[0] : numbers[0] - 1);
            for (var i = 1; i < numbers[0]; i++)
                AddCopies(s.Drawing, chosen.Select(e => e.Apply(Xf.Rotate(centre, step * i))));
        }
        else
            for (var row = 0; row < numbers[0]; row++)
                for (var column = 0; column < numbers[1]; column++)
                    if (row + column > 0)
                        AddCopies(s.Drawing, chosen.Select(e => e.Apply(Xf.Move(new(column * numbers[3], row * numbers[2])))));
    }

    private static IEnumerable<Prompt> Join(Session s)
    {
        var objects = Objects();
        yield return objects;
        s.Say($"{Edit.Join(s.Drawing, objects.Ids)} joined");
    }

    private static IEnumerable<Prompt> Explode(Session s)
    {
        var objects = Objects();
        yield return objects;
        foreach (var entity in Chosen(s, objects))
        {
            IEnumerable<Entity> parts = entity switch
            {
                InsertEntity insert => insert.Contents(s.Drawing).ToList(),
                PolyEntity poly => poly.Edges().Select(c => Edit.Build([c], false, poly with { Tags = [] })!).ToList(),
                IComposite composite => composite.Parts(s.Drawing).ToList(),
                _ => []
            };
            if (!parts.Any()) continue;
            s.Drawing.Remove([entity.Id]);
            foreach (var part in parts) s.Drawing.Add(part with { Id = 0 });
        }
    }

    private static IEnumerable<Prompt> Match(Session s)
    {
        var source = new Prompt(Ask.Object, "Select source object");
        yield return source;
        if (source.Entered) yield break;
        var objects = Objects();
        yield return objects;
        foreach (var entity in Chosen(s, objects)) s.Drawing.Replace(entity with { Layer = source.Object!.Layer });
    }

    private static IEnumerable<Prompt> MakeBlock(Session s)
    {
        var name = new Prompt(Ask.Text, "Enter block name");
        yield return name;
        if (name.Entered) yield break;
        var block = name.Text.Trim().ToUpperInvariant();
        if (block.Length > 100 || block.StartsWith('*') || block.Any(c => char.IsControl(c) || "<>/\\\":;?|,=`".Contains(c)))
            throw new ArgumentException("Use a block name without punctuation such as / : ; or ,.");
        if (s.Drawing.Blocks.ContainsKey(block)) throw new ArgumentException($"Block {block} already exists.");
        var at = new Prompt(Ask.Point, "Specify insertion base point");
        yield return at;
        if (at.Entered) yield break;
        var objects = Objects();
        yield return objects;
        var chosen = Chosen(s, objects);
        if (chosen.Count == 0) yield break;
        s.Drawing.Blocks[block] = new(at.Point, chosen);
        s.Drawing.Remove(objects.Ids);
        s.Drawing.Add(new InsertEntity(block, at.Point) { Layer = s.Drawing.CurrentLayer });
    }

    private static IEnumerable<Prompt> Insert(Session s)
    {
        var names = s.Drawing.Blocks.Keys.Where(n => !n.StartsWith('*')).Order().ToList();
        if (names.Count == 0) throw new InvalidOperationException("No blocks yet. Make one with BLOCK.");
        var name = new Prompt(Ask.Text, $"Enter block name ({string.Join(", ", names.Take(12))})");
        yield return name;
        if (name.Entered) yield break;
        var block = name.Text.Trim().ToUpperInvariant();
        if (!s.Drawing.Blocks.ContainsKey(block)) throw new ArgumentException($"No block named {block}.");
        var at = new Prompt(Ask.Point, "Specify insertion point") { Preview = p => [new InsertEntity(block, p)] };
        yield return at;
        if (at.Entered) yield break;
        var scale = new Prompt(Ask.Number, "Scale <1>");
        yield return scale;
        var k = scale.Entered ? 1 : scale.Value;
        if (k == 0) throw new ArgumentException("Scale cannot be zero.");
        var angle = new Prompt(Ask.Number, "Rotation angle <0>");
        yield return angle;
        Add(s, new InsertEntity(block, at.Point, k, Math.Abs(k), angle.Value * Math.PI / 180));
    }

    // Layers

    private static IEnumerable<Prompt> LayerCommand(Session s)
    {
        while (true)
        {
            var option = new Prompt(Ask.Word, $"Layer option (current {s.Drawing.CurrentLayer})",
                "Set", "New", "ON", "OFF", "Color", "Ltype", "LWeight", "LOck", "Unlock", "?");
            yield return option;
            if (option.Entered) yield break;
            if (option.Keyword == "?")
            {
                foreach (var layer in s.Drawing.Layers)
                    s.Say($"{(layer.Name == s.Drawing.CurrentLayer ? "*" : " ")} {layer.Name}  color {layer.Color}" +
                        $"{(layer.Visible ? "" : "  off")}{(layer.Locked ? "  locked" : "")}{(layer.LineType == LineTypes.Continuous ? "" : $"  {layer.LineType}")}{(layer.Weight > 0 ? FormattableString.Invariant($"  {layer.Weight:0.00} mm") : "")}  ({s.Drawing.Entities.Count(e => e.Layer == layer.Name)} objects)");
                s.Request("HISTORY", "show");
                continue;
            }
            var name = new Prompt(Ask.Text, "Layer name");
            yield return name;
            if (name.Entered) continue;
            var existing = s.Drawing.Layers.FirstOrDefault(l => l.Name.Equals(name.Text, StringComparison.OrdinalIgnoreCase));
            if (option.Keyword == "New")
            {
                var made = name.Text.Trim().ToUpperInvariant();
                if (made.Length > 100 || made.Any(c => char.IsControl(c) || "<>/\\\":;?*|,=`".Contains(c)))
                    throw new ArgumentException("Use a layer name without punctuation such as / : ; or ,.");
                if (existing is null) s.Drawing.SetLayer(new(made, 7));
                s.Drawing.CurrentLayer = existing?.Name ?? made;
                s.Drawing.Changed();
                continue;
            }
            if (existing is null) throw new ArgumentException($"No layer named {name.Text}.");
            switch (option.Keyword)
            {
                case "Set":
                    s.Drawing.CurrentLayer = existing.Name;
                    s.Drawing.SetLayer(existing with { Visible = true });
                    break;
                case "ON": s.Drawing.SetLayer(existing with { Visible = true }); break;
                case "OFF": s.Drawing.SetLayer(existing with { Visible = false }); break;
                case "LOck": s.Drawing.SetLayer(existing with { Locked = true }); break;
                case "Unlock": s.Drawing.SetLayer(existing with { Locked = false }); break;
                case "Ltype":
                    var type = new Prompt(Ask.Word, "Line type", ["CONTINUOUS", .. LineTypes.Patterns.Keys]);
                    yield return type;
                    if (type.Entered) break;
                    s.Drawing.SetLayer(existing with { LineType = LineTypes.Known(type.Keyword) });
                    break;
                case "LWeight":
                    var weight = new Prompt(Ask.Number, "Line weight in mm", "Default");
                    yield return weight;
                    if (weight.Entered) break;
                    if (weight.Keyword != "Default" && weight.Value is < 0 or > 2.11) throw new ArgumentException("Use a line weight from 0 to 2.11 mm.");
                    s.Drawing.SetLayer(existing with { Weight = weight.Keyword == "Default" ? 0 : LineWeights.Known(weight.Value) });
                    break;
                case "Color":
                    var color = new Prompt(Ask.Number, "Colour number (1-255)");
                    yield return color;
                    if (color.Value is < 1 or > 255) throw new ArgumentException("Use a colour from 1 to 255.");
                    s.Drawing.SetLayer(existing with { Color = (int)color.Value });
                    break;
            }
        }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Drawing, List<Layer>> Isolated = new();

    private static IEnumerable<Prompt> IsolateLayers(Session s)
    {
        var objects = Objects();
        yield return objects;
        var keep = Chosen(s, objects).Select(e => e.Layer).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (keep.Count == 0) yield break;
        Isolated.AddOrUpdate(s.Drawing, [.. s.Drawing.Layers]);
        foreach (var layer in s.Drawing.Layers.ToArray()) s.Drawing.SetLayer(layer with { Visible = keep.Contains(layer.Name) });
    }

    private static IEnumerable<Prompt> UnisolateLayers(Session s) => Do(() =>
    {
        if (!Isolated.TryGetValue(s.Drawing, out var before)) { s.Say("No layers are isolated."); return; }
        foreach (var layer in before) s.Drawing.SetLayer(layer);
        Isolated.Remove(s.Drawing);
    });

    private static IEnumerable<Prompt> LayerOff(Session s)
    {
        while (true)
        {
            var pick = new Prompt(Ask.Object, "Select an object on the layer to turn off");
            yield return pick;
            if (pick.Entered) yield break;
            s.Drawing.SetLayer(s.Drawing.LayerOf(pick.Object!.Layer) with { Visible = false });
        }
    }

    private static IEnumerable<Prompt> LayerOn(Session s) => Do(() =>
    {
        foreach (var layer in s.Drawing.Layers.ToArray()) s.Drawing.SetLayer(layer with { Visible = true });
    });

    private static IEnumerable<Prompt> ChangeLayer(Session s)
    {
        var name = new Prompt(Ask.Text, "Move to layer");
        yield return name;
        if (name.Entered) yield break;
        var layer = s.Drawing.Layers.FirstOrDefault(l => l.Name.Equals(name.Text, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"No layer named {name.Text}.");
        var objects = Objects();
        yield return objects;
        foreach (var entity in Chosen(s, objects)) s.Drawing.Replace(entity with { Layer = layer.Name });
    }

    private static IEnumerable<Prompt> LayerMapping(Session s)
    {
        var option = new Prompt(Ask.Word, "Layer map <Suggest>", "Suggest", "Auto", "Map", "?");
        yield return option;
        if (option.Keyword == "?")
        {
            s.Say("Standard layers: " + string.Join(", ", LayerMap.Standard.Select(l => l.Name)));
            s.Request("HISTORY", "show");
            yield break;
        }
        if (option.Keyword == "Map")
        {
            var source = new Prompt(Ask.Text, "Layer to move");
            yield return source;
            if (source.Entered) yield break;
            var target = new Prompt(Ask.Text, "Standard layer");
            yield return target;
            if (target.Entered) yield break;
            Apply(new Dictionary<string, string> { [source.Text] = target.Text });
            yield break;
        }
        var foreign = LayerMap.Foreign(s.Drawing);
        if (foreign.Count == 0) { s.Say("Every object is on a standard layer."); yield break; }
        var map = foreign.Where(f => f.Suggested is not null).ToDictionary(f => f.Name, f => f.Suggested!);
        if (option.Keyword != "Auto")
        {
            foreach (var (name, count, suggested) in foreign) s.Say($"{name} ({count}) → {suggested ?? "no suggestion"}");
            s.Request("HISTORY", "show");
            if (map.Count == 0) yield break;
            var confirm = new Prompt(Ask.Word, "Apply these suggestions? <No>", "Yes", "No");
            yield return confirm;
            if (confirm.Keyword != "Yes") yield break;
        }
        if (map.Count == 0) { s.Say("No layer name suggests a standard one. Use LAYMAP Map."); yield break; }
        Apply(map);

        void Apply(IReadOnlyDictionary<string, string> chosen)
        {
            var (moved, held) = LayerMap.Apply(s.Drawing, chosen);
            s.Say($"{moved} objects moved{(held > 0 ? $", {held} on locked layers left" : "")}.");
        }
    }

    private static IEnumerable<Prompt> Units(Session s)
    {
        var units = new Prompt(Ask.Word, $"Units for typed numbers <{s.Drawing.DraftUnit}>", s.Drawing.SystemUnits);
        yield return units;
        if (units.Entered) yield break;
        s.Drawing.SetDraftUnit(units.Keyword);
        s.Say($"A typed number is now {units.Keyword}. What is drawn does not change.");
    }

    private static IEnumerable<Prompt> LineTypeScale(Session s)
    {
        var scale = new Prompt(Ask.Number, $"Line type scale <{s.Drawing.LineTypeScale.ToString(System.Globalization.CultureInfo.InvariantCulture)}>");
        yield return scale;
        if (scale.Entered || scale.Value <= 0) yield break;
        s.Drawing.LineTypeScale = scale.Value;
        s.Drawing.Changed();
    }

    private static IEnumerable<Prompt> TextSize(Session s)
    {
        var size = new Prompt(Ask.Distance, $"Text and dimension height <{s.Drawing.Format(s.Drawing.TextHeight)}>");
        yield return size;
        if (size.Entered || size.Value <= 0) yield break;
        s.Drawing.TextHeight = size.Value;
        s.Drawing.Changed();
    }
}
