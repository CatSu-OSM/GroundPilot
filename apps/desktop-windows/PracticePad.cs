namespace GroundPilot.Windows;

internal sealed class PracticePad : Panel
{
    public event Action<string>? Outcome;
    private bool twice;
    private Point? start;
    private int horizontal, vertical;
    public PracticePad()
    {
        AccessibleName = "Practice pad";
        AccessibleRole = AccessibleRole.Pane;
        BackColor = Color.AliceBlue;
        SetStyle(ControlStyles.StandardDoubleClick | ControlStyles.StandardClick, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.DrawString($"Practice pad    X {horizontal}    Y {vertical}", Font, Brushes.Navy, 10, 10);
        e.Graphics.FillEllipse(Brushes.SteelBlue, Width / 4 - 12, Height / 2 - 12, 24, 24);
        e.Graphics.DrawEllipse(Pens.SteelBlue, Width * 3 / 4 - 12, Height / 2 - 12, 24, 24);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        start = e.Location;
        twice = e.Clicks == 2;
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) Outcome?.Invoke("Right click");
        else if (start is { } from && e.X - from.X > Width / 3) Outcome?.Invoke("Drop complete");
        else Outcome?.Invoke(twice ? "Double click" : "Single click");
        start = null;
        base.OnMouseUp(e);
    }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg is 0x20A or 0x20E)
        {
            int amount = (short)(message.WParam.ToInt64() >> 16) / 120;
            if (message.Msg == 0x20A) vertical += amount;
            else horizontal += amount;
            Outcome?.Invoke($"Scroll {horizontal}, {vertical}");
            Invalidate();
            return;
        }
        base.WndProc(ref message);
    }
}
