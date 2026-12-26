using System.Text.Json;
using System.Text.Json.Serialization;

namespace GroundPilot.Core;

public enum Mode { Observe, Guide, Copilot, Supervised }
public sealed record Target(
    string Id,
    string Label,
    string Kind,
    int X,
    int Y,
    int Width,
    int Height,
    bool Enabled,
    bool Password,
    string? Value,
    bool Focused = false,
    string AutomationId = "",
    string[]? Patterns = null,
    bool IsReadOnly = false,
    bool? Expanded = null,
    bool? Selected = null,
    string? ToggleState = null,
    double? RangeValue = null,
    double? RangeMin = null,
    double? RangeMax = null)
{
    public bool HasPattern(string pattern) =>
        Patterns != null && Patterns.Any(p => p.Equals(pattern, StringComparison.OrdinalIgnoreCase));

    public static bool EquivalentIgnoringFocus(Target a, Target b) =>
        a with { Focused = b.Focused, Patterns = b.Patterns } == b &&
        (a.Patterns ?? []).SequenceEqual(b.Patterns ?? [], StringComparer.OrdinalIgnoreCase);

    public static bool ExactMatch(Target a, Target b) =>
        a.Focused == b.Focused && EquivalentIgnoringFocus(a, b);
}
public sealed record Observation(long Window, int Process, string Title, DateTimeOffset At, Target[] Targets, PixelRegion? Bounds = null, uint Dpi = 0, bool Workspace = false);
public enum ActionKind { Unknown, Report, Highlight, Click, ReplaceText, Press, Scroll, Slider, Move, DoubleClick, RightClick, Drag, Tap }
public sealed record Proposal(string Type, string? TargetId = null, string? Text = null, int Version = 1, string? Expected = null)
{
    [JsonIgnore] public ActionKind Kind => Type switch
    {
        "report" => ActionKind.Report, "highlight" => ActionKind.Highlight, "click_element" => ActionKind.Click,
        "type_text" => ActionKind.ReplaceText, "press" => ActionKind.Press, "scroll" => ActionKind.Scroll,
        "slider" => ActionKind.Slider, "move" => ActionKind.Move, "double" => ActionKind.DoubleClick,
        "right" => ActionKind.RightClick, "drag" => ActionKind.Drag, "tap" => ActionKind.Tap,
        _ => ActionKind.Unknown
    };
}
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
public sealed partial class PermissionBroker
{
    public Decision Check(Mode mode, Observation original, Observation current, Proposal action, bool approved, DateTimeOffset now)
    {
        if (!Enum.IsDefined(mode) || action.Version != 1 || action.Kind == ActionKind.Unknown)
            return new(false, "Unknown mode or action version.");
        if (original.Bounds != current.Bounds || original.Dpi != current.Dpi || original.Workspace != current.Workspace)
            return new(false, "Window geometry or scope changed.");
        if (original.Window == 0 || original.Window != current.Window || original.Process != current.Process) return new(false, "Window identity changed.");
        if (original.At > now || current.At > now || now - original.At > TimeSpan.FromSeconds(30) || now - current.At > TimeSpan.FromSeconds(3)) return new(false, "Observation expired or invalid.");
        if (action.Type == "report") return new(true, "Read-only.");
        if (mode is Mode.Observe or Mode.Supervised || (mode == Mode.Guide && action.Type != "highlight")) return new(false, "Mode does not permit this action.");
        if (original.Title != current.Title) return new(false, "Window title changed.");
        var priorMatches = original.Targets.Where(t => t.Id == action.TargetId).Take(2).ToArray();
        var currentMatches = current.Targets.Where(t => t.Id == action.TargetId).Take(2).ToArray();
        if (priorMatches.Length != 1 || currentMatches.Length != 1) return new(false, "Target identity missing or ambiguous.");
        var old = priorMatches[0];
        var fresh = currentMatches[0];
        if (old is null || fresh is null || !Target.EquivalentIgnoringFocus(old, fresh) || fresh.Password || !fresh.Enabled) return new(false, "Target unavailable, changed, disabled or sensitive.");
        if (fresh.Width <= 0 || fresh.Height <= 0) return new(false, "Target has no visible bounds.");
        if (action.Type == "highlight") return new(true, "Guidance only.");
        if (action.Kind == ActionKind.Press && !old.Focused) return new(false, "Original control lacked focus.");
        if (!approved) return new(false, "Explicit per-action approval required.");
        if (action.Type == "type_text" && (fresh.Kind != "Edit" || action.Text is null || action.Text.Length is < 1 or > 512 || action.Text.Any(char.IsControl))) return new(false, "Only short plain text in an observed non-password edit control.");
        if (action.Type == "click_element" && fresh.Kind is not ("Button" or "CheckBox" or "RadioButton" or "TabItem" or "MenuItem" or "Hyperlink" or "ListItem")) return new(false, "Unsupported click target.");
        return ActionPolicy.Validate(original, fresh, action);
    }
}
public static class Verification
{
    public static Result Compare(Observation before, Observation after, Proposal action)
    {
        if (before.Window != after.Window || before.Process != after.Process || before.Bounds != after.Bounds || before.Dpi != after.Dpi || before.Workspace != after.Workspace)
            return new("unverified", "Window identity changed; inspect manually.");
        var control = after.Targets.SingleOrDefault(t => t.Id == action.TargetId);
        if (action.Expected is { } label && !before.Targets.Any(t => t.Label == label) && after.Targets.Count(t => t.Label == label) == 1)
            return new("verified", "Expected control visible.");
        if (action.Expected != null) return new("unverified", "Expected control absent or ambiguous.");
        if (before.Workspace)
        {
            string? expected = action.Type switch
            {
                "tap" => "Single click", "double" => "Double click", "drag" => "Drop complete",
                "right" => "Right click", "press" when action.Text == "alt+p" => "Practice menu open",
                "click_element" when control?.Label == "Toggle status" =>
                    before.Targets.Any(t => t.Kind == "Text" && t.Label == "Waiting") ? "Changed" : "Waiting",
                _ => null
            };
            if (after.Targets.Any(t => t.Kind == "Text" &&
                (t.Label == expected || action.Type == "scroll" && t.Label.StartsWith("Scroll ", StringComparison.Ordinal)) &&
                before.Targets.Any(old => old.Id == t.Id && old.Label != t.Label)))
                return new("verified", "Workspace reported the expected action.");
        }
        if (action.Type == "slider" && control?.Value == action.Text)
            return new("verified", "Slider reached requested value.");
        if (action.Type == "click_element" && control is { Kind:"CheckBox", Value:"On" } &&
            before.Targets.Any(t => t.Id == control.Id && t.Value == "Off"))
            return new("verified", "Checkbox checked.");
        if (action.Type == "press" && action.Text is "tab" or "shift+tab" &&
            after.Targets.Any(t => t.Focused && t.Id != action.TargetId))
            return new("verified", "Focus moved.");
        if (action.Type == "type_text")
            return after.Targets.Count(t => t.Id == action.TargetId) == 1 &&
                after.Targets.Any(t => t.Id == action.TargetId && t.Value == action.Text)
                ? new("verified", "Observed exact requested text.")
                : new("unverified", "Text dispatched but exact resulting value could not be observed.");
        // Changes in traversal order alone do not establish a change in UI state.
        var beforeOrdered = before.Targets.OrderBy(t => t.Id).ToArray();
        var afterOrdered = after.Targets.OrderBy(t => t.Id).ToArray();
        bool targetsChanged = beforeOrdered.Length != afterOrdered.Length ||
            beforeOrdered.Zip(afterOrdered).Any(pair => !Target.ExactMatch(pair.First, pair.Second));
        return targetsChanged || before.Title != after.Title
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
        var tokens = input.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length >= 2)
        {
            var verb = tokens[0].ToLowerInvariant();
            if (verb == "press" && tokens.Length == 2)
                return Task.FromResult(new Proposal(verb, observation.Targets.Single(t => t.Focused).Id, tokens[1].ToLowerInvariant()));
            if (verb is "scroll" or "slider" && tokens.Length == 3)
                return Task.FromResult(new Proposal(verb, Find(tokens[2], observation).Id, tokens[1].ToLowerInvariant()));
            if (verb is "move" or "double" or "right" or "drag" or "tap")
                return Task.FromResult(new Proposal(verb, Find(input[(verb.Length + 1)..], observation).Id));
        }
        throw new InvalidOperationException("Try 'inspect', 'highlight <label>', 'click <label>' or 'type <text>', or choose an Ollama model.");
    }
    private static Target Find(string label, Observation observation)
    {
        var matches = observation.Targets.Where(t => t.Enabled && !t.Password && t.Label.Equals(label.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidOperationException("Use a unique exact visible control label.");
    }
}
