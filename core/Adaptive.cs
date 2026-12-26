using System.Text.Json;
using System.Text.RegularExpressions;

namespace GroundPilot.Core;

public sealed record Change(string Find,string Replacement);
public sealed record EditProposal(Change[] Changes,string Reason);

public static class Adaptive
{
    public static string ValidateProposal(string json,string content)
    {
        var proposal=JsonSerializer.Deserialize<EditProposal>(json,Protocol.Json);
        if(proposal?.Changes is not {Length:>=1 and <=4} changes ||
            string.IsNullOrWhiteSpace(proposal.Reason) || proposal.Reason.Length>160 ||
            changes.Any(c=>c==null || Invalid(c.Find) || Invalid(c.Replacement)))
            throw new FormatException("Unsupported model edit.");
        string goal=string.Join(" then ",changes.Select(c=>$"replace \"{c.Find}\" with \"{c.Replacement}\""));
        _=Compose(goal,content);
        return goal;
    }
    private static bool Invalid(string? text)=>string.IsNullOrWhiteSpace(text) || text.Length>100 ||
        text.Contains('"') || text.Any(char.IsControl);

    public static TaskStep[] Compose(string objective,string source)
    {
        if(source.Length>100 || source.Any(char.IsControl) || objective.Length>240)throw new FormatException();
        var clauses=Regex.Split(objective.Trim(),@"\s+then\s+(?=(?:replace|write)\s+"")",RegexOptions.IgnoreCase);
        if(clauses.Length is <1 or >5) throw new FormatException("Limit the edit sequence to five instructions.");
        var steps=new List<TaskStep>();
        foreach(string clause in clauses)
        {
            var match=Regex.Match(clause,@"^(write|replace)\s+""([^""]{1,100})""(?:\s+with\s+""([^""]{1,100})"")?$",RegexOptions.IgnoreCase);
            if(!match.Success || Invalid(match.Groups[2].Value)) throw new FormatException("Use replace \"old\" with \"new\".");
            string value=match.Groups[2].Value;
            if(match.Groups[1].Value.Equals("write",StringComparison.OrdinalIgnoreCase))
            {
                if(source!="" || match.Groups[3].Success)throw new FormatException("Write requires an empty document.");
            }
            else
            {
                string replacement=match.Groups[3].Value;
                int index=source.IndexOf(value,StringComparison.Ordinal);
                if(Invalid(replacement) || index<0 || index!=source.LastIndexOf(value,StringComparison.Ordinal))
                    throw new FormatException("Identify exactly one matching span in the current note.");
                value=source.Remove(index,value.Length).Insert(index,replacement);
                if(value.Length>100 || value==source) throw new FormatException("No change or result too long.");
                steps.Add(new(Operation.SelectText,"ctrl+a",source,source));
            }
            steps.Add(new(Operation.Write,value,source,value));
            source=value;
        }
        return steps.ToArray();
    }

    public static string Capabilities(Observation state,AppGrant? scope,DateTimeOffset now)
    {
        if(state.At>now || now-state.At>TimeSpan.FromSeconds(3)) return "Refresh observation.";
        var available=state.Targets.Where(t=>t.Enabled && !t.Password).ToArray();
        var profile=scope!=null && scope.Until>now && scope.Window==state.Window && scope.Process==state.Process;
        var ops=profile?Enum.GetValues<Operation>().Where(op=>scope!.Allows(op)).Select(op=>op.ToString()):[];
        return $"{available.Length} controls · {available.Count(t=>t.Kind=="Button")} buttons · "+
            (profile?"Conditional on validation and approval: "+string.Join(", ",ops):"Read only · application tasks restricted");
    }
    public static Target? Ground(Observation state,string label,DateTimeOffset now)
    {
        if(string.IsNullOrWhiteSpace(label)||state.At>now||now-state.At>TimeSpan.FromSeconds(3))return null;
        var matches=state.Targets.Where(t=>t.Enabled && !t.Password && t.Width>0 && t.Height>0 &&
            t.Label.Equals(label,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return matches.Length==1?matches[0]:null;
    }
}
