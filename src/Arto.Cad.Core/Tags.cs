using System.Globalization;

namespace Arto.Cad;

/// <summary>A leader whose words come from the object it points at, and follow it.</summary>
public sealed record TagEntity(string Target, IReadOnlyList<Pt> Points, double Height) : Entity, IComposite, IAnnotation
{
    public override string Kind => "TAG";

    public string Words(Drawing drawing) =>
        drawing.Entities.FirstOrDefault(e => e.Key == Target) is { } found ? Describe(drawing, found) : "?";

    public static string Describe(Drawing drawing, Entity entity)
    {
        static string Lines(params string[] rows) => string.Join('\n', rows.Where(r => r.Length > 0));
        string Size(double millimetres) => Standards.Show(drawing, millimetres);
        switch (entity)
        {
            case InsertEntity insert when insert.Code.Length > 0:
            {
                var group = insert.Block.StartsWith("WINDOW", StringComparison.Ordinal) ? Standards.Window : Standards.Door;
                var type = Standards.Find(drawing, group, insert.Code);
                if (type is not null && !Placing.Fits(drawing, type, insert)) type = null;
                var height = Takeoff.OpeningHeight(drawing, insert);
                var width = type is not null ? Size(type.Width)
                    : Schedules.DrawnWidth(drawing, insert.Block);
                return Lines(Openings.Number(insert), $"{insert.Code}  {width}{(height > 0 ? " × " + Size(height) : "")}".Trim(),
                    Specifications.Words(drawing, insert.Code, type?.Spec ?? ""));
            }
            case InsertEntity insert:
                var name = DynamicBlocks.Parse(insert.Block)?.Block ?? insert.Block;
                return Lines(insert.TypeCode.Length > 0 ? insert.TypeCode : name, Specifications.Words(drawing, name));
            case RoomEntity room:
            {
                string Finish(string what, string code) => code.Length == 0 ? "" : $"{what} {code}  {Specifications.Words(drawing, code)}".TrimEnd();
                return Lines($"{room.Label} {room.Name}", Finish("Floor", room.FloorFinish), Finish("Wall", room.WallFinish), Finish("Ceiling", room.CeilingFinish));
            }
            case WallEntity wall:
            {
                var type = WallTypes.All(drawing).FirstOrDefault(t => t.Code == wall.Type);
                return Lines(wall.Type.Length > 0 ? wall.Type : "Wall", $"{drawing.Format(wall.Thickness)} {type?.Material}".Trim(),
                    Specifications.Words(drawing, wall.Type, type?.Spec ?? ""));
            }
            case ElementEntity element:
                return Lines(element.Note.Length > 0 ? element.Note : element.Element,
                    element.Element == ElementEntity.Slab ? drawing.Format(element.Size) : "", Specifications.Words(drawing, element.Note));
            case HatchEntity hatch:
                return Lines(hatch.Pattern, Specifications.Words(drawing, hatch.Pattern));
            case not InsertEntity when Design.Read(entity) is { } design:
                return Lines(design.Mark, $"{design.Design.Name} {design.View}".ToLowerInvariant());
            case { TypeCode.Length: > 0 }:
            {
                var group = entity.Layer.Contains("BEAM", StringComparison.OrdinalIgnoreCase) ? Standards.Beam : Standards.Column;
                var type = Standards.Find(drawing, group, entity.TypeCode);
                return Lines(entity.TypeCode, type is null ? "" : $"{Size(type.Width)} × {Size(type.Height)}",
                    Specifications.Words(drawing, entity.TypeCode, type?.Spec ?? ""));
            }
            default:
                return Lines(entity.Kind, entity.Layer);
        }
    }

    public IEnumerable<Entity> Parts(Drawing drawing) =>
        new LeaderEntity(Points, Words(drawing), Height) { Layer = Layer }.Parts(drawing);

    public override IEnumerable<Curve> Curves(Drawing drawing) =>
        Parts(drawing).Where(p => p is LineEntity).SelectMany(p => p.Curves(drawing));
    public override Entity Apply(Xf xf) => this with { Points = Points.Select(xf.Apply).ToArray(), Height = Height * xf.Factor };
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => this with { Points = Points.Select(p => inside(p) ? p + by : p).ToArray() };
    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing) => Points.Select(p => ("end", p));
}
