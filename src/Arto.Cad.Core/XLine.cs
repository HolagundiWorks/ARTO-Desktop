namespace Arto.Cad;

/// <summary>A construction line through a point, running as far as the drawing is worked in either direction.</summary>
/// <param name="Reach">How far it runs each way, in drawing units.</param>
public sealed record XLineEntity(Pt At, double Angle, double Reach) : Entity
{
    public override IEnumerable<Curve> Curves(Drawing drawing) => new LineEntity(At - Pt.Polar(Angle, Reach), At + Pt.Polar(Angle, Reach)).Curves(drawing);
    public override Entity Apply(Xf xf) => this with { At = xf.Apply(At), Angle = xf.Vector(Pt.Polar(Angle, 1)).Angle };
    public override Entity Stretch(Func<Pt, bool> inside, Pt by) => inside(At) ? this with { At = At + by } : this;
    // Its far ends are nowhere anyone draws to.
    public override IEnumerable<(string Kind, Pt Point)> Snaps(Drawing drawing) => [("end", At)];
}
