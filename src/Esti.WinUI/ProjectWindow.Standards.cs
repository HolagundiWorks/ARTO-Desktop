using Arto.Cad;
using Esti.Domain;
using Microsoft.UI.Xaml.Controls;

namespace Esti.WinUI;

/// <summary>The project's standard sizes, component types and specification codes, which its drawings take from here.</summary>
public sealed partial class ProjectWindow
{
    // Declared with the building's levels.
    private static readonly string[] LevelHeights = ["lintel", "slab"];

    private void ShowStandards()
    {
        if (project is not { } owner || projectPath is not { } path || SyncLink is not { } link) return;
        var standards = link.Standards ?? DrawingStandards.Empty;
        var form = new StandardsForm(new ProjectFile(ProjectFile.Kind, 1, [], [],
            standards.Heights.ToDictionary(h => h.Key, h => (double)h.Value),
            standards.Walls.Select(w => new WallType(w.Code, w.Material, (double)w.Core, (double)w.Finish, (double)w.Height, w.Spec)).ToList(),
            standards.Types.ToDictionary(t => t.Key, t => t.Value.Select(c =>
                new ComponentType(c.Code, c.Kind, (double)c.Width, (double)c.Height, (double)c.Sill, c.Spec)).ToList()),
            standards.Specifications.Select(s => new Specification(s.Code, s.Description, s.Material, s.Finish, s.Make)).ToList()),
            owner.Details.Profile.UnitSystem == ProjectProfile.Imperial, !readOnly, LevelHeights);
        var page = Show("standards", "Standard sizes and types", ProjectBreadcrumbs());
        var sizes = WorkspaceSection("Sizes and types");
        sizes.Children.Add(Label(owner.Details.Profile.UnitSystem == ProjectProfile.Imperial ? "Sizes in feet and inches."
            : "Sizes in millimetres."));
        sizes.Children.Add(Label("The project's drawings use these. Lintel height and slab thickness are in Building and levels."));
        sizes.Children.Add(form.Sizes);
        var codes = WorkspaceSection("Specification codes");
        codes.Children.Add(form.Specifications);
        page.Children.Add(WorkspaceTabs("Standard sizes and specifications", ("Sizes and types", SectionLayout(sizes)), ("Specification codes", SectionLayout(codes))));
        if (readOnly) return;

        var before = form.Typed;
        hasPendingEdit = () => form.Typed != before;
        SaveEditor = () =>
        {
            var read = form.Read();
            var held = new Dictionary<string, decimal>(standards.Heights);
            foreach (var (key, value) in read.Heights) held[key] = (decimal)value;
            var taken = new DrawingStandards(held,
                read.Walls.Select(w => new StandardWall(w.Code, w.Material, (decimal)w.Core, (decimal)w.Finish, (decimal)w.Height, w.Spec)).ToList(),
                read.Types.ToDictionary(t => t.Key, t => (IReadOnlyList<StandardType>)t.Value.Select(c =>
                    new StandardType(c.Code, c.Kind, (decimal)c.Width, (decimal)c.Height, (decimal)c.Sill, c.Spec)).ToList()),
                (read.Specifications ?? []).Select(s => new CodeSpecification(s.Code, s.Description, s.Material, s.Finish, s.Make)).ToList()).Validated();
            project = workbook.Save(path, owner with { Details = owner.Details with { Profile = owner.Details.Profile with
                { Sync = link with { Standards = taken } } } });
            hasPendingEdit = null;
            KeepInStep(false);
            ShowStandards();
            ReportStatus("Standard sizes and types saved.");
            return Task.CompletedTask;
        };
        SetFormActions(Action("Cancel", async () => { if (await CanLeave()) ShowStandards(); }), Action("Save", SaveEditor, true));
    }
}
