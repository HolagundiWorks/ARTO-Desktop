namespace Arto.Cad;

public sealed partial class Session
{
    /// <summary>Catches the pointer to whole angles from the last point. F10.</summary>
    public bool Polar { get; set; } = true;
    public double PolarStep { get; set; } = 45;
    /// <summary>Lines up the pointer with snap points it has passed over. F11.</summary>
    public bool ObjectTracking { get; set; } = true;
    /// <summary>The dashed lines that show what the pointer is lined up with.</summary>
    public List<(Pt From, Pt To)> Guides { get; } = [];
    private readonly List<Pt> acquired = [];

    public (Pt Point, string Snap) Resolve(Pt raw, double tolerance)
    {
        Guides.Clear();
        var picking = Current?.Kind is Ask.Point or Ask.Distance;
        if (!picking)
        {
            acquired.Clear();
            return (raw, "");
        }
        if (OSnap && Snapped(raw, tolerance) is { } snapped)
        {
            // The last two points passed over are what tracking works from.
            if (ObjectTracking && !acquired.Contains(snapped.Point))
            {
                acquired.Add(snapped.Point);
                if (acquired.Count > 2) acquired.RemoveAt(0);
            }
            return snapped;
        }

        var (point, kind) = (raw, "");
        Pt? along = null;
        if (Current!.From is { } from && (raw - from).Length > Geo.Eps)
        {
            if (Ortho)
            {
                point = Math.Abs(raw.X - from.X) >= Math.Abs(raw.Y - from.Y) ? raw with { Y = from.Y } : raw with { X = from.X };
                along = point - from;
            }
            else if (Polar)
            {
                var step = PolarStep * Math.PI / 180;
                var way = Arto.Cad.Pt.Polar(Math.Round((raw - from).Angle / step) * step, 1);
                var on = from + way * Arto.Cad.Pt.Dot(raw - from, way);
                if (on.DistanceTo(raw) <= tolerance) (point, along, kind) = (on, way, "polar");
            }
            if (kind == "polar") Guides.Add((from, point));
        }
        if (!ObjectTracking) return (point, kind);

        foreach (var at in acquired)
        {
            if (along is { } way && Current.From is { } start)
            {
                // Where the line being drawn crosses the level or upright through the point.
                foreach (var cross in new[] {
                    Math.Abs(way.X) > 1e-9 ? start + way * ((at.X - start.X) / way.X) : (Pt?)null,
                    Math.Abs(way.Y) > 1e-9 ? start + way * ((at.Y - start.Y) / way.Y) : null })
                    if (cross is { } c && c.DistanceTo(raw) <= tolerance && c.DistanceTo(at) > Geo.Eps)
                    {
                        Guides.Add((at, c));
                        return (c, "track");
                    }
                continue;
            }
            if (Math.Abs(point.X - at.X) <= tolerance && Math.Abs(point.Y - at.Y) > tolerance)
                (point, kind) = (point with { X = at.X }, "track");
            else if (Math.Abs(point.Y - at.Y) <= tolerance && Math.Abs(point.X - at.X) > tolerance)
                (point, kind) = (point with { Y = at.Y }, "track");
            else continue;
            Guides.Add((at, point));
        }
        return (point, kind);
    }
}
