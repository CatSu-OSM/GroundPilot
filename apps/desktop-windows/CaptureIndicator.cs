using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed class CaptureIndicator : Form
{
    private readonly Label status = new() { AutoSize = true, ForeColor = Color.DarkGreen };
    private readonly Label goal = new() { AutoSize=true,MaximumSize=new(330,0),UseMnemonic=false };
    private readonly Label feedback = new() { AutoSize = true, MaximumSize = new(330,0), UseMnemonic = false };
    private readonly TextBox instruction = new() { Width = 240, AccessibleName = "Quick instruction", PlaceholderText = "Enter one instruction" };
    private readonly Button run = new() { Text = "Run", AutoSize = true };
    private readonly Button approve = new() { Text = "Approve", AutoSize = true, Visible = false };
    private readonly Button reject = new() { Text = "Decline", AutoSize = true, Visible = false };
    private TaskCompletionSource<bool>? pending;
    public CaptureIndicator(string stopKey, Action stop, Action pause, Action expand, Action<string> submit, Action changed)
    {
        Text = $"GroundPilot   ·   Stop {stopKey}";
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(355,210);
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
        panel.Controls.AddRange([status, goal, instruction, run, feedback, approve, reject,
            Command("Pause", pause), Command("Replan", () => submit(instruction.Text)), Command("Stop", stop), Command("Main", expand)]);
        foreach (var control in new Control[] {status,goal,run,feedback,reject}) panel.SetFlowBreak(control,true);
        Controls.Add(panel);
        instruction.TextChanged += (_,_) => changed();
        run.Click += (_,_) => submit(instruction.Text);
        approve.Click += (_,_) => pending?.TrySetResult(true);
        reject.Click += (_,_) => pending?.TrySetResult(false);
        FormClosed += (_,_) => pending?.TrySetResult(false);
    }
    public void Objective(string text)
    {
        goal.Text = text;
        if (instruction.Text != text) instruction.Text = text;
    }
    public void UpdateStatus(bool active, Mode mode, OperatorState state)
    {
        status.Text = $"{mode}  ·  {state}  ·  Capture {(active ? "on" : "paused")}";
        run.Enabled = state is OperatorState.Observing or OperatorState.Completed or OperatorState.Failed or OperatorState.Interrupted or OperatorState.Paused or OperatorState.Cancelled;
    }
    public void Feedback(string text)
    {
        if (pending == null) feedback.Text = text.Length > 155 ? text[..155] + "…" : text;
    }
    public async Task<bool> ConfirmAsync(string details, CancellationToken token)
    {
        pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        run.Enabled = false;
        feedback.Text = details;
        ClientSize = new Size(355,Math.Min(Screen.FromControl(this).WorkingArea.Height-60,270+feedback.PreferredHeight));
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
                ClientSize = new Size(355,210);
            }
        }
    }
    protected override bool ShowWithoutActivation => true;
}
