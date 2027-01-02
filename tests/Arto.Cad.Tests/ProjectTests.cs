using System.Text;
using Xunit;

namespace Arto.Cad.Tests;

public sealed class ProjectTests
{
    private static Session Filled()
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(["LINE 0,0 9000,6000 ", "PROJECT project.name Lake View House",
            "PROJECT client.name Asha Rao", "PROJECT firm.name Sample Architects | Studio",
            "PROJECT project.location " + string.Join(' ', Enumerable.Repeat("Plot 12, Main Road,", 8))]);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    [Fact]
    public void Details_are_kept_in_the_drawing_file_and_undone()
    {
        var session = Filled();
        Assert.Equal("Sample Architects   Studio", Project.Get(session.Drawing, "firm.name"));
        var read = Dxf.Read(Encoding.UTF8.GetBytes(Dxf.Write(session.Drawing))).Drawing;
        Assert.Equal(session.Drawing.Info.OrderBy(i => i.Key), read.Info.OrderBy(i => i.Key));
        Assert.True(session.Undo());
        Assert.Equal("", Project.Get(session.Drawing, "project.location"));
        Assert.False(session.Script(["PROJECT colour red"]).Ok);
    }

    [Fact]
    public void Details_that_belong_to_the_project_are_not_changed_in_its_drawing()
    {
        var session = Filled();
        session.DetailsFrom = "Project details";
        foreach (var key in new[] { "project.name", "client.name", "firm.name" })
        {
            var before = Project.Get(session.Drawing, key);
            var (ok, said) = session.Script([$"PROJECT {key} Another"]);
            Assert.False(ok);
            Assert.Contains("is changed in Project details", string.Join('\n', said));
            Assert.Equal(before, Project.Get(session.Drawing, key));
        }
        Assert.True(session.Script(["PROJECT sheet.title Ground floor plan"]).Ok);
    }

    [Fact]
    public void A_logo_is_shrunk_and_plotted()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var file = Path.Combine(folder, "logo.jpg");
            using (var bitmap = new SkiaSharp.SKBitmap(1200, 300))
            {
                bitmap.Erase(SkiaSharp.SKColors.Navy);
                using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
                File.WriteAllBytes(file, data.ToArray());
            }
            var logo = Project.Logo(File.ReadAllBytes(file));
            using var read = SkiaSharp.SKBitmap.Decode(logo);
            Assert.Equal((600, 150), (read.Width, read.Height));
            var session = Filled();
            using var plain = new MemoryStream();
            using var marked = new MemoryStream();
            Plot.Pdf(session.Drawing, plain, new("A4", 0, true), null, "plan");
            Plot.Pdf(session.Drawing, marked, new("A4", 0, true), null, "plan", logo);
            Assert.True(marked.Length > plain.Length);
            File.WriteAllText(file, "not a picture");
            Assert.Throws<InvalidDataException>(() => Project.Logo(File.ReadAllBytes(file)));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void A_sheet_with_details_has_a_title_plate_on_every_paper()
    {
        var session = Filled();
        foreach (var paper in Plot.Papers.Keys)
        {
            using var sheet = new MemoryStream();
            Assert.Contains(paper, Plot.Pdf(session.Drawing, sheet, new(paper, 0, true), null, "plan"));
            Assert.True(sheet.Length > 1000);
        }
    }
}
