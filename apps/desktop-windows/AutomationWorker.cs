using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal record WorkerRequest(WindowChoice Window, Observation? Before = null, Proposal? Action = null,
    Mode Mode = Mode.Observe, bool Approved = false, uint Stamp = 0, TaskCommand? Command = null, SemanticCommand? Semantic = null);
internal record WorkerReply(Observation? Snapshot, string? Error = null, bool Physical = false, long DispatchTicks = 0, double OperationMs = 0, Evidence? Evidence = null);

internal static class AutomationWorker
{
    // Each pipe pair belongs to one request. A killed worker cannot respond to a new request.
    public static async Task<WorkerReply> CallAsync(WorkerRequest request, CancellationToken ct, int timeoutMs = 3000)
    {
        ct.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeoutMs);
        var token = deadline.Token;
        using var child = new Process
        {
            StartInfo = new(Path.Combine(AppContext.BaseDirectory, "GroundPilot.exe"), "--uia-worker")
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false,
                CreateNoWindow = true, StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
            }
        };
        child.Start();
        using var registration = token.Register(() =>
        {
            try { child.Kill(); }
            catch (InvalidOperationException) { } // Already exited.
            catch (System.ComponentModel.Win32Exception) { } // Retry on disposal.
        });
        try
        {
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request).AsMemory(), token).WaitAsync(token);
            child.StandardInput.Close();
            string? line = await child.StandardOutput.ReadLineAsync(token).AsTask().WaitAsync(token);
            await child.WaitForExitAsync(token);
            token.ThrowIfCancellationRequested();
            if (child.ExitCode != 0 || line is null) throw new IOException("UI Automation worker exited unexpectedly.");
            var reply = JsonSerializer.Deserialize<WorkerReply>(line) ?? throw new IOException("Invalid worker response.");
            if (reply.Error != null) throw new InvalidOperationException(reply.Error);
            if (reply.Snapshot is not { } state || state.Window != request.Window.Handle ||
                state.Process != request.Window.Process || !Desktop.IsCurrent(request.Window))
                throw new InvalidOperationException("Target changed during worker request.");
            return reply;
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            ct.ThrowIfCancellationRequested();
            throw new TimeoutException("UI Automation timed out. Inspect the target before retrying.");
        }
        finally
        {
            if (!child.HasExited)
            {
                try { child.Kill(); }
                catch (InvalidOperationException) { }
            }
        }
    }

    public static void Serve()
    {
        using var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
        WorkerReply reply;
        try
        {
            var request = JsonSerializer.Deserialize<WorkerRequest>(input.ReadLine() ?? "")!;
            reply = Desktop.HandleRequest(request);
        }
        catch (Exception error) { reply = new(null, error.Message); }
        output.WriteLine(JsonSerializer.Serialize(reply));
    }
}
