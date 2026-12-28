using GroundPilot.Core;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace GroundPilot.Windows;

internal static class AppScope
{
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
    private static extern int GetPackageFamilyName(nint process, ref uint length, StringBuilder name);
    public static string Root(Guid session) => Path.Combine(Path.GetTempPath(),"GroundPilot-"+session.ToString("N"));
    public static string Note(Guid session) => "Pilot-"+session.ToString("N")+".txt";
    private delegate bool ChildCallback(nint hwnd,nint data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent,ChildCallback callback,nint data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd,out int pid);

    public static Process Owner(AppKind app, WindowChoice window, Process host) =>
        app == AppKind.Calculator ? HostedOwner(window, host) : Process.GetProcessById(window.Process);

    internal static Process HostedOwner(WindowChoice window, Process host)
    {
        if (!IsApplicationFrameHost(host.MainModule?.FileName)) return Process.GetProcessById(window.Process);
        var children = new HashSet<int>();
        EnumChildWindows((nint)window.Handle,(hwnd,_)=>{
            GetWindowThreadProcessId(hwnd,out int pid);
            if (pid != window.Process) children.Add(pid);
            return true;
        },0);
        if (children.Count != 1) throw new UnauthorizedAccessException("No unique packaged application owner.");
        return Process.GetProcessById(children.Single());
    }
    internal static bool IsApplicationFrameHost(string? executable) =>
        string.Equals(executable, Path.Combine(Environment.SystemDirectory, "ApplicationFrameHost.exe"),
            StringComparison.OrdinalIgnoreCase);

    public static string Identity(AppKind app, Process process)
    {
        string path = process.MainModule?.FileName ?? throw new UnauthorizedAccessException();
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (app == AppKind.Explorer && path.Equals(Path.Combine(windows,"explorer.exe"),StringComparison.OrdinalIgnoreCase))
            return path;
        var family = new StringBuilder(256);
        uint size = 256;
        if (GetPackageFamilyName(process.Handle,ref size,family) == 0 &&
            path.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps") + "\\",StringComparison.OrdinalIgnoreCase) &&
            (app == AppKind.Notepad && family.ToString() == "Microsoft.WindowsNotepad_8wekyb3d8bbwe" &&
            path.EndsWith(@"\Notepad\Notepad.exe",StringComparison.OrdinalIgnoreCase) ||
            app == AppKind.Calculator && family.ToString() == "Microsoft.WindowsCalculator_8wekyb3d8bbwe" &&
            path.EndsWith(@"\CalculatorApp.exe",StringComparison.OrdinalIgnoreCase))) return path;
        throw new UnauthorizedAccessException("Executable does not match the application profile.");
    }
    public static void Validate(AppGrant grant, WindowChoice window)
    {
        using var p = Process.GetProcessById(window.Process);
        using var owner = Owner(grant.App,window,p);
        if (owner.Id != grant.Owner || owner.StartTime.ToFileTimeUtc() != grant.OwnerStart)
            throw new UnauthorizedAccessException("Application owner changed.");
        if (grant.Window != window.Handle || grant.Process != p.Id || grant.Started != p.StartTime.ToFileTimeUtc() ||
            grant.Exe != Identity(grant.App,owner) || grant.Folder != Root(grant.Session) || grant.Until <= DateTimeOffset.UtcNow ||
            !Desktop.IsCurrent(window)) throw new UnauthorizedAccessException("Application session changed.");
        Desktop.RequireOrdinaryWindow(window);
        if (grant.App != AppKind.Calculator)
        {
            CheckPath(grant.Folder);
            CheckPath(Path.Combine(grant.Folder,grant.App == AppKind.Notepad ? Note(grant.Session) : "Examples"));
            if (grant.App == AppKind.Notepad && !window.Title.Contains(Path.GetFileNameWithoutExtension(Note(grant.Session)),StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("Unexpected document.");
        }
    }
    public static void CheckPath(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new UnauthorizedAccessException("Linked paths are prohibited.");
    }
    public static async Task<(WindowChoice Window,AppGrant Grant)> Launch(AppKind app, CancellationToken ct,
        bool restoreForeground = true, Action? beforeDispatch = null)
    {
        var session = Guid.NewGuid();
        var before=Desktop.Windows(0).Select(w=>w.Handle).ToHashSet();
        string root = Root(session);
        string file = Path.Combine(root,Note(session));
        if (app != AppKind.Calculator)
        {
            if (Directory.Exists(root)) throw new IOException("Workspace already exists.");
            Directory.CreateDirectory(root);
            CheckPath(root);
            if (app == AppKind.Notepad) File.Open(file,FileMode.CreateNew).Dispose();
            else
            {
                string examples = Directory.CreateDirectory(Path.Combine(root,"Examples")).FullName;
                CheckPath(examples);
                foreach (string name in new[]{"Sample.txt","Welcome.txt"})
                {
                    using var stream = File.Open(Path.Combine(examples,name),FileMode.CreateNew);
                    stream.Write("GroundPilot example"u8);
                }
            }
        }
        string exe = app switch {
            AppKind.Notepad => Path.Combine(Environment.SystemDirectory,"notepad.exe"),
            AppKind.Calculator => Path.Combine(Environment.SystemDirectory,"calc.exe"),
            AppKind.Explorer => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
            _ => throw new UnauthorizedAccessException() };
        var start = app == AppKind.Calculator ? new ProcessStartInfo("calculator:"){UseShellExecute=true} : new ProcessStartInfo(exe){UseShellExecute=false};
        if (app != AppKind.Calculator) start.ArgumentList.Add(app == AppKind.Notepad ? file : root);
        ct.ThrowIfCancellationRequested();
        beforeDispatch?.Invoke();
        using var launched = Process.Start(start);
        int focusAttempts=0;
        bool identified=false;
        for (int i=0;i<120;i++)
        {
            await Task.Delay(200,ct);
            foreach (var w in Desktop.Windows(0))
            {
                if (app == AppKind.Notepad && !w.Title.Contains(Path.GetFileNameWithoutExtension(file),StringComparison.OrdinalIgnoreCase)) continue;
                if(app==AppKind.Calculator && before.Contains(w.Handle)) continue;
                if (app == AppKind.Explorer && !w.Title.Contains(Path.GetFileName(root))) continue;
                try
                {
                    using var process = Process.GetProcessById(w.Process);
                    using var owner = Owner(app,w,process);
                    string path = Identity(app,owner);
                    identified=true;
                    if (!Desktop.IsCurrent(w))
                    {
                        if (restoreForeground && focusAttempts < 3 && i >= 2 && i % 5 == 2 && Application.OpenForms.Cast<Form>().Any(f=>f.Handle.ToInt64()==Desktop.Foreground))
                        { focusAttempts++; Desktop.RestoreFocus(w); }
                        continue;
                    }
                    Desktop.RequireOrdinaryWindow(w);
                    return (w,new(session,app,path,w.Process,process.StartTime.ToFileTimeUtc(),w.Handle,root,false,false,false,DateTimeOffset.UtcNow.AddMinutes(10),Owner:owner.Id,OwnerStart:owner.StartTime.ToFileTimeUtc()));
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException) {  }
            }
        }
        if(!identified)throw new InvalidOperationException(app == AppKind.Calculator
            ? "No new Calculator window matched the verified application identity. Close any existing Calculator window and try again."
            : "No new window matched the verified application identity.");
        throw new InvalidOperationException("No matching foreground window. Activate the newly opened application during setup.");
    }
}
