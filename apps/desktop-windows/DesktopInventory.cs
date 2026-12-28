using System.Runtime.InteropServices;
using System.Text;

namespace GroundPilot.Windows;

internal enum ObservationScope { SelectedWindow, SelectedApplication, SelectedMonitor, EntireDesktop }

internal sealed record DisplayChoice(nint Handle, string Name, Rectangle Bounds, uint Dpi)
{
    public override string ToString() => $"{Name} · {Bounds.Width}×{Bounds.Height} at {Bounds.X},{Bounds.Y} · {Dpi} DPI";
}

internal sealed record DesktopWindow(WindowChoice Window, string Executable, string? Package, long ProcessStart,
    int ApplicationProcess, long ApplicationStart, Rectangle Bounds, bool Minimized, bool Maximized, nint Display, long Owner, long Parent)
{
    public string Application => Package == "Microsoft.WindowsCalculator_8wekyb3d8bbwe"
        ? "Calculator" : Path.GetFileNameWithoutExtension(Executable);
    public bool SameWindow(DesktopWindow other) => Window.Handle == other.Window.Handle &&
        Window.Process == other.Window.Process && ProcessStart == other.ProcessStart &&
        ApplicationProcess == other.ApplicationProcess && ApplicationStart == other.ApplicationStart && SameApplication(other);

    public bool SameApplication(DesktopWindow other) =>
        StringComparer.OrdinalIgnoreCase.Equals(Executable, other.Executable) &&
        StringComparer.OrdinalIgnoreCase.Equals(Package, other.Package);
}

internal sealed record DesktopSnapshot(long Foreground, DesktopWindow[] Windows)
{
    public DesktopWindow? Active => Windows.FirstOrDefault(w => w.Window.Handle == Foreground);
}

internal static partial class Desktop
{
    public static DisplayChoice[] Displays()
    {
        var displays = new List<DisplayChoice>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                uint dpi = GetDpiForMonitor(monitor, 0, out uint x, out _) == 0 ? x : 96;
                displays.Add(new(monitor, info.Device,
                    Rectangle.FromLTRB(info.Bounds.Left, info.Bounds.Top, info.Bounds.Right, info.Bounds.Bottom), dpi));
            }
            return true;
        }, 0);
        return displays.OrderBy(display => display.Name, StringComparer.Ordinal).ToArray();
    }

    public static DesktopSnapshot Inventory()
    {
        var windows = new List<DesktopWindow>();
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle) ||
                (DwmGetWindowAttribute(handle, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0)) return true;
            GetWindowThreadProcessId(handle, out uint pid);
            if (pid == (uint)Environment.ProcessId) return true;
            var title = new StringBuilder(512);
            if (GetWindowText(handle, title, title.Capacity) == 0) return true;
            var entry = Describe(new(handle.ToInt64(), (int)pid, title.ToString()));
            if (entry != null) windows.Add(entry);
            return true;
        }, 0);
        return new(Foreground, windows.ToArray());
    }

    public static DesktopWindow? Describe(WindowChoice window)
    {
        var handle = (nint)window.Handle;
        try
        {
            using var host = System.Diagnostics.Process.GetProcessById(window.Process);
            long hostStart = host.StartTime.ToFileTimeUtc();
            var (exe, family, owner, ownerStart) = SemanticAdapter.InspectWindowIdentity(window);
            string name = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            if (name is "credentialuibroker" or "consent" or "logonui" or "lockapp" or "winlogon") return null;
            if (!GetWindowRect(handle, out var bounds) || !IsAvailable(window)) return null;
            return new(window, exe, family, hostStart, owner, ownerStart,
                Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom),
                IsIconic(handle), IsZoomed(handle), MonitorFromWindow(handle, 2),
                GetWindow(handle, 4).ToInt64(), GetAncestor(handle, 1).ToInt64());
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or
                                   System.ComponentModel.Win32Exception or ArgumentException)
        {
            return null;
        }
    }

    internal static bool ExcludeFromCapture(nint handle) => SetWindowDisplayAffinity(handle, 0x11);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Bounds, WorkArea;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    private delegate bool MonitorCallback(nint monitor, nint dc, nint bounds, nint state);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint state);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint handle, uint flags);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint handle);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint handle, uint attribute, out int value, int size);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint handle, uint affinity);
}
