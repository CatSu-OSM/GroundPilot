namespace GroundPilot.Core;

public enum RouteKind { Deterministic, TextModel, OcrAssisted, VisionModel, Clarification }

public sealed record RouteDecision(RouteKind Route, string Reason);

public static class AdaptiveRouter
{
    public static RouteDecision Select(
        bool deterministicMatch,
        bool modelAvailable,
        bool ocrAvailable,
        bool semanticSufficient,
        bool ocrSufficient,
        bool visionAvailable,
        bool visionNeeded)
    {
        if (deterministicMatch)
            return new(RouteKind.Deterministic, "Unambiguous deterministic match.");
        if (modelAvailable)
        {
            if (semanticSufficient)
                return new(RouteKind.TextModel, "Local text model reasoning over semantic controls.");
            if (ocrAvailable && ocrSufficient)
                return new(RouteKind.OcrAssisted, "Semantic controls do not cover the request; OCR text supplements the local text model.");
            if (visionNeeded && visionAvailable)
                return new(RouteKind.VisionModel, "Semantic and OCR information are insufficient; use the local vision model.");
            if (ocrAvailable)
                return new(RouteKind.OcrAssisted, "Local text model reasoning with available OCR text.");
            return new(RouteKind.TextModel, "Local text model reasoning; semantic and OCR data may be limited.");
        }
        if (visionNeeded && visionAvailable)
            return new(RouteKind.VisionModel, "Vision model required for a visual target.");
        return new(RouteKind.Clarification, "No reliable route is available; ask the user to clarify the intended action.");
    }

    public static string Label(RouteKind route) => route switch
    {
        RouteKind.Deterministic => "Deterministic",
        RouteKind.TextModel => "TextModel",
        RouteKind.OcrAssisted => "OcrAssisted",
        RouteKind.VisionModel => "VisionModel",
        _ => "Clarification"
    };
}

// Latency and success statistics per route. One instance per application process or trial.
public sealed class RouteMetrics
{
    private sealed record Row(int Attempts, int Successes, double TotalMs, double LastMs, double MinMs, double MaxMs);
    private readonly object gate = new();
    private readonly Dictionary<RouteKind, Row> rows = new();

    public void Record(RouteKind route, bool success, double elapsedMs)
    {
        double ms = Math.Max(0, elapsedMs);
        lock (gate)
        {
            rows.TryGetValue(route, out var row);
            row ??= new Row(0, 0, 0, 0, ms, ms);
            rows[route] = new Row(row.Attempts + 1, row.Successes + (success ? 1 : 0), row.TotalMs + ms, ms,
                Math.Min(row.MinMs, ms), Math.Max(row.MaxMs, ms));
        }
    }

    public (int Attempts, int Successes, double AverageMs) Snapshot(RouteKind route)
    {
        lock (gate)
        {
            if (!rows.TryGetValue(route, out var row) || row.Attempts == 0) return (0, 0, 0);
            return (row.Attempts, row.Successes, row.TotalMs / row.Attempts);
        }
    }

    public string Summary()
    {
        lock (gate)
        {
            if (rows.Count == 0) return "No routes measured.";
            return string.Join(" · ", rows.OrderBy(pair => pair.Key).Select(pair =>
                $"{pair.Key}: {pair.Value.Successes}/{pair.Value.Attempts} ok, avg {pair.Value.TotalMs / Math.Max(1, pair.Value.Attempts):F0} ms, min {pair.Value.MinMs:F0}, max {pair.Value.MaxMs:F0}"));
        }
    }
}
