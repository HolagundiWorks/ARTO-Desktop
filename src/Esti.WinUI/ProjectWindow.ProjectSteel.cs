using System.Globalization;
using Esti.Domain;
using Esti.Infrastructure.Reports;
using Microsoft.UI.Xaml.Controls;

namespace Esti.WinUI;

public sealed partial class ProjectWindow
{
    private List<SteelRun> ProjectBars(Project owner,string file,out int missing)
    {
        var profile=owner.Details.Profile;
        var bars=new List<SteelRun>();
        missing=0;
        foreach(var e in profile.MeasuredElements ?? [])
            foreach(var q in ReinforcementTakeoff.Calculate(e))
                bars.Add(new(e.Name,q.Bar.Mark,q.Bar.Grade,q.Bar.DiameterMillimetres,q.Bar.UnitMassKgPerMetre,
                    checked((int)q.TotalCount),q.Bar.CuttingLengthMetres*1000,0,0,0,0,q.Bar.ShapeReference+" / "+q.ApprovedReference));
        foreach(var drawing in profile.Sync?.Drawings ?? [])
            foreach(var item in workbook.ReadDraft(file,owner.Id,drawing.EstimateId).Items.Where(i=>i.Template=="weight"))
                foreach(var row in item.Rows.Where(r=>r.Notes.Contains(" · Geometry SHA-256 ",StringComparison.Ordinal)))
                {
                    var runs=SteelRun.Drawing(drawing.Drawing,row.Notes).ToList();
                    if(runs.Count==0) missing++;
                    bars.AddRange(runs);
                }
        return bars;
    }

    private Button ProjectCutButton()=>Action("Project cutting plan",()=>ShowCuttingPlan());

    private Task ShowCuttingPlan(string stockValue="12000",string rate="0",string type="Threaded",string jointRate="0",bool calculate=false, Dictionary<SteelRun,SteelRun>? overrides=null)
    {
        if(project is not {} owner || projectPath is not {} file) return Task.CompletedTask;
        var runs=ProjectBars(owner,file,out var missing);
        var page=Show("draft-boq","Project cutting plan",ProjectBreadcrumbs());
        page.Children.Add(Label($"{runs.Count} scheduled marks · {missing} drawing weight rows without bar details. Sync those details before ordering."));
        page.Children.Add(Label("Includes measured schedules and bar marks from the drawings. Check for duplicate scope. Equal pieces rounded up to whole mm. Review all joints before fabrication."));
        if(runs.Count==0) return Task.CompletedTask;
        var fields=FormFields(page);
        var stock=AddText(fields,"Stock (mm)",stockValue);
        var steel=AddText(fields,"Steel (INR/kg)",rate);
        var method=AddChoice(fields,"Coupling method",type,["Threaded","Swaged","Grouted sleeve","Bolted"]);
        var price=AddText(fields,"Installed coupler (INR)",jointRate);
        var result=Label("");
        var read=new List<Func<SteelRun>>();
        page.Children.Add(Actions(Action("Calculate",()=>Run(),true),Action("Excel…",()=>Run(".xlsx")),Action("PDF…",()=>Run(".pdf"))));
        page.Children.Add(result);
        foreach(var source in runs)
        {
            var run=overrides?.GetValueOrDefault(source) ?? source;
            var expander=new Expander { Header=$"{run.Member} · {run.Mark} · {run.Count} × {run.LengthMm:0.###} mm · D{run.Diameter} {run.Grade}" };
            var body=new StackPanel();
            body.Children.Add(Label(run.Section));
            if(run.Diagram.Length>0) body.Children.Add(SectionView(run.Diagram,run.Member));
            var inputs=FormFields(body);
            var grade=AddText(inputs,"Grade",run.Grade);
            var joints=AddText(inputs,"Joints per run",run.Joints.ToString(CultureInfo.CurrentCulture));
            var included=AddText(inputs,"Included lap (mm)",run.IncludedMm.ToString(CultureInfo.CurrentCulture));
            var lap=AddText(inputs,"Lap per joint (mm)",run.LapMm.ToString(CultureInfo.CurrentCulture));
            var adjust=AddText(inputs,"Coupled ±mm/joint",run.AdjustmentMm.ToString(CultureInfo.CurrentCulture));
            foreach(var box in new[]{grade,joints,included,lap,adjust}) box.TextChanged+=(_,_)=>result.Text="";
            read.Add(()=>run with { Grade=grade.Text.Trim(), Joints=int.Parse(joints.Text,CultureInfo.CurrentCulture),
                IncludedMm=Value(included),LapMm=Value(lap),AdjustmentMm=Value(adjust) });
            expander.Content=body;
            page.Children.Add(expander);
        }
        foreach(var box in new[]{stock,steel,price}) box.TextChanged+=(_,_)=>result.Text="";
        method.SelectionChanged+=(_,_)=>result.Text="";
        refreshDrawingView=()=>_ = RunRefresh();
        async Task RunRefresh()
        {
            try
            {
                var values=new Dictionary<SteelRun,SteelRun>();
                for(int i=0;i<runs.Count;i++) values[runs[i]]=read[i]();
                await ShowCuttingPlan(stock.Text,steel.Text,(string)method.SelectedItem,price.Text,true,values);
            }
            catch(Exception error) when(error is ArgumentException or ArithmeticException or FormatException)
            { ReportStatus(error.Message, Alert.Error); }
        }
        return calculate ? Run() : Task.CompletedTask;

        static decimal Value(TextBox t)=>decimal.Parse(t.Text.Trim(),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.CurrentCulture);
        async Task Run(string? ext=null)
        {
            var settings=new ProjectSteel(Value(stock),Value(steel),(string)method.SelectedItem,Value(price));
            var marks=read.Select(get=>get()).ToList();
            var (a,b)=settings.Plan(marks);
            static string Summary(SteelOrder o)=>$"{o.Bars.Count} bars · {o.PurchasedKg:N2} kg · {o.WasteKg:N2} kg unused · INR {o.Total:N2}";
            result.Text=$"Lap · {Summary(a)}\n{settings.Method} · {Summary(b)}\nLap minus coupled · INR {a.Total-b.Total:N2}";
            if(ext!=null) await ExportReport(()=>ProjectReports.CuttingPlan(owner.Details.Name,marks,settings,
                $"Scheduled marks only. {missing} mass-only drawing rows excluded. Review scenario inputs and duplicate scope."),
                owner.Details.Name+" - Cutting plan",ext);
        }
    }

