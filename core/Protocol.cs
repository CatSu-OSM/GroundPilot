using System.Text.Json;
using System.Text.Json.Serialization;

namespace GroundPilot.Core;

public enum Mode { Observe, Guide, Copilot }
public sealed record Target(string Id, string Label, string Kind, int X, int Y, int Width, int Height, bool Enabled, bool Password, string? Value);
public sealed record Observation(long Window, int Process, string Title, DateTimeOffset At, Target[] Targets);
public sealed record Proposal(string Type, string? TargetId = null, string? Text = null);
public sealed record Decision(bool Allowed, string Reason);
public sealed record Result(string Status, string Detail);
public static class Protocol
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public static Proposal Parse(string json) => JsonSerializer.Deserialize<Proposal>(json, Json) ?? throw new FormatException("Missing proposal.");
}
public interface IPlanner
{
    Task<Proposal> PlanAsync(string instruction, Observation observation, IReadOnlyList<string> history, CancellationToken ct);
}
public sealed class PermissionBroker
{
    public Decision Check(Mode mode, Observation original, Observation current, Proposal action, bool approved, DateTimeOffset now)
    {
        if (action.Type is not ("report" or "highlight" or "click_element" or "type_text")) return new(false, "Unknown action.");
        if (original.Window == 0 || original.Window != current.Window || original.Process != current.Process) return new(false, "Window identity changed.");
        if (original.At > now || current.At > now || now - original.At > TimeSpan.FromSeconds(30) || now - current.At > TimeSpan.FromSeconds(3)) return new(false, "Observation expired or invalid.");
        if (action.Type == "report") return new(true, "Read-only.");
        if (mode == Mode.Observe || (mode == Mode.Guide && action.Type != "highlight")) return new(false, "Mode does not permit this action.");
        if (!Enum.IsDefined(mode)) return new(false, "Unknown mode.");
        var priorMatches = original.Targets.Where(t => t.Id == action.TargetId).Take(2).ToArray();
        var currentMatches = current.Targets.Where(t => t.Id == action.TargetId).Take(2).ToArray();
        if (priorMatches.Length != 1 || currentMatches.Length != 1) return new(false, "Target identity missing or ambiguous.");
        var old = priorMatches[0];
        var fresh = currentMatches[0];
        if (old is null || fresh is null || old != fresh || fresh.Password || !fresh.Enabled) return new(false, "Target unavailable, changed, disabled or sensitive.");
        if (fresh.Width <= 0 || fresh.Height <= 0) return new(false, "Target has no visible bounds.");
        if (action.Type == "highlight") return new(true, "Guidance only.");
        if (!approved) return new(false, "Explicit per-action approval required.");
        if (action.Type == "type_text" && (fresh.Kind != "Edit" || action.Text is null || action.Text.Length is < 1 or > 512 || action.Text.Any(char.IsControl))) return new(false, "Only short plain text in an observed non-password edit control.");
        if (action.Type == "click_element" && fresh.Kind is not ("Button" or "CheckBox" or "RadioButton" or "TabItem" or "MenuItem" or "Hyperlink" or "ListItem")) return new(false, "Unsupported click target.");
        return new(true, "Approved bounded action.");
    }
}
public static class Verification
{
    public static Result Compare(Observation before, Observation after, Proposal action)
    {
        if (before.Window != after.Window || before.Process != after.Process)
            return new("unverified", "Window identity changed; inspect manually.");
        if (action.Type == "type_text")
            return after.Targets.Count(t => t.Id == action.TargetId) == 1 &&
                after.Targets.Any(t => t.Id == action.TargetId && t.Value == action.Text)
                ? new("verified", "Observed exact requested text.")
                : new("unverified", "Text dispatched but exact resulting value could not be observed.");
        // Changes in traversal order alone do not establish a change in UI state.
        return !before.Targets.OrderBy(t => t.Id).SequenceEqual(after.Targets.OrderBy(t => t.Id)) || before.Title != after.Title
            ? new("changed", "UI changed after action; intended outcome needs user verification.")
            : new("unverified", "No semantic change observed; inspect before continuing.");
    }
}
public sealed class LocalPlanner : IPlanner
{
    public Task<Proposal> PlanAsync(string instruction, Observation observation, IReadOnlyList<string> history, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var input = instruction.Trim();
        if (input.Equals("what can you see?", StringComparison.OrdinalIgnoreCase) || input.Equals("inspect", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(new Proposal("report", Text: observation.Title + ": " + string.Join(", ", observation.Targets.Select(t => t.Label).Where(s => s.Length > 0))));
        foreach (var (prefix, type) in new[] { ("click ", "click_element"), ("highlight ", "highlight"), ("find ", "highlight") })
            if (input.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(new Proposal(type, Find(input[prefix.Length..], observation).Id));
        if (input.StartsWith("type ", StringComparison.OrdinalIgnoreCase))
        {
            var edit = observation.Targets.Where(t => t.Kind == "Edit" && t.Enabled && !t.Password).ToArray();
            if (edit.Length != 1) throw new InvalidOperationException("There must be exactly one visible editable field for the built-in planner.");
            return Task.FromResult(new Proposal("type_text", edit[0].Id, input[5..]));
        }
        throw new InvalidOperationException("Try 'inspect', 'highlight <label>', 'click <label>' or 'type <text>', or choose an Ollama model.");
    }
    private static Target Find(string label, Observation observation)
    {
        var matches = observation.Targets.Where(t => t.Enabled && !t.Password && t.Label.Equals(label.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidOperationException("Use a unique exact visible control label.");
    }
}
