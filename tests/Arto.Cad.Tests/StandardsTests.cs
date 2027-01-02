using Xunit;

namespace Arto.Cad.Tests;

public class StandardsTests
{
    private static Session Run(params string[] lines)
    {
        var session = new Session(Drawing.New());
        var (ok, output) = session.Script(lines);
        Assert.True(ok, string.Join('\n', output));
        return session;
    }

    [Fact]
    public void Doors_and_columns_are_drawn_to_the_projects_types_and_follow_them()
    {
        var s = Run("WALL 0,0 6000,0", "DOOR W 1000 1000,0 700,800", "DOOR D2 3000,0 2700,800", "COLUMN C2 0,2000 ");
        var doors = s.Drawing.Entities.OfType<InsertEntity>().ToList();
        Assert.Equal("D2", doors[1].Code);
        Assert.StartsWith("DOOR_750_", doors[1].Block);
        // The odd size had taken D1, which now means 900.
        Assert.NotEqual("D1", doors[0].Code);
        Assert.Equal("C2", s.Drawing.Entities.OfType<PolyEntity>().Single().TypeCode);

        s.Script(["STANDARDS Door D2 Swing 800 2100", "STANDARDS Column C2 300 300"]);
        Assert.StartsWith("DOOR_800_", s.Drawing.Entities.OfType<InsertEntity>().Single(i => i.Code == "D2").Block);
        var column = s.Drawing.Entities.OfType<PolyEntity>().Single();
        Assert.Equal(300, column.Vertices[0].P.DistanceTo(column.Vertices[1].P), 6);
    }

    [Fact]
    public void Standards_and_specifications_stay_with_the_drawing_when_saved()
    {
        var s = Run("STANDARDS Door D7 Sliding 1650 2250", "STANDARDS Height slab 175", "WALLTYPE W9 Stone 300 15 3200",
            "SPEC FL1 Vitrified tile of a long name, laid with a three millimetre joint");
        s.Change(d => { d.Info["arto.file"] = "House.artodb"; d.Changed(); });
        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(s.Drawing))).Drawing;
        Assert.Equal(s.Drawing.Info.OrderBy(i => i.Key), read.Info.OrderBy(i => i.Key));
    }

    [Fact]
    public void A_drawing_finds_the_database_of_its_folder()
    {
        var folder = Directory.CreateTempSubdirectory("arto-cad-").FullName;
        try
        {
            var drawing = Path.Combine(folder, "Ground.dxf");
            Assert.Null(ProjectFile.Beside(drawing, ""));
            var file = Path.Combine(folder, "House.artodb");
            File.WriteAllText(file, "{}");
            Assert.Equal(file, ProjectFile.Beside(drawing, ""));
            Assert.Equal("House.artodb", ProjectFile.Remember(drawing, file));
            Assert.Null(ProjectFile.Beside(null, "House.artodb"));
            File.WriteAllText(Path.Combine(folder, "Other.artodb"), "{}");
            Assert.Null(ProjectFile.Beside(drawing, ""));
            Assert.Equal(file, ProjectFile.Beside(drawing, "House.artodb"));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void A_project_file_carries_the_standards_to_another_drawing()
    {
        var source = Run("STANDARDS Window W5 Casement 1500 1350 750", "STANDARDS Height lintel 2250", "PROJECT project.name Lake House");
        var target = Run("WALL 0,0 6000,0");
        ProjectFile.Apply(target.Drawing, ProjectFile.Read(ProjectFile.Write(source.Drawing)));
        Assert.Equal("Lake House", Project.Get(target.Drawing, "project.name"));
        Assert.Equal(2250, Standards.Height(target.Drawing, "lintel"));
        Assert.Equal(750, Standards.Find(target.Drawing, Standards.Window, "W5")!.Sill);
        Assert.True(target.Script(["WINDOW W5 3000,0"]).Ok);
        Assert.StartsWith("WINDOW_1500_", target.Drawing.Entities.OfType<InsertEntity>().Single().Block);
        var read = Dxf.Read(System.Text.Encoding.UTF8.GetBytes(Dxf.Write(target.Drawing))).Drawing;
        Assert.Equal("W5", read.Entities.OfType<InsertEntity>().Single().Code);
        Assert.Throws<InvalidDataException>(() => ProjectFile.Read("{}"));
    }
}
