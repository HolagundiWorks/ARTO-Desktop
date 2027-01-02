using System.Globalization;

namespace Esti.Domain;

public sealed record SteelRun(string Member, string Mark, string Grade, decimal Diameter, decimal KgPerM,
    int Count, decimal LengthMm, int Joints, decimal IncludedMm, decimal LapMm, decimal AdjustmentMm, string Section, string Diagram = "", string Link = "")
{
    public string Description => $"{Member} / {Mark} · {Section} · D{Diameter} {Grade} · {LengthMm:0.###} mm";
    public string LinkNote => Link.Length==0 ? "" : " · BarLink1|"+Link;

    public MeasurementRow Measurement(string template,string description)
    {
        if(template is not ("steel" or "weight") || Count<=0 || LengthMm<=0 || KgPerM<=0)
            throw new ArgumentException("Select a kg item and check the scheduled dimensions.");
        var length=LengthMm/1000;
        return new(Guid.NewGuid().ToString("N"),description,false,Count.ToString(CultureInfo.InvariantCulture),
            (template=="steel" ? length : length*KgPerM).ToString(CultureInfo.InvariantCulture),
            template=="steel" ? KgPerM.ToString(CultureInfo.InvariantCulture) : "","","",
            "Scheduled bar. Verify executed count." + LinkNote + (Diagram.Length==0 ? "" : " · Section1|"+Diagram));
    }

    public static IEnumerable<SteelRun> Drawing(string drawing, string notes)
    {
        foreach (var token in notes.Split(" · ").Where(t => t.StartsWith("BBS1|", StringComparison.Ordinal)).SelectMany(t => t.Split(';')))
        {
            var p = token.Split('|');
            if (p.Length is not (13 or 14 or 15) || p[0] != "BBS1") throw new ArgumentException("Invalid Draft bar schedule. Sync again.");
            decimal D(int i) => decimal.Parse(p[i], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            int I(int i) => int.Parse(p[i], CultureInfo.InvariantCulture);
            yield return new(drawing + " / " + p[1], p[2], p[3], D(4), D(5), I(6), D(7), I(8), D(9), D(10), D(11), p[12], p.ElementAtOrDefault(13) ?? "", p.Length==15 && p[14].Length==65 ? p[14] : "");
        }
    }
}

public sealed record StockCut(int Index, decimal LengthMm, int Count);
public sealed record StockPattern(string Grade, decimal Diameter, decimal KgPerM, decimal RemainingMm, IReadOnlyList<StockCut> Cuts);
public sealed record SteelOrder(IReadOnlyList<StockPattern> Bars, int Joints, decimal StockMm, decimal SteelRate, decimal JointRate)
{
    public decimal PurchasedKg => Bars.Sum(b => b.KgPerM * StockMm / 1000);
    public decimal WasteKg => Bars.Sum(b => b.KgPerM * b.RemainingMm / 1000);
    public decimal SteelCost => MoneyRounding.Round(PurchasedKg * SteelRate);
    public decimal JointCost => MoneyRounding.Round(Joints * JointRate);
    public decimal Total => SteelCost + JointCost;
}

public sealed record ProjectSteel(decimal StockMm, decimal SteelRate, string Method, decimal CouplerRate)
{
    public (SteelOrder Lap, SteelOrder Coupled) Plan(IReadOnlyList<SteelRun> runs)
    {
        if (runs.Count == 0 || StockMm <= 0 || SteelRate < 0 || CouplerRate < 0 || string.IsNullOrWhiteSpace(Method))
            throw new ArgumentException("Enter stock length, method, non-negative rates and at least one bar mark.");
        long pieces = 0;
        foreach (var r in runs)
        {
            if (r.Count <= 0 || r.KgPerM <= 0 || r.Diameter <= 0 || string.IsNullOrWhiteSpace(r.Grade) || r.Grade.Equals("Unspecified",StringComparison.OrdinalIgnoreCase) ||
                r.Joints is < 0 or > 10000 || r.IncludedMm < 0 || r.LengthMm <= r.IncludedMm ||
                (r.Joints == 0 ? r.IncludedMm != 0 : r.LapMm <= 0 || r.Diameter > 36))
                throw new ArgumentException($"Check dimensions, grade and approved joint inputs for {r.Member} {r.Mark}.");
            pieces += (long)r.Count * (1 + r.Joints);
            if (pieces > 250000) throw new ArgumentException("Split orders above 250,000 cuts.");
        }
        var groups = Enumerable.Range(0,runs.Count).GroupBy(i => (Grade: runs[i].Grade.Trim().ToUpperInvariant(), runs[i].Diameter)).ToList();
        return (Pack(false), Pack(true));

        SteelOrder Pack(bool coupled)
        {
            var bars = new List<StockPattern>();
            foreach (var group in groups)
            {
                var mass = runs[group.First()].KgPerM;
                var lengths = new List<(int Index, decimal Length, int Count)>();
                foreach (var i in group)
                {
                    var r = runs[i];
                    if (mass != r.KgPerM) throw new ArgumentException($"Conflicting unit masses for {group.Key}. Review kg/m.");
                    var total = r.LengthMm - r.IncludedMm + r.Joints * (coupled ? r.AdjustmentMm : r.LapMm);
                    var length = decimal.Ceiling(total / (1 + r.Joints));
                    if (length <= 0 || length > StockMm || (!coupled && r.Joints > 0 && length <= r.LapMm))
                        throw new ArgumentException($"Check stock and splice lengths for {r.Member} {r.Mark}.");
                    lengths.Add((i,length,r.Count * (1+r.Joints)));
                }
                var open = new SortedSet<(decimal Free,int Id)>();
                var cuts = new Dictionary<int,List<StockCut>>();
                foreach (var (index,length,count) in lengths.OrderByDescending(l => l.Length))
                {
                    var left = count;
                    while (left > 0)
                    {
                        var fit = open.GetViewBetween((length,0),(StockMm,int.MaxValue));
                        var (free,id) = fit.Min;
                        if (free == 0)
                        {
                            id = bars.Count;
                            free = StockMm;
                            cuts[id] = [];
                            bars.Add(new(group.Key.Grade,group.Key.Diameter,mass,free,cuts[id]));
                        }
                        else open.Remove((free,id));
                        var take = (int)Math.Min(left,decimal.Floor(free/length));
                        cuts[id].Add(new(index,length,take));
                        left -= take;
                        free -= take * length;
                        bars[id] = bars[id] with { RemainingMm = free };
                        if (free > 0) open.Add((free,id));
                    }
                }
            }
            return new(bars,runs.Sum(r => r.Count*r.Joints),StockMm,SteelRate,coupled ? CouplerRate : 0);
        }
    }
}
