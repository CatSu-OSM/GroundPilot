using System.Globalization;
using System.Text.Json.Serialization;

namespace GroundPilot.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SemanticOp
{
    Inspect,
    FindControl,
    Focus,
    Invoke,
    Expand,
    Collapse,
    SelectItem,
    SetValue,
    ReadValue,
    SetSlider,
    Toggle,
    ReadSelection,
    NavigateMenu,
    VerifyOutcome
}

public sealed record SemanticAction(
    SemanticOp Op,
    string? TargetId = null,
    string? Value = null,
    string? ExpectedState = null,
    int Version = 1);

public static class SemanticCapabilities
{
    public static bool IsReadOnlyOp(SemanticOp op) =>
        op is SemanticOp.Inspect or SemanticOp.FindControl or SemanticOp.ReadValue or SemanticOp.ReadSelection or SemanticOp.VerifyOutcome;

    public static ActionRisk ClassifyRisk(SemanticOp op) => op switch
    {
        SemanticOp.Inspect or SemanticOp.FindControl or SemanticOp.ReadValue or SemanticOp.ReadSelection or SemanticOp.VerifyOutcome => ActionRisk.ReadOnly,
        SemanticOp.Focus or SemanticOp.Expand or SemanticOp.Collapse or SemanticOp.SelectItem or SemanticOp.NavigateMenu => ActionRisk.Navigation,
        SemanticOp.Invoke or SemanticOp.SetValue or SemanticOp.SetSlider or SemanticOp.Toggle => ActionRisk.Edit,
        _ => ActionRisk.Restricted
    };

    public static IReadOnlyList<SemanticOp> SupportedFor(Target target, AppProfile profile)
    {
        if (!target.Enabled || target.Password || target.Width <= 0 || target.Height <= 0)
            return [];
        if (!profile.AllowsControlType(target.Kind))
            return [];
        if (profile.IsRestrictedLabel(target.Label, target.AutomationId))
            return [SemanticOp.Inspect, SemanticOp.ReadValue];

        var ops = new List<SemanticOp> { SemanticOp.Inspect, SemanticOp.FindControl, SemanticOp.ReadValue };
        if (profile.AllowsCategory(ActionRisk.Navigation))
            ops.Add(SemanticOp.Focus);

        if (target.HasPattern("Invoke") && profile.AllowsPattern("Invoke") && target.Kind is "Button" or "MenuItem" or "Hyperlink")
            ops.Add(target.Kind == "MenuItem" ? SemanticOp.NavigateMenu : SemanticOp.Invoke);

        if (target.HasPattern("ExpandCollapse") && profile.AllowsPattern("ExpandCollapse"))
        {
            ops.Add(SemanticOp.Expand);
            ops.Add(SemanticOp.Collapse);
            if (target.Kind == "MenuItem")
                ops.Add(SemanticOp.NavigateMenu);
        }

        if (target.HasPattern("SelectionItem") && profile.AllowsPattern("SelectionItem"))
        {
            ops.Add(SemanticOp.ReadSelection);
            ops.Add(SemanticOp.SelectItem);
        }

        if (target.HasPattern("Selection") && profile.AllowsPattern("Selection"))
            ops.Add(SemanticOp.ReadSelection);

        if (target.HasPattern("Value") && profile.AllowsPattern("Value") && !target.IsReadOnly && profile.IsWritableKind(target.Kind) && target.Kind is "Edit" or "Document" or "ComboBox")
            ops.Add(SemanticOp.SetValue);

        if ((target.HasPattern("RangeValue") && profile.AllowsPattern("RangeValue") ||
             target.HasPattern("Value") && profile.AllowsPattern("Value")) &&
            !target.IsReadOnly && profile.IsWritableKind(target.Kind) && target.Kind == "Slider")
            ops.Add(SemanticOp.SetSlider);

        if (target.HasPattern("Toggle") && profile.AllowsPattern("Toggle") && profile.IsWritableKind(target.Kind) && target.Kind is "CheckBox" or "RadioButton" or "Button")
            ops.Add(SemanticOp.Toggle);

        return ops.Distinct().ToArray();
    }
}

