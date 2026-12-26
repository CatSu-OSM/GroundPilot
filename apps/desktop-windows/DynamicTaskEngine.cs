using System.Diagnostics;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed record DynamicStepLog(
    int StepIndex,
    string Action,
    string? TargetLabel,
    string Status,
    double PlanningMs,
    double InferenceMs,
    double ApprovalMs,
    double DispatchMs,
    double VerificationMs);

internal sealed record DynamicRunResult(
    bool Completed,
    string Summary,
    IReadOnlyList<DynamicStepLog> Steps,
    double TotalMs,
    double TotalInferenceMs,
    double TotalDispatchMs);

internal sealed class DynamicTaskEngine
{
    public async Task<DynamicRunResult> RunAsync(
        WindowChoice window,
        AuthorizedSession session,
        string objective,
        OllamaDynamicPlanner? modelPlanner,
        Func<string[]?> getOcrText,
        Func<string, CancellationToken, Task<bool>> approve,
        Func<bool> restoreFocus,
        Action<OperatorState, string> update,
        CancellationToken cancellation)
    {
        var totalClock = Stopwatch.StartNew();
        var deadlineSeconds = Math.Min(session.MaxSeconds, (int)Math.Max(1, (session.ExpiresAt - DateTimeOffset.UtcNow).TotalSeconds));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(deadlineSeconds));
        var token = deadline.Token;

        var logs = new List<DynamicStepLog>();
        var completedClauses = new List<string>();
        double totalInferenceMs = 0;
        double totalDispatchMs = 0;
        int observations = 0;
        int modelCalls = 0;
        const int maxObservations = 40;
        const int maxModelCalls = 8;

        InputGuard? guard = null;
        CancellationTokenSource? linked = null;

