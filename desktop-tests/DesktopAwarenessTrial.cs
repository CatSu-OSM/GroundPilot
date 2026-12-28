using System.Diagnostics;

namespace GroundPilot.Windows;

internal static class DesktopAwarenessTrial
{
    public static async Task RunAsync(string fixturePath)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = deadline.Token;
        var displays = Desktop.Displays();
        if (displays.Length == 0) throw new InvalidOperationException("No interactive displays.");
        Console.WriteLine("Displays: " + string.Join(" | ", displays.Select(d => d.ToString())));
        var processes = new List<Process>();
        try
        {
            var targetDisplay = displays[0];
            var monitorFrame = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var monitorLifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            var capture = new WindowCapture().RunMonitorAsync(targetDisplay, () => 5, frame =>
            {
                using (frame)
                {
                    if (frame.Info.ScreenBounds is not { } b || b.X != targetDisplay.Bounds.X || b.Y != targetDisplay.Bounds.Y ||
                        b.Width != targetDisplay.Bounds.Width || b.Height != targetDisplay.Bounds.Height)
                        monitorFrame.TrySetException(new InvalidOperationException("Physical display geometry mismatch."));
                    else monitorFrame.TrySetResult(true);
                }
            }, monitorLifetime.Token);
            try
            {
                var ready = await Task.WhenAny(monitorFrame.Task, capture).WaitAsync(token);
                await ready;
                if (!monitorFrame.Task.IsCompletedSuccessfully)
                    throw new InvalidOperationException("No validated WGC display frame.");
                Console.WriteLine("Verified Windows Graphics Capture display frame geometry.");

                foreach (string layout in new[] { "A", "B", "C" })
                {
                    var watch = Stopwatch.StartNew();
                    var process = Process.Start(new ProcessStartInfo(fixturePath, $"--layout {layout} --animate") { UseShellExecute = false })
                        ?? throw new InvalidOperationException("Could not launch fixture.");
                    processes.Add(process);
                    DesktopWindow? observed;
                    while ((observed = Desktop.Inventory().Active)?.Window.Process != process.Id)
                        await Task.Delay(25, token);
                    var ui = await Desktop.ObserveAsync(observed.Window, token);
                    if (ui.Process != process.Id || ui.Window != observed.Window.Handle)
                        throw new InvalidOperationException("Fresh UI Automation snapshot was attributed to a different window.");
                    Console.WriteLine($"Verified foreground {observed.Window.Title} and matching UIA snapshot in {watch.ElapsedMilliseconds} ms.");
                }
            }
            finally
            {
                monitorLifetime.Cancel();
                try { await capture; }
                catch (OperationCanceledException) when (monitorLifetime.IsCancellationRequested) { }
            }
        }
        finally
        {
            foreach (var process in processes)
            {
                using (process)
                {
                    if (!process.HasExited && !process.CloseMainWindow()) process.Kill();
                }
            }
        }
    }
}
