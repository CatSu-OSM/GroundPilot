namespace GroundPilot.Core;

/// <summary>A single, in-memory approval for two fixed, canonical supervised recipes.</summary>
public sealed class CalculationTaskAuthorization
{
    private readonly TaskPlan calculator;
    private readonly TaskPlan notepad;
    private readonly HashSet<(Guid Plan, int Step)> dispatched = [];
    private readonly HashSet<long> activated = [];
    private readonly DateTimeOffset approvedAt;
    private bool resultVerified;

    private CalculationTaskAuthorization(TaskPlan calculator, TaskPlan notepad, DateTimeOffset approvedAt)
    {
        this.calculator = calculator with { Steps = [.. calculator.Steps] };
        this.notepad = notepad with { Steps = [.. notepad.Steps] };
        this.approvedAt = approvedAt;
    }

    public DateTimeOffset ExpiresAt => calculator.Deadline < notepad.Deadline ? calculator.Deadline : notepad.Deadline;
    public int ActionLimit => calculator.Steps.Length + notepad.Steps.Length + 2;

    // Issued by the host only after the user approves the displayed two-window objective.
    public static CalculationTaskAuthorization Issue(TaskPlan calculation, TaskPlan write, DateTimeOffset approvedAt)
    {
        if (calculation.Scope.App != AppKind.Calculator || write.Scope.App != AppKind.Notepad ||
            calculation.Scope.Window == 0 || write.Scope.Window == 0 || calculation.Scope.Window == write.Scope.Window ||
            calculation.Scope.Session == Guid.Empty || write.Scope.Session == Guid.Empty ||
            calculation.Scope.Session == write.Scope.Session || calculation.Id == write.Id ||
            calculation.Source != null || write.Source != null || !write.Scope.Edit || write.Scope.Save ||
            calculation.Deadline <= approvedAt || write.Deadline <= approvedAt ||
            calculation.Deadline > approvedAt.AddSeconds(60) || write.Deadline > approvedAt.AddSeconds(60) ||
            calculation.Deadline > calculation.Scope.Until || write.Deadline > write.Scope.Until ||
            !CalculationTransfer.IsSafeNumber(calculation.Outcome) ||
            write.Objective != $"Write \"{calculation.Outcome}\"" ||
            calculation.Steps.Length == 0 || write.Steps is not [{ Op: Operation.Write, Before: "" }] ||
            !Canonical(calculation) || !Canonical(write))
            throw new UnauthorizedAccessException("The calculation and blank-document write could not be bound to one approval.");
        return new(calculation, write, approvedAt);

        bool Canonical(TaskPlan plan)
        {
            var canonical = GoalPlanner.Build(plan.Objective, plan.Scope, approvedAt);
            return canonical.Outcome == plan.Outcome && canonical.Steps.SequenceEqual(plan.Steps);
        }
    }

    public bool AllowsPlan(TaskPlan plan, DateTimeOffset now) =>
        IsActive(now) && (Matches(calculator, plan) || resultVerified && Matches(notepad, plan));

    public bool AcceptVerifiedResult(string number, DateTimeOffset now)
    {
        if (!IsActive(now) || number != calculator.Outcome ||
            !dispatched.Contains((calculator.Id, calculator.Steps.Length - 1))) return false;
        resultVerified = true;
        return true;
    }

    public bool ReserveActivation(AppGrant scope, DateTimeOffset now) =>
        IsActive(now) && (calculator.Scope == scope || resultVerified && notepad.Scope == scope) && activated.Add(scope.Window);

    public bool ReserveStep(TaskPlan plan, int index, DateTimeOffset now) =>
        AllowsPlan(plan, now) && index >= 0 && index < plan.Steps.Length && dispatched.Add((plan.Id, index));

    private bool IsActive(DateTimeOffset now) => now >= approvedAt && now < ExpiresAt &&
        now < calculator.Scope.Until && now < notepad.Scope.Until;

    private static bool Matches(TaskPlan bound, TaskPlan input) =>
        bound.Id == input.Id && bound.Scope == input.Scope && bound.Objective == input.Objective &&
        bound.Outcome == input.Outcome && bound.Deadline == input.Deadline && bound.Source == input.Source &&
        bound.Version == input.Version && bound.Retries == input.Retries && bound.Steps.SequenceEqual(input.Steps);
}
