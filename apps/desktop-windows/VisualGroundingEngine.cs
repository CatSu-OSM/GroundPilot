using System.Diagnostics;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed record FreshFrame(FrameInfo Info, long Revision, byte[] Png);

internal sealed record VisualGroundingResult(
    bool Completed,
    string Status,
    string Detail,
    VisualTargetProposal? Proposal,
    double VisionMs,
    double ApprovalMs,
    double DispatchMs,
    double VerificationMs,
    double TotalMs,
    double Confidence);

// Supervised visual grounding for visible controls that UI Automation cannot see.
// Sequence: fresh frame -> local vision proposal -> validate -> show overlay -> explicit approval ->
// re-validate identity, geometry, revision and freshness -> single left click -> independent verification.
internal sealed class VisualGroundingEngine
{
    // UI settle wait: overlay removal, focus restoration and post-click state refresh.
    private const int SettleMs = 220;

    public async Task<VisualGroundingResult> RunAsync(
        WindowChoice window,
        AuthorizedSession session,
        string description,
        Func<CancellationToken, Task<FreshFrame?>> getFreshFrame,
        OllamaPlanner vision,
        Func<VisualTargetProposal, CancellationToken, Task<bool>> approve,
        Func<bool> restoreFocus,
        Action<VisualTargetProposal?> showOverlay,
        Action<OperatorState, string> update,
        CancellationToken cancellation, string? expectedLabel = null, Action? beforeDispatch = null)
    {
        var total = Stopwatch.StartNew();
        double visionMs = 0, approvalMs = 0, dispatchMs = 0, verificationMs = 0;
        string clean = description.Trim();
        if (clean.Length is < 2 or > 120 || clean.Any(char.IsControl))
            throw new FormatException("Describe one visible target in a short single-line phrase.");
        if (VisualGrounding.IsRestrictedDescription(clean))
            throw new UnauthorizedAccessException("Visual target description matches a restricted operation.");
        if (session.Profile.ReadOnly || !session.AllowWrite || !session.Profile.AllowsCategory(ActionRisk.Edit))
            throw new UnauthorizedAccessException("The authorized session does not permit supervised visual interaction.");
        if (!session.IsActiveAt(DateTimeOffset.UtcNow))
            throw new UnauthorizedAccessException("Authorized session expired or invalid.");

        int budgetSeconds = Math.Min(session.MaxSeconds, (int)Math.Max(1, (session.ExpiresAt - DateTimeOffset.UtcNow).TotalSeconds));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(budgetSeconds));
        var token = deadline.Token;

