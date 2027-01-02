namespace Arto.Cad;

/// <summary>Fits a stair in the local axes of the selected clear rectangle. All sizing is in millimetres.</summary>
internal sealed record StairFit(Answers Answers, Pt Origin, double Angle)
{
    internal static StairFit Find(Drawing drawing, Answers requested, Pt corner, Pt side, Pt other)
    {
        var scale = drawing.MetresPerUnit * 1000;
        if (Math.Min(side.Length, other.Length) <= Geo.Eps)
            throw new InvalidOperationException("Pick two opposite corners of a rectangle with positive length and width.");
        var preferred = requested["Kind"];
        var winders = requested.Yes("WInders");
        var kinds = preferred == "Straight" && !winders ? new[] { "Straight", "Dogleg", "LShape" }
            : preferred == "Straight" ? new[] { "Dogleg", "LShape" } : new[] { preferred };
        var required = new List<string>();
        foreach (var kind in kinds)
        {
            var options = requested.Copy();
            options.Set("Kind", kind);
            if (winders && options.Number("WinderCount") == 0)
            {
                var turn = Math.PI / 4 * options.Number("Width") + (kind == "UShape" ? options.Number("WEll") / 2 : 0);
                options.Set("WinderCount", Math.Clamp(Math.Floor(turn / options.Number("Tread") + 1e-9), 1, 3));
            }
            var stair = Stair.Of(options);
            if (stair.Riser > options.Number("RIser") + 1e-9)
                throw new InvalidOperationException($"Use at least {Math.Ceiling(stair.Rise / options.Number("RIser"))} risers for the selected maximum rise.");
            if (stair.Winders > 0 && stair.WinderGoing + 1e-9 < stair.Going)
                throw new InvalidOperationException("The winders are narrower than the requested tread at the walking line. Reduce the winder count or increase the flight width.");
            var (length, width) = Footprint(stair);
            required.Add($"{kind} {Standards.Show(drawing, length)} × {Standards.Show(drawing, width)}");
            var axes = new[] { (Along: side, Across: other), (Along: other, Across: side) };
            foreach (var (along, across) in axes.OrderByDescending(p => p.Along.Length))
            {
                var available = along.Length * scale;
                var span = across.Length * scale;
                var solution = stair;
                if (kind == "LShape" && options.Number("First") == 0)
                {
                    // Each extra tread on the first flight takes one off the second.
                    var total = stair.First + stair.Second;
                    var low = Math.Max(2, total - 1 - Math.Floor((span - stair.Width) / stair.Going + 1e-9));
                    var high = Math.Min(total - 2, 1 + Math.Floor((available - stair.Landing) / stair.Going + 1e-9));
                    if (low > high) continue;
                    var first = (int)Math.Clamp(stair.First, low, high);
                    solution = stair with { First = first, Second = total - first };
                }
                var (run, breadth) = Footprint(solution);
                if (run > available + 1e-6 || breadth > span + 1e-6) continue;
                var result = options.Copy();
                if (solution.Two && solution.First != stair.First) result.Set("First", solution.First);
                var left = Pt.Cross(along, across) > 0;
                var origin = corner;
                if (!solution.Two) result.Set("TUrn", left ? "Left" : "Right");
                if (solution.Two && left != (result["TUrn"] == "Left")) origin += across;
                if (solution.Returns) origin += along.Unit * (Math.Max(0, solution.SecondRun - solution.FirstRun) / scale);
                result.Design.Summary(result);
                return new(result, origin, along.Angle);
            }
        }
        throw new InvalidOperationException($"No stair fits {Standards.Show(drawing, side.Length * scale)} × {Standards.Show(drawing, other.Length * scale)}. Required footprints: {string.Join(", ", required)}.");
    }

    internal static (double Length, double Width) Footprint(Stair stair) =>
        !stair.Two ? (stair.FirstRun, stair.Width)
        : stair.Returns ? (Math.Max(stair.FirstRun, stair.SecondRun) + stair.Landing, stair.Across)
        : (stair.FirstRun + stair.Landing, stair.Width + stair.SecondRun);
}
