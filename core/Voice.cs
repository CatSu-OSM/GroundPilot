using System.Text.RegularExpressions;

namespace GroundPilot.Core;

public record AudioDevice(int Id,string Name)
{
    public override string ToString()=>Name;
}
public record Transcript(string Text, bool Final, double? Confidence=null);
public enum VoiceIntent { Review, Goal, DynamicGoal, Inspect, Explain, Read, Guide, Pause, Stop, Reset, Resume, Mute }
public record Spoken(VoiceIntent Intent, string Text="");
public interface IAudioCaptureProvider
{
    IReadOnlyList<AudioDevice> Devices();
    Task CaptureAsync(AudioDevice device,Action<short[]> frame,CancellationToken token);
}
public interface ISpeechRecognitionProvider
{
    Task<Transcript> RecognizeAsync(short[] samples,string language,bool final,CancellationToken token);
}
public interface IVoiceActivityDetector
{
    bool Active {get;}
    double Level {get;}
    short[]? Add(short[] frame);
    short[]? Snapshot();
}
public interface ITextToSpeechProvider
{
    string[] Voices();
    Task SpeakAsync(string text,string voice,int rate,int volume,CancellationToken token);
}
public interface IVoiceSessionController : IDisposable
{
    bool Listening {get;}
    void Start(AudioDevice device,string language,bool continuous);
    void Release();
    void Mute();
}

public static class VoiceCommands
{
    private static readonly string[] Numbers="zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty".Split();
    public static Spoken Parse(Transcript input)
    {
        if(!input.Final || input.Text.Length>240) return new(VoiceIntent.Review);
        string text=input.Text.Trim().TrimEnd('.','!','?').Trim();
        string lower=text.ToLowerInvariant();
        if(lower is "stop" or "stop now" or "stop what you are doing" or "stop what you're doing" or "emergency stop") return new(VoiceIntent.Stop);
        if(lower is "pause" or "cancel" or "cancel that" or "never mind") return new(VoiceIntent.Pause);
        if(lower is "mute" or "stop listening") return new(VoiceIntent.Mute);
        if(input.Confidence is <0.65 || text.Any(char.IsControl)) return new(VoiceIntent.Review);
        if(lower is "start over" or "reset") return new(VoiceIntent.Reset);
        if(lower is "resume" or "replan" or "try again") return new(VoiceIntent.Resume);
        if(lower is "what can you see" or "what do you see" or "inspect" or "describe the screen" or "describe the window" or "what is on the screen" or "what's on the screen") return new(VoiceIntent.Inspect,"inspect");
        if(lower is "read the screen" or "read screen") return new(VoiceIntent.Read,"read screen");
        var hint=Regex.Match(text,@"^(?:highlight|show me where (?:the )?)(.+?)(?: is)?$",RegexOptions.IgnoreCase);
        if(hint.Success) return new(VoiceIntent.Guide,"highlight "+hint.Groups[1].Value.Trim());
        var write=Regex.Match(text,@"^(?:write|type) (.{1,100}?) (?:in|into) note\s?pad$",RegexOptions.IgnoreCase);
        if(write.Success && !write.Groups[1].Value.Contains('"')) return new(VoiceIntent.Goal,"Write \""+write.Groups[1].Value+"\"");
        if(Regex.IsMatch(lower,@"^find (?:the file )?sample(?:[. ]+(?:dot )?t\s*x\s*t| dot text)$"))
            return new(VoiceIntent.Goal,"Find Sample.txt");
        string math=Regex.Replace(lower,@"\b[a-z]+\b",m=> Array.IndexOf(Numbers,m.Value) is int n && n>=0 ? n.ToString() : m.Value);
        if(Regex.IsMatch(math,@"^(?:(?:calculate|compute|what is) )?[0-9]{1,4}\s*(?:plus|minus|times|\+|-|x|\*)\s*[0-9]{1,4}$"))
            return new(VoiceIntent.Goal,math);
        // Questions about the application are answered read-only; they never start an action.
        if(Regex.IsMatch(lower,@"^(what|where|which|who|whose|why|how|is|are|does|do|can|could|should|would|did|was|were)\b") ||
            text.EndsWith('?'))
            return new(VoiceIntent.Explain,text);
        if(Regex.IsMatch(lower,@"^(?:set|type|enter|click|press|invoke|check|uncheck|toggle|select|choose|switch to|open tab|expand|collapse|focus|slider)\s+.+$"))
            return new(VoiceIntent.DynamicGoal,text);
        return new(VoiceIntent.Review,text);
    }
}
