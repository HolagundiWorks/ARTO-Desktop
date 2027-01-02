using Xunit;

namespace Arto.Cad.Tests;

public class PlainWordsTests
{
    [Theory]
    [InlineData("- **Window type:** sliding, from `W1`.", "• Window type: sliding, from W1.")]
    [InlineData("## Done\n\n\n\nThe room is **4000 × 3000**.", "Done\n\nThe room is 4000 × 3000.")]
    [InlineData("| Room | Area |\n|---|---:|\n| Study | 12 |", "| Room | Area |\n| Study | 12 |")]
    [InlineData("```\nWALL T 230 0,0\n```", "WALL T 230 0,0")]
    [InlineData("See [the guide](https://example.com/a).", "See the guide (https://example.com/a).")]
    [InlineData("1. First\n  * Second", "1. First\n  • Second")]
    // What only looks like a mark stays.
    [InlineData("3 * 4 * 2 = 24 on DOOR_900_230, #12 at -115,0", "3 * 4 * 2 = 24 on DOOR_900_230, #12 at -115,0")]
    [InlineData("#12 is a wall\n-115 mm", "#12 is a wall\n-115 mm")]
    [InlineData("", "")]
    public void The_marks_of_markdown_are_taken_out(string written, string shown) => Assert.Equal(shown, PlainWords.Of(written));
}
