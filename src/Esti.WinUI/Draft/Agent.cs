using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;

namespace Arto.Cad;

/// <param name="Command">The agent's command-line program.</param>
/// <param name="Arguments">As for <see cref="AiAgent"/>: {mcpConfig} and {program} are filled in.</param>
public sealed record AgentSettings(bool Enabled, string Command, IReadOnlyList<string> Arguments)
{
    public static readonly string Folder = Settled();

    // The app was ARTO CAD: its settings, logo, snaps and recovery copies come across once, and the old folder is left.
    private static string Settled()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var (now, before) = (Path.Combine(local, "Arto Draft"), Path.Combine(local, "Arto CAD"));
        try
        {
            if (!Directory.Exists(now) && Directory.Exists(before))
                foreach (var file in Directory.EnumerateFiles(before, "*", SearchOption.AllDirectories))
                {
                    var to = Path.Combine(now, Path.GetRelativePath(before, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    System.IO.File.Copy(file, to);
                }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        return now;
    }
    public static string File => Path.Combine(Folder, "agent.json");

    private static readonly AgentSettings Default = new(false, AiAgents.All[0].Command, AiAgents.All[0].Arguments);

    /// <summary>The agent's name, or its program for one the user set up.</summary>
    public string Name => AiAgents.Known(Command, Arguments)?.Name ?? Command;

    public static AgentSettings Load()
    {
        try
        {
            var read = System.IO.File.Exists(File) ? JsonSerializer.Deserialize<AgentSettings>(System.IO.File.ReadAllText(File)) : null;
            // The tools were allowed by the app's earlier name.
            return read is { Command: not null, Arguments: not null }
                ? read with { Arguments = read.Arguments.Select(a => a == "mcp__artocad" ? "mcp__artodraft" : a).ToArray() }
                : Default;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException) { return Default; }
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        System.IO.File.WriteAllText(File, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>The program's full path: as given, on PATH, or where Claude Code installs itself.</summary>
    public string? Resolve()
    {
        if (Path.IsPathRooted(Command)) return System.IO.File.Exists(Command) ? Command : null;
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin"));
        return folders.Where(Path.IsPathRooted)
            .SelectMany(f => new[] { ".exe", ".cmd" }.Select(x => Path.Combine(f, Command + x)))
            .FirstOrDefault(System.IO.File.Exists)
            ?? (Command == "claude" ? Bundled(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)) : null);
    }

    /// <summary>
    /// The Claude Code that the Claude desktop app keeps for itself, for a PC with no claude of its own. Its folders are
    /// the app's business and may move; then this finds nothing and the user is told to install Claude Code.
    /// </summary>
    public static string? Bundled(string localData)
    {
        var root = Path.Combine(localData, "Claude-Data");
        if (!Directory.Exists(root)) return null;
        // <install>\claude-code\<version>\<build>\claude.exe, the newest version first.
        return Directory.GetDirectories(root)
            .Select(install => Path.Combine(install, "claude-code")).Where(Directory.Exists)
            .SelectMany(Directory.GetDirectories)
            .OrderByDescending(v => Version.TryParse(Path.GetFileName(v), out var version) ? version : new Version())
            .SelectMany(Directory.GetDirectories)
            .Select(build => Path.Combine(build, "claude.exe"))
            .FirstOrDefault(System.IO.File.Exists);
    }
}

/// <summary>
/// The two ends of the AI link: a pipe on this PC, for any MCP agent to work on the open drawing, and the command-line
/// agent that the command bar hands a sentence to. Nothing listens on the network.
/// </summary>
public sealed class Agent(Mcp mcp, DispatcherQueue dispatcher)
{
    public static readonly string PipeName = $"artodraft-mcp-{Environment.UserName}";
    private Process? running;
    private readonly CancellationTokenSource shut = new();
    public bool Busy => running is not null;

    /// <summary>Serves the pipe until the window closes. False when another ARTO Draft window already serves it.</summary>
    public bool Listen()
    {
        NamedPipeServerStream first;
        try { first = Create(true); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return false; }
        _ = Accept(first);
        return true;
    }

    private static NamedPipeServerStream Create(bool first) => new(PipeName, PipeDirection.InOut, 4, PipeTransmissionMode.Byte,
        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | (first ? PipeOptions.FirstPipeInstance : PipeOptions.None));

    private async Task Accept(NamedPipeServerStream pipe)
    {
        while (true)
        {
            try { await pipe.WaitForConnectionAsync(shut.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                return;
            }
            _ = Serve(pipe);
            while (true)
            {
                if (shut.IsCancellationRequested) return;
                try { pipe = Create(false); break; }
                // All instances are taken; wait for one to close.
                catch (IOException) { await Task.Delay(1000).ConfigureAwait(false); }
            }
        }
    }

    private async Task Serve(NamedPipeServerStream pipe)
    {
        var utf8 = new UTF8Encoding(false);
        try
        {
            await using (pipe.ConfigureAwait(false))
            {
                using var reader = new StreamReader(pipe, utf8, false, 4096, leaveOpen: true);
                var writer = new StreamWriter(pipe, utf8, 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
                while (await reader.ReadLineAsync(shut.Token).ConfigureAwait(false) is { } line)
                {
                    if (line.Length > 1_000_000 || Parse(line) is not { } request) continue;
                    // The drawing belongs to the window's thread.
                    var done = new TaskCompletionSource<JsonObject?>();
                    dispatcher.TryEnqueue(() =>
                    {
                        try { done.SetResult(mcp.Handle(request)); }
                        catch (Exception exception) { done.SetException(exception); }
                    });
                    if (await done.Task.ConfigureAwait(false) is { } reply) await writer.WriteLineAsync(reply.ToJsonString()).ConfigureAwait(false);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException
            or OperationCanceledException) { }
    }

    private static JsonObject? Parse(string line)
    {
        try { return JsonNode.Parse(line) as JsonObject; }
        catch (JsonException) { return null; }
    }

    /// <summary>Hands a sentence to the agent and returns what it says when it has finished.</summary>
    public async Task<string> Ask(AgentSettings settings, string sentence, IReadOnlyList<Attachment> attached)
    {
        var program = settings.Resolve()
            ?? throw new InvalidOperationException($"\"{settings.Command}\" was not found. Install it, or type AGENT to choose another AI.");
        var work = Path.Combine(AgentSettings.Folder, "agent");
        var config = Path.Combine(work, "mcp.json");
        foreach (var (name, text) in AiAgents.Files(Environment.ProcessPath!))
        {
            var file = Path.Combine(work, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, text);
        }
        var start = new ProcessStartInfo(program)
        {
            WorkingDirectory = work, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in settings.Arguments) start.ArgumentList.Add(argument.Replace("{mcpConfig}", config).Replace("{program}", Environment.ProcessPath));
        foreach (var (name, value) in AiAgents.Environment) start.Environment[name] = value;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("The agent did not start.");
        running = process;
        try
        {
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            await process.StandardInput.WriteAsync("Work on the open ARTO Draft drawing through the artodraft tools. "
                + (attached.Count > 0 ? $"The user attached {string.Join(", ", attached.Select(a => $"\"{a.Name}\""))}; read what the request needs with get_attachment. " : "")
                + "Request: " + sentence);
            process.StandardInput.Close();
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            try { await process.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException)
            {
                Stop();
                throw new InvalidOperationException("The agent took more than five minutes and was stopped.");
            }
            var text = (await output).Trim();
            return process.ExitCode == 0 ? text : $"The agent stopped with an error. {(await errors).Trim()} {text}".Trim();
        }
        finally { running = null; }
    }

    /// <summary>Stops the agent and gives up the pipe, so that the next drawing workspace can serve it.</summary>
    public void Close()
    {
        Stop();
        shut.Cancel();
    }

    public void Stop()
    {
        try { running?.Kill(entireProcessTree: true); }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
}
