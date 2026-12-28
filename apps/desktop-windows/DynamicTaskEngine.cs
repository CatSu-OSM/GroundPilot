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
    double VerificationMs,
    string Route = "Deterministic");

internal sealed record DynamicRunResult(
    bool Completed,
    TaskOutcomeStatus Status,
    string Summary,
    IReadOnlyList<DynamicStepLog> Steps,
    double TotalMs,
    double TotalInferenceMs,
    double TotalDispatchMs,
    IReadOnlyList<ObjectiveRequirement>? Requirements = null);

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
        CancellationToken cancellation,
        Action<string>? requirementUpdate = null,
        Action<VerifiedActionRecord>? onVerified = null,
        RouteMetrics? metrics = null, Action? beforeDispatch = null)
    {
        var totalClock = Stopwatch.StartNew();
        var deadlineSeconds = Math.Min(session.MaxSeconds, (int)Math.Max(1, (session.ExpiresAt - DateTimeOffset.UtcNow).TotalSeconds));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(deadlineSeconds));
        var token = deadline.Token;

        metrics ??= new RouteMetrics();
        var logs = new List<DynamicStepLog>();
        var completedClauses = new List<string>();
        var verifiedOutcomes = new List<VerifiedOutcome>();
        double totalInferenceMs = 0;
        double totalDispatchMs = 0;
        int observations = 0;
        int modelCalls = 0;
        const int maxObservations = 40;
        const int maxModelCalls = 8;

        InputGuard? guard = null;
        CancellationTokenSource? linked = null;

        void ReportRequirements(IReadOnlyList<ObjectiveRequirement> reqs)
        {
            int done = reqs.Count(r => r.Satisfied);
            int unresolved = reqs.Count(r => r.Unresolved);
            string text = reqs.Count == 0
                ? "No objective requirements extracted."
                : $"Requirements {done}/{reqs.Count} verified" + (unresolved > 0 ? $" · {unresolved} unresolved" : "") + " · " +
                  string.Join("; ", reqs.Select((r, i) => $"{i + 1}.{(r.Satisfied ? "OK" : r.Unresolved ? "?" : "NO")} {(r.Detail ?? r.Clause)}"));
            if (text.Length > 300) text = text[..300] + "…";
            requirementUpdate?.Invoke(text);
        }

        try
        {
            var clauses = DynamicPlanner.SplitClauses(objective);
            if (clauses.Length == 0)
                throw new InvalidOperationException("Enter a short objective.");
            var initialObs = await ObserveBoundedAsync(window, token);
            observations++;
            List<ObjectiveRequirement> requirements = ObjectiveTracker.ExtractRequirements(objective, session, initialObs);
            ReportRequirements(requirements);
            int nextClause = 0;
            bool singleReadOnlyReport = clauses.Length == 1 && requirements is [{ Unresolved: false, Expected: null }];

            for (int stepIndex = 0; stepIndex < session.MaxActions; stepIndex++)
            {
                token.ThrowIfCancellationRequested();
                var currentObs = stepIndex == 0 ? initialObs : await ObserveBoundedAsync(window, token);
                var planObs = currentObs;
                if (stepIndex > 0) observations++;
                // A model step can satisfy an unresolved requirement without advancing the clause cursor.
                if (requirements.Count == clauses.Length)
                    nextClause = ObjectiveTracker.NextUnsatisfied(requirements, nextClause, clauses.Length);
                if (observations > maxObservations)
                    throw new InvalidOperationException("Observation budget exceeded.");

                // 1. Plan next operation: deterministic fast path first, then adaptive routing to the local model.
                update(OperatorState.Planning, $"Planning step {stepIndex + 1}…");
                var planWatch = Stopwatch.StartNew();
                double inferenceMs = 0;
                DynamicProposal? proposal = null;
                bool deterministic = false;
                int clauseIndex = -1;
                if (nextClause < clauses.Length)
                {
                    clauseIndex = nextClause;
                    proposal = DynamicPlanner.TryPlanSingleClause(clauses[nextClause], session, currentObs);
                    deterministic = proposal != null;
                }
                else if (requirements.Count > 0 && requirements.All(r => !r.Unresolved))
                {
                    proposal = new DynamicProposal("done", Reason: "All instruction clauses completed.", ObjectiveSatisfied: true);
                    deterministic = true;
                }

                string remainingText = clauseIndex >= 0 ? clauses[clauseIndex] : objective;
                string[]? ocrText = null;
                RouteDecision decision = AdaptiveRouter.Select(deterministic, modelPlanner != null, false, false, false, false, false);
                if (proposal == null)
                {
                    ocrText = getOcrText();
                    bool semanticSufficient = UnifiedPerception.SemanticCovers(currentObs, remainingText);
                    bool ocrSufficient = UnifiedPerception.OcrCovers(ocrText, remainingText);
                    decision = AdaptiveRouter.Select(false, modelPlanner != null,
                        ocrText is { Length: > 0 }, semanticSufficient, ocrSufficient,
                        visionAvailable: false, visionNeeded: !semanticSufficient && !ocrSufficient);
                }

                if (proposal == null && decision.Route == RouteKind.Clarification)
                {
                    metrics.Record(RouteKind.Clarification, false, planWatch.Elapsed.TotalMilliseconds);
                    int verifiedSoFar = logs.Count(l => l.Status is "verified" or "skipped");
                    update(OperatorState.Failed, "Need clarification: " + decision.Reason);
                    return new(false, verifiedSoFar > 0 ? TaskOutcomeStatus.Partial : TaskOutcomeStatus.Unverifiable,
                        $"Clarification needed: no safe supported operation for '{remainingText}'. {decision.Reason}",
                        logs, totalClock.Elapsed.TotalMilliseconds, totalInferenceMs, totalDispatchMs, requirements);
                }

                string routeName = AdaptiveRouter.Label(decision.Route);
                if (proposal == null && modelPlanner != null)
                {
                    var remainingSec = Math.Max(1, deadlineSeconds - (int)totalClock.Elapsed.TotalSeconds);
                    var request = DynamicPlanner.BuildRequest(
                        objective, session with { ActionsUsed = stepIndex }, currentObs, completedClauses, remainingSec, ocrText);
                    if (++modelCalls > maxModelCalls)
                        throw new InvalidOperationException("Model inference budget exceeded.");
                    try
                    {
                        var planned = await modelPlanner.ProposeNextAsync(request, token);
                        proposal = planned.Proposal;
                        inferenceMs = planned.InferenceMs;
                        totalInferenceMs += inferenceMs;
                    }
                    catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException)
                    {
                        modelCalls--; // A malformed reply is not an executed step.
                        metrics.Record(decision.Route, false, planWatch.Elapsed.TotalMilliseconds);
                        completedClauses.Add($"Rejected malformed model reply: {ex.Message}");
                        planWatch.Stop();
                        logs.Add(new(stepIndex, "model_parse", null, "rejected", planWatch.Elapsed.TotalMilliseconds, inferenceMs, 0, 0, 0, routeName));
                        update(OperatorState.Replanning, "Model reply was not valid JSON; no action was executed.");
                        continue;
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
                    {
                        metrics.Record(decision.Route, false, planWatch.Elapsed.TotalMilliseconds);
                        int verifiedSoFar = logs.Count(l => l.Status is "verified" or "skipped");
                        update(OperatorState.Failed, "Local model unavailable.");
                        return new(false, verifiedSoFar > 0 ? TaskOutcomeStatus.Partial : TaskOutcomeStatus.Unverifiable,
                            $"Local model unavailable: {ex.Message}. No action was dispatched without a plan.",
                            logs, totalClock.Elapsed.TotalMilliseconds, totalInferenceMs, totalDispatchMs, requirements);
                    }
                }
                planWatch.Stop();

                if (proposal == null)
                {
                    metrics.Record(decision.Route, false, planWatch.Elapsed.TotalMilliseconds);
                    var partial = logs.Count > 0 ? TaskOutcomeStatus.Partial : TaskOutcomeStatus.Failed;
                    throw new InvalidOperationException($"{partial}: Could not determine a safe supported operation for this objective.");
                }

                // Slow local inference must not become a stale dispatch: re-observe what the model planned against.
                if (!deterministic && proposal.Action != "done")
                {
                    currentObs = await ObserveBoundedAsync(window, token);
                    if (++observations > maxObservations)
                        throw new InvalidOperationException("Observation budget exceeded.");
                }

                // 2. Completion requires a fresh final observation and independent evidence for every requirement.
                if (proposal.Action == "done")
                {
                    var finalObs = await ObserveBoundedAsync(window, token);
                    observations++;
                    int verifiedCount = logs.Count(l => l.Status is "verified" or "skipped");
                    var (allSatisfied, evalSummary, updatedReqs) = ObjectiveTracker.EvaluateFinalObjective(
                        initialObs, finalObs, requirements, verifiedCount, proposal, verifiedOutcomes);
                    requirements = updatedReqs.ToList();
                    ReportRequirements(requirements);
                    metrics.Record(decision.Route, allSatisfied, planWatch.Elapsed.TotalMilliseconds);

                    if (!allSatisfied)
                    {
                        if (modelPlanner != null && modelCalls < maxModelCalls && stepIndex + 1 < session.MaxActions)
                        {
                            completedClauses.Add($"Rejected incomplete done: {evalSummary}");
                            update(OperatorState.Replanning, $"Completion not verified ({evalSummary}). Replanning…");
                            continue;
                        }
                        update(OperatorState.Failed, $"Incomplete: {evalSummary}");
                        return new(false, verifiedCount > 0 ? TaskOutcomeStatus.Partial : TaskOutcomeStatus.Unverifiable,
                            evalSummary, logs, totalClock.Elapsed.TotalMilliseconds, totalInferenceMs, totalDispatchMs, requirements);
                    }

                    update(OperatorState.Completed, $"Completed: {evalSummary} ({logs.Count} steps · {totalClock.ElapsedMilliseconds} ms total, {totalInferenceMs:F0} ms inference)");
                    return new(true, TaskOutcomeStatus.Completed, evalSummary, logs, totalClock.Elapsed.TotalMilliseconds, totalInferenceMs, totalDispatchMs, requirements);
                }

                // 3. Validate the proposal independently.
                var (exe, family, _, _) = SemanticAdapter.InspectWindowIdentity(window);
                var preCheck = DynamicPlanner.ValidateProposal(
                    proposal, session with { ActionsUsed = stepIndex }, planObs, currentObs, approved: true, DateTimeOffset.UtcNow, exe, family);
                if (!preCheck.Allowed)
                {
                    metrics.Record(decision.Route, false, planWatch.Elapsed.TotalMilliseconds);
                    if (!deterministic && modelPlanner != null && modelCalls < maxModelCalls && stepIndex + 1 < session.MaxActions)
                    {
                        completedClauses.Add($"Rejected model proposal ({proposal.Action}): {preCheck.Reason}");
                        update(OperatorState.Replanning, $"Rejected model proposal: {preCheck.Reason}");
                        continue;
                    }
                    throw new UnauthorizedAccessException(preCheck.Reason);
                }

                var op = proposal.ToSemanticOp()!.Value;
                var target = proposal.TargetId != null ? currentObs.Targets.SingleOrDefault(t => t.Id == proposal.TargetId) : null;

                // 4. Read-only inspect report.
                if (op == SemanticOp.Inspect)
                {
                    string summary = $"{currentObs.Title}: {currentObs.Targets.Length} controls ({string.Join(", ", currentObs.Targets.Select(t => t.Label).Where(l => l.Length > 0).Take(10))})";
                    logs.Add(new(stepIndex, proposal.Action, null, "verified", planWatch.Elapsed.TotalMilliseconds, inferenceMs, 0, 0, 0, routeName));
                    if (singleReadOnlyReport)
                    {
                        update(OperatorState.Completed, "Report: " + summary);
                        return new(true, TaskOutcomeStatus.Completed, summary, logs, totalClock.Elapsed.TotalMilliseconds, totalInferenceMs, totalDispatchMs, requirements);
                    }
                    if (deterministic && clauseIndex >= 0)
                    {
                        nextClause = Math.Max(nextClause, clauseIndex + 1);
                        completedClauses.Add($"inspect (read-only report)");
                    }
                    update(OperatorState.Replanning, "Report: " + summary);
                    continue;
                }

                // 5. Skip an operation that is already satisfied on the current observation.
                if (DynamicVerification.IsAlreadySatisfied(currentObs, proposal) && proposal.ExpectedResult is { } alreadyExpected)
                {
                    var normalizedAlready = alreadyExpected.TargetId == null && proposal.TargetId != null
                        ? alreadyExpected with { TargetId = proposal.TargetId }
                        : alreadyExpected;
                    if (clauseIndex >= 0 && clauseIndex < requirements.Count)
                    {
                        if (deterministic)
                        {
                            requirements[clauseIndex] = requirements[clauseIndex] with
                            {
                                Expected = requirements[clauseIndex].Expected ?? normalizedAlready,
                                Unresolved = false, Satisfied = true, Detail = "Already satisfied on a fresh observation.", VerifiedAt = currentObs.At
                            };
                            nextClause = Math.Max(nextClause, clauseIndex + 1);
                        }
                        else if (requirements[clauseIndex].Unresolved)
                        {
                            requirements[clauseIndex] = requirements[clauseIndex] with
                            {
                                Expected = normalizedAlready, Unresolved = false, Satisfied = true,
                                Detail = "Already satisfied on a fresh observation.", VerifiedAt = currentObs.At
                            };
                        }
                    }
                    completedClauses.Add($"{proposal.Action} {target?.Label ?? proposal.TargetId} (already satisfied)");
                    logs.Add(new(stepIndex, proposal.Action, target?.Label, "skipped", planWatch.Elapsed.TotalMilliseconds, inferenceMs, 0, 0, 0, routeName));
                    ReportRequirements(requirements);
                    metrics.Record(decision.Route, true, planWatch.Elapsed.TotalMilliseconds);
                    update(OperatorState.Replanning, $"Skipped {proposal.Action} on '{target?.Label}' (already satisfied).");
                    continue;
                }

                // 6. Request explicit approval for non-read-only operations.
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
                    string prompt = $"Dynamic ({routeName}) · {session.Profile.DisplayName}\n" +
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

                var execToken = linked?.Token ?? token;
                execToken.ThrowIfCancellationRequested();

                // A human approval can take a long time; take a fresh baseline so dispatch and verification never expire.
                currentObs = await ObserveBoundedAsync(window, execToken);
                if (++observations > maxObservations)
                    throw new InvalidOperationException("Observation budget exceeded.");

                // 7. Execute the semantic operation in an isolated worker.
                uint stamp = Desktop.InputStamp;
                update(OperatorState.Executing, $"Executing {proposal.Action} on '{target?.Label}'…");
                var dispatchWatch = Stopwatch.StartNew();
                var semanticCmd = new SemanticCommand(
                    session with { ActionsUsed = stepIndex },
                    new SemanticAction(op, proposal.TargetId, proposal.Value, proposal.ExpectedResult?.Value),
                    approved);
                beforeDispatch?.Invoke();
                await AutomationWorker.CallAsync(
                    new(window, Before: currentObs, Mode: Mode.Supervised, Approved: approved, Stamp: stamp, Semantic: semanticCmd),
                    execToken);
                dispatchWatch.Stop();
                totalDispatchMs += dispatchWatch.Elapsed.TotalMilliseconds;

                // 8. Fresh observation and 9. independent dynamic verification.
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
                {
                    metrics.Record(decision.Route, false, planWatch.Elapsed.TotalMilliseconds);
                    throw new InvalidOperationException($"Unverifiable ({verification.Status}): {verification.Detail}");
                }

                var expectedOutcome = proposal.ExpectedResult!;
                var normalizedExpected = expectedOutcome.TargetId == null && proposal.TargetId != null
                    ? expectedOutcome with { TargetId = proposal.TargetId }
                    : expectedOutcome;
                verifiedOutcomes.Add(new VerifiedOutcome(normalizedExpected, currentObs, afterObs.At, verification.Detail));

                if (clauseIndex >= 0 && clauseIndex < requirements.Count)
                {
                    if (deterministic)
                    {
                        requirements[clauseIndex] = requirements[clauseIndex] with
                        {
                            Expected = requirements[clauseIndex].Expected ?? normalizedExpected,
                            Unresolved = false, Satisfied = true, Detail = verification.Detail, VerifiedAt = afterObs.At
                        };
                        nextClause = Math.Max(nextClause, clauseIndex + 1);
                    }
                    else if (requirements[clauseIndex].Unresolved)
                    {
                        requirements[clauseIndex] = requirements[clauseIndex] with
                        {
                            Expected = normalizedExpected, Unresolved = false, Satisfied = true,
                            Detail = verification.Detail, VerifiedAt = afterObs.At
                        };
                    }
                }
                completedClauses.Add($"{proposal.Action} '{target?.Label}' → {verification.Detail}");
                logs.Add(new(stepIndex, proposal.Action, target?.Label, verification.Status,
                    planWatch.Elapsed.TotalMilliseconds, inferenceMs, approvalMs,
                    dispatchWatch.Elapsed.TotalMilliseconds, verifyWatch.Elapsed.TotalMilliseconds, routeName));
                ReportRequirements(requirements);
                onVerified?.Invoke(new VerifiedActionRecord(proposal.Action, target?.Label ?? proposal.TargetId ?? "(none)", verification.Detail, afterObs.At));
                metrics.Record(decision.Route, true, planWatch.Elapsed.TotalMilliseconds);
                update(OperatorState.Verifying,
                    $"Verified {proposal.Action} on '{target?.Label}' · plan {planWatch.ElapsedMilliseconds} ms (infer {inferenceMs:F0} ms) · exec {dispatchWatch.ElapsedMilliseconds} ms · verify {verifyWatch.ElapsedMilliseconds} ms");
            }

            // Action budget reached: accept completion only with independent final evidence.
            var budgetObs = await ObserveBoundedAsync(window, token);
            observations++;
            int verifiedTotal = logs.Count(l => l.Status is "verified" or "skipped");
            DynamicProposal? finalClaim = null;
            if (requirements.Count > 0 && requirements.All(r => !r.Unresolved) && modelPlanner != null && modelCalls < maxModelCalls)
            {
                // After the budget is spent the model may only supply a completion claim; any other action is ignored.
                try
                {
                    var remainingSec = Math.Max(1, deadlineSeconds - (int)totalClock.Elapsed.TotalSeconds);
                    var probe = DynamicPlanner.BuildRequest(objective, session with { ActionsUsed = session.MaxActions }, budgetObs,
                        [.. completedClauses, "Action budget reached. If and only if the whole objective is complete on the current observation, return done with expected_result. Otherwise return inspect."],
                        remainingSec, getOcrText());
                    var planned = await modelPlanner.ProposeNextAsync(probe, token);
                    totalInferenceMs += planned.InferenceMs;
                    if (planned.Proposal.Action == "done") finalClaim = planned.Proposal;
                }
                catch (Exception ex) when (!token.IsCancellationRequested && ex is FormatException or System.Text.Json.JsonException or HttpRequestException or TaskCanceledException or InvalidOperationException) { }
            }
            var (budgetOk, budgetSummary, budgetReqs) = ObjectiveTracker.EvaluateFinalObjective(
                initialObs, budgetObs, requirements, verifiedTotal, finalClaim, verifiedOutcomes);
            requirements = budgetReqs.ToList();
            ReportRequirements(requirements);
            if (budgetOk)
            {
                update(OperatorState.Completed, $"Completed: {budgetSummary} ({logs.Count} steps · {totalClock.ElapsedMilliseconds} ms total, {totalInferenceMs:F0} ms inference)");
                return new(true, TaskOutcomeStatus.Completed, budgetSummary, logs, totalClock.Elapsed.TotalMilliseconds, totalInferenceMs, totalDispatchMs, requirements);
            }
            update(OperatorState.Failed, $"Incomplete: {budgetSummary}");
            return new(false, verifiedTotal > 0 ? TaskOutcomeStatus.Partial : TaskOutcomeStatus.Unverifiable,
                $"Action budget exhausted before objective completed. {budgetSummary}", logs, totalClock.Elapsed.TotalMilliseconds, totalInferenceMs, totalDispatchMs, requirements);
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
