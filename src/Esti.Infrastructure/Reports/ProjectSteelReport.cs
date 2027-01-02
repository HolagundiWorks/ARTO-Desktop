using Esti.Domain;

namespace Esti.Infrastructure.Reports;

public static partial class ProjectReports
{
    public static ReportDocument CuttingPlan(string project, IReadOnlyList<SteelRun> runs, ProjectSteel settings, string basis)
    {
        var (lap,coupled)=settings.Plan(runs);
        static ReportCell N(decimal x)=>ReportCell.Quantity(x,"0.######");
        var rows=new List<ReportRow>();
        void Compare(string title,decimal a,decimal b)=>rows.Add(new([title,N(a),N(b),N(a-b)]));
        Compare("Stock bars",lap.Bars.Count,coupled.Bars.Count);
        Compare("Joints",lap.Joints,coupled.Joints);
        Compare("Purchased kg",lap.PurchasedKg,coupled.PurchasedKg);
        Compare("Cut kg",lap.PurchasedKg-lap.WasteKg,coupled.PurchasedKg-coupled.WasteKg);
        Compare("Unused kg",lap.WasteKg,coupled.WasteKg);
        Compare("Waste %",lap.WasteKg*100/lap.PurchasedKg,coupled.WasteKg*100/coupled.PurchasedKg);
        Compare("Steel INR",lap.SteelCost,coupled.SteelCost);
        Compare("Installed joints INR",lap.JointCost,coupled.JointCost);
        Compare("Total INR",lap.Total,coupled.Total);
        var tables=new List<ReportTable>
        {
            new("Procurement comparison",[new("Measure",30),new("Lapping",20),new(settings.Method,20),new("Lap minus coupled",22)],rows),
            new("Member sections and schedule",[new("ID",6),new("Member",26),new("Mark",12),new("Section and shape",36),new("Grade",10),new("Dia mm",9),new("kg/m",12),new("Nos",7),new("Run mm",12),new("Scheduled kg",14)],
                runs.Select((r,i)=>new ReportRow([N(i+1),r.Member,r.Mark,r.Section,r.Grade,N(r.Diameter),N(r.KgPerM),N(r.Count),N(r.LengthMm),N(r.LengthMm*r.Count*r.KgPerM/1000)])).ToArray()),
            new("Splice inputs per run",[new("ID",7),new("Mark",18),new("Joints",9),new("Included mm",15),new("Lap mm/joint",17),new("Coupled ±mm/joint",19)],
                runs.Select((r,i)=>new ReportRow([N(i+1),r.Mark,N(r.Joints),N(r.IncludedMm),N(r.LapMm),N(r.AdjustmentMm)])).ToArray())
        };
        void Add(string name,SteelOrder order)
        {
            tables.Add(new(name+" stock by grade and diameter",[new("Grade",14),new("Dia mm",10),new("Stock bars",12),new("Purchased kg",16),new("Unused mm",15),new("Unused kg",14)],
                order.Bars.GroupBy(b=>(b.Grade,b.Diameter)).Select(g=>new ReportRow([g.Key.Grade,N(g.Key.Diameter),N(g.Count()),N(g.Sum(b=>b.KgPerM*settings.StockMm/1000)),N(g.Sum(b=>b.RemainingMm)),N(g.Sum(b=>b.KgPerM*b.RemainingMm/1000))])).ToArray()));
            tables.Add(new(name+" cutting list",[new("Stock ID",9),new("Grade",12),new("Dia mm",10),new("Schedule ID",11),new("Mark",18),new("Pieces",10),new("Cut mm",12),new("Left after cut mm",17)],
                order.Bars.SelectMany((b,i)=>
                {
                    decimal free=settings.StockMm;
                    return b.Cuts.Select(c=>new ReportRow([N(i+1),b.Grade,N(b.Diameter),N(c.Index+1),runs[c.Index].Mark,N(c.Count),N(c.LengthMm),N(free-=c.LengthMm*c.Count)]));
                }).ToArray()));
        }
        Add("Lapping",lap);
        Add(settings.Method,coupled);
        return new(project+" · Steel cutting plan","Procurement scenario",
            [("Source",basis),("Stock",$"{settings.StockMm} mm at INR {settings.SteelRate}/kg"),
             ("Coupling",$"{settings.Method} at INR {settings.CouplerRate} installed per joint"),
             ("Method","Best fit, longest cuts first. Equal cuts rounded up to whole mm. No kerf, scrap credit or separate lapping labour."),
             ("Scope","Review splice positions and cut dimensions against approved details before fabrication. Stock IDs restart per method.")],tables);
    }
}
