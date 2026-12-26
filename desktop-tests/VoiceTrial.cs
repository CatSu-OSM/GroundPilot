using System.Diagnostics;
using GroundPilot.Core;
using System.Runtime.InteropServices;

namespace GroundPilot.Windows;
internal static class VoiceTrial
{
    public static short[] Render(string text)
    {
        dynamic speaker=WindowsSpeech.Create("SAPI.SpVoice");
        dynamic memory=WindowsSpeech.Create("SAPI.SpMemoryStream");
        try
        {
            memory.Format.Type=18;
            speaker.AllowAudioOutputFormatChangesOnNextSet=false;
            speaker.AudioOutputStream=memory;
            speaker.Speak(text,16);
            if(memory.Format.Type!=18) throw new InvalidOperationException("Unexpected synthesis format "+memory.Format.Type);
            byte[] audio=memory.GetData();
            var samples=new short[audio.Length/2];
            Buffer.BlockCopy(audio,0,samples,0,audio.Length);
            return samples;
        }
        finally { Marshal.FinalReleaseComObject(speaker); Marshal.FinalReleaseComObject(memory); }
    }
    public static async Task Benchmark()
    {
        Console.WriteLine($"Inputs {new WindowsMicrophone().Devices().Count-1} · voices {new WindowsSpeech().Voices().Length}");
        var recognizer=new WhisperRecognition();
        foreach(string text in new[]{"Calculate twelve plus seven","Write hello in Notepad","Type hello in Notepad","What can you see?","Stop","Pause","Read the screen","Find sample dot T X T"})
        {
            var samples=Render(text);
            var timer=Stopwatch.StartNew();
            var transcript=await recognizer.RecognizeAsync(samples,"en",true,default);
            double recognition=timer.Elapsed.TotalMilliseconds;
            timer.Restart();
            var intent=VoiceCommands.Parse(transcript);
            Console.WriteLine($"{text} => {transcript.Text} ({intent}) audio {samples.Length/16} ms, decode {recognition:F1} ms parse {timer.Elapsed.TotalMilliseconds:F3} ms");
        }
    }

    public static void Mic()
    {
        using var dialog=new Form{Text="GroundPilot · 10 second microphone test",Width=515,Height=185,TopMost=true,StartPosition=FormStartPosition.CenterScreen};
        var stop=new Button{Text="Stop microphone",Dock=DockStyle.Bottom,Height=42};
        var label=new Label{Text="Default microphone · level only · no recording",Dock=DockStyle.Top,Height=48,TextAlign=ContentAlignment.MiddleCenter};
        var level=new ProgressBar{Dock=DockStyle.Top};
        dialog.Controls.AddRange([level,label,stop]);
        using var cancel=new CancellationTokenSource();
        stop.Click+=(_,_)=>cancel.Cancel();
        dialog.FormClosing+=(_,_)=>cancel.Cancel();
        dialog.Shown+=async(_,_)=>{
            int frames=0,peak=0;
            double first=-1;
            var provider=new WindowsMicrophone();
            var devices=provider.Devices();
            Console.WriteLine($"Inputs {devices.Count-1} · default selected");
            await Task.Delay(350);
            if(cancel.IsCancellationRequested) return;
            var timer=Stopwatch.StartNew();
            cancel.CancelAfter(10000);
            try
            {
                await provider.CaptureAsync(devices[0],block=>{
                    if(frames++==0) first=timer.Elapsed.TotalMilliseconds;
                    int current=block.Max(x=>Math.Abs((int)x));
                    peak=Math.Max(current,peak);
                    if(frames%5==0 && !cancel.IsCancellationRequested)
                        dialog.BeginInvoke(()=>{level.Value=Math.Min(100,current/80);label.Text=$"Default microphone on · {Math.Max(0,10-timer.Elapsed.Seconds)} s remaining · no recording";});
                },cancel.Token);
            }
            catch(OperationCanceledException) { }
            catch(Exception e) { Console.WriteLine(e.Message); Environment.ExitCode=1; }
            Console.WriteLine($"First frame {first:F1} ms, frames {frames}, peak {peak}, closed {timer.ElapsedMilliseconds} ms");
            dialog.Close();
        };
        Application.Run(dialog);
    }
}
