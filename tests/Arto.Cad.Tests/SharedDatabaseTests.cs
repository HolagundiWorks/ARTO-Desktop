using Xunit;

namespace Arto.Cad.Tests;

public class SharedDatabaseTests
{
    private static Dictionary<string, string> Read(string file)
    {
        using var db = SharedDatabase.Connect(file);
        using var transaction = db.BeginTransaction();
        return SharedDatabase.Read(db, transaction);
    }

    private static void Put(string file, string id, string? payload)
    {
        using var db = SharedDatabase.Connect(file);
        using var transaction = db.BeginTransaction();
        SharedDatabase.Put(db, transaction, id, payload);
        transaction.Commit();
    }

    [Fact]
    public void Structural_quantities_update_in_place_when_a_floor_opening_changes()
    {
        var session = new Session(Drawing.New());
        Assert.True(session.Script(["SLAB Thickness 150 0,0 4000,3000", "STAIR 0,-9000 1,-9000"]).Ok);
        var folder = Directory.CreateTempSubdirectory("arto-structure-").FullName;
        try
        {
            var file = Path.Combine(folder, "House.artodb");
            SharedDatabase.Create(file);
            var sync = new SharedSync(file);
            Dictionary<string, decimal> Publish()
            {
                sync.Sync(session.Drawing, "House.dxf", session.Change);
                var sheet = Read(file).Single(pair => pair.Key.StartsWith("takeoff/", StringComparison.Ordinal));
                using var data = System.Text.Json.JsonDocument.Parse(sheet.Value);
                return data.RootElement.GetProperty("rows").EnumerateArray().ToDictionary(
                    r => r.GetProperty("mark").GetString()!, r => r.GetProperty("quantity").GetDecimal());
            }
            var before = Publish();
            var stale = new SharedSync(file);
            var old = new Session(session.Drawing.Snapshot());
            stale.Sync(old.Drawing, "House.dxf", old.Change);
            Assert.Equal(12m, before["Slabs formwork"]);
            Assert.Equal(1.8m, before["Slabs concrete"]);
            Assert.True(before["Stair ST1 reinforcement"] > 0);
            Assert.True(session.Script(["FLOOROPENING 200,200 1200,1200"]).Ok);
            var after = Publish();
            Assert.Throws<InvalidOperationException>(() => stale.Sync(old.Drawing, "House.dxf", old.Change));
            Assert.Equal(11m, after["Slabs formwork"]);
            Assert.Equal(1.65m, after["Slabs concrete"]);
            Assert.Equal(before["Stair ST1 reinforcement"], after["Stair ST1 reinforcement"]);
            var revision = SharedDatabase.Revision(file);
            Publish();
            Assert.Equal(revision, SharedDatabase.Revision(file));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void A_drawing_and_its_database_take_each_others_changes()
    {
        var folder = Directory.CreateTempSubdirectory("arto-db-").FullName;
        try
        {
            var file = Path.Combine(folder, "House.artodb");
            SharedDatabase.Create(file);
            var s = new Session(Drawing.New());
            Assert.True(s.Script(["STANDARDS Door D7 Sliding 1650 2250", "SPEC FL1 Tile", "RECTANG 0,0 4000,3000"]).Ok);
            Assert.True(s.Script([$"TAKEOFF Area Flooring  #{s.Drawing.Entities[0].Id}"]).Ok);
            var sync = new SharedSync(file);
            bool Sync() => sync.Sync(s.Drawing, "plan.dxf", s.Change);

            Assert.False(Sync());
            var rows = Read(file);
            Assert.Contains("type/door/D7", rows.Keys);
            Assert.Contains("spec/FL1", rows.Keys);
            Assert.Contains("\"quantity\":12", rows.Single(r => r.Key.StartsWith("takeoff/", StringComparison.Ordinal)).Value);
            var revision = SharedDatabase.Revision(file);
            Assert.False(Sync());
            Assert.Equal(revision, SharedDatabase.Revision(file));

            // The other application changes a client and a type and takes a specification away.
            Put(file, "project/client.name", "\"A client\"");
            Put(file, "type/door/D7", """{"code":"D7","kind":"Sliding","width":1800,"height":2250,"sill":0,"spec":""}""");
            Put(file, "spec/FL1", null);
            Assert.True(Sync());
            Assert.Equal("A client", Project.Get(s.Drawing, "client.name"));
            Assert.Equal(1800, Standards.Find(s.Drawing, Standards.Door, "D7")!.Width);
            Assert.Null(Specifications.Find(s.Drawing, "FL1"));

            // And the drawing's own change goes out.
            Assert.True(s.Script(["SPEC WL1 Paint"]).Ok);
            Assert.False(Sync());
            Assert.Contains("spec/WL1", Read(file).Keys);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void A_drawing_takes_the_levels_its_project_declares_and_never_adds_its_own()
    {
        var folder = Directory.CreateTempSubdirectory("arto-db-").FullName;
        try
        {
            var file = Path.Combine(folder, "House.artodb");
            SharedDatabase.Create(file);
            var s = new Session(Drawing.New());
            var sync = new SharedSync(file, projectLevels: true);
            bool Sync() => sync.Sync(s.Drawing, "plan.dxf", s.Apply);
            string[] Floors() => [.. s.Drawing.Levels.Where(l => Levels.IsFloor(l.Name)).OrderBy(l => l.Elevation).Select(l => $"{l.Name} {l.Elevation}")];

            // A project with no levels yet takes the ones already drawn.
            Assert.True(s.Script(["LEVEL New Ground 0", "LEVEL New First 3000", "LEVEL New Roof 6000", "LEVEL Set First",
                "WALL T 230 0,0 6000,0", "LEVEL Set Ground"]).Ok);
            Assert.False(Sync());
            Assert.Contains("level/First", Read(file).Keys);

            // From then on the project's levels are the levels: changed, added and removed.
            Put(file, "level/First", """{"name":"First","elevation":3.3}""");
            Put(file, "level/Second", """{"name":"Second","elevation":6.6}""");
            Put(file, "level/Roof", null);
            Assert.True(Sync());
            Assert.Equal(["Ground 0", "First 3300", "Second 6600"], Floors());
            Assert.DoesNotContain("level/Roof", Read(file).Keys);

            // What is drawn on a removed level stays in the drawing, and the level does not return to the project.
            Put(file, "level/First", null);
            Sync();
            Sync();
            Assert.Contains("First 3300", Floors());
            Assert.NotEmpty(s.Drawing.Entities.OfType<WallEntity>());
            Assert.DoesNotContain("level/First", Read(file).Keys);

            s.LevelsFrom = "Building and levels";
            Assert.False(s.Script(["LEVEL New Third 9900"]).Ok);
            Assert.False(s.Script(["LEVEL Height Second 7000"]).Ok);
            Assert.True(s.Script(["LEVEL Set Second"]).Ok);
        }
        finally { Directory.Delete(folder, true); }
    }
}
