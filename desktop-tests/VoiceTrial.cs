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
        var queued=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var speech=new WindowsSpeech(()=>queued.TrySetResult());
        var voice=speech.Voices().First();
        using var stop=new CancellationTokenSource();
        var clock=Stopwatch.StartNew();
        var speaking=speech.SpeakAsync("Ground Pilot is ready. This is a local speech interruption test.",voice,0,40,stop.Token);
        await queued.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Console.WriteLine($"Speech submitted {clock.Elapsed.TotalMilliseconds:F1} ms");
        await Task.Delay(600);
        clock.Restart();
        stop.Cancel();
        try { await speaking; throw new Exception("Expected speech cancellation."); }
        catch(OperationCanceledException) { Console.WriteLine($"Purge returned {clock.Elapsed.TotalMilliseconds:F1} ms"); }

        var recognizer=new WhisperRecognition();
        var source=new SyntheticInput { Samples=Render("Please help me understand what is visible on this computer screen right now.") };
        var complete=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int parts=0;
        using var session=new VoiceSession(source,recognizer,a=>a(),t=>{
            Console.WriteLine($"{source.Timer.ElapsedMilliseconds} ms final={t.Final} {t.Text}");
            if(t.Final) complete.TrySetResult(); else parts++;
        },Console.WriteLine,()=>{});
        session.Start(source.Devices()[0],"en",false);
        await complete.Task.WaitAsync(TimeSpan.FromSeconds(20));
        if(parts==0) throw new Exception("Missing partial");
        using var host=Process.GetCurrentProcess();
        var cpu=host.TotalProcessorTime;
        var measure=Stopwatch.StartNew();
        long peak=0;
        var workers=new Dictionary<int,TimeSpan>();
        foreach(string text in new[]{"Calculate twelve plus seven","Write hello in Notepad","Type hello in Notepad","What can you see?","Stop","Pause","Read the screen","Find sample dot T X T"})
        {
            var samples=Render(text);
            var timer=Stopwatch.StartNew();
            var work=recognizer.RecognizeAsync(samples,"en",true,default);
            while(!work.IsCompleted)
            {
                host.Refresh();
                long ram=host.WorkingSet64;
                foreach(var worker in Process.GetProcessesByName("whisper-cli"))
                using(worker)
                {
                    try
                    {
                        if(worker.MainModule?.FileName!=Path.Combine(WhisperRecognition.Assets,"Release","whisper-cli.exe")) continue;
                        ram+=worker.WorkingSet64;
                        workers[worker.Id]=worker.TotalProcessorTime;
                    }
                    catch(InvalidOperationException) { }
                    catch(System.ComponentModel.Win32Exception) { }
                }
                peak=Math.Max(peak,ram);
                await Task.WhenAny(work,Task.Delay(30));
            }
            var transcript=await work;
            double recognition=timer.Elapsed.TotalMilliseconds;
            timer.Restart();
            var intent=VoiceCommands.Parse(transcript);
            Console.WriteLine($"{text} => {transcript.Text} ({intent}) audio {samples.Length/16} ms, decode {recognition:F1} ms parse {timer.Elapsed.TotalMilliseconds:F3} ms");
        }
        Console.WriteLine($"Host + {workers.Count} decoders peak {peak/1048576} MiB, host {(host.TotalProcessorTime-cpu).TotalSeconds:F2} CPU s, workers {workers.Values.Sum(t=>t.TotalSeconds):F2} CPU s over {measure.Elapsed.TotalSeconds:F2} s");
    }

    public static async Task Compare()
    {
        Environment.SetEnvironmentVariable("GROUNDPILOT_RESIDENT","1");
        var pcm=Render("Calculate twelve plus seven");
        using var resident=new ResidentSpeech();
        ISpeechRecognitionProvider[] providers=[new WhisperRecognition(),resident];
        foreach(bool final in new[]{false,true})
        for(int i=0;i<6;i++)
        foreach(var provider in providers)
        {
            var timer=Stopwatch.StartNew();
            var result=await provider.RecognizeAsync(pcm,"en",final,default);
            Console.WriteLine($"{provider.GetType().Name} {final} {i} {timer.ElapsedMilliseconds} {result.Text} fallback={resident.FellBack}");
            if(resident.FellBack)throw new Exception("Fallback");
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