        try
        {
            var initialObs = await ObserveBoundedAsync(window, token);
            observations++;

            for (int stepIndex = 0; stepIndex < session.MaxActions; stepIndex++)
            {
                token.ThrowIfCancellationRequested();
                var currentObs = stepIndex == 0 ? initialObs : await ObserveBoundedAsync(window, token);
                if (stepIndex > 0) observations++;
                if (observations > maxObservations)
                    throw new InvalidOperationException("Observation budget exceeded.");

                // 1. Plan next operation (deterministic fast-path first, then optional local model)
                update(OperatorState.Planning, $"Planning step {stepIndex + 1}…");
                var planWatch = Stopwatch.StartNew();
                double inferenceMs = 0;
                string route = "Deterministic";
                DynamicProposal? proposal = DynamicPlanner.TryPlanDeterministic(objective, session, currentObs, completedClauses);
                if (proposal == null && modelPlanner != null)
                {
                    if (++modelCalls > maxModelCalls)
                        throw new InvalidOperationException("Model inference budget exceeded.");
                    var remainingSec = Math.Max(1, deadlineSeconds - (int)totalClock.Elapsed.TotalSeconds);
                    var request = DynamicPlanner.BuildRequest(
                        objective,
                        session with { ActionsUsed = stepIndex },
                        currentObs,
                        completedClauses,
                        remainingSec,
                        getOcrText());
                    var planned = await modelPlanner.ProposeNextAsync(request, token);
                    proposal = planned.Proposal;
                    inferenceMs = planned.InferenceMs;
                    route = planned.Route;
                    totalInferenceMs += inferenceMs;
                }
                planWatch.Stop();

                if (proposal == null)
                    throw new InvalidOperationException("Could not determine a safe supported operation for this objective. Try naming the control label or enable a local Ollama model.");

                // 2. Check completion
                if (proposal.Action == "done")
                {
                    if (logs.Count == 0 && !DynamicVerification.IsAlreadySatisfied(currentObs, proposal))
                        throw new InvalidOperationException("No operation was verified toward the objective.");
                    update(OperatorState.Completed, $"Completed ({logs.Count} steps · {totalClock.ElapsedMilliseconds} ms total, {totalInferenceMs:F0} ms inference)");
                    return new(true, proposal.Reason ?? "Objective verified.", logs, totalClock.Elapsed.TotalMilliseconds, totalInferenceMs, totalDispatchMs);
                }

                // 3. Validate proposal independently
                var (exe, family, _, _) = SemanticAdapter.InspectWindowIdentity(window);
                var preCheck = DynamicPlanner.ValidateProposal(
                    proposal, session with { ActionsUsed = stepIndex }, initialObs, currentObs, approved: true, DateTimeOffset.UtcNow, exe, family);
                if (!preCheck.Allowed)
                    throw new UnauthorizedAccessException(preCheck.Reason);

                var op = proposal.ToSemanticOp()!.Value;
                var target = proposal.TargetId != null ? currentObs.Targets.SingleOrDefault(t => t.Id == proposal.TargetId) : null;

                // 4. Read-only inspect
                if (op == SemanticOp.Inspect)
                {
                    string summary = $"{currentObs.Title}: {currentObs.Targets.Length} controls ({string.Join(", ", currentObs.Targets.Select(t => t.Label).Where(l => l.Length > 0).Take(10))})";
                    logs.Add(new(stepIndex, proposal.Action, null, "verified", planWatch.Elapsed.TotalMilliseconds, inferenceMs, 0, 0, 0));
                    update(OperatorState.Completed, "Report: " + summary);
                    return new(true, summary, logs, totalClock.Elapsed.TotalMilliseconds, totalInferenceMs, totalDispatchMs);
                }

                // 5. Skip already satisfied operation
                if (DynamicVerification.IsAlreadySatisfied(currentObs, proposal))
                {
                    completedClauses.Add($"{proposal.Action} {target?.Label ?? proposal.TargetId} (already satisfied)");
                    logs.Add(new(stepIndex, proposal.Action, target?.Label, "skipped", planWatch.Elapsed.TotalMilliseconds, inferenceMs, 0, 0, 0));
                    update(OperatorState.Replanning, $"Skipped {proposal.Action} on '{target?.Label}' (already satisfied).");
                    continue;
                }

                // 6. Request explicit approval for non-read-only operations
                double approvalMs = 0;
                bool approved = SemanticCapabilities.IsReadOnlyOp(op);
                if (!approved)
                {
                    linked?.Dispose();
                    guard?.Dispose();
                    linked = null;
                    guard = null;

                    update(OperatorState.AwaitingApproval, $"Step {stepIndex + 1} · {proposal.Action} · {target?.Label}");
                    var approveWatch = Stopwatch.StartNew();
                    string prompt = $"Dynamic ({route}) · {session.Profile.DisplayName}\n" +
                                    $"Action: {proposal.Action} → {target?.Label} ({target?.Kind})\n" +
                                    (proposal.Value != null ? $"Value: {proposal.Value}\n" : "") +
                                    $"Expected: {proposal.ExpectedResult?.Type} {proposal.ExpectedResult?.Value ?? proposal.ExpectedResult?.Label}";
                    if (!await approve(prompt, token))
                        throw new OperationCanceledException("Declined.");
                    approveWatch.Stop();
                    approvalMs = approveWatch.Elapsed.TotalMilliseconds;
                    approved = true;

                    if (!restoreFocus())
                        throw new InvalidOperationException("Could not restore focus to authorized window.");
                    guard = new InputGuard();
                    linked = CancellationTokenSource.CreateLinkedTokenSource(token, guard.Interrupted);
                    await Task.Delay(140, linked.Token);
                }

                var execToken = (linked?.Token ?? token);
                execToken.ThrowIfCancellationRequested();

                // 7. Execute semantic operation in isolated worker
                uint stamp = Desktop.InputStamp;
                update(OperatorState.Executing, $"Executing {proposal.Action} on '{target?.Label}'…");
                var dispatchWatch = Stopwatch.StartNew();
                var semanticCmd = new SemanticCommand(
                    session with { ActionsUsed = stepIndex },
                    new SemanticAction(op, proposal.TargetId, proposal.Value, proposal.ExpectedResult?.Value),
                    approved);
                await AutomationWorker.CallAsync(
                    new(window, Before: currentObs, Mode: Mode.Supervised, Approved: approved, Stamp: stamp, Semantic: semanticCmd),
                    execToken);
                dispatchWatch.Stop();
                totalDispatchMs += dispatchWatch.Elapsed.TotalMilliseconds;

                // 8. Fresh observation and 9. Dynamic verification
                update(OperatorState.Verifying, $"Verifying {proposal.Action} on '{target?.Label}'…");
                var verifyWatch = Stopwatch.StartNew();
                await Task.Delay(120, execToken);
                var afterObs = await ObserveBoundedAsync(window, execToken);
                observations++;

                var verification = DynamicVerification.Verify(currentObs, afterObs, proposal, getOcrText());
                int readRetries = 0;
                while (!verification.Verified && readRetries < 2)
                {
                    readRetries++;
                    await Task.Delay(200, execToken);
                    afterObs = await ObserveBoundedAsync(window, execToken);
                    observations++;
                    verification = DynamicVerification.Verify(currentObs, afterObs, proposal, getOcrText());
                }
                verifyWatch.Stop();

                if (!verification.Verified)
                    throw new InvalidOperationException($"Verification failed ({verification.Status}): {verification.Detail}");

                completedClauses.Add($"{proposal.Action} '{target?.Label}' → {verification.Detail}");
                logs.Add(new(stepIndex, proposal.Action, target?.Label, verification.Status,
                    planWatch.Elapsed.TotalMilliseconds, inferenceMs, approvalMs,
                    dispatchWatch.Elapsed.TotalMilliseconds, verifyWatch.Elapsed.TotalMilliseconds));
                update(OperatorState.Verifying,
                    $"Verified {proposal.Action} on '{target?.Label}' · plan {planWatch.ElapsedMilliseconds} ms (infer {inferenceMs:F0} ms) · exec {dispatchWatch.ElapsedMilliseconds} ms · verify {verifyWatch.ElapsedMilliseconds} ms");
            }

            throw new InvalidOperationException("Action budget exhausted before objective completed.");
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested && deadline.IsCancellationRequested && guard?.Interrupted.IsCancellationRequested != true)
        {
            throw new TimeoutException("Dynamic task time budget expired.");
        }
        catch (Exception) when (guard?.Interrupted.IsCancellationRequested == true)
        {
            update(OperatorState.Interrupted, "User took control. Pending dynamic steps discarded.");
            throw new OperationCanceledException("User interrupted.");
        }
        finally
        {
            linked?.Dispose();
            guard?.Dispose();
        }
    }

    private static async Task<Observation> ObserveBoundedAsync(WindowChoice window, CancellationToken ct)
    {
        var obs = await Desktop.ObserveAsync(window, ct);
        return obs;
    }
}
