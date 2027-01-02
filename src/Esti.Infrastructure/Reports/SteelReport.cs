using Esti.Domain;

namespace Esti.Infrastructure.Reports;

public static partial class ProjectReports
{
    public static ReportDocument Steel(string member, IReadOnlyList<ReinforcementQuantity> bars,
        ReinforcementQuantity selected, SteelComparison settings)
    {
        var (lap, coupled) = settings.Calculate(selected);
        ReportCell N(decimal value) => ReportCell.Quantity(value, "0.###");
        var schedule = new ReportTable("Bar bending schedule",
            [new("Mark",12),new("Grade",12),new("Dia mm",10),new("Shape",20),new("Cuts per member",14),
             new("Bars",10),new("Cut m",11),new("Total m",12),new("kg/m",10),new("Mass kg",12)],
            bars.Select(q => new ReportRow([q.Bar.Mark,q.Bar.Grade,N(q.Bar.DiameterMillimetres),q.Bar.ShapeReference,
                N(q.Bar.CountPerMember),N(q.TotalCount),N(q.Bar.CuttingLengthMetres),N(q.TotalLengthMetres),
                N(q.Bar.UnitMassKgPerMetre),N(q.TotalMassKg)])).ToList());
        var rows = new List<ReportRow>();
        void Add(string label, decimal a, decimal b) => rows.Add(new([label,N(a),N(b),N(a-b)]));
        Add("Joints",lap.Joints,coupled.Joints);
        Add("Pieces",lap.Pieces,coupled.Pieces);
        Add("Equal cut length (m)",lap.PieceLength,coupled.PieceLength);
        Add("Total cut length (m)",lap.CutLength,coupled.CutLength);
        Add("Cut steel (kg)",lap.CutMass,coupled.CutMass);
        Add("Stock bars",lap.StockBars,coupled.StockBars);
        Add("Purchased steel (kg)",lap.PurchasedMass,coupled.PurchasedMass);
        Add("Offcuts (m)",lap.Offcut,coupled.Offcut);
        Add("Offcuts (kg)",lap.PurchasedMass-lap.CutMass,coupled.PurchasedMass-coupled.CutMass);
        Add("Waste (%)",lap.WastePercent,coupled.WastePercent);
        Add("Stock cost (INR)",lap.SteelCost,coupled.SteelCost);
        Add("Coupler cost (INR)",lap.JointCost,coupled.JointCost);
        Add("Total (INR)",lap.Total,coupled.Total);
        var comparison = new ReportTable("Splice comparison",
            [new("Selected mark " + selected.Bar.Mark,32),new("Lapping",18),new(settings.Coupler,24),new("Lap minus coupled",22)],rows);
        return new(member + " · Bar bending schedule","Procurement comparison",
            [("Approved reference",selected.ApprovedReference),("Scheduled steel", $"{bars.Sum(q => q.TotalMassKg):0.###} kg"),
             ("Comparison mark",selected.Bar.Mark),("Stock", $"{settings.StockLength} m per bar"),
             ("Joints per run",settings.JointsPerBar.ToString(System.Globalization.CultureInfo.InvariantCulture)),
             ("Included overlap", $"{settings.IncludedLap} m per scheduled bar"),
             ("Lap per joint", $"{settings.Lap} m"),("Coupled adjustment", $"{settings.CouplerAdjustment} m per joint"),
             ("Rates", $"INR {settings.RatePerKg}/kg and INR {settings.RatePerJoint}/coupler installed"),
             ("Basis","Equal cuts per run. Offcuts stay within this mark. No kerf or scrap credit. Waste is a percentage of purchased mass.")],
             [schedule,comparison]);
    }
}
