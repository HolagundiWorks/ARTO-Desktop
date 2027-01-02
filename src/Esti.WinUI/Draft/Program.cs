using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Arto.Cad;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // "Esti.WinUI.exe --mcp" is the stdio server an agent starts; it passes messages to the window that is open.
        if (args is ["--mcp"]) return Bridge().GetAwaiter().GetResult();
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Microsoft.UI.Xaml.Application.Start(_ =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            new Esti.WinUI.App();
        });
        return 0;
    }

    private static async Task<int> Bridge()
    {
        var utf8 = new UTF8Encoding(false);
        using var pipe = new NamedPipeClientStream(".", Agent.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var input = new StreamReader(Console.OpenStandardInput(), utf8);
        await using var output = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" };

        // A client starts this with every session. Only a call to a tool needs a window, so until one comes the
        // greeting and the lists are answered here.
        var idle = new Mcp(() => new Session(Drawing.New()) { MaterialHatch = true });
        string? first = null;
        while (first is null && await input.ReadLineAsync() is { } asked)
        {
            JsonObject? request;
            try { request = JsonNode.Parse(asked) as JsonObject; }
            catch (System.Text.Json.JsonException) { continue; }
            if (request is null) continue;
            if (request["method"]?.GetValue<string>() == "tools/call") first = asked;
            else if (idle.Handle(request) is { } answer) await output.WriteLineAsync(answer.ToJsonString());
        }
        if (first is null) return 0;
        try
        {
            try { await pipe.ConnectAsync(1500); }
            catch (TimeoutException)
            {
                await Console.Error.WriteLineAsync("Open the project in ARTO Launcher and choose Draft before using the drawing tools.");
                return 1;
            }
        }
        catch (Exception exception) when (exception is TimeoutException or IOException or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception)
        {
            await Console.Error.WriteLineAsync("ARTO Draft could not be reached. Open it and try again.");
            return 1;
        }
        using var reader = new StreamReader(pipe, utf8, false, 4096, leaveOpen: true);
        var writer = new StreamWriter(pipe, utf8, 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
        var waiting = 0;
        var replies = Task.Run(async () =>
        {
            while (await reader.ReadLineAsync() is { } reply)
            {
                await output.WriteLineAsync(reply);
                Interlocked.Decrement(ref waiting);
            }
        });
        for (var line = first; line is not null; line = await input.ReadLineAsync())
        {
            if (line.Length == 0) continue;
            try { if (JsonNode.Parse(line) is JsonObject request && request["id"] is not null) Interlocked.Increment(ref waiting); }
            catch (System.Text.Json.JsonException) { continue; }
            await writer.WriteLineAsync(line);
        }
        // Give the answers still on their way a moment to arrive.
        for (var i = 0; i < 100 && Volatile.Read(ref waiting) > 0 && !replies.IsCompleted; i++) await Task.Delay(100);
        return 0;
    }
}
