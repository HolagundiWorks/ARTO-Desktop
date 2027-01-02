using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Esti.WinUI;

public sealed partial class ProjectWindow
{
    private static FrameworkElement SectionView(string diagram,string name)
    {
        static double Number(string text) => double.TryParse(text,NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,out var value) && double.IsFinite(value) && Math.Abs(value)<=1000000 ? value : throw new FormatException();
        try
        {
            var ink=(Brush)CarbonDesktop.Resources["TextFillColorPrimaryBrush"];
            var parts=diagram.Split('/');
            var points=parts.Where(p=>p.StartsWith('P')).Select(p=>p[1..].Split(' ').Select(v=>
            {
                if(v.Split(',') is not [var x,var y]) throw new FormatException();
                return new Windows.Foundation.Point(Number(x),Number(y));
            }).ToList()).ToList();
            if(points.Count==0 || points[0].Count<3) throw new FormatException();
            var all=points.SelectMany(p=>p).ToList();
            var left=all.Min(p=>p.X);
            var top=all.Max(p=>p.Y);
            var width=all.Max(p=>p.X)-left;
            var height=top-all.Min(p=>p.Y);
            if(width<=0 || height<=0) throw new FormatException();
            var canvas=new Canvas { Width=width,Height=height };
            foreach(var polygon in points)
            {
                var shape=new Polygon { Stroke=ink, StrokeThickness=Math.Max(width,height)/150 };
                foreach(var p in polygon) shape.Points.Add(new(p.X-left,top-p.Y));
                canvas.Children.Add(shape);
            }
            foreach(var circle in parts.Where(p=>p.StartsWith('C')))
            {
                if(circle[1..].Split(',') is not [var x,var y,var radius]) throw new FormatException();
                var r=Number(radius);
                if(r<=0) throw new FormatException();
                var dot=new Ellipse { Fill=ink,Width=2*r,Height=2*r };
                Canvas.SetLeft(dot,Number(x)-left-r);
                Canvas.SetTop(dot,top-Number(y)-r);
                canvas.Children.Add(dot);
            }
            var view=new Viewbox { Child=canvas,Height=CarbonDesktop.CommandHeight*6,HorizontalAlignment=HorizontalAlignment.Left };
            AutomationProperties.SetName(view,name+" schematic section");
            return view;
        }
        catch(FormatException) { return Label("Invalid section diagram. Check the member in Drafting."); }
    }
}
