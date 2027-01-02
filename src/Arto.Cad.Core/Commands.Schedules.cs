namespace Arto.Cad;

public static partial class Commands
{
    private static IEnumerable<Prompt> Tag(Session s)
    {
        while (true)
        {
            var pick = new Prompt(Ask.Object, "Select the component to tag");
            yield return pick;
            if (pick.Entered) yield break;
            var target = pick.Object;
            // A pick in a doorway or a window's gap is on the opening, not on the wall around it.
            if (target is null or WallEntity or LineEntity
                && s.Drawing.Entities.OfType<WallEntity>().Where(s.Drawing.Visible).SelectMany(w => w.Openings(s.Drawing))
                    .FirstOrDefault(o => o.Middle.DistanceTo(pick.Point) < o.Width / 2) is { Opening: { } opening })
                target = opening;
            // A pick on open floor tags the room it is in.
            if (target is null or LineEntity or HatchEntity
                && s.Drawing.Entities.OfType<RoomEntity>().FirstOrDefault(r => s.Drawing.Visible(r) && Geo.Inside(r.Outline, pick.Point)) is { } room)
                target = room;
            if (target is null or TagEntity or FinishEntity) { s.Say("Nothing there to tag."); continue; }
            var key = target.Key;
            if (key.Length == 0) s.Drawing.Replace(target with { Key = key = Guid.NewGuid().ToString("N")[..10] });
            var tip = pick.Point;
            TagEntity Make(Pt at) => new(key, [tip, at], s.Drawing.TextHeight);
            var place = new Prompt(Ask.Point, "Specify where the text goes") { From = tip, Preview = p => [Make(p)] };
            yield return place;
            if (place.Entered) yield break;
            s.Drawing.Add(Make(place.Point) with { Layer = EnsureLayer(s, "A-ANNO-IDEN", 7) });
        }
    }

    private static IEnumerable<Prompt> Spec(Session s)
    {
        var code = new Prompt(Ask.Text, "Code to specify, such as FL1");
        yield return code;
        if (code.Entered) yield break;
        var was = Specifications.Find(s.Drawing, code.Text);
        var text = new Prompt(Ask.Text, $"Description <{was?.Description}>") { Rest = true };
        yield return text;
        if (!text.Entered) Specifications.Set(s.Drawing, (was ?? new(code.Text, "")) with { Code = code.Text, Description = text.Text });
    }

    private static IEnumerable<Prompt> ScheduleCommand(Session s)
    {
        var which = new Prompt(Ask.Word, "Schedule", [.. Schedules.Names, "Update", "Export"]);
        yield return which;
        if (which.Entered) yield break;
        if (which.Keyword == "Update")
        {
            var changed = Schedules.Refresh(s.Drawing);
            s.Say(changed == 0 ? "The tables placed are up to date." : $"{changed} table{(changed == 1 ? "" : "s")} brought up to date.");
            yield break;
        }
        if (which.Keyword == "Export")
        {
            Export("All");
            yield break;
        }
        var schedule = Schedules.Of(s.Drawing, which.Keyword);
        if (which.Keyword == "BOQ" && !s.Scripting) s.Request("HISTORY", "show");
        s.Say(schedule.Title);
        if (which.Keyword == "BOQ" && schedule.Rows.Count == 0) s.Say("No quantities in this drawing.");
        foreach (var row in schedule.Rows.Prepend(schedule.Columns)) s.Say("  " + string.Join("  |  ", row));
        var next = new Prompt(Ask.Word, "Put it <nowhere>", "Place", "Export");
        yield return next;
        if (next.Keyword == "Export") Export(which.Keyword);
        if (next.Keyword != "Place") yield break;
        var layer = EnsureLayer(s, "A-ANNO-SCHD", 7);
        var at = new Prompt(Ask.Point, "Specify the top left corner of the table")
        {
            Preview = p => Schedules.Table(s.Drawing, schedule, p, layer)
        };
        yield return at;
        if (at.Entered) yield break;
        foreach (var entity in Schedules.Table(s.Drawing, schedule, at.Point, layer, which.Keyword).ToList()) s.Drawing.Add(entity);

        // A script never writes a file.
        void Export(string name)
        {
            if (s.Scripting) throw new InvalidOperationException("Exporting a schedule is for the user, not a script.");
            s.Request("EXPORTSCHEDULE", name);
        }
    }
}
