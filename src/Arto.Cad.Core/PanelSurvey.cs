using System.Globalization;

namespace Arto.Cad;

public static partial class Commands
{
    private static IEnumerable<Prompt> PanelTakeoff(Session s)
    {
        var d=s.Drawing;
        if(Levels.IsView(d.CurrentLevel)) throw new ArgumentException("Choose a plan level.");
        var layer=new Prompt(Ask.Text,"Beam face layer <BEAM LAYOUT>");
        yield return layer;
        var schedule=new Prompt(Ask.Text,"Slab schedule in mm. Grade/cover then tag/thickness/diameter/X pitch/Y pitch separated by commas");
        yield return schedule;
        var panels=PanelSurvey.Read(d,layer.Entered?"BEAM LAYOUT":layer.Text.Trim(),schedule.Text);
        var area=panels.Sum(p=>p.Area);
        var volume=panels.Sum(p=>p.Area*p.Slab.Size*d.MetresPerUnit);
        var steel=panels.Sum(p=>p.Slab.Reinforcement!.Layers.Sum(b=>b.Count*b.Cut*b.Mass/1000));
        foreach(var p in panels) s.Say($"{p.Slab.Reinforcement!.Member}  {p.Area:F3} m²");
        var review=new Prompt(Ask.Word,$"{panels.Count} clear panels, {volume:F3} m³, {area:F3} m², {steel:F2} kg straight bars only. Accept for takeoff? <No>","Yes","No");
        yield return review;
        if(review.Keyword!="Yes") yield break;
        var target=EnsureLayer(s,"S-SLAB",30,"DASHED");
        foreach(var p in panels) d.Add(p.Slab with {Layer=target});
        s.Say($"Added {panels.Count} slabs. Review openings and extra bars before pricing.");
    }
}

internal static class PanelSurvey
{
    internal static List<(ElementEntity Slab,double Area)> Read(Drawing d,string layer,string input)
    {
        decimal Mm(string value)=>decimal.TryParse(value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)
            && n>0 && n<=10000?n:throw new ArgumentException("Supply positive millimetres up to 10000.");
        var entries=input.Split(',',StringSplitOptions.TrimEntries);
        var header=entries[0].Split('/');
        if(entries.Length<2 || header.Length!=2 || header[0].Length is 0 or >24 || !header[0].All(char.IsAsciiLetterOrDigit))
            throw new ArgumentException("Enter grade/cover,tag/thickness/diameter/X pitch/Y pitch in mm.");
        var cover=Mm(header[1]);
        var scale=d.MetresPerUnit*1000;
        if(!double.IsFinite(scale) || scale<=0) throw new ArgumentException("Set drawing units.");
        var objects=d.Entities.Where(e=>e.Level==d.CurrentLevel || e.Level=="").ToList();
        var lines=objects.OfType<LineEntity>().Where(e=>e.Layer.Equals(layer,StringComparison.OrdinalIgnoreCase)).ToList();
        var tol=0.5/scale;
        var vertical=lines.Where(l=>Math.Abs(l.A.X-l.B.X)<tol).ToList();
        var horizontal=lines.Where(l=>Math.Abs(l.A.Y-l.B.Y)<tol).ToList();
        var result=new List<(ElementEntity Slab,double Area)>();
        var existing=objects.OfType<ElementEntity>().Where(e=>e.Element is ElementEntity.Slab or ElementEntity.Opening or ElementEntity.Shaft).ToList();
        foreach(var entry in entries.Skip(1))
        {
            var f=entry.Split('/');
            if(f.Length!=5 || f[0].Length is 0 or >20 || !f[0].All(char.IsAsciiLetterOrDigit))
                throw new ArgumentException("Use tag/thickness/diameter/X pitch/Y pitch.");
            var depth=Mm(f[1]); var dia=Mm(f[2]); var sx=Mm(f[3]); var sy=Mm(f[4]);
            if(depth<=2*(cover+dia)||Math.Min(sx,sy)<=dia) throw new ArgumentException("Check cover, pitch and slab depth.");
            var tags=objects.OfType<TextEntity>().Concat(objects.OfType<MTextEntity>().Select(t=>new TextEntity(t.At,t.Height,t.Rotation,t.Text))).Where(t=>t.Text.Trim().Equals(f[0],StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(t=>t.At.Y).ThenBy(t=>t.At.X).ToArray();
            if(tags.Length==0) throw new ArgumentException($"No labels for {f[0]} on this level.");
            int index=0;
            foreach(var tag in tags)
            {
                var mark=f[0]+"."+(++index);
                var x=tag.At.X; var y=tag.At.Y;
                bool Between(double a,double b,double v)=>Math.Min(a,b)-tol<=v && v<=Math.Max(a,b)+tol;
                var ys=horizontal.Where(l=>Between(l.A.X,l.B.X,x)).Select(l=>l.A.Y).ToList();
                var bottom=ys.Where(v=>v<y).DefaultIfEmpty(double.NaN).Max();
                var top=ys.Where(v=>v>y).DefaultIfEmpty(double.NaN).Min();
                var xs=vertical.Where(l=>Between(l.A.Y,l.B.Y,y)||Between(l.A.Y,l.B.Y,(bottom+top)/2)).Select(l=>l.A.X).ToList();
                var left=xs.Where(v=>v<x).DefaultIfEmpty(double.NaN).Max();
                var right=xs.Where(v=>v>x).DefaultIfEmpty(double.NaN).Min();
                if(!double.IsFinite((right-left)*(top-bottom))) throw new ArgumentException($"Missing beam faces at {mark}. Check layer and units.");
                if(existing.Any(e=>e.Points.Min(p=>p.X)<right-tol && e.Points.Max(p=>p.X)>left+tol &&
                    e.Points.Min(p=>p.Y)<top-tol && e.Points.Max(p=>p.Y)>bottom+tol))
                    throw new ArgumentException($"Existing slab, opening or duplicate bay at {mark}. Review manually.");
                var slab=new ElementEntity(ElementEntity.Slab,[new(left,bottom),new(right,bottom),new(right,top),new(left,top)],(double)depth/scale,d.TextHeight);
                var bars=new Rebar(mark,"Slab",depth,cover,[
                    new BarLayer("Bottom","Y",header[0],dia,Spacing:sy){BySpacing=true,CutBasis="Run"},
                    new BarLayer("Bottom Y","X",header[0],dia,Spacing:sx){BySpacing=true,CutBasis="Width"}
                ]).Identified().Resolved(d,slab);
                if(bars.Layers.Any(b=>b.Count>500 || b.Cut<=0)) throw new ArgumentException($"Check dimensions at {mark}.");
                slab=slab with {Reinforcement=bars};
                existing.Add(slab);
                result.Add((slab,(right-left)*(top-bottom)*d.MetresPerUnit*d.MetresPerUnit));
            }
        }
        return result;
    }
}
