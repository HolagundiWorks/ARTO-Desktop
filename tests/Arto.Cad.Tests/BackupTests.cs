using Xunit;

namespace Arto.Cad.Tests;

public class BackupTests
{
    [Fact]
    public void Each_save_keeps_the_earlier_drawing_and_only_the_newest_five()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var drawing = Path.Combine(folder, "plan.dxf");
            var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Backup.Keep(drawing, start);
            Assert.False(Directory.Exists(Backup.Folder(drawing)));

            for (var version = 0; version < 8; version++)
            {
                File.WriteAllText(drawing, $"version {version}");
                Backup.Keep(drawing, start.AddMinutes(version));
                // A save that changes nothing adds nothing.
                Backup.Keep(drawing, start.AddMinutes(version).AddSeconds(30));
            }
            var other = Path.Combine(Backup.Folder(drawing), "plan notes.dxf");
            File.WriteAllText(other, "mine");
            var kept = Directory.GetFiles(Backup.Folder(drawing)).Where(f => f != other).Order().Select(File.ReadAllText).ToList();
            Assert.Equal(["version 3", "version 4", "version 5", "version 6", "version 7"], kept);

            File.WriteAllText(drawing, "much later");
            Backup.Keep(drawing, start.AddDays(200));
            Assert.Equal(2, Directory.GetFiles(Backup.Folder(drawing)).Length);
            Assert.True(File.Exists(other));
        }
        finally { Directory.Delete(folder, true); }
    }
}
