using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Arto.Cad;

/// <summary>Schedules as a spreadsheet: an Excel workbook with a sheet for each, or one as comma separated text.</summary>
public static class Workbook
{
    // A code such as 01 stays writing; only a plain number is one.
    private static bool Numeric(string text) => text.Length is > 0 and <= 15 && double.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)
        && double.IsFinite(n) && !(text.Length > 1 && text[0] == '0' && text[1] != '.');

    private static string Escaped(string text) =>
        System.Security.SecurityElement.Escape(new string(text.Where(c => c >= ' ' || c is '\n' or '\t').ToArray())) ?? "";

    private static string Letter(int column) => column < 26 ? ((char)('A' + column)).ToString() : Letter(column / 26 - 1) + Letter(column % 26);

    private static string Sheet(Schedule schedule)
    {
        var xml = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><cols>""");
        for (var c = 0; c < schedule.Columns.Count; c++)
        {
            var width = Math.Clamp(schedule.Rows.Select(r => r[c].Length).Append(schedule.Columns[c].Length).Max() + 3, 8, 60);
            xml.Append(CultureInfo.InvariantCulture, $"<col min=\"{c + 1}\" max=\"{c + 1}\" width=\"{width}\" customWidth=\"1\"/>");
        }
        xml.Append("</cols><sheetData>");
        var row = 0;
        void Row(IReadOnlyList<string> cells, int style)
        {
            row++;
            xml.Append(CultureInfo.InvariantCulture, $"<row r=\"{row}\">");
            for (var c = 0; c < cells.Count; c++)
            {
                if (cells[c].Length == 0) continue;
                var at = Letter(c) + row.ToString(CultureInfo.InvariantCulture);
                xml.Append(style == 0 && Numeric(cells[c]) ? $"<c r=\"{at}\"><v>{cells[c]}</v></c>"
                    : $"<c r=\"{at}\" t=\"inlineStr\" s=\"{style}\"><is><t xml:space=\"preserve\">{Escaped(cells[c])}</t></is></c>");
            }
            xml.Append("</row>");
        }
        Row([schedule.Title], 1);
        Row(schedule.Columns, 1);
        foreach (var line in schedule.Rows) Row(line, 0);
        return xml.Append("</sheetData></worksheet>").ToString();
    }

    public static void Write(Stream to, IReadOnlyList<Schedule> schedules)
    {
        if (schedules.Count == 0) throw new InvalidOperationException("There is no schedule to export.");
        // A sheet's name has at most 31 characters, none of []:*?/\, and is not used twice.
        var names = new List<string>();
        foreach (var schedule in schedules)
        {
            var stem = new string(schedule.Title.Where(c => !"[]:*?/\\'".Contains(c)).Take(28).ToArray());
            var name = stem;
            for (var i = 2; names.Contains(name, StringComparer.OrdinalIgnoreCase); i++) name = $"{stem} {i}";
            names.Add(name);
        }
        using var zip = new ZipArchive(to, ZipArchiveMode.Create, true);
        void Part(string path, string text)
        {
            using var part = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
            part.Write(text);
        }
        const string head = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""";
        const string kinds = "application/vnd.openxmlformats-officedocument.spreadsheetml.", rels = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var numbers = Enumerable.Range(1, schedules.Count).ToList();
        Part("[Content_Types].xml", $"{head}<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
            + $"<Override PartName=\"/xl/workbook.xml\" ContentType=\"{kinds}sheet.main+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"{kinds}styles+xml\"/>"
            + string.Concat(numbers.Select(n => $"<Override PartName=\"/xl/worksheets/sheet{n}.xml\" ContentType=\"{kinds}worksheet+xml\"/>")) + "</Types>");
        Part("_rels/.rels", $"{head}<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{rels}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        Part("xl/workbook.xml", $"{head}<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"{rels}\"><sheets>"
            + string.Concat(numbers.Select(n => $"<sheet name=\"{Escaped(names[n - 1])}\" sheetId=\"{n}\" r:id=\"rId{n}\"/>")) + "</sheets></workbook>");
        Part("xl/_rels/workbook.xml.rels", $"{head}<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + string.Concat(numbers.Select(n => $"<Relationship Id=\"rId{n}\" Type=\"{rels}/worksheet\" Target=\"worksheets/sheet{n}.xml\"/>"))
            + $"<Relationship Id=\"rId{numbers.Count + 1}\" Type=\"{rels}/styles\" Target=\"styles.xml\"/></Relationships>");
        Part("xl/styles.xml", $"{head}<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><fonts count=\"2\"><font><sz val=\"10\"/><name val=\"Noto Sans\"/></font><font><b/><sz val=\"10\"/><name val=\"Noto Sans\"/></font></fonts>"
            + "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills><borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs>"
            + "<cellXfs count=\"2\"><xf fontId=\"0\" applyFont=\"1\"/><xf fontId=\"1\" applyFont=\"1\"/></cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>");
        for (var i = 0; i < schedules.Count; i++) Part($"xl/worksheets/sheet{i + 1}.xml", Sheet(schedules[i]));
    }

    /// <summary>One schedule as comma separated text. A cell that a spreadsheet would run as a formula is kept as writing.</summary>
    public static string Csv(Schedule schedule)
    {
        static string Cell(string text)
        {
            if (text.Length > 0 && "=+-@".Contains(text[0]) && !Numeric(text)) text = "'" + text;
            return text.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
        }
        return string.Join("\r\n", schedule.Rows.Prepend(schedule.Columns).Select(r => string.Join(',', r.Select(Cell)))) + "\r\n";
    }

    /// <summary>Writes the schedules named, or every one that has something in it, to a file of the kind its name says.</summary>
    public static void Save(Drawing drawing, string names, string path)
    {
        var chosen = names is "" or "All" ? Schedules.Names.Select(n => Schedules.Of(drawing, n)).Where(s => s.Rows.Count > 0).ToList() : [Schedules.Of(drawing, names)];
        if (path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            if (chosen.Count != 1) throw new InvalidOperationException("A CSV file holds one schedule. Choose one, or save as an Excel workbook.");
            // The mark at the start tells Excel that it is UTF-8.
            File.WriteAllText(path, Csv(chosen[0]), new UTF8Encoding(true));
            return;
        }
        using var held = new MemoryStream();
        Write(held, chosen);
        File.WriteAllBytes(path, held.ToArray());
    }
}
