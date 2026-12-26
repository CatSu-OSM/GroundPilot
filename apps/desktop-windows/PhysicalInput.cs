using GroundPilot.Core;
using System.Runtime.InteropServices;

namespace GroundPilot.Windows;

// Only active while executing/verifying. Never inspect key codes or suppress events.
internal sealed class InputGuard : IDisposable
{
    internal static readonly nint Marker = Random.Shared.Next(1, int.MaxValue);
    private readonly CancellationTokenSource interruption = new();
    public CancellationToken Interrupted => interruption.Token;
    private delegate nint Hook(int code, nint message, nint data);
    private readonly Hook keyboard, mouse;
    private readonly nint keyboardHandle, mouseHandle;

    public InputGuard()
    {
        keyboard = (code, msg, data) => Inspect(code, msg, data, 8, 16, 0x10);
        mouse = (code, msg, data) => Inspect(code, msg, data, 12, IntPtr.Size == 8 ? 24 : 20, 1);
        keyboardHandle = SetWindowsHookEx(13, keyboard, GetModuleHandle(null), 0);
        mouseHandle = SetWindowsHookEx(14, mouse, GetModuleHandle(null), 0);
        if (keyboardHandle == 0 || mouseHandle == 0)
        {
            Dispose();
            throw new InvalidOperationException("Input monitoring unavailable.");
        }
    }
    private nint Inspect(int code, nint msg, nint data, int flagsOffset, int extraOffset, int injected)
    {
        if (code >= 0 && ((Marshal.ReadInt32(data, flagsOffset) & injected) == 0 ||
            Marshal.ReadIntPtr(data, extraOffset) != Marker))
            interruption.Cancel();
        return CallNextHookEx(0, code, msg, data);
    }
    public void Dispose()
    {
        if (keyboardHandle != 0) UnhookWindowsHookEx(keyboardHandle);
        if (mouseHandle != 0) UnhookWindowsHookEx(mouseHandle);
        interruption.Dispose();
    }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] private static extern nint GetModuleHandle(string? module);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern nint SetWindowsHookEx(int id, Hook hook, nint module, uint thread);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
}

