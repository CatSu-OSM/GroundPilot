using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed class WhisperRecognition : ISpeechRecognitionProvider
{
    public static string Assets => Environment.GetEnvironmentVariable("GROUNDPILOT_VOICE") ??
        Path.Combine(AppContext.BaseDirectory,"voice");
    public static string Model => Environment.GetEnvironmentVariable("GROUNDPILOT_MODEL") ??
        Path.Combine(Assets,"ggml-small.en-q5_1.bin");
    private static string Cli => Path.Combine(Assets,"Release","whisper-cli.exe");
    public static void Validate(string language)
    {
        if (!File.Exists(Cli) || !File.Exists(Model) || !Path.IsPathFullyQualified(Cli) || !Path.IsPathFullyQualified(Model))
            throw new FileNotFoundException("Install the offline voice pack first. See README.");
        if(language!="en" && Model.Contains(".en.",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose English or provide a multilingual model.");
    }
    public async Task<Transcript> RecognizeAsync(short[] samples,string language,bool final,CancellationToken token)
    {
        Validate(language);
        token.ThrowIfCancellationRequested();
        var start=new ProcessStartInfo(Cli) {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
            RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8, WorkingDirectory=Path.GetDirectoryName(Cli)!
        };
        var tiny=Path.Combine(Assets,"ggml-tiny.en.bin");
        string model=!final && language=="en" && File.Exists(tiny) ? tiny : Model;
        int context=Math.Clamp(samples.Length/320+200,400,840);
        foreach(var arg in new[]{"-m",model,"-ng","-nf","-bo","1","-bs","1","-t","6","-l",language,"-ac",context.ToString(),"-np","-nt","-of","transcript","-f","-"})
            start.ArgumentList.Add(arg);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var child=Process.Start(start) ?? throw new IOException("Could not start whisper.cpp.");
        using var registration=timeout.Token.Register(()=>{
            try { if(!child.HasExited) child.Kill(); } catch(InvalidOperationException) { }
        });
        try
        {
            var output=child.StandardOutput.ReadToEndAsync(timeout.Token);
            var error=child.StandardError.ReadToEndAsync(timeout.Token);
            await child.StandardInput.BaseStream.WriteAsync(Wave(samples),timeout.Token);
            child.StandardInput.Close();
            await child.WaitForExitAsync(timeout.Token);
            string text=(await output).Trim();
            await error;
            timeout.Token.ThrowIfCancellationRequested();
            if(child.ExitCode!=0) throw new IOException($"Whisper failed ({child.ExitCode}). Check model and language.");
            return new(text,final);
        }
        catch(Exception) when(timeout.IsCancellationRequested)
        {
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("Local transcription timed out.");
        }
        finally { if(!child.HasExited) { try { child.Kill(); } catch(InvalidOperationException) { } } }
    }
    private static byte[] Wave(short[] samples)
    {
        int bytes=Math.Max(32000,samples.Length*2);
        byte[] wave=new byte[44+bytes];
        using var stream=new MemoryStream(wave);
        using var writer=new BinaryWriter(stream);
        writer.Write("RIFF"u8); writer.Write(bytes+36); writer.Write("WAVEfmt "u8);
        writer.Write(16);writer.Write((short)1);writer.Write((short)1);
        writer.Write(16000);writer.Write(32000);writer.Write((short)2);writer.Write((short)16);
        writer.Write("data"u8);writer.Write(bytes);
        Buffer.BlockCopy(samples,0,wave,44,samples.Length*2);
        return wave;
    }
}

internal sealed class WindowsSpeech(Action? queued=null) : ITextToSpeechProvider
{
    internal static dynamic Create(string id)=>Activator.CreateInstance(Type.GetTypeFromProgID(id,true)!)!;
    public string[] Voices()
    {
        dynamic engine=Create("SAPI.SpVoice");
        try
        {
            var names=new List<string>();
            foreach(dynamic voice in engine.GetVoices())
                if(((string)voice.GetDescription()).StartsWith("Microsoft ",StringComparison.Ordinal))
                    names.Add(voice.GetDescription());
            return names.ToArray();
        }
        finally { Marshal.FinalReleaseComObject(engine); }
    }
    public Task SpeakAsync(string text,string voice,int rate,int volume,CancellationToken token)=>Task.Run(()=>
    {
        dynamic engine=Create("SAPI.SpVoice");
        try
        {
            bool found=false;
            foreach(dynamic item in engine.GetVoices())
                if(voice.StartsWith("Microsoft ",StringComparison.Ordinal) && item.GetDescription()==voice)
                { engine.Voice=item; found=true; break; }
            if(!found) throw new InvalidOperationException("Select an installed Microsoft desktop voice.");
            engine.Rate=Math.Clamp(rate,-10,10);
            engine.Volume=Math.Clamp(volume,0,100);
            token.ThrowIfCancellationRequested();
            engine.Speak(text,17); // Async, plain text only. No SSML.
            queued?.Invoke();
            while(!engine.WaitUntilDone(15)) token.ThrowIfCancellationRequested();
        }
        finally
        {
            try { if(token.IsCancellationRequested) engine.Speak("",19); }
            finally { Marshal.FinalReleaseComObject(engine); }
        }
    },token);
}
