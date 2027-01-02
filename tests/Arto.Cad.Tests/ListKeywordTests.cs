using Xunit;

namespace Arto.Cad.Tests;

public class ListKeywordTests
{
    [Theory]
    [InlineData("LIBRARY ? ")]
    [InlineData("PROJECT ?")]
    public void A_question_mark_lists_the_names(string line)
    {
        var session = new Session(Drawing.New());
        var (ok, lines) = session.Script([line]);
        var output = string.Join("\n", lines);
        Assert.True(ok, output);
        Assert.DoesNotContain("There is no", output);
        Assert.Contains(line.StartsWith("LIBRARY", StringComparison.Ordinal) ? "Sofa" : "project.name", output, StringComparison.OrdinalIgnoreCase);
    }
}
