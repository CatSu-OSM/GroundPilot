using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed partial class PilotForm
{
    private readonly ComboBox scopePicker = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ComboBox displayPicker = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly CheckBox followActive = new() { Text = "Follow active application", Checked = true, AutoSize = true };
    private readonly PictureBox desktopPreview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(23, 30, 43) };
    private readonly Dictionary<DisplayChoice, MonitorFeed> monitorFeeds = new();
    private readonly Dictionary<long, AuthorizedSession> desktopGrants = new();
    private ObservationScope currentScope;
    private DesktopWindow? applicationAnchor, followed, previousApplication;
    private string? selectedDisplay;
    private DesktopSnapshot? inventory;
    private DisplayChoice[] displays = [];
    private DateTimeOffset nextInventory, nextDisplayPoll;
    private CancellationTokenSource? contextLifetime;
    private bool inventoryRunning, desktopNeedsRedraw;
    private long lastDesktopForeground;
    private readonly HashSet<string> excludedApplications = new(StringComparer.OrdinalIgnoreCase);
    private bool IsMultiWindow => currentScope != ObservationScope.SelectedWindow;

    private void ConfigureObservation()
    {
        scopePicker.Items.AddRange(["Selected window", "Selected application", "Selected monitor", "Entire desktop"]);
        scopePicker.SelectedIndex = 0;
        displayPicker.Enabled = false;
        scopePicker.SelectedIndexChanged += (_, _) =>
            displayPicker.Enabled = scopePicker.SelectedIndex == (int)ObservationScope.SelectedMonitor;
        followActive.CheckedChanged += (_, _) =>
        {
            if (consent && IsMultiWindow) BindContext(null);
        };
        RefreshDisplays();
    }

    private void RefreshDisplays()
    {
        displays = Desktop.Displays();
        var previous = (displayPicker.SelectedItem as DisplayChoice)?.Name;
        displayPicker.Items.Clear();
        displayPicker.Items.AddRange(displays);
        displayPicker.SelectedItem = displays.FirstOrDefault(display => display.Name == previous) ?? displays.FirstOrDefault();
    }

    private bool PrepareObservation()
    {
        currentScope = (ObservationScope)scopePicker.SelectedIndex;
        selectedDisplay = (displayPicker.SelectedItem as DisplayChoice)?.Name;
        applicationAnchor = null;
        if (currentScope == ObservationScope.SelectedApplication)
        {
            applicationAnchor = windows.SelectedItem is WindowChoice window ? Desktop.Describe(window) : null;
            if (applicationAnchor is null) { Log("Select an ordinary window to identify the application."); return false; }
        }
        if (currentScope == ObservationScope.SelectedMonitor && selectedDisplay is null)
        {
            Log("Select a display before granting observation.");
            return false;
        }
        if (currentScope is ObservationScope.EntireDesktop or ObservationScope.SelectedMonitor && excludedApplications.Count > 0)
        {
            Log("Clear the exclusions in App permissions before granting display capture.");
            return false;
        }
        if (currentScope is ObservationScope.EntireDesktop or ObservationScope.SelectedMonitor &&
            !Desktop.ExcludeFromCapture(Handle))
        {
            Log("Windows could not exclude GroundPilot's preview from display capture.");
            return false;
        }
        return true;
    }

    private void RefreshDesktop()
    {
        if (!consent || !IsMultiWindow) return;
        long foreground = Desktop.Foreground;
        if (!expectedDesktopTransition && foreground != lastDesktopForeground)
        {
            lastDesktopForeground = foreground;
            if (!Desktop.ForegroundIsOwnProcess())
            {
                if (followed is { } old && old.Window.Handle != foreground)
                {
                    previousApplication = old;
                    BindContext(null);
                }
                nextInventory = default;
            }
        }
        var now = DateTimeOffset.UtcNow;
        if (!inventoryRunning && now >= nextInventory)
            _ = RefreshInventoryAsync(session.Token);
        if (now >= nextDisplayPoll)
        {
            nextDisplayPoll = now.AddSeconds(1);
            RefreshMonitorFeeds();
        }
        RenderDesktopPreview();
        indicator?.UpdateStatus(true, SelectedMode, phase);
        indicator?.DesktopContext(ScopeName(), followed?.Application,
            string.Join(", ", desktopGrants.Values.Where(g => g.IsActiveAt(now))
                .Select(g => g.Profile.DisplayName).Distinct()));
    }

    private string ScopeName() => currentScope switch
    {
        ObservationScope.SelectedApplication => "Application · " + applicationAnchor?.Application,
        ObservationScope.SelectedMonitor => "Monitor · " + selectedDisplay,
        ObservationScope.EntireDesktop => "Entire desktop",
        _ => "Selected window"
    };

    private async Task RefreshInventoryAsync(CancellationToken token)
    {
        inventoryRunning = true;
        nextInventory = DateTimeOffset.UtcNow.AddMilliseconds(350);
        try
        {
            var snapshot = await Task.Run(Desktop.Inventory, token);
            if (token.IsCancellationRequested) return;
            inventory = snapshot;
            var active = snapshot.Active;
            if (expectedDesktopTransition || snapshot.Foreground != Desktop.Foreground || Desktop.ForegroundIsOwnProcess()) return;
            BindContext(followActive.Checked && active is not null && WithinObservation(active) ? active : null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { inventoryRunning = false; }
    }

    private bool WithinObservation(DesktopWindow window) => !excludedApplications.Contains(window.Executable) && (currentScope switch
    {
        ObservationScope.SelectedApplication => applicationAnchor?.SameApplication(window) == true,
        ObservationScope.SelectedMonitor => displays.Any(d => d.Name == selectedDisplay && d.Handle == window.Display),
        ObservationScope.EntireDesktop => true,
        _ => false
    });

    private void BindContext(DesktopWindow? target, bool cancelOperation = true)
    {
        if (target is null && followed is null || target is not null && followed?.SameWindow(target) == true) return;
        if (cancelOperation) Correct();
        contextLifetime?.Cancel();
        contextLifetime?.Dispose();
        contextLifetime = null;
        followed = target;
        observation = null;
        dynamicSession = null;
        indicator?.Seen("");
        indicator?.Understand("");
        StopPerception();
        plan.Enabled = consent && IsMultiWindow && !busy;
        if (target is null) return;
        contextLifetime = CancellationTokenSource.CreateLinkedTokenSource(session.Token);
        StartPerception(target.Window, contextLifetime.Token);
        if (desktopGrants.TryGetValue(target.Window.Handle, out var authorization) &&
            authorization.Started == target.ProcessStart && authorization.Owner == target.ApplicationProcess &&
            authorization.OwnerStart == target.ApplicationStart &&
            ProfileRegistry.VerifyIdentity(authorization.Profile, target.Executable, target.Package) &&
            authorization.IsActiveAt(DateTimeOffset.UtcNow))
            dynamicSession = authorization;
    }

    private void RefreshMonitorFeeds()
    {
        if (currentScope is not (ObservationScope.SelectedMonitor or ObservationScope.EntireDesktop)) return;
        displays = Desktop.Displays();
        // A selected display is pinned to the native handle and device name at consent time.
        var pinned = displayPicker.SelectedItem as DisplayChoice;
        var wanted = displays.Where(d => currentScope == ObservationScope.EntireDesktop ||
            pinned is not null && d.Handle == pinned.Handle && d.Name == selectedDisplay).ToArray();
        if (currentScope == ObservationScope.SelectedMonitor && wanted.Length == 0)
        {
            Stop();
            Log("Selected display disconnected. Review the displays before resuming.");
            RefreshDisplays();
            return;
        }
        foreach (var old in monitorFeeds.Keys.Except(wanted).ToArray())
        {
            monitorFeeds[old].Dispose();
            monitorFeeds.Remove(old);
            desktopNeedsRedraw = true;
        }
        foreach (var display in wanted)
        {
            if (monitorFeeds.ContainsKey(display)) continue;
            var feed = new MonitorFeed(session.Token);
            monitorFeeds.Add(display, feed);
            desktopNeedsRedraw = true;
            _ = CaptureMonitorAsync(display, feed);
        }
    }

    private async Task CaptureMonitorAsync(DisplayChoice display, MonitorFeed feed)
    {
        var token = feed.Token;
        try
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    await new WindowCapture().RunMonitorAsync(display, () => feed.Pipeline.CurrentRate,
                        feed.Pipeline.Accept, token);
                    return;
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    feed.Pipeline.Take()?.Dispose();
                    feed.Clear();
                    desktopNeedsRedraw = true;
                    if (attempt == 2) { Log($"Display {display.Name}: {ex.Message}"); return; }
                    await Task.Delay(500 * (attempt + 1), token);
                }
            }
        }
        catch (Exception) when (token.IsCancellationRequested) { }
    }

    private void RenderDesktopPreview()
    {
        bool redraw = desktopNeedsRedraw;
        desktopNeedsRedraw = false;
        foreach (var feed in monitorFeeds.Values)
        {
            if (feed.Pipeline.Take() is not { } frameSample) continue;
            feed.Clear();
            feed.Frame = frameSample;
            redraw = true;
        }
        if (!redraw) return;
        if (monitorFeeds.Count == 0)
        {
            desktopPreview.Image?.Dispose();
            desktopPreview.Image = null;
            return;
        }
        var bounds = monitorFeeds.Keys.Select(display => display.Bounds).Aggregate(Rectangle.Union);
        double scale = Math.Min(1, 1400d / Math.Max(bounds.Width, bounds.Height));
        var bitmap = new Bitmap(Math.Max(1, (int)(bounds.Width * scale)), Math.Max(1, (int)(bounds.Height * scale)));
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(desktopPreview.BackColor);
            foreach (var (display, feed) in monitorFeeds)
            {
                if (feed.Frame is not { } sample || sample.Frame.Info.ScreenBounds is null) continue;
                var b = display.Bounds;
                graphics.DrawImage(sample.Frame.Image, new RectangleF((float)((b.X - bounds.X) * scale),
                    (float)((b.Y - bounds.Y) * scale), (float)(b.Width * scale), (float)(b.Height * scale)));
            }
        }
        var prior = desktopPreview.Image;
        desktopPreview.Image = bitmap;
        prior?.Dispose();
    }

    private void StopDesktopObservation()
    {
        contextLifetime?.Cancel();
        contextLifetime?.Dispose();
        contextLifetime = null;
        foreach (var feed in monitorFeeds.Values) feed.Dispose();
        monitorFeeds.Clear();
        desktopPreview.Image?.Dispose();
        desktopPreview.Image = null;
        desktopGrants.Clear();
        desktopFixtures.Clear();
        inventory = null;
        followed = previousApplication = null;
        lastDesktopForeground = 0;
        nextInventory = nextDisplayPoll = default;
    }

    private sealed class MonitorFeed(CancellationToken parent) : IDisposable
    {
        private readonly CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(parent);
        public CancellationToken Token => lifetime.Token;
        public VisualPipeline Pipeline { get; } = new() { MaxRate = 12 };
        public VisualSample? Frame { get; set; }
        public void Clear() { Frame?.Dispose(); Frame = null; }
        public void Dispose() { lifetime.Cancel(); Pipeline.Dispose(); Clear(); lifetime.Dispose(); }
    }
}
