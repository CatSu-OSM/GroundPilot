using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed record WindowChoice(long Handle, int Process, string Title)
{
    public override string ToString() => Title;
}
internal static class Desktop
{
    public static long Foreground => GetForegroundWindow().ToInt64();
    public static uint InputStamp { get { var info = new LastInput { Size=(uint)Marshal.SizeOf<LastInput>() }; if (!GetLastInputInfo(ref info)) throw new InvalidOperationException("Cannot check human input."); return info.Time; } }
    public static WindowChoice[] Windows(long exclude)
    {
        var list = new List<WindowChoice>();
        EnumWindows((hwnd, _) => {
            if (hwnd.ToInt64() == exclude || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
            var title = new StringBuilder(512);
            if (GetWindowText(hwnd,title,title.Capacity) > 0)
            { GetWindowThreadProcessId(hwnd,out var pid); list.Add(new(hwnd.ToInt64(),(int)pid,title.ToString())); }
            return true;
        },0);
        return list.ToArray();
    }
    public static bool IsCurrent(WindowChoice w)
    {
        return Foreground == w.Handle && IsAvailable(w) && !IsIconic((nint)w.Handle);
    }
    public static bool IsAvailable(WindowChoice w) =>
        GetWindowThreadProcessId((nint)w.Handle, out uint pid) != 0 &&
        pid == w.Process && IsWindowVisible((nint)w.Handle);

    public static string? ForegroundContext(WindowChoice window, bool selectedIsForeground)
    {
        if (selectedIsForeground)
        {
            uint thread = GetWindowThreadProcessId((nint)window.Handle, out _);
            var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
            const uint menuFlags = 0x04 | 0x08 | 0x10;
            return thread != 0 && GetGUIThreadInfo(thread, ref info) && (info.Flags & menuFlags) != 0
                ? "Window menu open" : null;
        }

        nint foreground = (nint)Foreground;
        if (GetWindowThreadProcessId(foreground, out uint process) == 0 || process != window.Process) return null;
        nint owner = foreground;
        for (int depth = 0; depth < 8; depth++)
        {
            const uint getOwner = 4;
            owner = GetWindow(owner, getOwner);
            if (owner == 0) return null;
            if (owner == (nint)window.Handle)
            {
                var className = new StringBuilder(128);
                GetClassName(foreground, className, className.Capacity);
                return className.ToString() switch
                {
                    "#32768" => "Window menu open",
                    "#32770" => "Owned dialog in foreground",
                    _ => "Owned window in foreground"
                };
            }
        }
        return null;
    }

    public static FrameInfo FrameGeometry(WindowChoice window, Guid session, long id, DateTimeOffset at, int width, int height)
    {
        nint handle = (nint)window.Handle;
        static bool Matches(NativeRect rect, int width, int height) =>
            rect.Right - rect.Left == width && rect.Bottom - rect.Top == height;
        PixelRegion? screen = null;
        if ((DwmGetWindowAttribute(handle, 9, out var rect, Marshal.SizeOf<NativeRect>()) == 0 &&
             Matches(rect, width, height)) || (GetWindowRect(handle, out rect) && Matches(rect, width, height)))
            screen = new(rect.Left, rect.Top, width, height);
        return new(session, id, at, width, height, GetDpiForWindow(handle), screen);
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size;
        public uint Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public NativeRect CaretBounds;
    }
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder className, int capacity);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, uint attribute, out NativeRect value, int size);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out NativeRect value);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    private static (Observation Observation, Dictionary<string,AutomationElement> Elements) Read(WindowChoice w, CancellationToken ct)
    {
        if(!IsCurrent(w)) throw new InvalidOperationException("Switch to the selected window.");
        var root = AutomationElement.FromHandle(new IntPtr(w.Handle));
        var targets = new List<Target>();
        var elements = new Dictionary<string,AutomationElement>();
        var walker = TreeWalker.ControlViewWalker;
        var pending = new Stack<AutomationElement>();
        pending.Push(root);
        int visited=0;
        while(pending.Count>0 && visited++<350 && targets.Count<100)
        {
            ct.ThrowIfCancellationRequested();
            var item=pending.Pop();
            try {
                var p=item.Current;
                var b=p.BoundingRectangle;
                if(!p.IsOffscreen && !p.IsPassword && !b.IsEmpty && double.IsFinite(b.X+b.Y+b.Width+b.Height) && b.Width>1 && b.Height>1)
                {
                    var id=string.Join(".",item.GetRuntimeId());
                    if(id.Length>0 && !elements.ContainsKey(id))
                    {
                        string? value=null;
                        if(p.ControlType==ControlType.Edit && item.TryGetCurrentPattern(ValuePattern.Pattern,out var v))
                            value=Limit(((ValuePattern)v).Current.Value,512);
                        if(p.ControlType==ControlType.CheckBox && item.TryGetCurrentPattern(TogglePattern.Pattern,out var toggle))
                            value=((TogglePattern)toggle).Current.ToggleState.ToString();
                        targets.Add(new(id,Limit(p.Name,160),p.ControlType.ProgrammaticName.Replace("ControlType.",""),(int)b.X,(int)b.Y,(int)b.Width,(int)b.Height,p.IsEnabled,false,value));
                        elements.Add(id,item);
                    }
                }
                var children=new List<AutomationElement>();
                for(var child=walker.GetFirstChild(item);child!=null && children.Count<200;child=walker.GetNextSibling(child)) { ct.ThrowIfCancellationRequested(); children.Add(child); }
                for(int i=children.Count-1;i>=0;i--) pending.Push(children[i]);
            } catch(ElementNotAvailableException) { }
        }
        if(!IsCurrent(w)) throw new InvalidOperationException("Focus changed during observation.");
        return (new(w.Handle,w.Process,Limit(root.Current.Name,200),DateTimeOffset.UtcNow,targets.ToArray()),elements);
    }
    public static Task<Observation> ObserveAsync(WindowChoice w,CancellationToken ct) => Task.Run(()=>Read(w,ct).Observation,ct);
    public static async Task<Result> ExecuteAsync(WindowChoice w,Observation original,Proposal action,Mode mode,bool approved,uint input,CancellationToken ct)
    {
        var result=await Task.Run(() => {
            var fresh=Read(w,ct);
            var decision=new PermissionBroker().Check(mode,original,fresh.Observation,action,approved,DateTimeOffset.UtcNow);
            if(!decision.Allowed) throw new InvalidOperationException(decision.Reason);
            var target=fresh.Observation.Targets.Single(t=>t.Id==action.TargetId);
            var element=fresh.Elements[target.Id];
            ct.ThrowIfCancellationRequested();
            if(!IsCurrent(w)||InputStamp!=input) throw new InvalidOperationException("Human input or focus change detected; action abandoned.");
            if(action.Type=="type_text")
            {
                if(!element.TryGetCurrentPattern(ValuePattern.Pattern,out var val) || ((ValuePattern)val).Current.IsReadOnly)
                    throw new InvalidOperationException("This edit control does not support verified text entry.");
                ct.ThrowIfCancellationRequested();
                if(InputStamp!=input || !IsCurrent(w)) throw new InvalidOperationException("Human takeover.");
                ((ValuePattern)val).SetValue(action.Text!);
                return "Text set";
            }
            if(action.Type!="click_element") throw new InvalidOperationException("Not an executable action.");
            // Prefer semantic activation; if unavailable, a hit-tested physical click.
            if(element.TryGetCurrentPattern(InvokePattern.Pattern,out var inv))
            {
                ct.ThrowIfCancellationRequested();
                if(InputStamp!=input||!IsCurrent(w)) throw new InvalidOperationException("Human takeover.");
                ((InvokePattern)inv).Invoke();
            }
            else
            {
                var point=new Point(target.X+target.Width/2,target.Y+target.Height/2);
                if(GetAncestor(WindowFromPoint(point),2).ToInt64()!=w.Handle) throw new InvalidOperationException("Target is obscured.");
                ct.ThrowIfCancellationRequested();
                if(InputStamp!=input||!IsCurrent(w)) throw new InvalidOperationException("Human takeover.");
                Click(point);
            }
            return "Click dispatched";
        },ct);
        await Task.Delay(400,ct);
        if(!IsCurrent(w)) return new("unverified",result+"; foreground changed. Inspect manually.");
        var after=await ObserveAsync(w,ct);
        return Verification.Compare(original,after,action);
    }
    private static string Limit(string? s,int max)=>string.IsNullOrEmpty(s)?"":s.Length<=max?s:s[..max];
    private static void Click(Point p)
    {
        var screen=SystemInformation.VirtualScreen;
        if(!screen.Contains(p)) throw new InvalidOperationException("Outside desktop.");
        int x=(int)((p.X-screen.Left)*65535L/Math.Max(1,screen.Width-1));
        int y=(int)((p.Y-screen.Top)*65535L/Math.Max(1,screen.Height-1));
        var inputs=new[]{new Input{Type=0,Mouse=new(){X=x,Y=y,Flags=0xC001}},new Input{Type=0,Mouse=new(){Flags=2}},new Input{Type=0,Mouse=new(){Flags=4}}};
        if(SendInput((uint)inputs.Length,inputs,Marshal.SizeOf<Input>())!=inputs.Length) { SendInput(1,[new Input{Type=0,Mouse=new(){Flags=4}}],Marshal.SizeOf<Input>()); throw new InvalidOperationException("Windows rejected input."); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public MouseInput Mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int X,Y; public uint Data,Flags,Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct LastInput { public uint Size,Time; }
    private delegate bool EnumProc(IntPtr hwnd,IntPtr param);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback,IntPtr param);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count,Input[] inputs,int size);
}
