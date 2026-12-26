using System.Diagnostics;
using GroundPilot.Core;

namespace GroundPilot.Windows;

// No device access. Replay synthesized samples in 20 ms frames.
internal sealed class SyntheticInput : IAudioCaptureProvider
{
    public short[] Samples=[];
    public Stopwatch Timer=new();
    public long LastVoice;
    public IReadOnlyList<AudioDevice> Devices()=>[new(-1,"Synthetic")];
    public Task CaptureAsync(AudioDevice device,Action<short[]> frame,CancellationToken token)=>Task.Run(async()=>{
        var source=Samples;
        Timer.Restart();
        LastVoice=0;
        for(int i=0;i<source.Length+32000;i+=320)
        {
            token.ThrowIfCancellationRequested();
            short[] next=new short[320];
            if(i<source.Length) Array.Copy(source,i,next,0,Math.Min(320,source.Length-i));
            if(next.Any(s=>Math.Abs((int)s)>300)) LastVoice=Timer.ElapsedMilliseconds;
            frame(next);
            int delay=(int)((i+320)/16-Timer.ElapsedMilliseconds);
            if(delay>0) await Task.Delay(delay,token);
        }
    },token);
}

internal sealed partial class PilotForm
{
    private async Task SpokenTrial(AppKind app,CaptureIndicator panel,SyntheticInput audio)
    {
        var bar=panel.Voice;
        Button Button(string label)=>panel.Controls[0].Controls.OfType<Button>().Single(b=>b.Text==label);
        var ok=Button("Approve");
        var quick=panel.Controls[0].Controls.OfType<TextBox>().Single();
        var watch=Stopwatch.StartNew();
        foreach(var label in bar.Controls.OfType<Label>()) label.TextChanged+=(_,_)=>{if(label.Text.StartsWith("Partial · ") && !label.Text.EndsWith("listening…"))Console.WriteLine($"{label.Text} at {audio.Timer.ElapsedMilliseconds} ms");};
        string final="";
        bar.HeardSpeech+=()=>Console.WriteLine($"VAD {audio.Timer.ElapsedMilliseconds} ms");
        bar.Final+=t=>{
            final=t.Text;
            Console.WriteLine($"Final {final} at {audio.Timer.ElapsedMilliseconds} ms, tail {audio.Timer.ElapsedMilliseconds-audio.LastVoice} ms");
        };
        async Task Wait(Func<bool> ready,string check)
        {
            var delay=Stopwatch.StartNew();
            while(!ready() && delay.ElapsedMilliseconds<16000) await Task.Delay(40);
            Require(ready(),check+" "+history.Text);
        }
        async Task Say(string phrase)
        {
            final="";
            audio.Samples=VoiceTrial.Render(phrase);
            bar.Start(false);
            await Wait(()=>final!="" || !consent,"No final");
        }
        await Say("What can you see?");
        await Wait(()=>history.Text.Contains("Report:") && !busy,"Inspect failed");
        Console.WriteLine("Read-only request complete");
        bar.Silence();
        await Task.Delay(500);
        if(app==AppKind.Calculator)
        {
            await Say("Calculate four plus five");
            await Wait(()=>ok.Visible,"Missing initial approval");
            await Say("Calculate twelve plus seven");
            await Wait(()=>ok.Visible && task.Text.Contains("12"),"Old task survived");
            Console.WriteLine("Corrected pending spoken goal");
        }
        else
        {
            await Say("Write hello in Notepad");
            await Wait(()=>ok.Visible,"No note approval");
        }
        Console.WriteLine($"Plan presented {audio.Timer.ElapsedMilliseconds} ms");
        ok.PerformClick();
        await Wait(()=>!busy,"Task did not finish");
        Console.WriteLine(history.Text);
        Require(phase==OperatorState.Completed && history.Text.Contains(app==AppKind.Calculator?"Verified 19":"Verified hello"),"Task failed");
        Console.WriteLine($"Voice to completion {audio.Timer.ElapsedMilliseconds} ms");
        panel.Activate();
        await Task.Delay(150);
        quick.Text=app==AppKind.Calculator?"Calculate 4 + 6":"Write a test message";
        Button("Run").PerformClick();
        await Wait(()=>ok.Visible,"Typed input failed");
        await Say("Stop");
        Console.WriteLine($"Stop at {audio.Timer.ElapsedMilliseconds} ms");
        await Wait(()=>!consent && grant==null,"Stop failed");
        Console.WriteLine($"Typed goal cancelled by speech, total {watch.ElapsedMilliseconds} ms");
    }
}
