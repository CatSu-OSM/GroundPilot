namespace GroundPilot.Core;

// A session has one capture loop, one inference slot and no audio backlog.
public sealed class VoiceSession(IAudioCaptureProvider capture, ISpeechRecognitionProvider recognizer,
    Action<Action> post, Action<Transcript> transcript, Action<string> status, Action started,
    Func<IVoiceActivityDetector>? detector=null) : IVoiceSessionController
{
    private readonly object sync=new();
    private readonly SemaphoreSlim inference=new(1);
    private CancellationTokenSource? lifetime, input, decode;
    private IVoiceActivityDetector vad=detector?.Invoke() ?? new SpeechSegments();
    private int generation, utterance, partialFrames;
    private bool partialPending, release, speaking;
    private long quietUntil;
    private int revision;
    private double level;
    public bool Listening { get { lock(sync) return input is { IsCancellationRequested:false }; } }
    public bool Hearing { get { lock(sync) return vad.Active; } }
    public double Level { get { lock(sync) return level; } }
    public bool Suppressed { get { lock(sync) return speaking || Environment.TickCount64<quietUntil; } }

    private void ResetSegment()
    {
        vad=detector?.Invoke() ?? new SpeechSegments();
        partialFrames=0;
        level=0;
    }
    public void Playback(bool active)
    {
        lock(sync)
        {
            speaking=active;
            quietUntil=Environment.TickCount64+300;
            ResetSegment();
        }
    }
    public void Start(AudioDevice device,string language,bool continuous)
    {
        lock(sync)
        {
            Mute();
            release=false;
            lifetime=new();
            input=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            int id=generation;
            var source=input;
            status(continuous?"Listening · conversation":"Listening · hold");
            _=Capture(id,device,language,source,continuous);
        }
    }
    private async Task Capture(int id,AudioDevice device,string language,CancellationTokenSource source,bool continuous)
    {
        string? error=null;
        try
        {
            await capture.CaptureAsync(device,samples=>Frame(id,samples,language,continuous),source.Token).ConfigureAwait(false);
        }
        catch(OperationCanceledException) when(source.IsCancellationRequested) { }
        catch(Exception ex) { error=ex.Message; }
        finally
        {
            lock(sync)
            {
                if(id==generation)
                {
                    input=null;
                    if(error!=null)
                    {
                        decode?.Cancel();
                        utterance++;
                        Post(id,()=>status(error));
                    }
                    else if(release && vad.Snapshot() is { } tail) Submit(id,tail,language,true);
                    else if(decode==null) Post(id,()=>status("Mic off"));
                    ResetSegment();
                }
            }
            source.Dispose();
        }
    }
    private void Post(int id,Action action) => post(()=> { if(Volatile.Read(ref generation)==id) action(); });
    private void Frame(int id,short[] samples,string language,bool continuous)
    {
        lock(sync)
        {
            if(id!=generation || !Listening || Suppressed) return;
            bool active=vad.Active;
            var final=vad.Add(samples);
            level=vad.Level;
            if(!active && vad.Active)
            {
                utterance++;
                decode?.Cancel();
                Post(id,started);
            }
            if(final!=null)
            {
                Submit(id,final,language,true);
                partialFrames=0;
                if(!continuous) input?.Cancel();
            }
            else if(active && !vad.Active)
            {
                utterance++;
                decode?.Cancel();
                partialFrames=0;
                Post(id,()=>status("Unclear or too long. Please repeat."));
            }
            else if(vad.Active && ++partialFrames>=55 && !partialPending && vad.Snapshot() is { } part)
            {
                partialFrames=0;
                Submit(id,part,language,false);
            }
        }
    }
    private void Submit(int id,short[] samples,string language,bool final)
    {
        decode?.Cancel();
        var job=CancellationTokenSource.CreateLinkedTokenSource(lifetime!.Token);
        decode=job;
        partialPending=!final;
        int turn=utterance, serial=++revision;
        if(final) Post(id,()=>status("Transcribing…"));
        _=Task.Run(async()=>{
            try
            {
                await inference.WaitAsync(job.Token);
                Transcript result;
                try { result=await recognizer.RecognizeAsync(samples,language,final,job.Token); }
                finally { inference.Release(); }
                job.Token.ThrowIfCancellationRequested();
                Post(id,()=>{
                    if(serial!=Volatile.Read(ref revision) || turn!=Volatile.Read(ref utterance) || job.IsCancellationRequested) return;
                    if(final) status(Listening?"Listening · conversation":"Mic off");
                    if(!string.IsNullOrWhiteSpace(result.Text)) transcript(result with {Final=final});
                    else if(final) status("No words recognized.");
                });
            }
            catch(Exception ex) when(!job.IsCancellationRequested)
            {
                Post(id,()=> { if(turn==utterance) status(ex.Message); });
            }
            catch(Exception) when(job.IsCancellationRequested) { }
            finally
            {
                lock(sync)
                {
                    if(decode==job) { decode=null; partialPending=false; }
                }
                job.Dispose();
            }
        });
    }
    public void Discard()
    {
        lock(sync)
        {
            utterance++;
            decode?.Cancel();
            ResetSegment();
        }
    }
    public void Release()
    {
        lock(sync) { release=true; input?.Cancel(); }
    }
    public void Mute()
    {
        lock(sync)
        {
            generation++;
            utterance++;
            lifetime?.Cancel();
            lifetime?.Dispose();
            lifetime=input=decode=null;
            partialPending=false;
            ResetSegment();
        }
    }
    public void Dispose()=>Mute();
}
