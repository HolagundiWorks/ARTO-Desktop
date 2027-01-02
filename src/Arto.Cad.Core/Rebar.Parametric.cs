namespace Arto.Cad;

public sealed partial record Rebar
{
    public string Link { get; init; }="";
    public decimal Base { get; init; }
    public decimal Head { get; init; }
    public decimal Offset { get; init; }
    public int Steps { get; init; }=2;
    public decimal Run { get; init; }

    public Rebar Identified()=>this with
    {
        Link=Link.Length==0 ? Guid.NewGuid().ToString("N") : Link,
        Layers=Layers.Select(b=>b.Key.Length>0 ? b : b with { Key=Guid.NewGuid().ToString("N") }).ToArray()
    };

    public Rebar Resolved(Drawing d,Entity owner)
    {
        if(!Layers.Any(b=>b.BySpacing || b.CutBasis!="Approved")) return this;
        var scale=(decimal)(d.MetresPerUnit*1000);
        decimal width,height,run;
        if(owner is PolyEntity poly && Properties.Rectangle(poly) is {} rect)
        {
            width=(decimal)(Kind=="Beam"?rect.Width:rect.Length)*scale;
            height=Kind=="Column"?(decimal)rect.Width*scale:Depth;
            run=Kind=="Column"?Run:(decimal)(Kind=="Beam"?rect.Length:rect.Width)*scale;
        }
        else if(owner is CircleEntity circle) { width=height=(decimal)(2*circle.Radius)*scale; run=Run; }
        else if(owner is ElementEntity slab)
        {
            width=(decimal)(slab.Points.Max(p=>p.X)-slab.Points.Min(p=>p.X))*scale;
            run=(decimal)(slab.Points.Max(p=>p.Y)-slab.Points.Min(p=>p.Y))*scale;
            height=(decimal)slab.Size*scale;
        }
        else throw new InvalidOperationException("Check the member outline.");
        BarLayer Resolve(BarLayer b)
        {
            var span=b.Face switch { "Link"=>run,"Left" or "Right"=>height,"Top Y" or "Bottom Y"=>run,_=>width };
            if(b.ZoneLength>0)
            {
                if(b.ZoneStart+b.ZoneLength>run && run>0) throw new InvalidOperationException("Bar zone extends beyond the member run.");
                if(b.Face=="Link") span=b.ZoneLength;
            }
            var count=b.Count;
            if(b.BySpacing)
            {
                var clear=span-2*Cover-b.Dia;
                if(clear<=0 || b.Spacing<=0 || clear/b.Spacing>99999)
                    throw new InvalidOperationException("Check the bar spacing, cover and member run.");
                count=(int)decimal.Ceiling(clear/b.Spacing)+1;
            }
            var length=b.CutBasis switch
            {
                "Approved"=>b.Cut,
                "Link" when Round=>(decimal)Math.PI*(width-2*Cover-b.Dia)+b.Extra,
                "Link"=>2*(width+height-4*Cover-2*b.Dia)+b.Extra,
                "Width"=>width-2*Cover+b.Extra,
                "Depth"=>height-2*Cover+b.Extra,
                "Run" when b.ZoneLength>0=>b.ZoneLength+b.Extra,
                "Run" when run>0=>run-2*Cover+b.Extra,
                _=>throw new InvalidOperationException("Set the member run before choosing this cut basis.")
            };
            return b with { Count=count,Cut=length };
        }
        return this with { Layers=Layers.Select(Resolve).ToArray() };
    }

    private PolyEntity Profile(double w,double h)
    {
        var a=(w-(double)Head)/2+(double)Offset;
        var b=a+(double)Head;
        if(a<0 || b>w || (double)Base>=h || Steps is <1 or >32)
            throw new InvalidOperationException("Check upper width, offset, step count and base thickness.");
        var pts=new List<Vertex>{new(new(0,0)),new(new(w,0)),new(new(w,(double)Base))};
        var left=new List<Vertex>{new(new(0,(double)Base))};
        if(Kind=="Sloped")
        {
            pts.Add(new(new(b,h)));
            left.Add(new(new(a,h)));
        }
        else
        {
            int n=Kind=="Stepped" ? Steps : 1;
            for(int i=1;i<=n;i++)
            {
                var x=a*i/n;
                var y=w-(w-b)*i/n;
                var rise=(h-(double)Base)/n;
                foreach(var z in new[]{(double)Base+rise*(i-1),(double)Base+rise*i})
                {
                    pts.Add(new(new(y,z)));
                    left.Add(new(new(x,z)));
                }
            }
        }
        left.Reverse();
        return new(pts.Concat(left).ToArray(),true);
    }

    internal string Group()=>"BSEC-"+Link+"-"+Guid.NewGuid().ToString("N");

