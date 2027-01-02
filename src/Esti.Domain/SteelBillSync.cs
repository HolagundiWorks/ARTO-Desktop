namespace Esti.Domain;

public static class SteelBillSync
{
    private const string Review="REVIEW · ";
    public static bool NeedsReview(MeasurementRow row)=>row.Notes.StartsWith("Steel review required · ",StringComparison.Ordinal);

    public static List<SteelRun> Marks(string drawing,IEnumerable<DraftItem> items)=>items
        .Where(i=>i.Template=="weight").SelectMany(i=>i.Rows)
        .Where(r=>r.Notes.Contains(" · Geometry SHA-256 ",StringComparison.Ordinal))
        .SelectMany(r=>SteelRun.Drawing(drawing,r.Notes)).ToList();

    public static RaBill Refresh(RaBill bill,IReadOnlyList<SteelRun> before,IReadOnlyList<SteelRun> after)
    {
        if(bill.Final) return bill;
        bool changed=false;
        MeasurementRow RefreshRow(MeasurementRow row,string template)
        {
            if(template is not ("steel" or "weight") || !row.Notes.StartsWith("Scheduled bar. Verify executed count.",StringComparison.Ordinal)) return row;
            var previous=before.Where(r=>r.Link.Length>0 ? row.Notes.Contains(r.LinkNote,StringComparison.Ordinal) && row.Description.StartsWith(r.Member.Split(" / ")[0]+" / ",StringComparison.Ordinal) :
                row.Description==r.Description).ToList();
            if(previous.Count!=1) return row;
            var old=previous[0];
            var matches=after.Where(r=>old.Link.Length>0 ? r.Link==old.Link : r.Member==old.Member && r.Mark==old.Mark).ToList();
            if(matches.Count==1 && matches[0]==old) return row;
            changed=true;
            MeasurementRow Flag(MeasurementRow item)=>item with {Description=Review+item.Description,Notes="Steel review required · "+item.Notes};
            var baseline=old.Measurement(template,old.Description);
            if(matches.Count!=1 || row.A!=baseline.A || row.B!=baseline.B || row.Description!=old.Description ||
                row.Formula.Length>0 || row.Deduct) return Flag(row);
            var current=matches[0];
            var replacement=current.Measurement(template,current.Description);
            var updated=row with {Description=current.Description,Notes=replacement.Notes,A=replacement.A,B=replacement.B,
                Count=row.Count==baseline.Count ? replacement.Count : row.Count};
            if(old.Grade!=current.Grade || old.Diameter!=current.Diameter ||
                !int.TryParse(updated.Count,out var count) || count>current.Count) return Flag(updated);
            return updated;
        }
        var items=bill.Items.Select(item=>item with {Rows=item.Rows.Select(r=>RefreshRow(r,item.Template)).ToArray()}).ToArray();
        return changed ? bill with {Items=items,Version=bill.Version+1} : bill;
    }
}
