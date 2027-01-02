using System.Globalization;

namespace Arto.Cad;

public sealed record BarLayer(string Face, string Mark = "", string Grade = "", decimal Dia = 0, int Count = 0,
    decimal Cut = 0, decimal Spacing = 0, int Joints = 0, decimal Included = 0, decimal Lap = 0, decimal Adjustment = 0,
    string Shape = "Straight")
{
    public string Key { get; init; } = "";
    public bool BySpacing { get; init; }
    public string CutBasis { get; init; } = "Approved";
    public decimal Extra { get; init; }
    public string Role { get; init; } = "";
    public decimal ZoneStart { get; init; }
    public decimal ZoneLength { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string Zone => ZoneLength>0 ? FormattableString.Invariant($" {ZoneStart}–{ZoneStart+ZoneLength} mm") : "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string Callout => (Face=="Link" ? $"Y{Dia}" : $"{Count}Y{Dia}")+
        " "+(Role.Length>0 ? Role : Face)+(Spacing>0 ? $" @{Spacing}" : "")+
        (Face=="Link" ? $" ({Count} nos)" : "")+Zone;
    [System.Text.Json.Serialization.JsonIgnore]
    public decimal Mass => Math.Round(Dia * Dia / 162m, 6);
    private string Description => string.Join(" ",new[]{Face,Shape,Role}.Where(s=>s.Length>0)
        .Distinct(StringComparer.OrdinalIgnoreCase))+(Spacing>0 ? FormattableString.Invariant($" @{Spacing} mm") : "")+Zone;
    public string Token(string member, string section) =>
        FormattableString.Invariant($"BBS1|{member}|{Mark}|{Grade}|{Dia}|{Mass}|{Count}|{Cut}|{Joints}|{Included}|{Lap}|{Adjustment}|{section} {Description}");
}

public sealed partial record Rebar(string Member, string Kind, decimal Depth, decimal Cover, BarLayer[] Layers)
{
    public string Outline { get; init; } = "";
    public bool Round { get; init; }
    public int Supports { get; init; }
    public decimal SupportWidth { get; init; }
    public decimal SupportHeight { get; init; }
    public decimal Centres { get; init; }
    public decimal Blinding { get; init; }
    public decimal Projection { get; init; }
    public static readonly string[] Foundations = ["Isolated","Combined","Strip","Strap","Raft","Pile cap","Stepped","Sloped","Eccentric","Grillage","Other"];
    public static void PropertiesFor(Drawing drawing,List<Property> fields, Entity poly, bool editable, string kind, decimal depth)
    {
        var start = poly.Reinforcement ?? new Rebar("", kind, depth, 0, []) { Round=poly is CircleEntity };
        Rebar Current(Drawing d) => d.Find(poly.Id)?.Reinforcement ?? start;
        void Save(Drawing d, Rebar value) => d.Replace(d.Find(poly.Id)! with { Reinforcement = value });
        void Field(string name, object value, Func<Rebar,string,Rebar> set, string[]? choices = null)
        {
            fields.Add(new(name, Convert.ToString(value,CultureInfo.InvariantCulture)!, editable ? (d,text) =>
            {
                if (text.IndexOfAny(['|',';','·','\r','\n']) >= 0) throw new InvalidOperationException("Use plain text without separators.");
                Save(d,set(Current(d),text.Trim()));
            } : null,choices));
        }
        static decimal Num(string text, bool signed = false) =>
            decimal.TryParse(text,NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out var n)
            && (signed || n >= 0) && Math.Abs(n) <= 1000000 ? n : throw new InvalidOperationException("Check the numeric value.");
        static int Whole(string text) => int.TryParse(text,out var n) && n is >= 0 and <= 100000 ? n : throw new InvalidOperationException("Enter a whole count.");
        Field("Section mark",start.Member,(r,v)=>r with { Member=v });
        if (kind == "Isolated")
        {
            Field("Footing type",start.Kind,(r,v)=>r with { Kind=v },Foundations);
            Field("Base thickness (mm)",start.Base,(r,v)=>r with { Base=Num(v) });
            Field("Upper width (mm)",start.Head,(r,v)=>r with { Head=Num(v) });
            Field("Upper offset (±mm)",start.Offset,(r,v)=>r with { Offset=Num(v,true) });
            Field("Steps",start.Steps,(r,v)=>r with { Steps=Whole(v) });
            Field("Support count",start.Supports,(r,v)=>r with { Supports=Whole(v) });
            Field("Support width (mm)",start.SupportWidth,(r,v)=>r with { SupportWidth=Num(v) });
            Field("Support height (mm)",start.SupportHeight,(r,v)=>r with { SupportHeight=Num(v) });
            Field("Support centres (mm)",start.Centres,(r,v)=>r with { Centres=Num(v) });
            Field("PCC thickness (mm)",start.Blinding,(r,v)=>r with { Blinding=Num(v) });
            Field("PCC projection (mm)",start.Projection,(r,v)=>r with { Projection=Num(v) });
        }
        if (kind=="Column") Field("Column run (mm)",start.Run,(r,v)=>r with { Run=Num(v) });
        if (kind is not ("Column" or "Slab")) Field("Section depth (mm)",start.Depth,(r,v)=>r with { Depth=Num(v) });
        if (kind == "Isolated") Field("Section outline x,y mm",start.Outline,(r,v)=>r with { Outline=v });
        Field("Clear cover (mm)",start.Cover,(r,v)=>r with { Cover=Num(v) });
        Field("Bar layers",start.Layers.Length,(r,v)=> Whole(v) is var n && n <= 32
            ? r with { Layers=Enumerable.Range(0,n).Select(i=>r.Layers.ElementAtOrDefault(i) ?? new BarLayer("Bottom")).ToArray() }
            : throw new InvalidOperationException("Use up to 32 layers."));
        Rebar? calculated=null;
        try { calculated=start.Resolved(drawing,poly); }
        catch(InvalidOperationException error) { fields.Add(new("Review",error.Message)); }
        for (int index=0; index<start.Layers.Length; index++)
        {
            int i=index;
            var bar=start.Layers[i];
            void Edit(string name, object value, Func<BarLayer,string,BarLayer> change, string[]? options=null) =>
                Field($"L{i+1} {name}",value,(r,v)=>r with { Layers=r.Layers.Select((b,j)=>j==i ? change(b,v) : b).ToArray() },options);
            Edit("Mark",bar.Mark,(b,v)=>b with { Mark=v });
            Edit("Face",bar.Face,(b,v)=>b with { Face=v },["Bottom","Top","Left","Right","Perimeter","Link","Bottom Y","Top Y"]);
            Edit("Role",bar.Role,(b,v)=>b with { Role=v },kind switch
            {
                "Beam"=>["","Top hanger","Main bottom","Extra top","Extra bottom","Stirrup"],
                "Column"=>["","Main","Corner","Side","Ties","Plinth ties"],
                "Slab"=>["","Main","Distribution","Extra top","Extra bottom","Support"],
                _=>["","Parallel to L","Parallel to B","R/F A","R/F B","R/F C","R/F D","Starter","Tie"]
            });
            Edit("Zone start (mm)",bar.ZoneStart,(b,v)=>b with { ZoneStart=Num(v) });
            Edit("Zone length (mm)",bar.ZoneLength,(b,v)=>b with { ZoneLength=Num(v) });
            Edit("Shape",bar.Shape,(b,v)=>b with { Shape=v });
            Edit("Grade",bar.Grade,(b,v)=>b with { Grade=v });
            Edit("Diameter (mm)",bar.Dia,(b,v)=>b with { Dia=Num(v) });
            Edit("Count",calculated?.Layers[i].Count ?? bar.Count,(b,v)=>b with { Count=Whole(v),BySpacing=false,Spacing=0 });
            Edit("Cut basis",bar.CutBasis,(b,v)=>b with { CutBasis=v },["Approved","Run","Width","Depth","Link"]);
            Edit("Cut adjustment (±mm)",bar.Extra,(b,v)=>b with { Extra=Num(v,true) });
            Edit("Spacing (mm)",bar.Spacing,(b,v)=>b with { Spacing=Num(v),BySpacing=Num(v)>0 });
            Edit("Approved cut (mm)",bar.Cut,(b,v)=>b with { Cut=Num(v),CutBasis="Approved" });
            if(calculated is not null)
            {
                var resolved=calculated.Layers[i];
                fields.Add(new($"L{i+1} Scheduled",$"{resolved.Count} × {resolved.Cut:0.###} mm · {resolved.Count*resolved.Cut*resolved.Mass/1000:0.00} kg"));
            }
            Edit("Joints per bar",bar.Joints,(b,v)=>b with { Joints=Whole(v) });
            Edit("Included lap (mm)",bar.Included,(b,v)=>b with { Included=Num(v) });
            Edit("Lap per joint (mm)",bar.Lap,(b,v)=>b with { Lap=Num(v) });
            Edit("Coupler ±mm",bar.Adjustment,(b,v)=>b with { Adjustment=Num(v,true) });
        }
    }

    public (double Width,double Height,string Label) Size(Drawing d, Entity p)
    {
        var scale=d.MetresPerUnit*1000;
        double width,height;
        if(p is CircleEntity circle) width=height=2*circle.Radius*scale;
        else if (p is ElementEntity {Element:ElementEntity.Slab} slab)
        {
            width=(slab.Points.Max(v=>v.X)-slab.Points.Min(v=>v.X))*scale;
            height=slab.Size*scale;
        }
        else
        {
            var rect=Properties.Rectangle((PolyEntity)p) ?? throw new InvalidOperationException("Section needs a rectangular outline.");
            width=(Kind=="Beam" ? rect.Width : rect.Length)*scale;
            height=Kind=="Column" ? rect.Width*scale : (double)Depth;
        }
        if (Member.Length==0 || Cover<=0 || Layers.Length==0 || Layers.Select(b=>b.Mark).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Layers.Length || Layers.Any(b=>b.Mark.Length==0 || b.Grade.Length==0 ||
            b.Dia<=0 || b.Count<=0 || b.Cut<=0 || b.Included>=b.Cut || (b.Joints>0 && b.Lap<=0)) ||
            Math.Min(width,height)<=2*(double)(Cover+Layers.Max(b=>b.Dia)))
            throw new InvalidOperationException($"Complete the section, cover and approved bar layers for {Member}.");
        if(Round) return (width,height,FormattableString.Invariant($"Column Ø{width:0.##} mm cover {Cover} mm"));
        return (width,height,FormattableString.Invariant($"{Kind} {width:0.##}x{height:0.##} mm cover {Cover} mm"));
    }
    public IEnumerable<Entity> Geometry(double w,double h)
    {
        PolyEntity Box(double inset)=>Placing.Rectangle(new(w/2,h/2),new(1,0),w-2*inset,h-2*inset);
        if (Round)
        {
            var centre=new Pt(w/2,h/2);
            PolyEntity Ring(double radius)=>new(Enumerable.Range(0,64)
                .Select(i=>new Vertex(centre+Pt.Polar(Math.Tau*i/64,radius))).ToArray(),true);
            yield return Ring(w/2);
            double tie=0;
            foreach(var layer in Layers.Where(b=>b.Face=="Link"))
            {
                tie=Math.Max(tie,(double)layer.Dia);
                yield return Ring(w/2-(double)Cover-(double)layer.Dia/2);
            }
            foreach(var layer in Layers.Where(b=>b.Face!="Link"))
            {
                var radius=w/2-(double)Cover-tie-(double)layer.Dia/2;
                if(layer.Count is <3 or >500 || radius<=0) throw new InvalidOperationException("Check ring count and cover.");
                for(int i=0;i<layer.Count;i++)
                    yield return new CircleEntity(centre+Pt.Polar(Math.Tau*i/layer.Count,radius),(double)layer.Dia/2);
            }
            yield break;
        }
        if (Outline.Length==0 && Base>0 && Head>0 && Foundations.Contains(Kind))
            yield return Profile(w,h);
        else if (Outline.Length==0) yield return Box(0);
        else
        {
            var vertices=new List<Vertex>();
            foreach (var pair in Outline.Split(' ',StringSplitOptions.RemoveEmptyEntries))
            {
                if (pair.Split(',') is not [var first,var second] ||
                    !double.TryParse(first,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var x) ||
                    !double.TryParse(second,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var y) ||
                    !(x>=0 && x<=w+0.001 && y>=0 && y<=h+0.001))
                    throw new InvalidOperationException("Enter outline points as x,y in mm inside the section.");
                vertices.Add(new(new(x,y)));
            }
            if (vertices.Count<3) throw new InvalidOperationException("A footing outline needs at least three points.");
            yield return new PolyEntity(vertices,true);
        }
        if(Foundations.Contains(Kind))
        {
            if(Supports>0 && SupportWidth>0 && SupportHeight>0)
            {
                var first=w/2+(double)Offset-(Supports-1)*(double)Centres/2;
                var limit=Kind=="Pile cap" || Head==0 || Base==0 ? w : (double)Head;
                if(Supports>50 || Supports>1 && Centres<SupportWidth ||
                    (double)(SupportWidth+(Supports-1)*Centres)>limit || first<(double)SupportWidth/2 ||
                    first+(Supports-1)*(double)Centres+(double)SupportWidth/2>w)
                    throw new InvalidOperationException("Check the support count, centres and section width.");
                var y=Kind=="Pile cap"?-(double)SupportHeight/2:h+(double)SupportHeight/2;
                for(int i=0;i<Supports;i++)
                    yield return Placing.Rectangle(new(first+i*(double)Centres,y),new(1,0),(double)SupportWidth,(double)SupportHeight);
            }
            if(Blinding>0)
                yield return Placing.Rectangle(new(w/2,-(double)Blinding/2),new(1,0),w+2*(double)Projection,(double)Blinding);
        }
        var link=(double)Layers.Where(b=>b.Face=="Link").Select(b=>b.Dia).DefaultIfEmpty().Max();
        var offsets=new Dictionary<string,double>();

        foreach(var b in Layers)
        {

            var dia=(double)b.Dia;
            if(b.Face=="Link"){ yield return Box((double)Cover+dia/2); continue; }
            var edge=(double)Cover+link+dia/2;
            var face=b.Face.Split(' ')[0];
            var inset=edge+offsets.GetValueOrDefault(face);
            offsets[face]=offsets.GetValueOrDefault(face)+dia*2;
            var side=face is "Left" or "Right";
            var span=side?h:w;
            var minX=0d;
            if(face=="Top" && Base>0 && Head>0 && Outline.Length==0 && Foundations.Contains(Kind))
            {
                span=(double)Head;
                minX=(w-span)/2+(double)Offset;
            }
            if(b.Face=="Perimeter")
            {
                if(b.Count<4 || b.Count>500 || b.Count%2!=0 || 2*inset>=Math.Min(w,h))
                    throw new InvalidOperationException("Use an even perimeter count of 4 to 500 that fits inside the section.");
                int horizontal=Math.Clamp((int)Math.Round(b.Count*w/(2*(w+h))),1,b.Count/2-1);
                int vertical=b.Count/2-horizontal;
                for(int i=0;i<=horizontal;i++)
                    foreach(double y in new[]{inset,h-inset})
                        yield return new CircleEntity(new(inset+(w-2*inset)*i/horizontal,y),dia/2);
                for(int i=1;i<vertical;i++)
                    foreach(double x in new[]{inset,w-inset})
                        yield return new CircleEntity(new(x,inset+(h-2*inset)*i/vertical),dia/2);
                continue;
            }
            if(b.Face.EndsWith(" Y",StringComparison.Ordinal) && Link.Length>0)
            {
                if(span<=2*edge || inset+dia/2>=h) throw new InvalidOperationException("Check the transverse bar layer.");
                yield return Placing.Rectangle(new(minX+span/2,face=="Top"?h-inset:inset),new(1,0),span-2*edge,dia);
                continue;
            }
            int n=b.Face.EndsWith(" Y",StringComparison.Ordinal)?1:b.Count;
            if(n>500 || inset+dia/2>=(side?w:h)) throw new InvalidOperationException("Review the section layer count and dimensions.");
            for(int i=0;i<n;i++)
            {
                var x=side ? edge+(span-2*edge)*(i+1)/(n+1) : n==1 ? span/2 : edge+(span-2*edge)*i/(n-1);
                var centre=face switch { "Left"=>new Pt(inset,x),"Right"=>new Pt(w-inset,x),"Top"=>new Pt(minX+x,h-inset),_=>new Pt(x,inset) };
                yield return new CircleEntity(centre,dia/2);
            }
        }
    }

    public string Diagram(double width,double height)
    {
        static string XY(Pt p)=>FormattableString.Invariant($"{p.X:0.###},{p.Y:0.###}");
        return string.Join("/",Geometry(width,height).Select(e=>e is CircleEntity c
            ? FormattableString.Invariant($"C{XY(c.Center)},{c.Radius:0.###}")
            : "P"+string.Join(" ",((PolyEntity)e).Vertices.Select(v=>XY(v.P)))));
    }
}

public static partial class Commands
{
    private static IEnumerable<Prompt> BarSection(Session s)
    {
        var pick=new Prompt(Ask.Object,"Select a detailed beam, column, footing or slab");
        yield return pick;
        if (pick.Entered) yield break;
        if (pick.Object is not Entity { Reinforcement: {} r } p) throw new InvalidOperationException("Set bar layers in Properties first.");
        r=r.Resolved(s.Drawing,p);
        r.Size(s.Drawing,p);
        var at=new Prompt(Ask.Point,"Section lower left");
        yield return at;
        if (at.Entered) yield break;
        var layer=EnsureLayer(s,"S-DETAIL",30);
        if (s.Drawing.LayerOf(layer) is not { Visible:true, Locked:false }) throw new InvalidOperationException("Show and unlock S-DETAIL.");
        s.Drawing.Replace(p);
        var linked=s.Drawing.Find(p.Id)!;
        foreach(var part in linked.Reinforcement!.Parts(s.Drawing,linked,at.Point,s.Drawing.CurrentLevel,linked.Reinforcement.Group()))
            s.Drawing.Add(part);
    }

    private static IEnumerable<Prompt> BarSet(Session s)
    {
        var pick=new Prompt(Ask.Object,"Select member");
        yield return pick;
        if(pick.Entered) yield break;
        var field=new Prompt(Ask.Text,"Property name");
        yield return field;
        var value=new Prompt(Ask.Text,"Property value");
        yield return value;
        var item=Properties.Of(s.Drawing,[pick.Object!.Id]).Items.FirstOrDefault(p=>
            p.Label.Equals(field.Text.Replace('_',' '),StringComparison.OrdinalIgnoreCase));
        var input=item?.Choices is null ? value.Text : value.Text.Replace('_',' ');
        if(item?.Set is null || item.Choices!=null && !item.Choices.Contains(input))
            throw new InvalidOperationException("Check the editable property and value.");
        item.Set(s.Drawing,input);
    }
}
