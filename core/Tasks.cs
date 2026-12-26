using System.Text.RegularExpressions;

namespace GroundPilot.Core;

public enum AppKind { Notepad, Explorer, Calculator }
public enum Operation { Write, AppendMarker, SelectText, Undo, OpenMenu, CloseMenu, SaveCopy, Navigate, Details, Sort, SelectFile, Calculate }
public record AppGrant(Guid Session, AppKind App, string Exe, int Process, long Started, long Window,
    string Folder, bool Edit, bool Save, bool Batch, DateTimeOffset Until, int MaxActions = 16, int Seconds = 60, int Owner = 0, long OwnerStart = 0)
{
    public bool Allows(Operation op) => App switch
    {
        AppKind.Notepad => op switch {
            Operation.SaveCopy => Save && Edit,
            Operation.Write or Operation.AppendMarker or Operation.Undo => Edit,
            Operation.SelectText or Operation.OpenMenu or Operation.CloseMenu => true,
            _ => false },
        AppKind.Explorer => op is Operation.Navigate or Operation.Details or Operation.Sort or Operation.SelectFile,
        AppKind.Calculator => op == Operation.Calculate,
        _ => false
    };
}
public record TaskStep(Operation Op, string Argument, string Before, string Expected)
{
    public ActionRisk Risk => Op switch {
        Operation.SaveCopy => ActionRisk.Restricted,
        Operation.Write or Operation.AppendMarker or Operation.Undo => ActionRisk.Edit,
        _ => ActionRisk.Navigation };
    public string Control => Op switch {
        Operation.Calculate => "Button", Operation.Navigate or Operation.Sort or Operation.Details => "ShellFolderView",
        Operation.SelectFile => "ListItem", Operation.CloseMenu => "Menu", _ => "Document" };
}
public record TaskPlan(Guid Id, string Objective, AppGrant Scope, TaskStep[] Steps, string Outcome,
    DateTimeOffset Deadline, int Retries = 2, int Version = 1, string? Source = null);
public record StepApproval(Guid TaskId, Guid Session, int Index, TaskStep Step, DateTimeOffset Until, bool WholeTask);
public record StepResult(int Index, string Outcome, double DispatchMs, double VerificationMs);
public sealed class TaskRun(TaskPlan plan, CancellationToken token)
{
    public TaskPlan Plan { get; } = plan;
    public bool Cancelled => token.IsCancellationRequested;
    public List<StepResult> Results { get; } = [];
    public int Replans { get; private set; }
    public bool RetryRead(DateTimeOffset now) => !Cancelled && now < Plan.Deadline && Replans < Plan.Retries && ++Replans > 0;
    public bool Complete => !Cancelled && Plan.Steps.Length > 0 && Results.Count == Plan.Steps.Length &&
        Results.Select((r,i) => r.Index == i && r.Outcome == Plan.Steps[i].Expected).All(x => x) &&
        Results[^1].Outcome == Plan.Outcome;
}

