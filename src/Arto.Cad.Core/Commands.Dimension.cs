namespace Arto.Cad;

public static partial class Commands
{
    /// <summary>
    /// Dimension chains outside the walls of the current level: the openings in the outer wall, then the walls,
    /// then the overall size. Walls at an angle are left to be dimensioned by hand.
    /// </summary>
    private static IEnumerable<Prompt> AutoDimension(Session s)
    {
        var side = new Prompt(Ask.Word, "Side, or what to dimension <All>", "All", "Bottom", "Top", "Left", "Right", "ROoms", "Walls", "Grid", "Columns", "CLear");
        yield return side;
        var drawing = s.Drawing;
        if (side.Keyword is "ROoms" or "Walls" or "Grid" or "Columns" or "CLear")
        {
            DimensionWhat(s, side.Keyword);
            yield break;
        }
        var walls = drawing.Entities.OfType<WallEntity>().Where(drawing.Editable).ToList();
        var stretches = walls.SelectMany(w => w.Stretches().Select(stretch => (Wall: w, Stretch: stretch))).ToList();
        if (stretches.Count == 0) throw new InvalidOperationException("There are no walls on this level to dimension.");

        static bool Upright(Seg seg) => Math.Abs(seg.A.X - seg.B.X) <= 1e-6 * seg.Length;
        static bool Level(Seg seg) => Math.Abs(seg.A.Y - seg.B.Y) <= 1e-6 * seg.Length;

        // The outer faces of the walls.
        var faces = stretches.SelectMany(p =>
        {
            var half = (p.Stretch.B - p.Stretch.A).Unit.Left * (p.Wall.Thickness / 2);
            return (Pt[])[p.Stretch.A + half, p.Stretch.A - half, p.Stretch.B + half, p.Stretch.B - half];
        }).ToList();
        var min = new Pt(faces.Min(p => p.X), faces.Min(p => p.Y));
        var max = new Pt(faces.Max(p => p.X), faces.Max(p => p.Y));
        var layer = drawing.Layers.Any(l => l.Name == "A-ANNO-DIMS") ? "A-ANNO-DIMS" : drawing.CurrentLayer;
        var made = 0;

        foreach (var name in new[] { "Bottom", "Top", "Left", "Right" })
        {
            if (!side.Entered && side.Keyword != "All" && side.Keyword != name) continue;
            // The chains of an earlier run are drawn again.
            ClearDimensions(drawing, name);
            // Along the side, and the way out from the plan.
            var across = name is "Bottom" or "Top";
            var first = name is "Bottom" or "Left";
            var edge = across ? first ? min.Y : max.Y : first ? min.X : max.X;
            double Along(Pt p) => across ? p.X : p.Y;
            double Off(Pt p) => across ? p.Y : p.X;
            Pt Make(double along, double off) => across ? new(along, off) : new(off, along);
            var (from, to) = across ? (min.X, max.X) : (min.Y, max.Y);

            var walled = stretches.Where(p => across ? Upright(p.Stretch) : Level(p.Stretch)).Select(p => Along(p.Stretch.A));
            var outer = stretches.Where(p => (across ? Level(p.Stretch) : Upright(p.Stretch))
                && Math.Abs(Off(p.Stretch.A) - edge) <= p.Wall.Thickness).ToList();
            var openings = outer.SelectMany(p => p.Wall.Openings(drawing)
                .Where(o => Math.Abs(Off(o.Middle) - Off(p.Stretch.A)) <= p.Wall.Thickness
                    && Along(o.Middle) > Math.Min(Along(p.Stretch.A), Along(p.Stretch.B))
                    && Along(o.Middle) < Math.Max(Along(p.Stretch.A), Along(p.Stretch.B)))
                .SelectMany(o => new[] { Along(o.Middle) - o.Width / 2, Along(o.Middle) + o.Width / 2 })).ToList();

            var chains = new List<double[]>();
            double[] Stations(IEnumerable<double> inner) => inner.Append(from).Append(to)
                .Select(v => Math.Round(v, 4)).Distinct().Order().ToArray();
            if (openings.Count > 0) chains.Add(Stations(openings));
            chains.Add(Stations(walled));
            chains.Add(Stations([]));

            var gap = drawing.TextHeight * 3;
            var written = new List<double[]>();
            foreach (var chain in chains)
            {
                if (written.Any(w => w.SequenceEqual(chain))) continue;
                written.Add(chain);
                var line = edge + (first ? -1 : 1) * gap * (written.Count + 0.5);
                for (var i = 0; i + 1 < chain.Length; i++)
                {
                    drawing.Add(new DimEntity(Make(chain[i], edge), Make(chain[i + 1], edge), Make(chain[i], line), across ? "H" : "V", drawing.TextHeight)
                    { Layer = layer, Ends = drawing.DimEnds, Key = DimensionKey(name) });
                    made++;
                }
            }
        }
        s.Say($"{made} dimensions added.");
    }

    private const string AutoDim = "AD-";
    private static string DimensionKey(string what) => $"{AutoDim}{what}-{Guid.NewGuid().ToString("N")[..10]}";