    private StackPanel BillSections(Project owner,string file,MeasurementBook book,DraftItem[] items)
    {
        var panel=new StackPanel();
        var marks=ProjectBars(owner,file,out var missing);
        panel.Children.Add(Label($"Current section references · {missing} weight rows without details. Add only executed work. Check earlier bills before adding."));
        var targets=items.Where(i=>i.Template is "weight" or "steel").ToList();
        if(marks.Count==0 || targets.Count==0)
        {
            panel.Children.Add(Label("A bar schedule and an agreement item measured in kg are required."));
            return panel;
        }
        var picker=AddChoice(FormFields(panel),"Agreement item (kg)","",targets.Select((i,n)=>$"{n+1}. {i.Description}"));
        if(targets.Count==1) picker.SelectedIndex=1;
        var feedback=Label("");
        panel.Children.Add(feedback);
        foreach(var r in marks)
        {
            var description=r.Description;
            panel.Children.Add(Label(description));
            if(r.Diagram.Length>0) panel.Children.Add(SectionView(r.Diagram,r.Member));
            panel.Children.Add(Action($"Add {r.Count} bars to measurements",()=>
            {
                if(picker.SelectedIndex<=0) throw new ArgumentException("Select an agreement item first.");
                var target=targets[picker.SelectedIndex-1];
                if(book.Read().Items.SelectMany(i=>i.Rows).Any(x=>x.Description==description))
                    throw new ArgumentException("This mark is already in this bill.");
                book.AddSteel(target.Id,r.Measurement(target.Template,description));
                feedback.Text=$"Added {r.Mark} to {target.Description}. Review the executed count in Measurements.";
                return Task.CompletedTask;
            }));
        }
        return panel;
    }
}
