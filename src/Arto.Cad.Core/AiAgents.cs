using System.Text.Json;

namespace Arto.Cad;

/// <summary>A command-line AI that the command bar can hand a sentence to.</summary>
/// <param name="Arguments">
/// {mcpConfig} stands for the file that points the agent at this drawing, {program} for ARTO Draft itself. The request
/// goes to its standard input, so that no words of the user's are part of a command line.
/// </param>
public sealed record AiAgent(string Name, string Command, IReadOnlyList<string> Arguments, string Install);

/// <summary>Another AI app that can work on the open drawing, and what to give it.</summary>
/// <param name="Where">The file or the place its text goes.</param>
public sealed record AiClient(string Name, string Where, Func<string, string> Text, bool InFile = true);

/// <summary>
/// The AIs that ARTO Draft knows how to start and how to be reached by. Each one started here gets the drawing's tools
/// and none of its own that read files or run programs.
/// </summary>
public static class AiAgents
{
    public static readonly IReadOnlyList<AiAgent> All =
    [
        // Claude Code in print mode, with its own tools off and only the drawing's tools allowed.
        new("Claude", "claude",
            ["-p", "--strict-mcp-config", "--mcp-config", "{mcpConfig}", "--tools", "", "--allowedTools", "mcp__artodraft"],
            "Claude Code (https://claude.com/claude-code) or the Claude desktop app"),
        // Single quotes, because codex is started through a .cmd file, which does not keep double ones.
        new("Codex (ChatGPT)", "codex",
            ["exec", "--skip-git-repo-check", "--ephemeral", "--ignore-user-config", "--color", "never", "-s", "read-only",
                "--web-search", "disabled", "--disable", "shell_tool", "--disable", "unified_exec", "--disable", "view_image", "--disable", "apps", "--disable", "plugins", "--no-subagents",
                "-c", "mcp_servers.artodraft.command='''{program}'''", "-c", "mcp_servers.artodraft.args=['--mcp']",
                "-c", "mcp_servers.artodraft.default_tools_approval_mode='approve'", "-"],
            "Codex CLI (npm install -g @openai/codex), signed in with codex login"),
        // Its drawing tools and the ban on its own are in the settings file written beside mcp.json.
        new("Gemini", "gemini",
            ["--allowed-mcp-server-names", "artodraft", "-e", "none", "-p", "Do what the request above asks."],
            "Gemini CLI (npm install -g @google/gemini-cli), signed in by running gemini once")
    ];

    /// <summary>The known agent that these settings start, or null for one the user set up.</summary>
    public static AiAgent? Known(string command, IReadOnlyList<string> arguments) =>
        All.FirstOrDefault(a => a.Command == command && a.Arguments.SequenceEqual(arguments));

    /// <summary>The files an agent finds in the folder it is started in, by path within it.</summary>
    public static IReadOnlyDictionary<string, string> Files(string program) => new Dictionary<string, string>
    {
        ["mcp.json"] = Servers(program),
        [Path.Combine(".gemini", "settings.json")] = Json(new
        {
            mcpServers = new { artodraft = new { command = program, args = Bridge, trust = true } },
            // With this list Gemini offers no tool of its own: none that reads files, searches the web or runs programs.
            tools = new { core = new[] { "mcp_artodraft_*" } }
        })
    };

    /// <summary>Set for the agent only. Gemini reads no settings in a folder that it has not been told to trust.</summary>
    public static readonly IReadOnlyDictionary<string, string> Environment =
        new Dictionary<string, string> { ["GEMINI_CLI_TRUST_WORKSPACE"] = "true" };

    private static readonly string[] Bridge = ["--mcp"];

    private static string Json(object value) => JsonSerializer.Serialize(value,
        new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private static string Servers(string program) =>
        Json(new { mcpServers = new { artodraft = new { command = program, args = Bridge } } });

    private static string Toml(string program) =>
        $"[mcp_servers.artodraft]\ncommand = '''{program}'''\nargs = [\"--mcp\"]\n";

    public static readonly IReadOnlyList<AiClient> Clients =
    [
        new("Claude desktop app", "Settings, Developer, Edit Config (claude_desktop_config.json)", Servers),
        new("Claude Code", "Run in a terminal", p => $"claude mcp add --scope user artodraft -- \"{p}\" --mcp", InFile: false),
        new("ChatGPT desktop app and Codex", @"%USERPROFILE%\.codex\config.toml", Toml),
        new("Gemini CLI", @"%USERPROFILE%\.gemini\settings.json", Servers),
        new("Cursor", @"%USERPROFILE%\.cursor\mcp.json", Servers),
        new("GitHub Copilot in VS Code", @"%USERPROFILE%\.copilot\mcp-config.json",
            p => Json(new { mcpServers = new { artodraft = new { type = "stdio", command = p, args = Bridge, tools = new[] { "*" } } } })),
        new("Kiro", @"%USERPROFILE%\.kiro\settings\mcp.json", Servers),
        new("Windsurf", @"%USERPROFILE%\.codeium\windsurf\mcp_config.json", Servers),
        new("LM Studio (models on this PC)", "Program, Install, Edit mcp.json", Servers),
        new("Another MCP client", "Its settings for a local (stdio) MCP server", Servers)
    ];
}