    /// <summary>Takes out the dimensions this command made, of one kind or all, on the current level.</summary>
    private static int ClearDimensions(Drawing drawing, string what = "")
    {
        var gone = drawing.Entities.Where(e => e is DimEntity && e.Key.StartsWith(what.Length > 0 ? $"{AutoDim}{what}-" : AutoDim, StringComparison.Ordinal) && drawing.Editable(e))
            .Select(e => e.Id).ToList();
        drawing.Remove(gone);
        return gone.Count;
    }

    private static void DimensionWhat(Session s, string what)
    {
        var drawing = s.Drawing;
        if (what == "CLear")
        {
            s.Say($"{ClearDimensions(drawing)} automatic dimensions taken out.");
            return;
        }
        var layer = LayerFor(s, "A-ANNO-DIMS");
        var made = 0;
        void Dim(Pt a, Pt b, Pt line, string mode)
        {
            if (a.DistanceTo(b) <= Geo.Eps) return;
            drawing.Add(new DimEntity(a, b, line, mode, drawing.TextHeight) { Layer = layer, Ends = drawing.DimEnds, Key = DimensionKey(what) });
            made++;
        }
        switch (what)
        {
            case "ROoms":
                var rooms = drawing.Entities.OfType<RoomEntity>().Where(drawing.Visible).Cast<RoomEntity>().ToList();
                if (rooms.Count == 0) throw new InvalidOperationException("No rooms on this level. Name them with ROOM first.");
                ClearDimensions(drawing, what);
                foreach (var room in rooms)
                {
                    // A quarter in from the lower left, clear of the room's name.
                    var at = new Pt(room.Outline.Min(p => p.X) * 0.75 + room.Outline.Max(p => p.X) * 0.25, room.Outline.Min(p => p.Y) * 0.75 + room.Outline.Max(p => p.Y) * 0.25);
                    if (Across(room.Outline, at, new(1, 0)) is var (left, right)) Dim(left, right, at, "H");
                    if (Across(room.Outline, at, new(0, 1)) is var (low, high)) Dim(low, high, at, "V");
                }
                break;
            case "Walls":
                var walls = drawing.Entities.OfType<WallEntity>().Where(drawing.Editable).Cast<WallEntity>().ToList();
                if (walls.Count == 0) throw new InvalidOperationException("There are no walls on this level to dimension.");
                ClearDimensions(drawing, what);
                foreach (var wall in walls)
                {
                    var openings = wall.Openings(drawing).ToList();
                    foreach (var stretch in wall.Stretches())
                    {
                        // Along the wall, stopping at each side of the doors and windows in it.
                        var along = (stretch.B - stretch.A).Unit;
                        var stations = openings.Where(o => stretch.DistanceTo(o.Middle) <= wall.Thickness / 2 + Geo.Eps && Math.Abs(Pt.Cross(along, o.Along)) < 0.02)
                            .SelectMany(o => new[] { Pt.Dot(o.Middle - stretch.A, along) - o.Width / 2, Pt.Dot(o.Middle - stretch.A, along) + o.Width / 2 })
                            .Append(0).Append(stretch.Length).Where(v => v >= -Geo.Eps && v <= stretch.Length + Geo.Eps).Select(v => Math.Round(v, 4)).Distinct().Order().ToList();
                        var line = stretch.A + along.Left * (wall.Thickness / 2 + drawing.TextHeight * 2.5);
                        for (var i = 0; i + 1 < stations.Count; i++) Dim(stretch.A + along * stations[i], stretch.A + along * stations[i + 1], line, "A");
                    }
                }
                break;
            default:
                var grid = Grids.Read(drawing);
                if (what == "Columns")
                {
                    var columns = drawing.Entities.Where(e => drawing.Visible(e) && Junctions.IsColumn(e)).ToList();
                    if (columns.Count < 2) throw new InvalidOperationException("There are not two columns on this level to dimension.");
                    grid = Grids.Through(drawing, columns, Mm(s, 1));
                }
                if (grid is null) throw new InvalidOperationException("There is no grid yet. GRID draws one.");
                ClearDimensions(drawing, what);
                var (u, v) = (Pt.Polar(grid.Angle, 1), Pt.Polar(grid.Angle, 1).Left);
                // Inside the bubbles for the grid; nearer the building for the columns.
                var (near, far) = what == "Grid" ? (Mm(s, 1100), Mm(s, 700)) : (Mm(s, 500), Mm(s, 0));
                Chain(grid.Xs, grid.Ys, (along, off) => u * along + v * off);
                Chain(grid.Ys, grid.Xs, (along, off) => v * along + u * off);
                break;

                void Chain(double[] stations, double[] others, Func<double, double, Pt> at)
                {
                    if (stations.Length < 2) return;
                    var edge = others.Length > 0 ? others[0] : 0;
                    for (var i = 0; i + 1 < stations.Length; i++) Dim(at(stations[i], edge), at(stations[i + 1], edge), at(0, edge - far - (what == "Grid" ? 0 : near)), "A");
                    if (stations.Length > 2) Dim(at(stations[0], edge), at(stations[^1], edge), at(0, edge - near - (what == "Grid" ? 0 : near)), "A");
                }
        }
        s.Say($"{made} dimensions added.");
    }
}
