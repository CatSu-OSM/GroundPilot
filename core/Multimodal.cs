using System.Text;

namespace GroundPilot.Core;

// Where a perceived fact came from. Semantic facts come from UI Automation, OCR facts from
// recognized text, Vision facts are model interpretations, and VerifiedAction facts were
// independently confirmed after a dispatched action.
public enum FactSource { Semantic, Ocr, Vision, VerifiedAction }

public sealed record PerceivedFact(
    string Kind,
    string Summary,
    FactSource Source,
    DateTimeOffset At,
    double Confidence,
    string? TargetId = null,
    PixelRegion? Region = null);

public sealed record VerifiedActionRecord(
    string Action,
    string Target,
    string Detail,
    DateTimeOffset At);

public sealed record UnifiedState(
    Guid FrameSession,
    long FrameId,
    int FrameRevision,
    string Application,
    string WindowTitle,
    DateTimeOffset BuiltAt,
    Observation Semantic,
    FrameInfo? Frame,
    TextObservation? Ocr,
    VisionObservation? Vision,
    VisualChange Change,
    IReadOnlyList<VerifiedActionRecord> RecentVerified,
    IReadOnlyList<PerceivedFact> Facts)
{
    public int Count(FactSource source) => Facts.Count(f => f.Source == source && f.Kind != "control");
}

public static class UnifiedPerception
{
    private static readonly string[] StopWords =
    [
        "the", "and", "then", "with", "that", "this", "from", "into", "onto", "for", "set", "click", "check",
        "uncheck", "select", "choose", "expand", "collapse", "please", "make", "turn", "change", "value",
        "field", "button", "control", "option", "box", "list", "slider", "label", "what", "where", "which",
        "should", "would", "could", "have", "has", "was", "are", "not", "all", "one", "two", "use", "using"
    ];

    public static string DescribeTarget(Target target)
    {
        string summary = target.Kind switch
        {
            "Edit" or "Document" when target.Value != null => $"{target.Label} (text: {target.Value})",
            "CheckBox" or "RadioButton" => $"{target.Label} ({(target.ToggleState ?? target.Value ?? "Unknown")})",
            "Slider" => $"{target.Label} ({target.Value ?? target.RangeValue?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"})",
            _ => target.Label
        };
        if (target.Selected == true) summary += " (selected)";
        if (target.Expanded == true) summary += " (expanded)";
        return summary;
    }

    public static UnifiedState Build(
        string application,
        Observation semantic,
        FrameInfo? frame,
        TextObservation? ocr,
        VisionObservation? vision,
        VisualChange change,
        int frameRevision,
        IReadOnlyList<VerifiedActionRecord>? recentVerified = null)
    {
        var verified = (recentVerified ?? []).TakeLast(5).ToArray();
        var facts = new List<PerceivedFact>();

        // Semantic observations are the most reliable source.
        foreach (var target in semantic.Targets.Where(t => t.Enabled && !t.Password && t.Label.Length > 0).Take(60))
            facts.Add(new PerceivedFact("control", DescribeTarget(target), FactSource.Semantic, semantic.At, 1.0, target.Id));

        // OCR observations: keep text that semantic data does not already cover.
        if (ocr != null)
        {
            foreach (var region in ocr.Regions.Take(80))
            {
                string text = region.Text.Trim();
                if (text.Length == 0) continue;
                bool covered = semantic.Targets.Any(t =>
                    t.Label.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                    (t.Value?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false));
                if (covered) continue;
                double confidence = region.Confidence is { } c ? Math.Clamp(c / 100.0, 0, 1) : 0.5;
                facts.Add(new PerceivedFact("text", text, FactSource.Ocr, ocr.Source.At, confidence, null, region.WindowRegion));
            }
        }

        // Vision output is an interpretation, not an established fact.
        if (vision != null)
            facts.Add(new PerceivedFact("vision_interpretation", vision.Description, FactSource.Vision,
                frame?.At ?? semantic.At, vision.Confidence ?? 0.5, null, vision.WindowRegion));

        foreach (var action in verified)
            facts.Add(new PerceivedFact("verified_action", $"{action.Action} on {action.Target}: {action.Detail}",
                FactSource.VerifiedAction, action.At, 1.0));

        return new UnifiedState(
            frame?.Session ?? Guid.Empty,
            frame?.Id ?? 0,
            frameRevision,
            application,
            semantic.Title,
            DateTimeOffset.UtcNow,
            semantic,
            frame,
            ocr,
            vision,
            change,
            verified,
            facts);
    }

    public static string Describe(UnifiedState state)
    {
        var builder = new StringBuilder();
        builder.Append($"Observing {state.Application} — {state.WindowTitle}. ");
        var controls = state.Semantic.Targets
            .Where(t => t.Enabled && !t.Password && t.Label.Length > 0)
            .Take(12)
            .Select(DescribeTarget)
            .ToArray();
        builder.Append($"{state.Semantic.Targets.Length} accessible controls: {string.Join(", ", controls)}. ");
        if (state.Ocr is { } recognized)
        {
            var extra = state.Facts.Where(f => f.Source == FactSource.Ocr).Select(f => f.Summary).Take(12).ToArray();
            if (extra.Length > 0)
                builder.Append("OCR text without accessible text: " + string.Join(" ", extra) + ". ");
            else
                builder.Append($"{recognized.Regions.Count} OCR text regions; text matches accessible controls. ");
        }
        if (state.Vision != null)
            builder.Append("Visual model interpretation (not an established fact): " + state.Vision.Description + ". ");
        if (state.RecentVerified.Count > 0)
        {
            var last = state.RecentVerified[^1];
            builder.Append($"Last verified action: {last.Action} on {last.Target} — {last.Detail}. ");
        }
        return builder.ToString().Trim();
    }

    public static string[] Keywords(string objective)
    {
        if (string.IsNullOrWhiteSpace(objective)) return [];
        var words = objective.Split([' ', '\t', '\r', '\n', '"', '\'', ',', '.', ';', ':', '?', '!', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.Trim().ToLowerInvariant())
            .Where(word => word.Length >= 3 && !word.All(char.IsDigit) && !StopWords.Contains(word))
            .Distinct()
            .Take(8)
            .ToArray();
        return words;
    }

    // True when at least one objective keyword already appears in accessible control text.
    public static bool SemanticCovers(Observation observation, string objective)
    {
        var words = Keywords(StripQuoted(objective));
        if (words.Length == 0) return observation.Targets.Any(t => t.Enabled && !t.Password && t.Label.Length > 0);
        return observation.Targets.Any(t => t.Enabled && !t.Password &&
            words.Any(word =>
                t.Label.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                t.AutomationId.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                (t.Value?.Contains(word, StringComparison.OrdinalIgnoreCase) ?? false)));
    }

    public static bool OcrCovers(string[]? ocrText, string objective)
    {
        if (ocrText is null || ocrText.Length == 0) return false;
        var words = Keywords(StripQuoted(objective));
        if (words.Length == 0) return false;
        string combined = string.Join(" ", ocrText);
        return words.Any(word => combined.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    private static string StripQuoted(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, "\"[^\"]*\"", " ");
}
