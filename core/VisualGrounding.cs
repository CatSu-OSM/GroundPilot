using System.Text.RegularExpressions;

namespace GroundPilot.Core;

// A visual target comes from a model interpretation of one specific selected-window frame.
// It never carries execution authority by itself; VisualGrounding.Validate must pass before
// any pointer dispatch, and the dispatch is a single approved left click at the region center.
public sealed record VisualTargetProposal(
    string Id,
    string Description,
    PixelRegion WindowRegion,
    double Confidence,
    Guid FrameSession,
    long FrameId,
    long FrameRevision,
    DateTimeOffset FrameAt,
    long Window,
    int Process,
    PixelRegion? WindowBounds,
    uint Dpi,
    string? SemanticTargetId = null,
    DateTimeOffset ProposedAt = default);

public sealed record VisualGroundingCheck(bool Allowed, string Reason);

public static class VisualGrounding
{
    public const double MinimumConfidence = 0.7;
    public const int MinimumRegionSize = 4;
    public static readonly TimeSpan FrameFreshness = TimeSpan.FromSeconds(3);
    // Long enough to read the overlay and click Approve, plus a margin after approval.
    public static readonly TimeSpan ProposalLifetime = TimeSpan.FromSeconds(30);

    public static VisualTargetProposal? FromVision(
        VisionObservation vision,
        FrameInfo frame,
        long frameRevision,
        Observation observation,
        string? semanticTargetId = null,
        DateTimeOffset? proposedAt = null)
    {
        if (vision.WindowRegion is not { } region) return null;
        return new VisualTargetProposal(
            Guid.NewGuid().ToString("N")[..8],
            vision.Description.Trim(),
            region,
            vision.Confidence ?? 0,
            frame.Session,
            frame.Id,
            frameRevision,
            frame.At,
            observation.Window,
            observation.Process,
            observation.Bounds,
            observation.Dpi,
            semanticTargetId,
            proposedAt ?? DateTimeOffset.UtcNow);
    }

    public static bool IsRestrictedDescription(string? description) => IsRestrictedText(description);

    // Typed objective prefix that selects supervised visual grounding instead of a read-only description.
    public const string VisualClickPrefix = "visually click ";

    public static bool IsVisualClickObjective(string? text) =>
        text is not null && text.TrimStart().StartsWith(VisualClickPrefix, StringComparison.OrdinalIgnoreCase);

    // A typed visual-click objective reaches supervised visual grounding only when the vision option is on
    // and an authorized dynamic session is active; every other case stays a read-only description or an error.
    public static bool RoutesToVisualGrounding(Mode mode, bool hasDynamicSession, bool hasGrant, bool visionChecked, string? objective) =>
        mode == Mode.Supervised && hasDynamicSession && !hasGrant && visionChecked && IsVisualClickObjective(objective);

    // Pixels hashed for frame-change detection: the visible frame inside the transparent window-frame
    // margins, minus a corner margin that also excludes rounded-corner cut-outs. Null when too small.
    public static PixelRegion? FrameHashArea(int width, int height, int insetLeft, int insetTop, int insetRight, int insetBottom, int cornerMargin)
    {
        if (insetLeft < 0 || insetTop < 0 || insetRight < 0 || insetBottom < 0 || cornerMargin < 0) return null;
        int x = insetLeft + cornerMargin, y = insetTop + cornerMargin;
        int hashWidth = width - x - insetRight - cornerMargin, hashHeight = height - y - insetBottom - cornerMargin;
        return hashWidth > 0 && hashHeight > 0 ? new PixelRegion(x, y, hashWidth, hashHeight) : null;
    }

