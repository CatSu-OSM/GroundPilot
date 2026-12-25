namespace GroundPilot.Windows;

internal sealed class CaptureIndicator : Form
{
    private readonly Label label = new() { Text = "CAPTURE ON", AutoSize = true, ForeColor = Color.DarkGreen, Margin = new Padding(4, 10, 12, 4) };
    public CaptureIndicator(Action stop)
    {
        Text = "GroundPilot capture"; FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
        Size = new Size(275, 76); var area = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(area.Right - Width - 12, area.Top + 12);
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        var button = new Button { Text = "Stop", AutoSize = true };
        button.Click += (_, _) => stop();
        panel.Controls.Add(label); panel.Controls.Add(button); Controls.Add(panel);
    }
    public void SetActive(bool active) => label.Text = active ? "CAPTURE ON" : "CAPTURE PAUSED";
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000; return p; } }
}
