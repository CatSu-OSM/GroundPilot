using System.Runtime.InteropServices;
using GroundPilot.Core;
namespace GroundPilot.Windows;
internal sealed class Highlight : Form
{
    public Highlight(Target target) : this(new Rectangle(target.X - 4, target.Y - 4, target.Width + 8, target.Height + 8), Color.DeepSkyBlue) { }
    public Highlight(Rectangle screenBounds, Color color)
    {
        Text = "GroundPilot guidance outline";
        FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;
        BackColor=color;
        Bounds=screenBounds;
        var outline = new Region(ClientRectangle);
        outline.Exclude(Rectangle.Inflate(ClientRectangle, -4, -4));
        Region = outline;
    }
    public void ShowWithoutTakingFocus()
    {
        var bounds = Bounds;
        const uint noActivateAndShow = 0x0010 | 0x0040;
        if (!SetWindowPos(Handle, -1, bounds.X, bounds.Y, bounds.Width, bounds.Height, noActivateAndShow))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        Update();
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p=base.CreateParams; p.ExStyle|=0x08000000|0x20|0x80; return p; } }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x84) { message.Result = -1; return; } // HTTRANSPARENT
        base.WndProc(ref message);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
}
