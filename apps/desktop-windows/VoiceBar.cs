using GroundPilot.Core;

namespace GroundPilot.Windows;

// One control and one voice session per consented desktop session.
internal sealed class VoiceBar : FlowLayoutPanel
{
    private readonly Label micStatus=new(){AutoSize=true,Text="Mic off",Font=new Font(SystemFonts.MessageBoxFont!,FontStyle.Bold)};
    private readonly Label state=new(){AutoSize=true,MaximumSize=new(320,0),UseMnemonic=false};
    private readonly Label words=new(){AutoSize=true,MaximumSize=new(320,70),UseMnemonic=false};
    private readonly Label speaking=new(){AutoSize=true,MaximumSize=new(300,0)};
    private string speechError="";
    private readonly ProgressBar level=new(){Width=86,Height=12,AccessibleName="Input level"};
    private readonly Button talk=new(){Text="Hold to talk",AutoSize=true};
    private readonly Button mute=new(){Text="Mute mic",AutoSize=true};
    private readonly Button settings=new(){Text="Voice…",AutoSize=true};
    private readonly Button quiet=new(){Text="Quiet",AutoSize=true};
    private readonly Button clear=new(){Text="Clear voice",AutoSize=true};
    private readonly IAudioCaptureProvider capture;
    private readonly ITextToSpeechProvider synthesis=new WindowsSpeech();
    private readonly ResidentSpeech resident=new();
    private readonly VoiceSession session;
    private readonly SemaphoreSlim output=new(1);
    private AudioDevice device=new(-1,"Windows default");
    private string language="en",voice="";
    private int rate=1,volume=70;
    private int requestId;
    private bool silent,enabled,holding;
    private CancellationTokenSource? playback;
    public void Discard() { session.Discard(); Silence(); }
    public event Action? HeardSpeech;
    public event Action<Transcript>? Final;
    public event Action<string>? Partial;
    public event Action? Cleared;
    public event Action? Revoked;
    public bool Listening=>session.Listening;
    public bool Speaking=>playback!=null;
    public VoiceBar(IAudioCaptureProvider? source=null,ISpeechRecognitionProvider? recognizer=null)
    {
        capture=source??new WindowsMicrophone();
        session=new VoiceSession(capture,recognizer??resident,Post,ShowWords,SetState,
            ()=>{ words.Text="Partial · listening…"; HeardSpeech?.Invoke(); });
        AutoSize=true;
        Width=330; MaximumSize=new(330,0);
        BackColor=Color.FromArgb(234,244,249);
        Padding=new Padding(4);
        Controls.AddRange([micStatus,level,speaking,state,talk,mute,settings,quiet,clear,words]);
        SetFlowBreak(speaking,true);
        SetFlowBreak(state,true);
        SetFlowBreak(settings,true);
        SetFlowBreak(clear,true);
        SetState("Mic off");
        talk.MouseDown+=(_,e)=>{ if(e.Button==MouseButtons.Left) BeginHold(); };
        talk.MouseUp+=(_,_)=>EndHold();
        talk.MouseCaptureChanged+=(_,_)=>{ if(!talk.Capture) EndHold(); };
        talk.KeyDown+=(_,e)=>{ if(e.KeyCode==Keys.Space && !holding) BeginHold(); };
        talk.KeyUp+=(_,e)=>{ if(e.KeyCode==Keys.Space) EndHold(); };
        talk.LostFocus+=(_,_)=>EndHold();
        mute.Click+=(_,_)=>Mute();
        settings.Click+=(_,_)=>ConfigureVoice();
        quiet.Click+=(_,_)=>{ silent=!silent; quiet.Text=silent?"Unmute replies":"Quiet"; Silence(); };
        clear.Click+=(_,_)=>{ Mute(); words.Text=""; Cleared?.Invoke(); };
    }
    private void Post(Action action)
    {
        if(IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(()=> {if(!IsDisposed) action();}); }
        catch(InvalidOperationException) { }
    }
    private void SetState(string value)
    {
        RefreshLevel();
        state.Text=value=="Mic off"?"":value;
        state.ForeColor=Listening?Color.DarkRed:Color.DarkSlateGray;
        state.AccessibleName=value;
    }
    public void RefreshLevel()
    {
        micStatus.Text=Listening?"Mic ON":"Mic off";
        micStatus.ForeColor=Listening?Color.DarkRed:Color.DarkSlateGray;
        level.Value=Math.Min(100,(int)(session.Level*550));
        speaking.Text=Speaking?"Speaking":session.Suppressed?"Echo guard":silent?"Replies muted":speechError;
    }
    private void ShowWords(Transcript transcript)
    {
        words.Text=(transcript.Final?"Final · ":"Partial · ")+transcript.Text;
        if(!transcript.Final) { Partial?.Invoke(transcript.Text); return; }
        Final?.Invoke(transcript);
    }
    private void BeginHold()
    {
        if(holding) return;
        holding=true;
        Start(false);
    }
    private void EndHold()
    {
        if(!holding) return;
        holding=false;
        requestId++;
        if(!Listening) SetState("Mic off");
        session.Release();
        RefreshLevel();
    }
    internal async void Start(bool conversation)
    {
        int id=++requestId;
        session.Mute();
        Revoked?.Invoke();
        Silence();
        try
        {
            WhisperRecognition.Validate(language);
            if(session.Suppressed)
            {
                SetState("Wait · stopping playback");
                while(session.Suppressed && id==requestId) await Task.Delay(15);
                if(id!=requestId || IsDisposed) return;
            }
            if(language=="en")resident.Prepare();
            enabled=true;
            session.Start(device,language,conversation);
        }
        catch(Exception ex) { Mute(); SetState("Mic off · "+ex.Message); }
    }
    public void Mute()
    {
        requestId++;
        enabled=holding=false;
        session.Mute();
        resident.Dispose();
        Silence();
        SetState("Mic off");
        level.Value=0;
        Revoked?.Invoke();
    }
    public void Silence()
    {
        playback?.Cancel();
    }
    public async void Say(string text)
    {
        if(!enabled || silent || session.Hearing || IsDisposed || string.IsNullOrWhiteSpace(text)) return;
        Silence();
        using var request=new CancellationTokenSource(TimeSpan.FromSeconds(18));
        speechError="";
        playback=request;
        session.Playback(true);
        try
        {
            await output.WaitAsync(request.Token);
            try
            {
                if(voice=="") voice=(await Task.Run(synthesis.Voices)).FirstOrDefault()??"";
                request.Token.ThrowIfCancellationRequested();
                await synthesis.SpeakAsync(text[..Math.Min(180,text.Length)],voice,rate,volume,request.Token);
            }
            finally { output.Release(); }
        }
        catch(OperationCanceledException) { }
        catch(Exception ex) { if(!IsDisposed) speechError="Speech unavailable · "+ex.Message; }
        finally
        {
            if(playback==request)
            {
                playback=null;
                session.Playback(false);
            }
        }
    }
    private void ConfigureVoice()
    {
        Mute();
        try
        {
            using var form=new Form{Text="Local voice settings",ClientSize=new(440,510),StartPosition=FormStartPosition.CenterParent,
                FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false};
            var layout=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};
            Label Caption(string s)=>new(){Text=s,AutoSize=true,MaximumSize=new(390,0)};
            ComboBox Choice(object[] list,object selected)
            {
                var box=new ComboBox{Width=390,DropDownStyle=ComboBoxStyle.DropDownList};
                box.Items.AddRange(list);
                box.SelectedItem=selected;
                if(box.SelectedIndex<0 && list.Length>0) box.SelectedIndex=0;
                return box;
            }
            var mic=Choice(capture.Devices().Cast<object>().ToArray(),device);
            var languages=Choice(["en","auto","de","es","fr","it","ja","pt","zh"],language);
            var voices=Choice(synthesis.Voices(),voice);
            var speed=new NumericUpDown{Minimum=-10,Maximum=10,Value=rate};
            var loud=new NumericUpDown{Maximum=100,Value=volume};
            var listen=new CheckBox{Text="Enable continuous microphone listening now",AutoSize=true};
            var silentMode=new CheckBox{Text="Silent assistant",Checked=silent,AutoSize=true};
            var test=new Button{Text="Test selected voice",AutoSize=true};
            test.Click+=async(_,_)=>{
                test.Enabled=false;
                using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
                form.FormClosing+=CancelTest;
                void CancelTest(object? sender,FormClosingEventArgs args)=>stop.Cancel();
                try { await synthesis.SpeakAsync("Ground Pilot voice test.",voices.SelectedItem as string??"", (int)speed.Value,(int)loud.Value,stop.Token); }
                catch(OperationCanceledException) { }
                catch(Exception ex) { if(!form.IsDisposed)MessageBox.Show(form,ex.Message); }
                finally { form.FormClosing-=CancelTest; if(!form.IsDisposed)test.Enabled=true; }
            };
            var apply=new Button{Text="Apply",AutoSize=true,DialogResult=DialogResult.OK};
            layout.Controls.AddRange([Caption("Input · Hold to talk opens the mic only while held"),mic,
                Caption("Recognition language · multilingual model required outside English"),languages,
                Caption("Local Windows voice"),voices,Caption("Rate (−10 to 10)"),speed,Caption("Volume (%)"),loud,
                test,silentMode,listen,Caption("Audio stays in memory. Mute mic or Stop to revoke. During replies use Hold to talk to interrupt."),apply]);
            form.Controls.Add(layout);
            if(form.ShowDialog(FindForm())!=DialogResult.OK || IsDisposed) return;
            device=(AudioDevice)mic.SelectedItem!;
            language=(string)languages.SelectedItem!;
            voice=voices.SelectedItem as string??"";
            rate=(int)speed.Value; volume=(int)loud.Value;
            silent=silentMode.Checked; quiet.Text=silent?"Unmute replies":"Quiet";
            if(listen.Checked) Start(true);
        }
        catch(Exception ex) { SetState("Mic off · "+ex.Message); }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) { requestId++; session.Dispose(); resident.Dispose(); Silence(); }
        base.Dispose(disposing);
    }
}
