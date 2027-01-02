namespace Esti.Domain;

public sealed record SteelCutPlan(string Method, long Joints, decimal PieceLength, long Pieces, long StockBars,
    decimal CutLength, decimal CutMass, decimal PurchasedMass, decimal Offcut, decimal WastePercent,
    decimal SteelCost, decimal JointCost)
{
    public decimal Total => SteelCost + JointCost;
}

public sealed record SteelComparison(decimal StockLength, int JointsPerBar, decimal IncludedLap, decimal Lap,
    string Coupler, decimal CouplerAdjustment, decimal RatePerKg, decimal RatePerJoint)
{
    public (SteelCutPlan Lapped, SteelCutPlan Coupled) Calculate(ReinforcementQuantity quantity)
    {
        if (StockLength <= 0 || JointsPerBar is < 0 or > 10000 || IncludedLap < 0 || Lap < 0 ||
            RatePerKg < 0 || RatePerJoint < 0 || string.IsNullOrWhiteSpace(Coupler))
            throw new ArgumentException("Check stock length, joint count, allowances and rates.");
        if (JointsPerBar > 0 && (Lap <= 0 || quantity.Bar.DiameterMillimetres > 36))
            throw new ArgumentException("The lap comparison needs a positive approved overlap and a diameter up to 36 mm.");
        var run = quantity.Bar.CuttingLengthMetres - IncludedLap;
        if (run <= 0 || (JointsPerBar == 0 && IncludedLap != 0))
            throw new ArgumentException("Check the total overlap included in the scheduled length.");
        return (Plan("Lapping", Lap, 0), Plan(Coupler, CouplerAdjustment, RatePerJoint));

        SteelCutPlan Plan(string method, decimal allowance, decimal jointRate)
        {
            var joints = checked(quantity.TotalCount * JointsPerBar);
            var pieces = checked(quantity.TotalCount + joints);
            var perRun = run + JointsPerBar * allowance;
            var piece = perRun / (JointsPerBar + 1);
            if (piece <= 0 || piece > StockLength || (method == "Lapping" && joints > 0 && piece <= allowance))
                throw new ArgumentException($"The {method} cuts do not fit. Check the approved joints and stock length.");
            var perStock = decimal.Floor(StockLength * (JointsPerBar + 1) / perRun);
            var bars = checked((long)decimal.Ceiling(pieces / perStock));
            var length = perRun * quantity.TotalCount;
            var purchased = bars * StockLength;
            var mass = purchased * quantity.Bar.UnitMassKgPerMetre;
            return new(method, joints, piece, pieces, bars, length, length * quantity.Bar.UnitMassKgPerMetre,
                mass, purchased - length, (purchased - length) * 100 / purchased,
                MoneyRounding.Round(mass * RatePerKg), MoneyRounding.Round(joints * jointRate));
        }
    }
}
