using System.Runtime.InteropServices;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed partial class PilotForm : Form
{
    private readonly ComboBox windows=new(){DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
    private readonly ComboBox mode=new(){DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
    private readonly ComboBox provider=new(){DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
    private readonly TextBox model=new(){PlaceholderText="Installed Ollama model name",Dock=DockStyle.Fill,Enabled=false};
    private readonly TextBox task=new(){PlaceholderText="Inspect, highlight <label>, click <label>, type <text>",Dock=DockStyle.Fill};
    private readonly PictureBox picture=new(){Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.FromArgb(23,30,43)};
    private readonly TextBox history=new(){ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly Label status=new(){AutoSize=true,Text="Capture off",ForeColor=Color.DarkSlateGray};
    private readonly Button capture=new(){Text="Start capture",AutoSize=true};
    private readonly Button plan=new(){Text="Propose next step",AutoSize=true,Enabled=false};
    private readonly System.Windows.Forms.Timer timer=new(){Interval=33};
    private CancellationTokenSource session=new();
    private Observation? observation;
    private bool consent,busy,reading,hotkey;
    private Highlight? overlay;
    private CaptureIndicator? indicator;
    private Form? demo;
    private readonly List<string> events=[];
    public PilotForm()
    {
        Text="GroundPilot 0.2 preview"; Size=new(1140,820); MinimumSize=new(900,620);
        Font=new Font("Segoe UI",10); BackColor=Color.FromArgb(239,243,248);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(16),ColumnCount=2,RowCount=1};
        layout.ColumnStyles.Add(new(SizeType.Percent,38)); layout.ColumnStyles.Add(new(SizeType.Percent,62));
        var left=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=0,AutoScroll=true,Padding=new Padding(4,4,14,4)};
        var right=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5};
        right.RowStyles.Add(new(SizeType.AutoSize)); right.RowStyles.Add(new(SizeType.Percent,64));
        right.RowStyles.Add(new(SizeType.AutoSize)); right.RowStyles.Add(new(SizeType.AutoSize)); right.RowStyles.Add(new(SizeType.Percent,36));
        void Add(Control c){left.RowStyles.Add(new(SizeType.AutoSize));left.Controls.Add(c);}
        Label Heading(string text,int size=10)=>new(){Text=text,Font=new Font("Segoe UI",size,FontStyle.Bold),AutoSize=true,Margin=new Padding(0,12,0,4)};
        Button Action(string label,Action onClick){var b=new Button{Text=label,AutoSize=true,Margin=new Padding(0,5,8,5)}; b.Click+=(_,_)=>onClick();return b;}
        FlowLayoutPanel Row(params Control[] controls){var row=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,WrapContents=true};row.Controls.AddRange(controls);return row;}
        Add(Heading("GroundPilot",25)); Add(new Label{Text="Supervised desktop assistant",AutoSize=true});
        Add(Heading("Target window")); Add(windows); Add(Row(Action("Refresh windows",RefreshWindows),Action("Open test window",OpenDemo)));
        Add(Heading("Authority")); mode.Items.AddRange(Enum.GetNames<Mode>());mode.SelectedIndex=0;Add(mode);
        Add(Heading("Planning provider")); provider.Items.AddRange(["Built-in (offline)","Ollama (local)"]);provider.SelectedIndex=0;Add(provider);Add(model);
        Add(visionEnabled);
        Add(Heading("Observation")); Add(Row(capture,Action("Stop  •  Ctrl+Shift+F8",Stop)));Add(status);
        Add(Row(new Label{Text="Max FPS",AutoSize=true,Anchor=AnchorStyles.Left},rateLimit,ocrEnabled));
        Add(new Label{Text="Switch to the selected window to capture. Return here to propose a step.",AutoSize=true,MaximumSize=new(380,0)});
        Add(Heading("Instruction"));Add(task);Add(Row(plan,Action("Clear history",()=>{events.Clear();history.Clear();})));
        right.Controls.Add(Heading("Live window preview"),0,0);right.Controls.Add(picture,0,1);
        right.Controls.Add(metrics,0,2);right.Controls.Add(Heading("Session activity"),0,3);right.Controls.Add(history,0,4);
        layout.Controls.Add(left,0,0);layout.Controls.Add(right,1,0);Controls.Add(layout);
        provider.SelectedIndexChanged+=(_,_)=>{
            model.Enabled=visionEnabled.Enabled=provider.SelectedIndex==1;
            if(!visionEnabled.Enabled)visionEnabled.Checked=false;
        };
        rateLimit.ValueChanged+=(_,_)=>{if(pipeline is {} active)active.MaxRate=(int)rateLimit.Value;};
        ocrEnabled.CheckedChanged+=(_,_)=>ResetOcr();
        visionEnabled.CheckedChanged+=(_,_)=>visionRequest?.Cancel();
        picture.Paint+=DrawAnnotations;
        windows.SelectedIndexChanged+=(_,_)=>Stop();
        mode.SelectedIndexChanged+=(_,_)=>{if(busy)Stop();};
        capture.Click+=(_,_)=>{if(consent)Stop();else StartCapture();};
        plan.Click+=async(_,_)=>await PlanAsync();
        timer.Tick+=(_,_)=>RefreshPerception();
        Shown+=(_,_)=>{RefreshWindows();hotkey=RegisterHotKey(Handle,7,0x4000|2|4,(uint)Keys.F8);if(!hotkey)Log("Emergency hotkey unavailable; Copilot disabled.");};
        FormClosing+=(_,_)=>{Stop();if(hotkey)UnregisterHotKey(Handle,7);demo?.Close();};
    }
    private WindowChoice? Selected=>windows.SelectedItem as WindowChoice;
    private Mode SelectedMode=>Enum.Parse<Mode>((string)mode.SelectedItem!);
    private void RefreshWindows()
    {
        Stop();windows.Items.Clear();windows.Items.AddRange(Desktop.Windows(Handle.ToInt64()));windows.SelectedIndex=-1;
    }
    private void OpenDemo()
    {
        if(demo is {IsDisposed:false}){demo.Activate();return;}
        demo=new Form{Text="GroundPilot test workspace",Size=new(430,250),StartPosition=FormStartPosition.CenterScreen};
        var box=new TextBox{AccessibleName="Demo text",Dock=DockStyle.Top};
        // Let UI Automation expose the live label text rather than a fixed accessible name.
        var indicator=new Label{Text="Waiting",Dock=DockStyle.Top,Height=36};
        var button=new Button{Text="Toggle status",Dock=DockStyle.Top,Height=40};
        button.Click+=(_,_)=>indicator.Text=indicator.Text=="Waiting"?"Changed":"Waiting";
        var canvas = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        var progress = new ProgressBar { Dock = DockStyle.Bottom, Maximum = 300, Height = 16, Visible = false };
        var tools = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 34 };
        var animate = new Button { Text = "Run 10 s capture benchmark", AutoSize = true };
        var showDialog = new Button { Text = "Open demo dialog", AutoSize = true };
        showDialog.Click += (_, _) => MessageBox.Show(demo, "This is a separate window.", "Demo dialog", MessageBoxButtons.OK);
        tools.Controls.Add(animate);
        tools.Controls.Add(showDialog);
        var animation = new System.Windows.Forms.Timer { Interval = 30 };
        var clock = new System.Diagnostics.Stopwatch();
        animate.Click += (_, _) =>
        {
            progress.Value = 0;
            progress.Visible = true;
            clock.Restart();
            animation.Start();
        };
        animation.Tick += (_, _) =>
        {
            progress.Value = Math.Min(progress.Maximum, (int)clock.ElapsedMilliseconds * 3 / 100);
            canvas.Invalidate();
            if (clock.ElapsedMilliseconds < 10000) return;
            animation.Stop();
            progress.Visible = false;
        };
        canvas.Paint += (_, e) =>
        {
            using var font = new Font("Segoe UI", 19, FontStyle.Bold);
            e.Graphics.DrawString("Visual test code 4827", font, Brushes.Black, 12, 14);
            if (animation.Enabled)
                e.Graphics.FillRectangle(Brushes.RoyalBlue, 12 + progress.Value % 235, 55, 30, 15);
        };
        demo.FormClosed += (_, _) => animation.Dispose();
        canvas.Controls.Add(progress);
        canvas.Controls.Add(tools);
        demo.Controls.Add(canvas);demo.Controls.Add(indicator);demo.Controls.Add(button);demo.Controls.Add(box);demo.Show();
        RefreshWindows();for(int i=0;i<windows.Items.Count;i++)if(((WindowChoice)windows.Items[i]!).Handle==demo.Handle.ToInt64())windows.SelectedIndex=i;
    }
    private void StartCapture()
    {
        if(Selected is not { } window){Log("Select a window first.");return;}
        session.Cancel();session=new();consent=true;capture.Text="Stop capture";status.Text="CAPTURE ON — switch to selected window";status.ForeColor=Color.DarkGreen;
        indicator=new CaptureIndicator(Stop);indicator.FormClosed+=(_,_)=>{if(consent)Stop();};indicator.Show();
        StartPerception(window);
        timer.Start();Log("Capture consent granted for selected window only.");
    }
    private void Stop()
    {
        session.Cancel();consent=false;timer.Stop();observation=null;plan.Enabled=false;capture.Text="Start capture";status.Text="Capture off / stopped";status.ForeColor=Color.DarkSlateGray;
        StopPerception();
        overlay?.Dispose();overlay=null;var floating=indicator;indicator=null;if(floating is {IsDisposed:false})floating.Close();
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x312 && m.WParam.ToInt32()==7)
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            Stop();
            Log($"Emergency stop: session cancelled and preview cleared in {watch.Elapsed.TotalMilliseconds:F1} ms.");
        }
        base.WndProc(ref m);
    }
    private async Task PlanAsync()
    {
        if(!consent||busy||Selected is not { } w||observation is not { } original)return;
        if(DateTimeOffset.UtcNow-original.At>TimeSpan.FromSeconds(30)){Log("Observation expired; switch back to the target window.");return;}
        var ct=session.Token;var selectedMode=SelectedMode;busy=true;plan.Enabled=false;
        try{
            if(selectedMode==Mode.Copilot&&!hotkey)throw new InvalidOperationException("Emergency hotkey registration failed.");
            if(string.IsNullOrWhiteSpace(task.Text))throw new InvalidOperationException("Enter an instruction.");
            if (visionEnabled.Checked)
            {
                await DescribeFrameAsync(original, ct);
                return;
            }
            if (task.Text.Trim().Equals("read screen", StringComparison.OrdinalIgnoreCase))
            {
                Log(screenText is { Regions.Count: > 0 } recognized
                    ? "Visible text: " + string.Join(" ", recognized.Regions.Take(120).Select(region => region.Text))
                    : "No current OCR text. Enable OCR and switch to the target.");
                return;
            }
            IPlanner planner=provider.SelectedIndex==0?new LocalPlanner():new OllamaPlanner(model.Text.Trim());
            Log("Planning one step…");
            var proposal=await planner.PlanAsync(task.Text,original,events.TakeLast(6).ToArray(),ct);
            ct.ThrowIfCancellationRequested();
            var preliminary=new PermissionBroker().Check(selectedMode,original,original,proposal,true,original.At);
            if(!preliminary.Allowed)throw new InvalidOperationException(preliminary.Reason);
            if(proposal.Type=="report"){Log("Report: "+proposal.Text);return;}
            var target=original.Targets.Single(t=>t.Id==proposal.TargetId);
            bool approved=false;
            if(proposal.Type!="highlight")
            {
                var detail=proposal.Type=="type_text"?"Replace field contents with:\n"+proposal.Text:"Activate the selected control. This may trigger application changes.";
                if(MessageBox.Show(this,$"{w.Title}\n{target.Label} ({target.Kind})\n\n{detail}\n\nApprove exactly this action?","Confirm desktop action",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){Log("Declined.");return;}
                approved=true;
            }
            else
            {
                overlay?.Dispose();
                overlay = new Highlight(target);
                // Create the native handle before the user switches to the target.
                _ = overlay.Handle;
            }
            ct.ThrowIfCancellationRequested();
            Log("Switch to target within 10 seconds; then leave mouse and keyboard still.");
            status.Text="Waiting for selected window; stop with Ctrl+Shift+F8";
            var deadline=DateTimeOffset.UtcNow.AddSeconds(10);
            while(!Desktop.IsCurrent(w)){ct.ThrowIfCancellationRequested();if(DateTimeOffset.UtcNow>deadline)throw new InvalidOperationException("Target activation timed out.");await Task.Delay(100,ct);}
            uint stamp=Desktop.InputStamp;await Task.Delay(600,ct);
            if(stamp!=Desktop.InputStamp||!Desktop.IsCurrent(w))throw new InvalidOperationException("Human input detected. Action cancelled.");
            if(proposal.Type=="highlight")
            {
                var fresh=await Desktop.ObserveAsync(w,ct);ct.ThrowIfCancellationRequested();
                var permission=new PermissionBroker().Check(selectedMode,original,fresh,proposal,false,DateTimeOffset.UtcNow);
                if(!permission.Allowed||!Desktop.IsCurrent(w)||stamp!=Desktop.InputStamp)throw new InvalidOperationException("Target changed or human took over.");
                try
                {
                    if (overlay is null) throw new InvalidOperationException("Guidance was cancelled.");
                    overlay.ShowWithoutTakingFocus();
                    await Task.Delay(80, ct);
                    if (!Desktop.IsCurrent(w))
                        throw new InvalidOperationException("Focus left the target while displaying guidance.");
                    guidedTarget = target;
                    picture.Invalidate();
                    Log("Guidance displayed.");
                    for (int tick = 0; tick < 22 && Desktop.IsCurrent(w); tick++)
                        await Task.Delay(100, ct);
                }
                finally
                {
                    overlay?.Dispose();
                    overlay = null;
                    guidedTarget = null;
                    picture.Invalidate();
                }
            }
            else
            {
                var result=await Desktop.ExecuteAsync(w,original,proposal,selectedMode,approved,stamp,ct);
                ct.ThrowIfCancellationRequested();
                Log($"{proposal.Type}: {result.Status} — {result.Detail}");
            }
        }catch(OperationCanceledException){Log("Cancelled.");}catch(Exception ex){if(!ct.IsCancellationRequested)Log("Stopped: "+ex.Message);}
        finally
        {
            overlay?.Dispose();
            overlay = null;
            busy=false;
            plan.Enabled=consent&&observation is not null;
        }
    }
    private void Log(string text){var line=$"{DateTime.Now:HH:mm:ss}  {text}";events.Add(line);history.AppendText(line+Environment.NewLine);}
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
}