    private static bool IsRestrictedText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return ProfileRegistry.DefaultRestrictedKeywords.Any(keyword =>
            Regex.IsMatch(text, $@"\b{Regex.Escape(keyword)}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
    }

    // A visual click is allowed only inside an active, write-enabled, bounded session for the same window and process.
    public static VisualGroundingCheck ValidateSession(AuthorizedSession session, Observation observation, DateTimeOffset now)
    {
        if (observation.Window == 0 || observation.Window != session.Window || observation.Process != session.Process)
            return new(false, "Observation does not belong to the authorized window.");
        if (!session.IsActiveAt(now))
            return new(false, "Authorized session expired or invalid.");
        if (session.Profile.ReadOnly || !session.AllowWrite || !session.Profile.AllowsCategory(ActionRisk.Edit))
            return new(false, "The authorized session does not permit supervised visual interaction.");
        if (session.RemainingActions <= 0)
            return new(false, "Session action budget exhausted.");
        return new(true, "Visual session authorized.");
    }

    public static VisualGroundingCheck Validate(
        VisualTargetProposal proposal,
        Observation current,
        FrameInfo? latestFrame,
        long latestRevision,
        bool approved,
        DateTimeOffset now,
        bool requireApproval = true)
    {
        if (proposal.Window != current.Window || proposal.Process != current.Process)
            return new(false, "Window identity changed since the frame was captured.");
        if (latestFrame is null)
            return new(false, "No current selected-window frame.");
        if (latestFrame.Session != proposal.FrameSession)
            return new(false, "Proposal does not belong to the current capture session.");
        if (latestRevision != proposal.FrameRevision)
            return new(false, "Frame changed between proposal and dispatch.");
        if (latestFrame.At > now || proposal.FrameAt > now || now - latestFrame.At > FrameFreshness)
            return new(false, "Frame is stale; capture a fresh frame.");
        if (proposal.ProposedAt == default || proposal.ProposedAt > now || now - proposal.ProposedAt > ProposalLifetime)
            return new(false, "Visual target proposal expired.");
        if (current.Bounds is not { } bounds)
            return new(false, "Window bounds unavailable.");
        if (proposal.WindowBounds != bounds)
            return new(false, "Window bounds changed since the proposal.");
        if (proposal.Dpi != current.Dpi || latestFrame.Dpi != current.Dpi)
            return new(false, "Display scaling changed since the proposal.");
        if (latestFrame.Width != bounds.Width || latestFrame.Height != bounds.Height)
            return new(false, "Frame size does not match the window size.");
        if (latestFrame.ScreenBounds is { } screen && screen != bounds)
            return new(false, "Frame screen placement does not match the window bounds.");
        if (!double.IsFinite(proposal.Confidence) || proposal.Confidence < MinimumConfidence)
            return new(false, "Visual target confidence is below the threshold.");
        if (string.IsNullOrWhiteSpace(proposal.Description) || proposal.Description.Length > 200)
            return new(false, "Visual target description is missing or too long.");
        if (IsRestrictedDescription(proposal.Description))
            return new(false, "Visual target description matches a restricted operation.");
        var region = proposal.WindowRegion;
        if (region.Width < MinimumRegionSize || region.Height < MinimumRegionSize)
            return new(false, "Proposed region is too small to be a reliable target.");
        if (region.X < 0 || region.Y < 0 || (long)region.X + region.Width > latestFrame.Width || (long)region.Y + region.Height > latestFrame.Height)
            return new(false, "Proposed region is outside the selected-window frame.");
        // A harmless description must not route a click onto a control that UI Automation marks as restricted.
        foreach (var target in current.Targets)
        {
            if (target.Password || target.Width <= 0 || target.Height <= 0) continue;
            if (!IsRestrictedText(target.Label) && !IsRestrictedText(target.AutomationId)) continue;
            if (region.X < target.X + target.Width && target.X < region.X + region.Width &&
                region.Y < target.Y + target.Height && target.Y < region.Y + region.Height)
                return new(false, "Proposed region overlaps a restricted semantic control.");
        }
        if (requireApproval && !approved)
            return new(false, "Explicit per-target approval is required.");
        return new(true, "Visual target validated.");
    }

    public static PixelRegion ToScreen(VisualTargetProposal proposal, Observation current)
    {
        if (current.Bounds is not { } bounds || proposal.WindowBounds != bounds)
            throw new InvalidOperationException("Window bounds changed.");
        var region = proposal.WindowRegion;
        return new PixelRegion(bounds.X + region.X, bounds.Y + region.Y, region.Width, region.Height);
    }

    public static (int X, int Y) Center(PixelRegion screenRegion) =>
        (screenRegion.X + screenRegion.Width / 2, screenRegion.Y + screenRegion.Height / 2);

    // Independent verification for a visual click: a fresh semantic observation must show a
    // real state change in the authorized window. A click without observed change is unverified.
    public static (bool Verified, string Detail) VerifyOutcome(Observation before, Observation after, int clickX, int clickY)
    {
        if (before.Window != after.Window || before.Process != after.Process || before.Bounds != after.Bounds || before.Dpi != after.Dpi)
            return (false, "Window identity or geometry changed during visual verification.");
        var oldTargets = before.Targets.OrderBy(t => t.Id).ToArray();
        var newTargets = after.Targets.OrderBy(t => t.Id).ToArray();
        if (oldTargets.Length != newTargets.Length)
            return (true, "Control set changed after the visual click.");
        for (int i = 0; i < oldTargets.Length; i++)
        {
            // A focus shift alone is not evidence that the click had its intended effect.
            if (!Target.EquivalentIgnoringFocus(oldTargets[i], newTargets[i]))
                return (true, "Control state changed after the visual click.");
        }
        if (before.Title != after.Title)
            return (true, "Window title changed after the visual click.");
        return (false, $"No independent state change observed after the visual click at ({clickX}, {clickY}).");
    }
}