        try
        {
            // The user starts a typed or spoken goal from GroundPilot's own window or panel.
            // Restore the authorized target first; any other foreground window is still refused.
            if (!Desktop.IsCurrent(window))
            {
                // Restore only from GroundPilot's own foreground window; another app keeps ownership.
                if (!Desktop.ForegroundIsOwnProcess() || !restoreFocus())
                    throw new InvalidOperationException("Switch to the authorized window before visual grounding.");
                await Task.Delay(SettleMs, token);
                if (!Desktop.IsCurrent(window))
                    throw new InvalidOperationException("Switch to the authorized window before visual grounding.");
            }
            Desktop.RequireOrdinaryWindow(window);
            var observation = await Desktop.ObserveAsync(window, token);
            var sessionCheck = VisualGrounding.ValidateSession(session, observation, DateTimeOffset.UtcNow);
            if (!sessionCheck.Allowed)
                throw new UnauthorizedAccessException(sessionCheck.Reason);
            var (actualExe, actualFamily, actualOwner, actualStarted) = SemanticAdapter.InspectWindowIdentity(window);
            if (actualOwner != session.Owner || actualStarted != session.OwnerStart ||
                !ProfileRegistry.VerifyIdentity(session.Profile, actualExe, actualFamily))
                throw new UnauthorizedAccessException("Application executable identity mismatch.");
            var fresh = await getFreshFrame(token)
                ?? throw new InvalidOperationException("No fresh selected-window frame. Keep the target in the foreground.");
            if (fresh.Info.Session == Guid.Empty || DateTimeOffset.UtcNow - fresh.Info.At > VisualGrounding.FrameFreshness)
                throw new InvalidOperationException("No fresh selected-window frame. Keep the target in the foreground.");

            update(OperatorState.Planning, "Locating the described visual target with the local vision model…");
            var perception = new PerceptionObservation(observation, fresh.Info, null, new VisualChange("Fresh frame"));
            var watch = Stopwatch.StartNew();
            VisionObservation found;
            try
            {
                found = await vision.DescribeAsync(
                    $"Locate the visible control described as: {clean}. Return its tight bounding box as region, a short description of the control, and confidence.",
                    perception, fresh.Png, token);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new TimeoutException("Local vision request timed out.");
            }
            watch.Stop();
            visionMs = watch.Elapsed.TotalMilliseconds;

            var proposal = VisualGrounding.FromVision(found, fresh.Info, fresh.Revision, observation);
            if (proposal == null)
                return Finish(false, "rejected", "The vision model did not identify a target region. Ask again or use semantic controls.", null, visionMs, 0, 0, 0, total, found.Confidence ?? 0);

            update(OperatorState.Planning, $"Visual target: {proposal.Description} (confidence {proposal.Confidence:P0}).");
            // The model may take many seconds. A newer frame of the same capture session with the SAME content
            // revision proves the screen did not change since the proposal frame; any pixel change is a new revision.
            var latestAfterInference = await getFreshFrame(token);
            if (latestAfterInference is null)
                return Finish(false, "rejected", "No fresh selected-window frame after the vision model finished.", proposal, visionMs, 0, 0, 0, total, proposal.Confidence);
            var pre = VisualGrounding.Validate(proposal, observation, latestAfterInference.Info, latestAfterInference.Revision, approved: false, DateTimeOffset.UtcNow, requireApproval: false);
            if (!pre.Allowed)
                return Finish(false, "rejected", pre.Reason, proposal, visionMs, 0, 0, 0, total, proposal.Confidence);

            showOverlay?.Invoke(proposal);
            update(OperatorState.AwaitingApproval, $"Awaiting approval for visual target: {proposal.Description}");
            var approveWatch = Stopwatch.StartNew();
            bool approved = await approve(proposal, token);
            approveWatch.Stop();
            approvalMs = approveWatch.Elapsed.TotalMilliseconds;
            if (!approved)
                return Finish(false, "declined", "Visual target was declined. No click was sent.", proposal, visionMs, approvalMs, 0, 0, total, proposal.Confidence);

            // The guidance outline is painted over the window. Hide it before the post-approval frame
            // check, so its pixels do not count as a frame change and the click sees the real control.
            showOverlay?.Invoke(null);
            token.ThrowIfCancellationRequested();
            if (!Desktop.IsCurrent(window) && (!Desktop.ForegroundIsOwnProcess() || !restoreFocus()))
                return Finish(false, "rejected", "Could not restore focus to the authorized window.", proposal, visionMs, approvalMs, 0, 0, total, proposal.Confidence);
            // Let the overlay disappear and the window become active again before comparing pixels.
            await Task.Delay(SettleMs, token);

            // Fresh frame and observation after approval: any change between proposal and dispatch rejects the target.
            FreshFrame? latest = null;
            for (int attempt = 0; attempt < 15; attempt++)
            {
                latest = await getFreshFrame(token);
                if (latest != null && latest.Info.Session == fresh.Info.Session &&
                    DateTimeOffset.UtcNow - latest.Info.At <= VisualGrounding.FrameFreshness)
                    break;
                await Task.Delay(100, token);
            }
            if (latest == null)
                return Finish(false, "rejected", "No fresh frame after approval.", proposal, visionMs, approvalMs, 0, 0, total, proposal.Confidence);
            if (!Desktop.IsCurrent(window))
                return Finish(false, "rejected", "Authorized window is not in the foreground.", proposal, visionMs, approvalMs, 0, 0, total, proposal.Confidence);

            var currentObs = await Desktop.ObserveAsync(window, token);
            var check = VisualGrounding.Validate(proposal, currentObs, latest.Info, latest.Revision, approved: true, DateTimeOffset.UtcNow);
            if (!check.Allowed)
                return Finish(false, "rejected", check.Reason, proposal, visionMs, approvalMs, 0, 0, total, proposal.Confidence);
            // Approval can take a long time: the session, its action budget and the executable identity are checked again.
            var dispatchSession = VisualGrounding.ValidateSession(session, currentObs, DateTimeOffset.UtcNow);
            if (!dispatchSession.Allowed)
                return Finish(false, "rejected", dispatchSession.Reason, proposal, visionMs, approvalMs, 0, 0, total, proposal.Confidence);
            var (dispatchExe, dispatchFamily, dispatchOwner, dispatchStarted) = SemanticAdapter.InspectWindowIdentity(window);
            if (dispatchOwner != session.Owner || dispatchStarted != session.OwnerStart ||
                !ProfileRegistry.VerifyIdentity(session.Profile, dispatchExe, dispatchFamily))
                return Finish(false, "rejected", "Application executable identity mismatch.", proposal, visionMs, approvalMs, 0, 0, total, proposal.Confidence);

            var screen = VisualGrounding.ToScreen(proposal, currentObs);
            var center = VisualGrounding.Center(screen);
            var point = new Point(center.X, center.Y);
            Desktop.RequireOrdinaryWindow(window);
            using var guard = new InputGuard();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, guard.Interrupted);
            await Task.Delay(140, linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            // Record the input stamp after the guard hook is installed and settled, like the semantic engine.
            // The guard cancels on any human input; the stamp re-check protects the pointer path itself.
            uint stamp = Desktop.InputStamp;

            update(OperatorState.Executing, $"Clicking visual target: {proposal.Description}…");
            var dispatchWatch = Stopwatch.StartNew();
            try
            {
                beforeDispatch?.Invoke();
                await PhysicalInput.ClickPointAsync(window, currentObs, point, stamp, linked.Token);
            }
            catch (OperationCanceledException) when (guard.Interrupted.IsCancellationRequested)
            {
                update(OperatorState.Interrupted, "User took control. Visual click cancelled.");
                throw new OperationCanceledException("User interrupted.");
            }
            dispatchWatch.Stop();
            dispatchMs = dispatchWatch.Elapsed.TotalMilliseconds;

            update(OperatorState.Verifying, "Verifying application state after the visual click…");
            var verifyWatch = Stopwatch.StartNew();
            await Task.Delay(SettleMs, linked.Token);
            Observation after;
            try
            {
                after = await Desktop.ObserveAsync(window, linked.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                verifyWatch.Stop();
                return Finish(false, "unverified", "Could not re-observe the authorized window after the click: " + ex.Message, proposal, visionMs, approvalMs, dispatchMs, verifyWatch.Elapsed.TotalMilliseconds, total, proposal.Confidence);
            }
            linked.Token.ThrowIfCancellationRequested();
            var outcome = VisualGrounding.VerifyOutcome(currentObs, after, point.X, point.Y, expectedLabel);
            verifyWatch.Stop();
            verificationMs = verifyWatch.Elapsed.TotalMilliseconds;
            if (!outcome.Verified)
                return Finish(false, "unverified", outcome.Detail, proposal, visionMs, approvalMs, dispatchMs, verificationMs, total, proposal.Confidence);
            return Finish(true, "verified", outcome.Detail, proposal, visionMs, approvalMs, dispatchMs, verificationMs, total, proposal.Confidence);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            return Finish(false, "rejected", "Visual grounding time budget expired.", null, visionMs, approvalMs, dispatchMs, verificationMs, total, 0);
        }
        finally
        {
            showOverlay?.Invoke(null);
        }
    }

    private static VisualGroundingResult Finish(bool completed, string status, string detail, VisualTargetProposal? proposal,
        double visionMs, double approvalMs, double dispatchMs, double verificationMs, Stopwatch total, double confidence) =>
        new(completed, status, detail, proposal, visionMs, approvalMs, dispatchMs, verificationMs, total.Elapsed.TotalMilliseconds, confidence);
}