internal static class PhysicalInput
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Mouse { public int X, Y, Data; public uint Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Explicit)]
    private struct Payload
    {
        [FieldOffset(0)] public Mouse Mouse;
        [FieldOffset(0)] public Keyboard Keyboard;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public Payload Data; }
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] input, int size);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    private static Input Button(uint flags, int data = 0) => new() { Data = new() { Mouse = new() { Extra = (nuint)InputGuard.Marker, Flags = flags, Data = data } } };
    private static Input Key(Keys key, bool up) => new() { Type = 1, Data = new() { Keyboard = new() { Extra = (nuint)InputGuard.Marker, Key = (ushort)key, Flags = up ? 2u : 0u } } };
    private static bool dragging;
    public static void ReleaseDrag()
    {
        if (!dragging) return;
        Send(Button(4));
        dragging = false;
    }

    private static void Send(params Input[] inputs)
    {
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != inputs.Length)
            throw new InvalidOperationException("Windows rejected input.");
    }

    public static void Editor(TaskStep step)
    {
        if (new[] { 1,2,4,16,17,18,91,92 }.Any(k=>GetAsyncKeyState(k)<0))
            throw new InvalidOperationException("Release held keys before starting.");
        Keys[] keys = step.Op switch {
            Operation.AppendMarker => [Keys.X],
            Operation.Undo => [Keys.ControlKey,Keys.Z],
            Operation.SelectText => [Keys.ControlKey,Keys.A],
            Operation.OpenMenu => [Keys.Menu,Keys.E],
            Operation.CloseMenu => [Keys.Escape],
            _ => throw new UnauthorizedAccessException() };
        if (keys.Any(k=>GetAsyncKeyState((int)k)<0)) throw new InvalidOperationException("Key already held.");
        if (step.Op==Operation.AppendMarker) Send(Key(Keys.End,false),Key(Keys.End,true));
        var up = keys.Reverse().Select(k=>Key(k,true)).ToArray();
        try { Send([..keys.Select(k=>Key(k,false)),..up]); }
        catch { Send(up); throw; }
    }

    // Single approved left click for a validated visual target. Re-checks window identity,
    // geometry, visibility, pointer path and human input before and after the move.
    public static async Task ClickPointAsync(WindowChoice window, Observation state, Point point, uint stamp, CancellationToken ct)
    {
        void CheckPoint(bool requireStamp)
        {
            ct.ThrowIfCancellationRequested();
            if (!Desktop.IsCurrent(window) || !Desktop.MatchesBounds(state))
                throw new InvalidOperationException("Target window changed before visual dispatch.");
            if (state.Bounds is not { } bounds || !new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height).Contains(point))
                throw new InvalidOperationException("Visual target point is outside the window.");
            if (!Desktop.Hit(window, point))
                throw new InvalidOperationException("Visual target is obscured by another window.");
            if (requireStamp)
            {
                if (Desktop.InputStamp != stamp)
                    throw new InvalidOperationException("User input interrupted the visual dispatch.");
                var held = new[] { 1, 2, 4, 16, 17, 18, 91, 92 }.Where(k => GetAsyncKeyState(k) < 0).ToArray();
                if (held.Length > 0)
                    throw new InvalidOperationException("Held keys or mouse buttons block visual dispatch.");
            }
        }
        Desktop.RequireOrdinaryWindow(window);
        CheckPoint(true);
        var screen = SystemInformation.VirtualScreen;
        if (!screen.Contains(point)) throw new InvalidOperationException("Outside virtual desktop.");
        var move = Button(0xC001); // ABSOLUTE | VIRTUALDESK | MOVE
        move.Data.Mouse.X = (int)(((point.X - screen.Left) + 0.5) * 65536 / screen.Width);
        move.Data.Mouse.Y = (int)(((point.Y - screen.Top) + 0.5) * 65536 / screen.Height);
        Send(move);
        await Task.Delay(30, ct);
        var actual = Cursor.Position;
        if (Math.Abs(actual.X - point.X) > 1 || Math.Abs(actual.Y - point.Y) > 1)
            throw new InvalidOperationException("Pointer position rejected.");
        // Our own injected move updates the last-input time; the armed InputGuard token covers real human input.
        CheckPoint(false);
        var down = Button(2u);
        var up = Button(4u);
        try { Send([down, up]); }
        catch { Send(up); throw; }
    }

    public static async Task DispatchAsync(WindowChoice window, Observation state, Proposal action, uint stamp, CancellationToken ct)
    {
        var target = state.Targets.Single(t => t.Id == action.TargetId);
        void Check(Point point)
        {
            ct.ThrowIfCancellationRequested();
            if (!Desktop.IsCurrent(window) || !Desktop.MatchesBounds(state) || !Desktop.Hit(window, point)
                || !new Rectangle(target.X, target.Y, target.Width, target.Height).Contains(point))
                throw new InvalidOperationException("Pointer path or target changed.");
        }
        Point center = Desktop.Center(target);
        Desktop.RequireOrdinaryWindow(window);
        Check(center);
        if (Desktop.InputStamp != stamp || new[] { 1, 2, 4, 16, 17, 18, 91, 92 }.Any(k => GetAsyncKeyState(k) < 0))
            throw new InvalidOperationException("User interrupted input.");
        if (action.Type == "press")
        {
            Keys[] keys = action.Text switch
            {
                "ctrl+a" => [Keys.ControlKey, Keys.A], "shift+tab" => [Keys.ShiftKey, Keys.Tab],
                "shift+right" => [Keys.ShiftKey, Keys.Right], "backspace" => [Keys.Back],
                "tab" => [Keys.Tab], "delete" => [Keys.Delete], "left" => [Keys.Left],
                "right" => [Keys.Right], "home" => [Keys.Home], "end" => [Keys.End],
                "alt+p" => [Keys.Menu, Keys.P], "f10" => [Keys.F10], "escape" => [Keys.Escape],
                _ => throw new InvalidOperationException("Unsupported shortcut.")
            };
            if (keys.Any(k => GetAsyncKeyState((int)k) < 0)) throw new InvalidOperationException("Key already down.");
            var release = keys.Reverse().Select(k => Key(k,true)).ToArray();
            Check(center);
            try { Send([..keys.Select(k => Key(k,false)), ..release]); }
            catch { Send(release); throw; }
            return;
        }
        void Move(Point point)
        {
            Check(point);
            var screen = SystemInformation.VirtualScreen;
            if (!screen.Contains(point)) throw new InvalidOperationException("Outside virtual desktop.");
            var move = Button(0xC001); // ABSOLUTE | VIRTUALDESK | MOVE
            move.Data.Mouse.X = (int)(((point.X - screen.Left) + 0.5) * 65536 / screen.Width);
            move.Data.Mouse.Y = (int)(((point.Y - screen.Top) + 0.5) * 65536 / screen.Height);
            Send(move);
            var actual = Cursor.Position;
            if (Math.Abs(actual.X - point.X) > 1 || Math.Abs(actual.Y - point.Y) > 1)
                throw new InvalidOperationException("Pointer position rejected.");
        }
        if (action.Type == "drag")
        {
            int distance = target.Width / 4;
            Move(center with { X = center.X - distance });
            try
            {
                Check(Cursor.Position);
                Send(Button(2));
                dragging = true;
                for (int step = 1; step <= 24; step++)
                {
                    await Task.Delay(20, ct);
                    Move(center with { X = center.X - distance + distance * step / 12 });
                }
            }
            finally { ReleaseDrag(); }
            return;
        }
        Move(center);
        Check(center);
        if (action.Type == "move") return;
        if (action.Type == "scroll")
        {
            Send(Button(action.Text is "left" or "right" ? 0x1000u : 0x800u, action.Text is "up" or "right" ? 120 : -120));
            return;
        }
        if (action.Type is not ("tap" or "right" or "double" or "click_element"))
            throw new InvalidOperationException("Unknown pointer action.");
        var down = Button(action.Type == "right" ? 8u : 2u);
        var up = Button(action.Type == "right" ? 16u : 4u);
        try { Send(action.Type == "double" ? [down,up,down,up] : [down,up]); }
        catch { Send(up); throw; }
    }
}
