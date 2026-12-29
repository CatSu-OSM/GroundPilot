using System.Runtime.InteropServices;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed partial class PilotForm : Form
{
    private readonly IActionEngine engine = new ActionEngine();
    private OperatorState phase;
    private readonly ComboBox windows=new(){DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
    private readonly ComboBox mode=new(){DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
    private readonly ComboBox provider=new(){DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
    private readonly ComboBox model=new(){DropDownStyle=ComboBoxStyle.DropDown,Dock=DockStyle.Fill,Enabled=false,MaxDropDownItems=8,AccessibleName="Local Ollama model name"};
    private readonly TextBox task=new(){PlaceholderText="Describe what you want to accomplish",Dock=DockStyle.Fill};
    private readonly PictureBox picture=new(){Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.FromArgb(23,30,43)};
    private readonly TextBox history=new(){ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly Label status=new(){AutoSize=true,Text="Capture off",ForeColor=Color.DarkSlateGray};
    private readonly Button capture=new(){Text="Start capture",AutoSize=true};
    private readonly Button plan=new(){Text="Run objective",AutoSize=true,Enabled=false};
    private readonly System.Windows.Forms.Timer timer=new(){Interval=33};
    private CancellationTokenSource session=new();
    private Observation? observation;
    private string stopKey = "Ctrl+Shift+F8";
    private bool consent,busy,reading,hotkey;
    private Highlight? overlay;
    private CaptureIndicator? indicator;
    private Form? demo;
    private readonly List<string> events=[];
    private readonly Button emergencyButton = new() { Text = "Stop capture and task", AutoSize = true };
    public PilotForm(bool showSetup = false)
    {
        Text="GroundPilot 0.9 preview"; Size=new(1140,820); MinimumSize=new(900,620);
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
        Add(Heading("Desktop settings", 18));
        ConfigureObservation();
        Add(Heading("Observation scope")); Add(scopePicker); Add(displayPicker); Add(followActive);
        Add(Heading("Target window")); Add(windows); Add(Row(Action("Refresh windows",RefreshWindows),Action("Open test window",OpenDemo)));
        Add(Heading("Authority")); mode.Items.AddRange(Enum.GetNames<Mode>());mode.SelectedIndex=0;Add(mode);
        Add(reviewCalculationAsTask);
        Add(Row(Action("New Notepad",()=>OpenProfile(AppKind.Notepad)),Action("Test folder",()=>OpenProfile(AppKind.Explorer)),Action("Calculator",()=>OpenProfile(AppKind.Calculator))));
        Add(Row(Action("Authorize selected…",AuthorizeSelectedWindow),Action("Permissions",ReviewProfile),Action("Revoke / reset",Stop)));
        Add(Row(Action("Desktop app permissions", ReviewDesktopPermissions)));
        Add(Heading("Planning provider")); provider.Items.AddRange(["Built-in (offline)","Ollama (local)"]);provider.SelectedIndex=0;Add(provider);Add(model);
        Add(visionEnabled);
        Add(Row(Action("Setup…", ShowSetup), Action("Clear history", () => { events.Clear(); history.Clear(); })));
        Add(Row(new Label{Text="Max FPS",AutoSize=true,Anchor=AnchorStyles.Left},rateLimit,ocrEnabled));
        right.Controls.Add(Heading("Live preview"),0,0);
        var previews = new TabControl { Dock = DockStyle.Fill };
        previews.TabPages.Add(new TabPage("Active window") { Controls = { picture } });
        previews.TabPages.Add(new TabPage("Displays") { Controls = { desktopPreview } });
        right.Controls.Add(previews,0,1);
        right.Controls.Add(metrics,0,2);right.Controls.Add(Heading("Session activity"),0,3);right.Controls.Add(history,0,4);
        layout.Controls.Add(left, 0, 0);
        layout.Controls.Add(right, 1, 0);
        var conversation = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(28), AutoScroll = true };
        conversation.Controls.Add(Heading("GroundPilot", 28));
        conversation.Controls.Add(status);
        conversation.Controls.Add(Heading("What would you like to do?", 15));
        task.AccessibleName = "Objective";
        conversation.Controls.Add(task);
        conversation.Controls.Add(Row(plan, capture, Action("Pause task", Correct), emergencyButton));
        conversation.Controls.Add(primaryFeedback);
        conversation.Controls.Add(Row(Action("Voice and approvals", () =>
        {
            if (indicator is { } floating) floating.Activate();
            else Log("Start observation to use voice.");
        }), Action("Setup…", ShowSetup), Action("App permissions…", ReviewDesktopPermissions)));
        var pages = new TabControl { Dock = DockStyle.Fill };
        pages.TabPages.Add(new TabPage("Assistant") { Controls = { conversation } });
        pages.TabPages.Add(new TabPage("Advanced") { Controls = { layout } });
        Controls.Add(pages);
        emergencyButton.Click += (_, _) => Stop();
        task.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || !plan.Enabled) return;
            e.SuppressKeyPress = true;
            await PlanAsync();
        };
        provider.SelectedIndexChanged+=(_,_) => {
            model.Enabled=visionEnabled.Enabled=provider.SelectedIndex==1;
            if(!visionEnabled.Enabled)visionEnabled.Checked=false;
            if(provider.SelectedIndex==1) _ = RefreshModelsAsync();
        };
        model.Enter+=(_,_)=>_ = RefreshModelsAsync();
        rateLimit.ValueChanged+=(_,_)=>{if(pipeline is {} active)active.MaxRate=(int)rateLimit.Value;};
        ocrEnabled.CheckedChanged+=(_,_)=>ResetOcr();
        visionEnabled.CheckedChanged+=(_,_)=>visionRequest?.Cancel();
        model.Leave+=async(_,_)=>await WarmupModelAsync();
        picture.Paint+=DrawAnnotations;
        windows.SelectionChangeCommitted += (_, _) => manualWindowSelections++;
        windows.SelectedIndexChanged+=(_,_)=>{ if (!consent || !IsMultiWindow) Stop(); };
        mode.SelectedIndexChanged+=(_,_)=>{if(busy || grant!=null || dynamicSession!=null)Stop(); else InstructionChanged();};
        task.TextChanged+=(_,_)=>InstructionChanged();
        capture.Click+=(_,_)=>{if(consent)Stop();else StartCapture();};
        plan.Click+=async(_,_)=>await PlanAsync();
        timer.Tick+=(_,_)=>{ RefreshDesktop(); RefreshPerception(); };
        Shown += (_, _) =>
        {
            RefreshWindows();
            RegisterEmergencyStop();
            if (showSetup) BeginInvoke(InitializeSetup);
        };
        FormClosing+=(_,_)=>{Stop();if(hotkey)UnregisterHotKey(Handle,7);demo?.Close();};
    }
    private WindowChoice? Selected=>consent && IsMultiWindow ? followed?.Window : windows.SelectedItem as WindowChoice;
    private Mode SelectedMode=>Enum.Parse<Mode>((string)mode.SelectedItem!);
    private void RefreshWindows()
    {
        if (!consent || !IsMultiWindow) { Stop(); RefreshDisplays(); }
        windows.Items.Clear();
        windows.Items.AddRange(Desktop.Windows(Handle.ToInt64()));
        windows.SelectedIndex=-1;
    }
    private void OpenDemo()
    {
        if(demo is {IsDisposed:false}){demo.Activate();return;}
        demo=new Form{Text="GroundPilot test workspace",Size=new(490,470),StartPosition=FormStartPosition.CenterScreen};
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
        var check = new CheckBox { Text = "Practice check", Dock = DockStyle.Bottom };
        var slider = new TrackBar { AccessibleName = "Level", Maximum = 100, Dock = DockStyle.Bottom };
        var pad = new PracticePad { Dock = DockStyle.Bottom, Height = 107 };
        pad.Outcome += value => indicator.Text = value;
        var menu = new MenuStrip { Dock = DockStyle.Top };
        var practice = new ToolStripMenuItem("&Practice", null, new ToolStripMenuItem("Sample"));
        practice.DropDownOpened += (_, _) => indicator.Text = "Practice menu open";
        practice.DropDownClosed += (_, _) => indicator.Text = "Practice menu closed";
        menu.Items.Add(practice);
        demo.MainMenuStrip = menu;
        demo.Controls.Add(menu);
        demo.Controls.Add(check);
        demo.Controls.Add(slider);
        demo.Controls.Add(pad);
        demo.Controls.Add(canvas);demo.Controls.Add(indicator);demo.Controls.Add(button);demo.Controls.Add(box);demo.Show();
        Desktop.SetProp(demo.Handle, "GroundPilot.Practice", Environment.ProcessId);
        RefreshWindows();for(int i=0;i<windows.Items.Count;i++)if(((WindowChoice)windows.Items[i]!).Handle==demo.Handle.ToInt64())windows.SelectedIndex=i;
    }
    private void StartCapture()
    {
        if (!PrepareObservation()) return;
        var window = windows.SelectedItem as WindowChoice;
        if (!IsMultiWindow)
        {
            if (window is null) { Log("Select a window first."); return; }
            if (excludedApplications.Count > 0 && (Desktop.Describe(window) is not { } identity ||
                excludedApplications.Contains(identity.Executable)))
            {
                Log("The selected window's application is excluded or cannot be identified.");
                return;
            }
            try { Desktop.RequireOrdinaryWindow(window); }
            catch (Exception error) { Log(error.Message); return; }
        }
        scopePicker.Enabled = displayPicker.Enabled = false;
        session.Cancel();session=new();consent=true;capture.Text="Stop capture";status.Text="CAPTURE ON — " + ScopeName();status.ForeColor=Color.DarkGreen;
        phase = OperatorState.Observing;
        indicator = new CaptureIndicator(stopKey, Stop, () =>
        {
            if (IsMultiWindow || grant!=null || dynamicSession!=null) { turn++; indicator?.Voice.Discard(); Correct(); phase=OperatorState.Paused; indicator?.Feedback("Task paused. Replan to review again."); return; }
            Stop();
            phase = OperatorState.Paused;
            status.Text = "Paused. Start capture to resume.";
        }, () => { WindowState = FormWindowState.Normal; Activate(); }, async text =>
        {
            if (busy || !IsMultiWindow && observation == null) { indicator?.Feedback("Wait for a fresh observation."); return; }
            task.Text = text;
            await PlanAsync();
        },InstructionChanged,grant?.App.ToString() ?? dynamicSession?.Profile.DisplayName ?? window?.Title ?? ScopeName(),voiceInput,
            IsMultiWindow ? ReviewDesktopPermissions : null, ChangeObservationScope);
        ConnectVoice(indicator);
        indicator.FormClosed+=(_,_)=>{if(consent)Stop();};
        if (currentScope is ObservationScope.EntireDesktop or ObservationScope.SelectedMonitor &&
            !Desktop.ExcludeFromCapture(indicator.Handle))
        {
            Stop();
            Log("Windows could not exclude the floating assistant from display capture.");
            return;
        }
        indicator.Show();
        if (!IsMultiWindow) StartPerception(window!, session.Token);
        else plan.Enabled = true;
        timer.Start();
        Log("Capture consent granted for " + ScopeName() + ".");
    }
    private void Stop()
    {
        indicator?.Voice.Mute();
        grant=null;
        dynamicSession=null;
        phase = OperatorState.Cancelled;
        session.Cancel();
        try { PhysicalInput.ReleaseDrag(); }
        catch (InvalidOperationException) { Log("Windows rejected button release. Check mouse state."); }
        consent=false;timer.Stop();observation=null;plan.Enabled=false;capture.Text="Start capture";status.Text="Capture off / stopped";status.ForeColor=Color.DarkSlateGray;
        StopDesktopObservation();
        StopPerception();
        scopePicker.Enabled = true;
        displayPicker.Enabled = scopePicker.SelectedIndex == (int)ObservationScope.SelectedMonitor;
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
    private async Task PlanAsync(bool spoken=false)
    {
        if (!consent || busy) return;
        if (IsMultiWindow && await TryDesktopObjectiveAsync(task.Text)) return;
        if (Selected is not { } w || observation is not { } original ||
            DateTimeOffset.UtcNow - original.At > TimeSpan.FromSeconds(30))
        {
            Log("Wait for a fresh observation of the active window.");
            return;
        }
        if (IsMultiWindow && SelectedMode is Mode.Copilot)
        {
            Log("Desktop interactions require a separately authorized window in Supervised mode.");
            return;
        }
        using var duration = CancellationTokenSource.CreateLinkedTokenSource(session.Token);
        assigning = true;
        try { indicator?.Objective(task.Text); }
        finally { assigning = false; }
        activeTask=duration;
        var ct=duration.Token;var selectedMode=SelectedMode;busy=true;plan.Enabled=false;
        phase = OperatorState.Planning;
        try{
            if(selectedMode is Mode.Copilot or Mode.Supervised && !hotkey)throw new InvalidOperationException("Emergency hotkey registration failed.");
            if(string.IsNullOrWhiteSpace(task.Text))throw new InvalidOperationException("Enter an instruction.");
            if(task.Text.Trim().Equals("capabilities",StringComparison.OrdinalIgnoreCase))
            {
                Log("Report: "+Adaptive.Capabilities(original,grant,DateTimeOffset.UtcNow));
                return;
            }
            bool dynamicVisualGoal = selectedMode == Mode.Supervised && dynamicSession != null && grant == null;
            if (!spoken && visionEnabled.Checked && !task.Text.Trim().Equals("read screen",StringComparison.OrdinalIgnoreCase) && !dynamicVisualGoal)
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
            bool localReport=spoken && task.Text=="inspect";
            if (selectedMode==Mode.Supervised && !localReport)
            {
                if (dynamicSession != null && grant == null)
                    await RunDynamicGoal(w, task.Text, ct, spoken);
                else
                    await RunGoal(w,task.Text,ct,spoken);
                return;
            }
            IPlanner planner=spoken || provider.SelectedIndex==0?new LocalPlanner():new OllamaPlanner(model.Text.Trim());
            string[] steps = !spoken && provider.SelectedIndex == 0 ? task.Text.Split(" then ", StringSplitOptions.TrimEntries) : [task.Text];
            if (steps.Length > 3 || steps.Length > 1 && (selectedMode != Mode.Copilot ||
                steps.Any(step => !step.StartsWith("type ", StringComparison.OrdinalIgnoreCase) &&
                    !step.Equals("click Practice check", StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("Use up to three supervised workspace text or check steps.");
            duration.CancelAfter(TimeSpan.FromSeconds(60));
            foreach (var step in steps)
            {
            phase = OperatorState.Planning;
            ct.ThrowIfCancellationRequested();
            Log("Planning one step…");
            var exact=step.StartsWith("highlight ",StringComparison.OrdinalIgnoreCase)
                ? Adaptive.Ground(original,step[10..].Trim(),DateTimeOffset.UtcNow):null;
            var proposal=exact!=null ? new Proposal("highlight",exact.Id) : await planner.PlanAsync(step,original,events.TakeLast(6).ToArray(),ct);
            ct.ThrowIfCancellationRequested();
            var preliminary=new PermissionBroker().Check(selectedMode,original,original,proposal,true,original.At);
            if(!preliminary.Allowed)throw new InvalidOperationException(preliminary.Reason);
            if(proposal.Type=="report")
            {
                UpdateUnified();
                string? spokenReport = unifiedState is { } unified ? UnifiedPerception.Describe(unified) : null;
                Log("Report: "+(spoken ? spokenReport ?? $"I see {original.Targets.Length} controls, including {original.Targets.Count(t=>t.Kind=="Button")} buttons." : proposal.Text));
                return;
            }
            var target=original.Targets.Single(t=>t.Id==proposal.TargetId);
            bool approved=false;
            if(proposal.Type!="highlight")
            {
                phase = OperatorState.AwaitingApproval;
                string detail = $"{ActionPolicy.Risk(original,target,proposal)} · {w.Title}\n{proposal.Type} · {target.Label} ({target.Kind})\n{proposal.Text}" + (proposal.Expected == null ? "" : $"\nExpect {proposal.Expected}");
                if (indicator == null || !await indicator.ConfirmAsync(detail, ct))
                {
                    phase = OperatorState.Cancelled;
                    Log("Declined.");
                    return;
                }
                ct.ThrowIfCancellationRequested();
                approved = true;
            }
            else
            {
                overlay?.Dispose();
                overlay = new Highlight(target);
                // Create the native handle before the user switches to the target.
                _ = overlay.Handle;
            }
            ct.ThrowIfCancellationRequested();
            Log("Waiting for target. Leave mouse and keyboard still.");
            status.Text="Waiting for selected window";
            await Task.Delay(80,ct);
            if (Desktop.Foreground == Handle.ToInt64() || Desktop.Foreground == indicator?.Handle.ToInt64() ||
                Desktop.Foreground == overlay?.Handle.ToInt64())
                Desktop.RestoreFocus(w);
            var deadline=DateTimeOffset.UtcNow.AddMilliseconds(500);
            while(!Desktop.IsCurrent(w)){ct.ThrowIfCancellationRequested();if(DateTimeOffset.UtcNow>deadline)throw new InvalidOperationException("Target activation timed out.");await Task.Delay(100,ct);}
            uint stamp=Desktop.InputStamp;await Task.Delay(160,ct);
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
                ct.ThrowIfCancellationRequested();
                var result=await engine.RunAsync(w,original,proposal,selectedMode,approved,stamp,state => phase = state,ct);
                ct.ThrowIfCancellationRequested();
                Log($"{proposal.Type}: {result.Status} — {result.Detail}");
                if (result.Status != "verified")
                {
                    phase = OperatorState.Failed;
                    return;
                }
                observation = null;
                if (steps.Length > 1)
                {
                    uint afterInput = Desktop.InputStamp;
                    original = await Desktop.ObserveAsync(w,ct);
                    if (afterInput != Desktop.InputStamp) throw new InvalidOperationException("User took control between steps.");
                    ct.ThrowIfCancellationRequested();
                    observation = original;
                }
            }
            }
        }
        catch (OperationCanceledException)
        {
            if (phase is OperatorState.Interrupted or OperatorState.Paused) Log("Task halted. Replan to continue.");
            else if (consent && duration.IsCancellationRequested) { phase = OperatorState.Failed; Log("Time budget exhausted."); }
            else { phase=OperatorState.Cancelled; Log("Cancelled."); }
        }catch(Exception ex){phase=OperatorState.Failed;if(!ct.IsCancellationRequested)Log("Stopped: "+ex.Message);}
        finally
        {
            overlay?.Dispose();
            overlay = null;
            if (!ct.IsCancellationRequested && phase is not (OperatorState.Failed or OperatorState.Cancelled or OperatorState.Interrupted or OperatorState.Paused)) phase = OperatorState.Completed;
            activeTask=null;
            busy=false;
            plan.Enabled=consent && (IsMultiWindow || observation is not null);
        }
    }
    private void Log(string text)
    {
        VoiceFeedback(text);
        indicator?.Feedback(text);
        primaryFeedback.Text = text.Length <= 650 ? text : text[..650] + "…";
        var line = $"{DateTime.Now:HH:mm:ss}  {text}";
        events.Add(line);
        history.AppendText(line + Environment.NewLine);
    }
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
}
