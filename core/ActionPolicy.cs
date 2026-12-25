namespace GroundPilot.Core;

public enum OperatorState { Idle, Preparing, Replanning, Interrupted, Observing, Planning, AwaitingApproval, Executing, Verifying, Paused, Cancelled, Completed, Failed }
public enum ActionRisk { ReadOnly, Navigation, Edit, Restricted }

public static class ActionPolicy
{
    public static ActionRisk Risk(Observation state, Target target, Proposal action)
    {
        if (action.Type is "report" or "highlight") return ActionRisk.ReadOnly;
        if (!state.Workspace) return ActionRisk.Restricted;
        if (action.Type == "move" && target.Kind is "Button" or "Edit" or "List" or "Text" or "Pane")
            return ActionRisk.Navigation;
        if (action.Type == "scroll" && target.Kind is "Document" or "List" or "DataGrid" or "Tree")
            return ActionRisk.Navigation;
        return action.Type switch
        {
            "click_element" when target.Label is "Toggle status" or "Practice check" => ActionRisk.Edit,
            "type_text" when target.Label == "Demo text" => ActionRisk.Edit,
            "press" when target.Label is "Demo text" or "Practice check" or "Toggle status" => ActionRisk.Edit,
            "slider" when target.Kind == "Slider" => ActionRisk.Edit,
            "scroll" or "tap" or "double" or "right" or "drag" when target.Label == "Practice pad" => ActionRisk.Navigation,
            _ => ActionRisk.Restricted
        };
    }

    public static Decision Validate(Observation state, Target target, Proposal action)
    {
        bool valid = action.Type switch
        {
            "press" => target.Focused && (action.Text is "tab" or "shift+tab" or "f10" or "alt+p" or "escape" ||
                target.Kind == "Edit" && action.Text is "ctrl+a" or "backspace" or "delete" or "left" or "right" or "home" or "end" or "shift+right"),
            "scroll" => action.Text is "up" or "down" or "left" or "right",
            "slider" => int.TryParse(action.Text, out int value) && value is >= 0 and <= 100 && action.Text == value.ToString(),
            "type_text" => target.Kind == "Edit" && target.Value != null,
            _ => action.Text == null
        };
        if (!valid || action.Expected != null && (action.Kind != ActionKind.Click || action.Expected.Length is 0 or > 160 || state.Targets.Any(t => t.Label == action.Expected))) return new(false, "Unsupported action parameters.");
        var risk = Risk(state, target, action);
        return risk == ActionRisk.Restricted ? new(false, "This control needs specialized authorization.")
            : new(true, risk.ToString());
    }
}
