using GroundPilot.Core;
namespace GroundPilot.Windows;
internal sealed class Highlight : Form
{
    public Highlight(Target target)
    {
        FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; TopMost=true;
        BackColor=Color.Magenta; TransparencyKey=Color.Magenta;
        Bounds=new Rectangle(target.X-4,target.Y-4,target.Width+8,target.Height+8);
    }
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams { get { var p=base.CreateParams; p.ExStyle|=0x08000000|0x20|0x80; return p; } }
    protected override void OnPaint(PaintEventArgs e) { using var pen=new Pen(Color.DeepSkyBlue,5); e.Graphics.DrawRectangle(pen,3,3,Math.Max(1,Width-7),Math.Max(1,Height-7)); }
}
