using Esti.Domain;
using Esti.Infrastructure;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;

namespace Esti.WinUI;

public sealed partial class ProjectWindow
{
    private void ShowDraftBoq(bool reviewAll = false)
    {
        if (projectPath is not { } file || project is not { } owner) return;
        var profile = owner.Details.Profile;
        var page = Show("draft-boq", "Priced bill of quantities", ProjectBreadcrumbs());
        if (profile.SpecificationsFrozenAt is null)
        {
            page.Children.Add(Label("Pending drawing quantities · Freeze project specifications before mapping rates or creating an estimate."));
            try
            {
                var received = DrawingSync.Preview(owner.Details);
                if (received.Count == 0) page.Children.Add(Label("No quantities received from the drawing."));
                foreach (var sheet in received)
                {
                    page.Children.Add(Label($"{sheet.Drawing} · {sheet.Rows.Count} rows"));
                    foreach (var group in sheet.Rows.GroupBy(r => r.Unit))
                        page.Children.Add(Label($"{group.Sum(r => r.Quantity):N2} {MeasurementCalculator.ShownUnit(group.Key)} · {group.Count()} rows"));
                    var rows = new StackPanel();
                    foreach (var row in sheet.Rows) rows.Children.Add(Label($"{row.Mark}   {row.Quantity:N2} {MeasurementCalculator.ShownUnit(row.Unit)}"));
                    page.Children.Add(new Expander { Header = "Review measurements", Content = rows });
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                page.Children.Add(AlertView.Notice(Alert.Error, $"Cannot read pending quantities. {e.Message}"));
            }
            return;
        }
        page.Children.Add(Actions(ProjectCutButton()));
        if (profile.Sync?.Drawings is not { Count: > 0 } drawings)
        {
            page.Children.Add(Label("Freeze the project specifications and save a drawing in Draft."));
            return;
        }
        var standards = profile.Sync.Standards ?? DrawingStandards.Empty;
        var measures = drawings.SelectMany(d => DraftSorMapping.Measures(workbook.ReadDraft(file, owner.Id, d.EstimateId), d.Drawing, standards)).ToList();
        var diagrams=measures.SelectMany(m=>SteelRun.Drawing(m.Drawing,m.Row.Notes)).Where(r=>r.Diagram.Length>0);
        foreach(var section in diagrams.GroupBy(r=>r.Member))
        {
            var body=new StackPanel();
            body.Children.Add(SectionView(section.First().Diagram,section.Key));
            foreach(var r in section) body.Children.Add(Label($"{r.Mark} · {r.Section} · {r.Count} × D{r.Diameter} {r.Grade} · {r.LengthMm} mm"));
            page.Children.Add(new Expander { Header=section.Key, Content=body });
        }
        var specs = profile.EstimatableSpecifications().Where(s => s.CatalogueWork?.Rate is { Length: > 0 }).ToArray();
        var mappings = new Dictionary<string,string>(profile.DraftSorMappings ?? new Dictionary<string,string>());
        var types = measures.Select(m => m.Type).Distinct().OrderBy(t => t.Name).ToList();
        var pending = types.Where(t => !specs.Any(s => s.SourceId == mappings.GetValueOrDefault(t.Key) && DraftSorMapping.Conversion(t,s.Unit) != null)).ToList();
        if (types.Count == 0) { page.Children.Add(Label("No drawing quantities.")); return; }
        if (pending.Count > 0 || reviewAll)
        {
            var controls = new List<(DraftSorType Type, ComboBox Box)>();
            foreach (var type in reviewAll ? types : pending)
            {
                var choices = specs.Where(s => DraftSorMapping.Conversion(type,s.Unit) != null).ToArray();
                var box = new ComboBox { Header = type.Name, ItemsSource = choices, DisplayMemberPath = nameof(ProjectSpecification.Code),
                    SelectedItem = choices.FirstOrDefault(s => s.SourceId == mappings.GetValueOrDefault(type.Key)), IsEnabled = !readOnly };
                AutomationProperties.SetName(box,type.Name);
                page.Children.Add(box);
                var detail = Label("");
                void Describe() => detail.Text = box.SelectedItem is ProjectSpecification s ? $"{s.Specification} · {s.Unit} · ₹{s.CatalogueWork!.Rate}" : "";
                box.SelectionChanged += (_,_) => Describe();
                Describe();
                page.Children.Add(detail);
                controls.Add((type,box));
            }
            if (!readOnly) SetFormActions(Action("Save mappings", () =>
            {
                foreach (var (type, box) in controls)
                    if (box.SelectedItem is ProjectSpecification spec) mappings[type.Key] = spec.SourceId;
                project = workbook.Save(file,owner with { Details = owner.Details with { Profile = profile with { DraftSorMappings = mappings } } });
                ShowDraftBoq();
                return Task.CompletedTask;
            },true));
            return;
        }
        var draft = DraftSorMapping.Build(profile, measures);
        var resources = specs.Select(s => s.CatalogueWork!).ToArray();
        var priced = EstimatePricing.Calculate(draft,resources);
        page.Children.Add(PricingTable(priced));
        page.Children.Add(Actions(Action("Review saved mappings", () => { ShowDraftBoq(true); return Task.CompletedTask; }),
            Action("Export priced BOQ…", async () =>
            {
                var output = await PickSave(".xlsx", ReportLabel(".xlsx"), Coded(owner.Details.Name + " - Priced BOQ"));
                if (output is null) return;
                var context = new EstimateExport.ReportContext(owner.Details,new("Priced BOQ",EstimateType.Detailed,""),draft,
                    RateBasis:EstimateExport.RateBasisOf(draft,resources));
                EstimateExport.Write(output,"Priced bill of quantities","Draft",priced,true,context);
                Exported(output);
            })));
    }
}
