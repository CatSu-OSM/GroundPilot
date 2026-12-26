using GroundPilot.Core;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace GroundPilot.Windows;

// One private child per model. Killing one decode leaves the other model warm.
internal sealed class ResidentSpeech : ISpeechRecognitionProvider, IDisposable
{
    private readonly Slot tiny=new(), small=new();
    private readonly WhisperRecognition fallback=new();
    internal bool FellBack {get;private set;}
    public void Prepare()
    {
        if(!Enabled || Environment.GetEnvironmentVariable("GROUNDPILOT_MODEL")!=null)return;
        try { tiny.Start(true); small.Start(false); }
        catch(System.ComponentModel.Win32Exception) { Dispose(); }
    }
    private static bool Enabled=>Environment.GetEnvironmentVariable("GROUNDPILOT_RESIDENT")=="1";
    public async Task<Transcript> RecognizeAsync(short[] samples,string language,bool final,CancellationToken token)
    {
        if(Enabled && language=="en" && Environment.GetEnvironmentVariable("GROUNDPILOT_MODEL")==null)
        {
            try { return new(await (final?small:tiny).Decode(samples,!final,token),final); }
            catch(Exception e) when(e is IOException or TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { token.ThrowIfCancellationRequested(); FellBack=true; }
        }
        return await fallback.RecognizeAsync(samples,language,final,token);
    }
    public void Dispose() { tiny.Close(); small.Close(); }

    private sealed class Slot
    {
        private Process? process;
        private int sequence;
        public Process Start(bool partial)
        {
            lock(this)
            {
                if(process is {HasExited:false}) return process;
                Close();
                var info=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"GroundPilot.exe"),partial?"--tiny":"--small"){
                    UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
                    StandardOutputEncoding=Encoding.UTF8,RedirectStandardError=true };
                process=Process.Start(info)!;
                process.BeginErrorReadLine();
                return process;
            }
        }
        public void Close()
        {
            lock(this)
            {
                if(process==null)return;
                try { if(!process.HasExited) process.Kill(); } catch(InvalidOperationException) {}
                process.Dispose();
                process=null;
            }
        }
        public async Task<string> Decode(short[] samples,bool partial,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var child=Start(partial);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(8000);
            using var cancel=timeout.Token.Register(()=>{try { child.Kill(); } catch(InvalidOperationException){} });
            try
            {
                int id=++sequence;
                byte[] data=new byte[8+samples.Length*2];
                BitConverter.TryWriteBytes(data.AsSpan(),id);
                BitConverter.TryWriteBytes(data.AsSpan(4),samples.Length);
                Buffer.BlockCopy(samples,0,data,8,data.Length-8);
                await child.StandardInput.BaseStream.WriteAsync(data,timeout.Token);
                await child.StandardInput.BaseStream.FlushAsync(timeout.Token);
                var line=await child.StandardOutput.ReadLineAsync(timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                if(line==null || !line.StartsWith(id+"|",StringComparison.Ordinal)) throw new IOException("Speech worker lost.");
                return line[(line.IndexOf('|')+1)..].Trim();
            }
            catch
            {
                Close();
                token.ThrowIfCancellationRequested();
                if(timeout.IsCancellationRequested) throw new TimeoutException();
                throw;
            }
        }
    }

    // Windows x64 whisper_full_params offsets for the exact v1.8.6 binary below.
    [StructLayout(LayoutKind.Explicit,Size=312)]
    private struct Parameters
    {
        [FieldOffset(4)] public int Threads;
        [FieldOffset(21)] public byte NoContext;
        [FieldOffset(22)] public byte NoTimes;
        [FieldOffset(24)] public int PrintFlags;
        [FieldOffset(56)] public int AudioContext;
        [FieldOffset(136)] public float Increment;
        [FieldOffset(152)] public int Best;
    }
    [DllImport("whisper")] private static extern nint whisper_init_from_file([MarshalAs(UnmanagedType.LPUTF8Str)] string path);
    [DllImport("whisper")] private static extern Parameters whisper_full_default_params(int strategy);
    [DllImport("whisper")] private static extern int whisper_full(nint ctx,Parameters args,float[] samples,int count);
    [DllImport("whisper")] private static extern int whisper_full_n_segments(nint ctx);
    [DllImport("whisper")] private static extern nint whisper_full_get_segment_text(nint ctx,int index);
    [DllImport("whisper")] private static extern void whisper_free(nint ctx);
    public static void Serve(bool partial)
    {
        var path=Path.Combine(WhisperRecognition.Assets,"Release","whisper.dll");
        if(!Environment.Is64BitProcess || !Path.IsPathFullyQualified(path) ||
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))!="AECC185550327461D74A7C89436E13A62E12CC408C05719E7A677E1586A9CDA3")return;
        var dll=NativeLibrary.Load(path,typeof(ResidentSpeech).Assembly,DllImportSearchPath.UseDllDirectoryForDependencies|DllImportSearchPath.System32);
        NativeLibrary.SetDllImportResolver(typeof(ResidentSpeech).Assembly,(name,_,_)=>name=="whisper"?dll:0);
        var ctx=whisper_init_from_file(partial?Path.Combine(WhisperRecognition.Assets,"ggml-tiny.en.bin"):WhisperRecognition.Model);
        if(ctx==0)return;
        try
        {
            using var input=new BinaryReader(Console.OpenStandardInput());
            using var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true};
            while(true)
            {
                int id=input.ReadInt32(), n=input.ReadInt32();
                if(n is <1 or >192000)return;
                var pcm=new float[Math.Max(16000,n)];
                var raw=new short[n];
                input.BaseStream.ReadExactly(MemoryMarshal.AsBytes(raw.AsSpan()));
                for(int i=0;i<n;i++) pcm[i]=raw[i]/32768f;
                var p=whisper_full_default_params(0);
                p.Threads=6;p.NoContext=p.NoTimes=1;p.PrintFlags=0;p.Increment=0;p.Best=1;
                p.AudioContext=Math.Clamp(n/320+200,400,840);
                if(whisper_full(ctx,p,pcm,pcm.Length)!=0)return;
                var text=new StringBuilder();
                for(int i=0;i<whisper_full_n_segments(ctx);i++) text.Append(Marshal.PtrToStringUTF8(whisper_full_get_segment_text(ctx,i)));
                output.WriteLine(id+"|"+text.Replace('\n',' ').Replace('\r',' '));
            }
        }
        catch(EndOfStreamException) {}
        finally { whisper_free(ctx); }
    }
}
