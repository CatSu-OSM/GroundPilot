using System.Runtime.InteropServices;
using System.Text;
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
using System.Windows.Automation;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed record WindowChoice(long Handle, int Process, string Title)
{
    public override string ToString() => Title;
}
internal static partial class Desktop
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
    public static void RequireOrdinaryWindow(WindowChoice window)
    {
        if (!IsAvailable(window) || !GetWindowDisplayAffinity((nint)window.Handle, out uint affinity) || affinity != 0)
            throw new InvalidOperationException("Unavailable or protected window.");
        using var process = OpenProcess(0x1000, false, window.Process);
        if (process.IsInvalid || !OpenProcessToken(process, 8, out var token))
            throw new InvalidOperationException("Cannot establish window permissions.");
        using (token)
            if (!GetTokenInformation(token, 20, out int elevated, sizeof(int), out _) || elevated != 0)
                throw new InvalidOperationException("Elevated or unknown privilege level.");
    }
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(nint handle, out uint affinity);
    [DllImport("kernel32.dll")] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("advapi32.dll")] private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
    [DllImport("advapi32.dll")] private static extern bool GetTokenInformation(SafeAccessTokenHandle token, int info, out int value, int size, out int returned);

    public static bool IsCurrent(WindowChoice w)
    {
        return Foreground == w.Handle && IsAvailable(w) && !IsIconic((nint)w.Handle);
    }
    // True only when the foreground window belongs to this GroundPilot process (main form, panel or dialog).
    public static bool ForegroundIsOwnProcess()
    {
        long foreground = Foreground;
        return foreground != 0 &&
            GetWindowThreadProcessId((nint)foreground, out uint pid) != 0 &&
            pid == (uint)Environment.ProcessId;
    }
    public static bool IsAvailable(WindowChoice w) =>
        GetWindowThreadProcessId((nint)w.Handle, out uint pid) != 0 &&
        pid == w.Process && IsWindowVisible((nint)w.Handle);

    // The Win32 window rect of a normal resizable window includes transparent resize borders around
    // the visible DWM frame. Returns how many pixels on each side belong to that invisible margin.
    public static (int Left, int Top, int Right, int Bottom) VisibleFrameInsets(long handle)
    {
        nint h = (nint)handle;
        if (DwmGetWindowAttribute(h, 9, out NativeRect visible, Marshal.SizeOf<NativeRect>()) == 0 && GetWindowRect(h, out var window) &&
            visible.Right > visible.Left && visible.Bottom > visible.Top)
            return (Math.Max(0, visible.Left - window.Left), Math.Max(0, visible.Top - window.Top),
                Math.Max(0, window.Right - visible.Right), Math.Max(0, window.Bottom - visible.Bottom));
        return (0, 0, 0, 0);
    }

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
        if ((DwmGetWindowAttribute(handle, 9, out NativeRect rect, Marshal.SizeOf<NativeRect>()) == 0 &&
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
        RequireOrdinaryWindow(w);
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
                if(p.ControlType != null && (!p.IsOffscreen || p.ControlType == ControlType.TabItem) && !p.IsPassword && !b.IsEmpty && double.IsFinite(b.X+b.Y+b.Width+b.Height) && b.Width>1 && b.Height>1)
                {
                    var id=string.Join(".",item.GetRuntimeId());
                    if(id.Length>0 && !elements.ContainsKey(id))
                    {
                        string? value=null;
                        var patterns = new List<string>();
                        bool isReadOnly = false;
                        bool? expanded = null;
                        bool? selected = null;
                        string? toggleState = null;
                        double? rangeValue = null, rangeMin = null, rangeMax = null;

                        if (item.TryGetCurrentPattern(InvokePattern.Pattern, out _)) patterns.Add("Invoke");
                        if (item.TryGetCurrentPattern(ValuePattern.Pattern, out var v))
                        {
                            patterns.Add("Value");
                            var vp = (ValuePattern)v;
                            isReadOnly = vp.Current.IsReadOnly;
                            if (p.ControlType == ControlType.Edit || p.ControlType == ControlType.Slider || p.ControlType == ControlType.ComboBox)
                                value = Limit(vp.Current.Value, 512);
                        }
                        if (item.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle))
                        {
                            patterns.Add("Toggle");
                            toggleState = ((TogglePattern)toggle).Current.ToggleState.ToString();
                            if (p.ControlType == ControlType.CheckBox || p.ControlType == ControlType.RadioButton)
                                value = toggleState;
                        }
                        if (item.TryGetCurrentPattern(RangeValuePattern.Pattern, out var range))
                        {
                            patterns.Add("RangeValue");
                            var rp = (RangeValuePattern)range;
                            rangeValue = rp.Current.Value;
                            rangeMin = rp.Current.Minimum;
                            rangeMax = rp.Current.Maximum;
                            isReadOnly |= rp.Current.IsReadOnly;
                            if (p.ControlType == ControlType.Slider)
                                value = rp.Current.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        }
                        if (item.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var ec))
                        {
                            patterns.Add("ExpandCollapse");
                            expanded = ((ExpandCollapsePattern)ec).Current.ExpandCollapseState == ExpandCollapseState.Expanded;
                        }
                        if (item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var si))
                        {
                            patterns.Add("SelectionItem");
                            selected = ((SelectionItemPattern)si).Current.IsSelected;
                        }
                        if (item.TryGetCurrentPattern(SelectionPattern.Pattern, out _))
                            patterns.Add("Selection");
                        if (item.TryGetCurrentPattern(TextPattern.Pattern, out var tp))
                        {
                            patterns.Add("Text");
                            if (value == null && p.ControlType == ControlType.Document)
                                value = Limit(((TextPattern)tp).DocumentRange.GetText(512).TrimEnd('\r', '\n'), 512);
                        }

                        targets.Add(new(id,Limit(p.Name,160),p.ControlType?.ProgrammaticName.Replace("ControlType.","") ?? "Unknown",(int)b.X,(int)b.Y,(int)b.Width,(int)b.Height,p.IsEnabled,false,value,p.HasKeyboardFocus,Limit(p.AutomationId,100),
                            patterns.Count > 0 ? patterns.ToArray() : null, isReadOnly, expanded, selected, toggleState, rangeValue, rangeMin, rangeMax));
                        elements.Add(id,item);
                    }
                }
                var children=new List<AutomationElement>();
                for(var child=walker.GetFirstChild(item);child!=null && children.Count<200;child=walker.GetNextSibling(child)) { ct.ThrowIfCancellationRequested(); children.Add(child); }
                if (p.ControlType == ControlType.Tab)
                {
                    foreach (AutomationElement tabItem in item.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem)))
                        if (!children.Any(c => Automation.Compare(c, tabItem))) children.Add(tabItem);
                }
                for(int i=children.Count-1;i>=0;i--) pending.Push(children[i]);
            } catch(ElementNotAvailableException) { }
        }
        if(!IsCurrent(w)) throw new InvalidOperationException("Focus changed during observation.");
        if (!GetWindowRect((nint)w.Handle, out var rect)) throw new InvalidOperationException("Window unavailable.");
        var bounds = new PixelRegion(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
        using var owner = System.Diagnostics.Process.GetProcessById(w.Process);
        bool workspace = GetProp((nint)w.Handle, "GroundPilot.Practice") == w.Process &&
            string.Equals(owner.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        return (new(w.Handle,w.Process,Limit(root.Current.Name,200),DateTimeOffset.UtcNow,targets.ToArray(),bounds,GetDpiForWindow((nint)w.Handle),workspace),elements);
    }
    public static async Task<Observation> ObserveAsync(WindowChoice window, CancellationToken ct) =>
        (await AutomationWorker.CallAsync(new(window), ct)).Snapshot!;

    public static WorkerReply HandleRequest(WorkerRequest request)
    {
        var window = request.Window;
        var (current, elements) = Read(window, default);
        if (request.Semantic is { } semantic)
            return SemanticAdapter.Handle(request, semantic, current, elements);
        if (request.Command is { } command)
            return AppAdapter.Handle(request,command,current,elements);
        if (request.Action is not { } action) return new(current);
        if (request.Mode != Mode.Copilot || !request.Approved || action.Type is "highlight" or "report")
            throw new InvalidOperationException("No execution authority.");
        var decision = new PermissionBroker().Check(request.Mode, request.Before!, current, action,
            request.Approved, DateTimeOffset.UtcNow);
        if (!decision.Allowed) throw new InvalidOperationException(decision.Reason);
        var target = current.Targets.Single(t => t.Id == action.TargetId);
        var element = elements[target.Id];
        long dispatched = 0;
        void Check()
        {
            if (InputStamp != request.Stamp || !IsCurrent(window) || !MatchesBounds(current) ||
                !Hit(window, Center(target)) || !Automation.Compare(element, AutomationElement.FromPoint(
                    new System.Windows.Point(Center(target).X, Center(target).Y))))
                throw new InvalidOperationException("Input, focus or hit target changed.");
            dispatched = Stopwatch.GetTimestamp();
        }
        Check();
        if (action.Type == "type_text")
        {
            var pattern = (ValuePattern)element.GetCurrentPattern(ValuePattern.Pattern);
            if (pattern.Current.IsReadOnly) throw new InvalidOperationException("Read-only edit.");
            Check();
            pattern.SetValue(action.Text!);
        }
        else if (action.Type == "slider")
        {
            if (element.TryGetCurrentPattern(RangeValuePattern.Pattern, out var range))
            {
                Check();
                ((RangeValuePattern)range).SetValue(int.Parse(action.Text!));
            }
            else
            {
                var value = (ValuePattern)element.GetCurrentPattern(ValuePattern.Pattern);
                Check();
                value.SetValue(action.Text!);
            }
        }
        else if (action.Type == "click_element" && element.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle))
        {
            Check();
            ((TogglePattern)toggle).Toggle();
        }
        else if (action.Type == "click_element" && element.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke))
        {
            Check();
            ((InvokePattern)invoke).Invoke();
        }
        else return new(current, Physical:true);
        return new(current, DispatchTicks: dispatched, OperationMs: Stopwatch.GetElapsedTime(dispatched).TotalMilliseconds);
    }

    public static Point Center(Target target) => new(target.X + target.Width / 2, target.Y + target.Height / 2);
    public static bool MatchesBounds(Observation state) =>
        GetWindowRect((nint)state.Window, out var r) && state.Bounds == new PixelRegion(r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top)
        && state.Dpi == GetDpiForWindow((nint)state.Window);
    public static bool Hit(WindowChoice window, Point point) =>
        GetAncestor(WindowFromPoint(point), 2).ToInt64() == window.Handle;
    public static bool RestoreFocus(WindowChoice window)
    {
        if (!IsAvailable(window)) return false;
        if (window.Process == Environment.ProcessId && Control.FromHandle((nint)window.Handle) is Form form)
        {
            form.Activate();
            return IsCurrent(window);
        }
        if (IsIconic((nint)window.Handle)) ShowWindow((nint)window.Handle, 9);
        return IsCurrent(window) || SetForegroundWindow((nint)window.Handle);
    }

    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern nint GetProp(nint window, string key);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern bool SetProp(nint window, string key, nint value);
    private static string Limit(string? s,int max)=>string.IsNullOrEmpty(s)?"":s.Length<=max?s:s[..max];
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
}