public static class GoalPlanner
{
    public const string Draft = "Hello from GroundPliot.";
    public const string Corrected = "Hello from GroundPilot.";
    public static TaskPlan Build(string objective, AppGrant grant, DateTimeOffset now,string? source=null)
    {
        string goal = objective.Trim();
        if (goal.Length is 0 or > 240 || goal.Any(char.IsControl)) throw new FormatException("Use a short single-line objective.");
        bool Has(string pattern) => Regex.IsMatch(goal, @"\b(" + pattern + @")\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (Has("delete|remove|overwrite|send|upload|purchase|transfer|password|terminal|execute|run|shell|email"))
            throw new UnauthorizedAccessException("This objective is outside the task catalog.");
        var steps = new List<TaskStep>();
        void Add(Operation op, string arg, string before, string after) => steps.Add(new(op,arg,before,after));
        switch (grant.App)
        {
            case AppKind.Calculator:
                var m = Regex.Match(goal, @"^(?:(?:calculate|compute|what is|calculator|solve)\s+)?([0-9]{1,4})\s*(\+|plus|-|minus|times|\*|x)\s*([0-9]{1,4})\??$", RegexOptions.IgnoreCase);
                if (!m.Success) throw new FormatException("Try calculate 12 + 7.");
                int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[3].Value);
                string op = m.Groups[2].Value.ToLowerInvariant() switch { "+" or "plus" => "plusButton", "-" or "minus" => "minusButton", _ => "multiplyButton" };
                int answer = op == "plusButton" ? a+b : op == "minusButton" ? a-b : a*b;
                string display = "0";
                Add(Operation.Calculate,"clearButton","standard","0");
                void Number(int n)
                {
                    string digits = "";
                    foreach(char c in n.ToString())
                    {
                        digits += c;
                        Add(Operation.Calculate,$"num{c}Button",display,digits);
                        display = digits;
                    }
                }
                Number(a);
                Add(Operation.Calculate,op,display,display);
                Number(b);
                Add(Operation.Calculate,"equalButton",display,answer.ToString());
                break;
            case AppKind.Notepad:
                if(source!=null || goal.StartsWith("replace ",StringComparison.OrdinalIgnoreCase) || Has("then replace"))
                {
                    steps.AddRange(Adaptive.Compose(goal,source??""));
                    break;
                }
                if (!Has("write|draft|type|compose|create")) throw new FormatException("Try write a short test message, correct spelling and save.");
                var quoted = Regex.Match(goal, "\"([^\"\\r\\n]{1,100})\"");
                string final = quoted.Success ? quoted.Groups[1].Value : Corrected;
                string first = !quoted.Success && Has("correct|fix|spelling|undo") ? Draft : final;
                Add(Operation.Write,first,"",first);
                if (first != final || Has("undo|select"))
                {
                    Add(Operation.SelectText,"ctrl+a",first,first);
                    Add(Operation.Write,final,first,final);
                    if (Has("undo"))
                    {
                        Add(Operation.AppendMarker,"x",final,final+"x");
                        Add(Operation.Undo,"ctrl+z",final+"x",final);
                    }
                }
                if (Has("menu|menus"))
                {
                    Add(Operation.OpenMenu,"alt+e",final,"menu");
                    Add(Operation.CloseMenu,"escape","menu",final);
                }
                if (Has("save|export")) Add(Operation.SaveCopy,"Result.txt",final,final);
                break;
            case AppKind.Explorer:
                if (!Has("find|select|show|locate|browse")) throw new FormatException("Try find Sample.txt in the test folder.");
                Add(Operation.Navigate,"Examples","root","Examples");
                if (Has("list")) Add(Operation.Details,"3","Examples","List");
                else if (Has("details|view")) Add(Operation.Details,"4","Examples","Details");
                if (Has("sort") && Has("size")) Add(Operation.Sort,"System.Size","Examples","Size");
                else if (Has("sort")) Add(Operation.Sort,"System.ItemNameDisplay","Examples","Name");
                Add(Operation.SelectFile,"Sample.txt","Examples","Sample.txt");
                break;
            default: throw new UnauthorizedAccessException();
        }
        if (steps.Count > grant.MaxActions || steps.Any(s => !grant.Allows(s.Op)))
            throw new UnauthorizedAccessException("Review application permissions and task limits.");
        return new(Guid.NewGuid(),goal,grant,steps.ToArray(),steps[^1].Expected,now.AddSeconds(grant.Seconds),Source:source);
    }
}

public sealed partial class PermissionBroker
{
    public Decision TaskCheck(Mode mode, AppGrant live, TaskPlan plan, int index, StepApproval approval,
        Observation original, Observation current, DateTimeOffset now)
    {
        if (mode != Mode.Supervised || plan.Version != 1 || plan.Scope != live || live.Session == Guid.Empty ||
            live.Until <= now || plan.Deadline <= now || approval.Until <= now || approval.TaskId != plan.Id ||
            approval.Session != live.Session || live.Seconds is < 1 or > 90 || live.MaxActions is < 1 or > 16 ||
            plan.Steps.Length > live.MaxActions || index < 0 || index >= plan.Steps.Length)
            return new(false,"Task authorization missing or expired.");
        var step = plan.Steps[index];
        if (!live.Allows(step.Op) || approval.Step != step || approval.Index != index ||
            approval.WholeTask && (!live.Batch || step.Op == Operation.SaveCopy))
            return new(false,"Step outside approval.");
        if (live.Process != current.Process || live.Window != current.Window || current.Workspace ||
            current.Dpi == 0 || current.Bounds == null || original.Title != current.Title ||
            !Check(Mode.Observe,original,current,new("report"),false,now).Allowed)
            return new(false,"Target or observation changed.");
        try
        {
            var canonical = GoalPlanner.Build(plan.Objective,live,now,plan.Source);
            if (!canonical.Steps.SequenceEqual(plan.Steps) || canonical.Outcome != plan.Outcome)
                return new(false,"Proposed steps differ from the authorized workflow.");
        }
        catch (Exception) { return new(false,"Unsupported workflow."); }
        return new(true,step.Risk.ToString());
    }
}
