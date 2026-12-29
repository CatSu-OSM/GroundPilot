using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed class CaptureIndicator : Form
{
    private readonly Label status = new() { AutoSize = true, ForeColor = Color.DarkGreen };
    private readonly Label activity=new(){AutoSize=true,ForeColor=Color.DarkSlateGray};
    public void Activity(string value)=>activity.Text=value;
    private readonly Label goal = new() { AutoSize=true,MaximumSize=new(330,0),UseMnemonic=false };
    private readonly Label verifiedOutcome = new() { AutoSize = true, MaximumSize = new(330, 0), ForeColor = Color.DarkBlue, UseMnemonic = false };
    private readonly Label feedback = new() { AutoSize = true, MaximumSize = new(330,0), UseMnemonic = false };
    private readonly TextBox instruction = new() { Width = 240, AccessibleName = "Quick instruction", PlaceholderText = "Enter one instruction" };
    private readonly Button run = new() { Text = "Run", AutoSize = true };
    private readonly Button approve = new() { Text = "Approve", AutoSize = true, Visible = false };
    private readonly Button reject = new() { Text = "Decline", AutoSize = true, Visible = false };
    private TaskCompletionSource<bool>? pending;
    public VoiceBar Voice {get;}
    public int ApprovalPrompts { get; private set; }
    public int ApprovalClicks { get; private set; }
    private readonly Label app=new(){AutoSize=true,MaximumSize=new(330,0),UseMnemonic=false};
    private readonly Label seen = new() { AutoSize = true, MaximumSize = new(330, 0), ForeColor = Color.DimGray, UseMnemonic = false };
    private readonly Label understanding = new() { AutoSize = true, MaximumSize = new(330, 0), ForeColor = Color.FromArgb(35, 35, 35), UseMnemonic = false };
    private readonly Label requirements = new() { AutoSize = true, MaximumSize = new(330, 0), ForeColor = Color.FromArgb(0, 90, 60), UseMnemonic = false };
    public void Seen(string value) => seen.Text = value;
    public void Understand(string value) => understanding.Text = value.Length > 260 ? value[..260] + "…" : value;
    public void Requirements(string value) => requirements.Text = value.Length > 260 ? value[..260] + "…" : value;
    public CaptureIndicator(string stopKey, Action stop, Action pause, Action expand, Action<string> submit, Action changed, string application, IAudioCaptureProvider? audio=null, Action? permissions=null, Action? scope=null)
    {
        Voice=new VoiceBar(audio);
        app.Text=application;
        Text = $"GroundPilot   ·   Stop {stopKey}";
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(365,500);
        AutoScroll = true;
        var area = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(area.Right - 380, area.Top + 12);
        var panel = new FlowLayoutPanel { Width = 350, AutoSize = true, MaximumSize = new(350,0), Padding = new Padding(6) };
        Button Command(string text, Action action)
        {
            var button = new Button { Text = text, AutoSize = true };
            button.Click += (_,_) => action();
            return button;
        }
        panel.Controls.AddRange([Command("Stop", stop), Command("Pause", pause), Command("Revoke", stop), Command("Main", expand), status, app, seen, understanding, requirements, activity, Voice, goal, instruction, run, verifiedOutcome, feedback, approve, reject,
            Command("Replan", () => submit(instruction.Text))]);
        if (scope != null) panel.Controls.Add(Command("Observation scope", scope));
        if (permissions != null) panel.Controls.Add(Command("App permissions", permissions));
        foreach (var control in new Control[] {status,app,seen,understanding,requirements,activity,Voice,goal,run,verifiedOutcome,feedback,reject}) panel.SetFlowBreak(control,true);
        Controls.Add(panel);
        instruction.TextChanged += (_,_) => changed();
        run.Click += (_,_) => submit(instruction.Text);
        approve.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) ApprovalClicks++; };
        reject.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) ApprovalClicks++; };
        approve.Click += (_,_) => pending?.TrySetResult(true);
        reject.Click += (_,_) => pending?.TrySetResult(false);
        FormClosed += (_,_) => pending?.TrySetResult(false);
    }
    public void DesktopContext(string scope, string? active, string authorized)
    {
        app.Text = $"{scope}\nActive application: {active ?? "none in observation scope"}\nAuthorized: {(authorized.Length == 0 ? "none" : authorized)}";
        Voice.RefreshLevel();
    }
    public void Objective(string text)
    {
        goal.Text = text;
        if (instruction.Text != text) instruction.Text = text;
    }
    public void UpdateStatus(bool active, Mode mode, OperatorState state)
    {
        Voice.RefreshLevel();
        status.Text = $"{mode}  ·  {state}  ·  Capture {(active ? "on" : "paused")}";
        run.Enabled = state is OperatorState.Observing or OperatorState.Completed or OperatorState.Failed or OperatorState.Interrupted or OperatorState.Paused or OperatorState.Cancelled;
    }
    public void Feedback(string text)
    {
        if (text.StartsWith("Verified ", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Completed", StringComparison.OrdinalIgnoreCase))
            verifiedOutcome.Text = text.Length > 140 ? text[..140] + "…" : text;
        if (pending == null) feedback.Text = text.Length > 155 ? text[..155] + "…" : text;
    }
    public async Task<bool> ConfirmAsync(string details, CancellationToken token)
    {
        ApprovalPrompts++;
        Voice.Say("Review the action on screen.");
        pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        run.Enabled = false;
        feedback.Text = details;
        ClientSize = new Size(365,Math.Min(Screen.FromControl(this).WorkingArea.Height-60,540+feedback.PreferredHeight));
        approve.Visible = reject.Visible = true;
        try { return await pending.Task.WaitAsync(TimeSpan.FromSeconds(25), token); }
        finally
        {
            pending = null;
            if (!IsDisposed)
            {
                approve.Visible = reject.Visible = false;
                instruction.Enabled = true;
                feedback.Text = "";
                ClientSize = new Size(365,500);
            }
        }
    }
    protected override bool ShowWithoutActivation => true;
}
