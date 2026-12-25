using System.Diagnostics;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal interface IActionEngine
{
    Task<Result> RunAsync(WindowChoice window, Observation before, Proposal action, Mode mode,
        bool approved, uint stamp, Action<OperatorState> transition, CancellationToken ct);
}

internal sealed class ActionEngine : IActionEngine
{
    public async Task<Result> RunAsync(WindowChoice window, Observation before, Proposal action, Mode mode,
        bool approved, uint stamp, Action<OperatorState> transition, CancellationToken ct)
    {
        using var guard = new InputGuard();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, guard.Interrupted);
        var token = linked.Token;
        var started = Stopwatch.GetTimestamp();
        try
        {
            transition(OperatorState.Executing);
            if (!approved || mode != Mode.Copilot || action.Type is "report" or "highlight")
                return new("failed", "Action requires Copilot approval.");
            var reply = await AutomationWorker.CallAsync(new(window, before, action, mode, approved, stamp), token);
            token.ThrowIfCancellationRequested();
            var current = reply.Snapshot!;
            long dispatch = reply.DispatchTicks;
            double operation = reply.OperationMs;
            if (reply.Physical)
            {
                var permission = new PermissionBroker().Check(mode, before, current, action, approved, DateTimeOffset.UtcNow);
                if (!permission.Allowed) return new("failed", permission.Reason);
                dispatch = Stopwatch.GetTimestamp();
                await PhysicalInput.DispatchAsync(window, current, action, stamp, token);
                operation = Stopwatch.GetElapsedTime(dispatch).TotalMilliseconds;
            }
            var latency = Stopwatch.GetElapsedTime(started, dispatch).TotalMilliseconds;
            var verification = Stopwatch.StartNew();
            transition(OperatorState.Verifying);
            await Task.Delay(90, token);
            if (!Desktop.IsCurrent(window)) return new("unverified", "Focus changed. Inspect the target.");
            var after = await Desktop.ObserveAsync(window, token);
            token.ThrowIfCancellationRequested();
            var result = Verification.Compare(current, after, action);
            if (action.Type == "move" && Desktop.MatchesBounds(current) && Cursor.Position == Desktop.Center(current.Targets.Single(t => t.Id == action.TargetId)))
                result = new("verified", "Pointer reached target.");
            return result with { Detail = $"{result.Detail} Validation {latency:F0} ms, dispatch {operation:F1} ms, verify {verification.ElapsedMilliseconds} ms." };
        }
        catch (Exception) when (guard.Interrupted.IsCancellationRequested) { return new("interrupted", "User took control."); }
        catch (OperationCanceledException) { return new("cancelled", "Session stopped."); }
        catch (TimeoutException error) { return new("timed out", error.Message); }
        catch (Exception error) { return new("failed", error.Message); }
    }
}