    internal IEnumerable<Entity> Parts(Drawing d,Entity owner,Pt at,string level,string group)
    {
        var r=Resolved(d,owner);
        var (w,h,label)=r.Size(d,owner);
        var mm=.001/d.MetresPerUnit;
        Pt Point(double x,double y)=>at+new Pt(x*mm,y*mm);
        Entity Part(Entity e)=>e with { Layer="S-DETAIL",Level=level,Group=group };
        foreach(var part in r.Geometry(w,h))
            if(part is CircleEntity c) yield return Part(new CircleEntity(Point(c.Center.X,c.Center.Y),c.Radius*mm));
            else if(part is PolyEntity outline) yield return Part(new PolyEntity(outline.Vertices.Select(v=>new Vertex(Point(v.P.X,v.P.Y))).ToList(),true));
        var text=r.Kind=="Slab"?Math.Max(h/4,w/185):Math.Min(Math.Max(w,h)/17,Math.Min(w,h)/7);
        var topEdge=h+(r.Supports>0 && r.Kind!="Pile cap" ? (double)r.SupportHeight : 0);
        yield return Part(new TextEntity(Point(0,topEdge+2.5*text),text,0,r.Member+" · "+label));
        if(Foundations.Contains(r.Kind))
        {
            var bottomEdge=-Math.Max((double)r.Blinding,r.Kind=="Pile cap"?(double)r.SupportHeight:0);
            yield return Part(new TextEntity(Point(0,bottomEdge-2*text),text,0,
                $"{owner.Level} · L {w:0.##}  B {runWidth():0.##}  D {h:0.##}  T {r.Base}  H {r.SupportHeight}  PCC {r.Blinding} mm"));
            double runWidth()=>owner is PolyEntity footing && Properties.Rectangle(footing) is {} size ? size.Width/mm : 0;
        }
        var run=r.Kind=="Column" ? (double)r.Run : owner is PolyEntity p && Properties.Rectangle(p) is {} rect
            ? (r.Kind=="Beam"?rect.Length:rect.Width)*d.MetresPerUnit*1000 : 0;
        if(run>0 && r.Kind is "Beam" or "Column")
        {
            var baseY=-h-Math.Max(6,r.Layers.Length*1.7+2)*text;
            yield return Part(Placing.Rectangle(Point(run/2,baseY+h/2),new(1,0),run*mm,h*mm));
            yield return Part(new TextEntity(Point(0,baseY+h+text),text,0,$"{owner.Level} · {r.Member}  {run:0.##} × {h:0.##} mm"));
            int zone=0;
            foreach(var bar in r.Layers)
            {
                var from=bar.ZoneLength>0 ? (double)bar.ZoneStart : (double)r.Cover;
                var to=bar.ZoneLength>0 ? from+(double)bar.ZoneLength : run-(double)r.Cover;
                if(to<=from || to>run+.001) throw new InvalidOperationException("Check the longitudinal bar zone.");
                var bottom=baseY+(double)r.Cover;
                var top=baseY+h-(double)r.Cover;
                if(bar.Face=="Link")
                {
                    if(bar.Count>2000) throw new InvalidOperationException("Split this link zone before drawing it.");
                    for(int k=0;k<bar.Count;k++)
                    {
                        var x=bar.Count==1?(from+to)/2:from+(to-from)*k/(bar.Count-1);
                        yield return Part(new LineEntity(Point(x,bottom),Point(x,top)));
                    }
                }
                else
                {
                    var y=bar.Face.StartsWith("Top",StringComparison.Ordinal)?top:bottom;
                    yield return Part(new LineEntity(Point(from,y),Point(to,y)));
                    if(bar.Face=="Perimeter") yield return Part(new LineEntity(Point(from,top),Point(to,top)));
                }
                yield return Part(new TextEntity(Point(from,baseY-(++zone)*text*1.5),text,0,bar.Mark+" "+bar.Callout));
            }
        }
        int row=0;
        foreach(var bar in r.Layers)
        {
            var tag=bar.Mark+"  "+bar.Callout.Trim()+"  "+bar.Grade+$"  ·  {bar.Cut:0.###} mm"+
                (bar.Joints==0 ? "" : $"  ·  {bar.Joints} joint(s)");
            if(r.Kind=="Slab")
            {
                var left=bar.ZoneLength>0 ? (double)bar.ZoneStart : 0;
                var right=bar.ZoneLength>0 ? left+(double)bar.ZoneLength : w;
                var y=-text*(2+row++*2.8);
                yield return Part(new LineEntity(Point(left,y),Point(right,y)));
                foreach(var end in new[]{left,right}) yield return Part(new LineEntity(Point(end,y-text*.35),Point(end,y+text*.35)));
                yield return Part(new TextEntity(Point(left,y-text*1.45),text,0,tag));
            }
            else
            {
                var y=h-text*(1+row++*1.8);
                yield return Part(new LineEntity(Point(w+text,y+text*.45),Point(w+text*3,y+text*.45)));
                yield return Part(new TextEntity(Point(w+text*3.5,y),text,0,tag));
            }
        }
    }

