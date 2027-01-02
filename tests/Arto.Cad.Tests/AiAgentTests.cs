using System.Text.Json;
using Xunit;

namespace Arto.Cad.Tests;

public class AiAgentTests
{
    private const string Program = @"C:\Users\O'Brien\ARTO Draft\ArtoDraft.exe";

    [Fact]
    public void Every_agent_is_known_again_by_its_settings()
    {
        Assert.Equal(["Claude", "Codex (ChatGPT)", "Gemini"], AiAgents.All.Select(a => a.Name));
        Assert.All(AiAgents.All, a => Assert.Same(a, AiAgents.Known(a.Command, a.Arguments.ToList())));
        Assert.Null(AiAgents.Known("claude", ["-p"]));
        // A .cmd file, which codex and gemini are on Windows, loses these.
        Assert.All(AiAgents.All.SelectMany(a => a.Arguments), a => Assert.DoesNotContain('"', a));
    }

    [Fact]
    public void Each_setup_names_the_program_and_can_be_read()
    {
        static string Command(string json) => JsonDocument.Parse(json).RootElement
            .GetProperty("mcpServers").GetProperty("artodraft").GetProperty("command").GetString()!;
        Assert.All(AiAgents.Files(Program).Values, text => Assert.Equal(Program, Command(text)));
        foreach (var client in AiAgents.Clients)
        {
            var text = client.Text(Program);
            Assert.Contains("--mcp", text);
            if (text.StartsWith('{')) Assert.Equal(Program, Command(text));
            else Assert.Contains(Program, text);
        }
    }

    [Fact]
    public void Gemini_is_left_only_the_drawing_tools()
    {
        var settings = JsonDocument.Parse(AiAgents.Files(Program)[Path.Combine(".gemini", "settings.json")]).RootElement;
        Assert.Equal(["mcp_artodraft_*"], settings.GetProperty("tools").GetProperty("core").EnumerateArray().Select(t => t.GetString()));
    }
}