public sealed partial class PermissionBroker
{
    public Decision CheckSemantic(
        AuthorizedSession session,
        Observation original,
        Observation current,
        SemanticAction action,
        bool approved,
        DateTimeOffset now,
        string? actualExe = null,
        string? actualPackageFamily = null)
    {
        if (action.Version != 1 || !Enum.IsDefined(action.Op))
            return new(false, "Unknown semantic action or version.");
        if (!session.IsActiveAt(now))
            return new(false, "Authorized session expired or invalid.");
        if (actualExe != null && !ProfileRegistry.VerifyIdentity(session.Profile, actualExe, actualPackageFamily))
            return new(false, "Application executable identity mismatch.");
        if (original.Window == 0 || original.Window != session.Window || original.Process != session.Process)
            return new(false, "Observation does not belong to the authorized window.");
        if (original.Window != current.Window || original.Process != current.Process ||
            original.Bounds != current.Bounds || original.Dpi != current.Dpi || original.Workspace != current.Workspace)
            return new(false, "Window identity or geometry changed.");
        if (original.At > now || current.At > now || now - original.At > TimeSpan.FromSeconds(30) || now - current.At > TimeSpan.FromSeconds(3))
            return new(false, "Observation expired or invalid.");

        if (action.Op is SemanticOp.Inspect or SemanticOp.VerifyOutcome)
            return new(true, "ReadOnly");

        if (session.RemainingActions <= 0)
            return new(false, "Session action budget exhausted.");

        if (string.IsNullOrWhiteSpace(action.TargetId))
            return new(false, "Target identity required.");

        var priorMatches = original.Targets.Where(t => t.Id == action.TargetId).Take(2).ToArray();
        var currentMatches = current.Targets.Where(t => t.Id == action.TargetId).Take(2).ToArray();
        if (priorMatches.Length != 1 || currentMatches.Length != 1)
            return new(false, "Target identity missing or ambiguous.");

        var old = priorMatches[0];
        var fresh = currentMatches[0];
        if (!Target.EquivalentIgnoringFocus(old, fresh) || fresh.Password || !fresh.Enabled)
            return new(false, "Target unavailable, changed, disabled or sensitive.");
        if (fresh.Width <= 0 || fresh.Height <= 0)
            return new(false, "Target has no visible bounds.");

        if (SemanticCapabilities.IsReadOnlyOp(action.Op))
            return new(true, "ReadOnly");

        if (session.Profile.ReadOnly)
            return new(false, "Application profile is read-only.");

        var risk = SemanticCapabilities.ClassifyRisk(action.Op);
        if (!session.Profile.AllowsCategory(risk))
            return new(false, $"Profile forbids {risk} operations.");

        if (risk == ActionRisk.Edit && !session.AllowWrite)
            return new(false, "Write permission not granted for this session.");

        if (session.Profile.IsRestrictedLabel(fresh.Label, fresh.AutomationId))
            return new(false, "Control label or identifier matches a restricted operation.");

        if (!string.IsNullOrEmpty(fresh.Label) && string.IsNullOrEmpty(fresh.AutomationId) &&
            current.Targets.Count(t => t.Enabled && !t.Password && t.Kind == fresh.Kind &&
                t.Label.Equals(fresh.Label, StringComparison.OrdinalIgnoreCase)) > 1)
            return new(false, "Ambiguous duplicate control label without unique AutomationId.");

        var supported = SemanticCapabilities.SupportedFor(fresh, session.Profile);
        if (!supported.Contains(action.Op))
            return new(false, $"Operation {action.Op} is not supported by control patterns or profile.");

        if (!approved)
            return new(false, "Explicit approval required.");

        if (action.Op == SemanticOp.SetValue)
        {
            if (action.Value is null || action.Value.Length > 512 || action.Value.Any(char.IsControl))
                return new(false, "Only short single-line plain text is permitted.");
            if (fresh.IsReadOnly)
                return new(false, "Control is read-only.");
        }

        if (action.Op == SemanticOp.SetSlider)
        {
            if (!double.TryParse(action.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) || !double.IsFinite(val))
                return new(false, "Slider value must be a finite number.");
            if (fresh.RangeMin.HasValue && val < fresh.RangeMin.Value || fresh.RangeMax.HasValue && val > fresh.RangeMax.Value)
                return new(false, "Slider value out of range.");
        }

        return new(true, risk.ToString());
    }
}