    internal static void Refresh(Drawing d,Entity old,Entity next)
    {
        if(old.Reinforcement is not {} previous || next.Reinforcement is not {} detail) return;
        var targets=new List<(Entity[] Parts,Pt Origin,string Group)>();
        if(previous.Link.Length>0)
        {
            foreach(var group in d.Entities.Where(e=>e.Group.StartsWith("BSEC-"+previous.Link+"-",StringComparison.Ordinal)).GroupBy(e=>e.Group))
            {
                if(group.First() is not PolyEntity border) continue;
                targets.Add((group.ToArray(),new(border.Vertices.Min(v=>v.P.X),border.Vertices.Min(v=>v.P.Y)),group.Key));
            }
        }
        else if(previous.Member.Length>0 && previous.Layers.Length>0 &&
            d.Entities.Count(e=>e.Reinforcement?.Member==previous.Member)==1)
        {
            // Adopt only intact, ungrouped details generated by the original section command.
            foreach(var title in d.Entities.OfType<TextEntity>().Where(t=>t.Layer=="S-DETAIL" && t.Group=="" &&
                t.Text.StartsWith(previous.Member+" ",StringComparison.Ordinal) && t.Text.EndsWith(" (schematic)",StringComparison.Ordinal)))
            {
                var (w,h,label)=previous.Size(d,old);
                if(title.Text!=previous.Member+" "+label+" (schematic)") continue;
                var origin=title.At-new Pt(0,(h+Math.Max(w,h)/22)*.001/d.MetresPerUnit);
                var expected=previous.Parts(d,old,origin,title.Level,"").TakeWhile(e=>e is not TextEntity)
                    .Append(title).Concat(previous.Layers.Select((bar,i)=>(Entity)new TextEntity(
                        origin+new Pt((w+Math.Max(w,h)/22)*.001/d.MetresPerUnit,(h-i*Math.Max(w,h)/22*1.6)*.001/d.MetresPerUnit),
                        title.Height,0,$"{bar.Mark} {bar.Face} {bar.Count} x Ø{bar.Dia} {bar.Grade} @{bar.Spacing} {bar.Shape}")
                        {Level=title.Level,Layer="S-DETAIL"})).ToArray();
                int start=d.Entities.IndexOf(title)-(expected.Length-previous.Layers.Length-1);
                if(start<0) continue;
                var actual=d.Entities.Skip(start).Take(expected.Length).ToArray();
                if(actual.Length==expected.Length && actual.Zip(expected).All(pair=>Same(pair.First,pair.Second)))
                    targets.Add((actual,origin,detail.Group()));
            }
        }
        if(targets.Count==0) return;
        if(d.LayerOf("S-DETAIL").Locked) throw new InvalidOperationException("Unlock S-DETAIL before editing the linked member.");
        var incomplete=detail.Layers.Length==0 || detail.Layers.Any(b=>b.Mark.Length==0 || b.Grade.Length==0 ||
            b.Dia<=0 || (!b.BySpacing && b.Count==0) || (b.CutBasis=="Approved" && b.Cut==0));
        var replacements=targets.SelectMany(t=>incomplete
            ? new Entity[]{t.Parts[0],new TextEntity(t.Origin,100*.001/d.MetresPerUnit,0,detail.Member+" · Complete bar layers")
                { Group=t.Group,Level=t.Parts[0].Level,Layer="S-DETAIL" }}
            : detail.Parts(d,next,t.Origin,t.Parts[0].Level,t.Group)).ToArray();
        foreach(var part in replacements) Limits.Check(part);
        d.Remove(targets.SelectMany(t=>t.Parts.Select(e=>e.Id)));
        foreach(var part in replacements)
        {
            var added=d.Add(part);
            if(added.Level!=part.Level) d.Replace(added with { Level=part.Level });
        }

        static bool Same(Entity a,Entity b)=>a.Group=="" && a.Level==b.Level && a.Layer==b.Layer && (a,b) switch
        {
            (TextEntity x,TextEntity y)=>x.At.DistanceTo(y.At)<.001 && y.Text.StartsWith(x.Text,StringComparison.Ordinal),
            (PolyEntity x,PolyEntity y)=>x.Vertices.Count==y.Vertices.Count && x.Vertices.Zip(y.Vertices).All(p=>p.First.P.DistanceTo(p.Second.P)<.001),
            (CircleEntity x,CircleEntity y)=>x.Center.DistanceTo(y.Center)<.001 && Math.Abs(x.Radius-y.Radius)<.001,
            _=>false
        };
    }
}
