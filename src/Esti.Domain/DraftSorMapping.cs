using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Esti.Domain;

/// <summary>One reusable drawing type and the measured rows from the linked drawing estimates.</summary>
public sealed record DraftSorType(string Key, string Name, string Template, decimal? OpeningArea, decimal? WallThickness);

public sealed record DraftSorMeasure(DraftSorType Type, string Drawing, MeasurementRow Row, decimal Quantity);

public static class DraftSorMapping
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static DraftSorType Identify(string mark, string template, string notes, DrawingStandards standards)
    {
        string name = mark;
        object? definition = null;
        decimal? opening = null, thickness = null;
        var counted = notes.Contains("counted from the drawing", StringComparison.Ordinal);
        var parts = mark.Split(' ');
        if (counted && template == "weight" && mark.StartsWith("Steel ",StringComparison.Ordinal) && notes.Contains("BBS1|",StringComparison.Ordinal))
        {
            var run = SteelRun.Drawing("", notes).Single();
            name = $"Steel {run.Grade} D{run.Diameter.ToString(Invariant)}";
        }
        else if (counted && template == "area" && mark.StartsWith("Floor area ", StringComparison.Ordinal))
            name = "Floor area";
        else if (counted && parts is ["Stair", _, "concrete" or "formwork" or "shuttering" or "reinforcement"])
            name = "Stair " + (parts[2] == "shuttering" ? "formwork" : parts[2]);
        else if (counted && template == "count" && parts.Length >= 5 && parts[0] is "Door" or "Window" && parts[3] == "x")
        {
            var type = standards.Types.GetValueOrDefault(parts[0].ToLowerInvariant())?.FirstOrDefault(t => t.Code == parts[1]);
            definition = type;
            opening = Metres(parts[2], "mm") * Metres(parts[4], "mm");
        }
        else if (counted && template == "area" && parts.Length > 3 && parts[0] == "Wall")
        {
            definition = standards.Walls.FirstOrDefault(t => t.Code == parts[1]);
            var at = Array.IndexOf(parts, "thick");
            var units = Regex.Match(notes, @"Drawing units (mm|cm|m|ft|in);");
            if (at > 0 && units.Success) thickness = Metres(parts[at - 1], units.Groups[1].Value);
        }
        var material = definition switch { StandardType t => t.Spec, StandardWall w => w.Spec, _ => null };
        var specification = standards.Specifications.FirstOrDefault(s => s.Code == material);
        // Rates are kept under the earlier word for formwork, so that those already mapped stay.
        var saved = name.Replace("formwork", "shuttering", StringComparison.Ordinal);
        var key = JsonSerializer.Serialize(new { name = saved, template, definition, specification, opening, thickness });
        return new(key, name, template, opening, thickness);
    }

    private static decimal? Metres(string text, string unit)
    {
        if (text.EndsWith('"') && text.Split("'-") is [var feet, var inches] &&
            decimal.TryParse(feet, NumberStyles.None, Invariant, out var ft) &&
            decimal.TryParse(inches.TrimEnd('"'), NumberStyles.AllowDecimalPoint, Invariant, out var inch))
            return (12 * ft + inch) * .0254m;
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, Invariant, out var value) || value <= 0) return null;
        return unit switch { "mm" => value / 1000, "cm" => value / 100, "m" => value, _ => null };
    }

    public static (string Template, decimal Factor)? Conversion(DraftSorType type, string unit)
    {
        if (MeasurementCalculator.Compatible(unit, MeasurementTemplate.Find(type.Template))) return (type.Template, 1);
        if (type.OpeningArea is > 0 && MeasurementCalculator.Compatible(unit, MeasurementTemplate.Find("area")))
            return ("area", type.OpeningArea.Value);
        if (type.WallThickness is > 0 && MeasurementCalculator.Compatible(unit, MeasurementTemplate.Find("volume")))
            return ("volume", type.WallThickness.Value);
        return null;
    }

    public static IReadOnlyList<DraftSorMeasure> Measures(DraftEstimate source, string drawing, DrawingStandards standards)
    {
        var measures = new List<DraftSorMeasure>();
        foreach (var item in source.Items)
        {
            var sheet = MeasurementCalculator.Calculate(item);
            foreach (var row in item.Rows.Where(r => r.Notes.Contains(" · Geometry SHA-256 ", StringComparison.Ordinal)))
            {
                var quantity = sheet.Rows[row.Id].Quantity ?? throw new InvalidOperationException($"Incomplete drawing quantity for {row.Description}.");
                measures.Add(new(Identify(row.Description, item.Template, row.Notes, standards), drawing, row, quantity));
            }
        }
        return measures;
    }

    public static DraftEstimate Build(ProjectProfile profile, IReadOnlyList<DraftSorMeasure> measures)
    {
        if (profile.SpecificationsFrozenAt is null) throw new InvalidOperationException("Freeze the project specifications first.");
        var specs = profile.EstimatableSpecifications().ToDictionary(s => s.SourceId);
        var bySpec = new Dictionary<string, List<MeasurementRow>>();
        var templates = new Dictionary<string, string>();
        foreach (var m in measures)
        {
            var source = profile.DraftSorMappings?.GetValueOrDefault(m.Type.Key);
            if (source is null || !specs.TryGetValue(source, out var spec) || spec.CatalogueWork?.Rate is not { Length: > 0 }
                || Conversion(m.Type, spec.Unit) is not { } conversion)
                throw new InvalidOperationException($"Review the frozen SOR mapping for {m.Type.Name}.");
            var template = MeasurementTemplate.ForRateUnit(spec.Unit)[0].Key;
            var quantity = (m.Quantity * conversion.Factor).ToString(Invariant);
            if (!bySpec.TryGetValue(source, out var rows)) bySpec[source] = rows = [];
            var sections = SteelRun.Drawing(m.Drawing,m.Row.Notes).Select(r=> $"{r.Mark} {r.Section} {r.Count} x D{r.Diameter} {r.Grade} cut {r.LengthMm} mm").ToArray();
            var description = sections.Length == 0 ? m.Row.Description : m.Row.Description + " / " + string.Join(", ", sections);
            rows.Add(new(m.Row.Id, description, false, template == "count" ? quantity : "1",
                template == "count" ? "" : quantity, "", "", "",
                $"{m.Drawing} · {m.Quantity} × {conversion.Factor} · {m.Row.Notes}"));
            templates[source] = template;
        }
        return new(0, bySpec.Select(group =>
        {
            var spec = specs[group.Key];
            var work = spec.CatalogueWork!;
            return new DraftItem(work.Id, "", spec.Category, spec.Specification, templates[group.Key], work.Id, work.Version, group.Value);
        }).ToArray());
    }
}
