using System.Diagnostics;
using System.Drawing.Imaging;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed partial class PilotForm
{
    private readonly IScreenCaptureProvider screenCapture = new WindowCapture();
    private readonly ILocalOcr ocr = new TesseractOcr();
    private readonly CheckBox ocrEnabled = new() { Text = "Local OCR", AutoSize = true };
    private readonly CheckBox visionEnabled = new() { Text = "Send selected frame to local Ollama for description", AutoSize = true, Enabled = false };
    private readonly NumericUpDown rateLimit = new() { Minimum = 5, Maximum = 30, Value = 15, Width = 54, AccessibleName = "Maximum capture frame rate" };
    private readonly Label metrics = new() { AutoSize = true, Text = "Windows Graphics Capture · OCR off", Dock = DockStyle.Fill };
    private readonly Process process = Process.GetCurrentProcess();
    private VisualPipeline? pipeline;
    private FrameInfo? frame;
    private TextObservation? screenText;
    private string? lastText;
    private VisionObservation? vision;
    private Target? guidedTarget;
    private VisualChange visualChange = new("Waiting for frames");
    private CancellationTokenSource? ocrRequest, visionRequest;
    private long revision, lastOcrRevision = -1;
    private long frames, ocrRuns, ocrSkips, metricsFrameCount, inspections, compositorSamples;
    private double captureTotal, detectionTotal, ocrTotal, uiaTotal, compositorTotal;
    private double actualFps, cpu;
    private DateTimeOffset nextInspection, nextOcr, lastMetrics, started;
    private TimeSpan lastCpu;
    private string? ocrError, inspectionError, semanticChange;
    private UnifiedState? unifiedState;
    private readonly List<VerifiedActionRecord> verifiedActions = [];
    private readonly RouteMetrics routeMetrics = new();
    private long visionRevision = -1;
    private string lastVisionInstruction = "";

    private void StartPerception(WindowChoice window, CancellationToken token)
    {
        var active = new VisualPipeline { MaxRate = (int)rateLimit.Value };
        pipeline = active;
        frames = ocrRuns = ocrSkips = metricsFrameCount = inspections = compositorSamples = 0;
        captureTotal = detectionTotal = ocrTotal = uiaTotal = compositorTotal = actualFps = cpu = 0;
        started = lastMetrics = DateTimeOffset.UtcNow;
        process.Refresh();
        lastCpu = process.TotalProcessorTime;
        nextInspection = nextOcr = default;
        _ = CaptureUntilStoppedAsync(window, active, Guid.NewGuid(), token);
    }

    private async Task CaptureUntilStoppedAsync(WindowChoice window, VisualPipeline active, Guid sessionId, CancellationToken token)
    {
        try { await screenCapture.RunAsync(window, sessionId, () => active.CurrentRate, active.Accept, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) when (!token.IsCancellationRequested)
        {
            if (IsMultiWindow) BindContext(null); else Stop();
            status.Text = "Capture failed: " + exception.Message;
            Log(status.Text);
        }
        catch (Exception) when (token.IsCancellationRequested) { }
    }

    private void StopPerception()
    {
        if (frames > 0)
        {
            var elapsed = Math.Max(0.001, (DateTimeOffset.UtcNow - started).TotalSeconds);
            Log($"Perception session · {frames} frames / {elapsed:F1} s wall time · mean compositor wait {Average(compositorTotal, compositorSamples)} · readback {captureTotal / frames:F1} ms · change detection {detectionTotal / frames:F1} ms · UIA {Average(uiaTotal, inspections)} · OCR {Average(ocrTotal, ocrRuns)} ({ocrRuns} completed, {ocrSkips} unchanged frames skipped) · working set {process.WorkingSet64 / 1048576} MiB");
        }
        frames = 0;
        pipeline?.Dispose();
        pipeline = null;
        frame = null;
        vision = null;
        guidedTarget = null;
        unifiedState = null;
        visionRevision = -1;
        lastVisionInstruction = "";
        verifiedActions.Clear();
        ResetOcr();
        revision = 0;
        inspectionError = semanticChange = null;
        visualChange = new("Waiting for frames");
        var old = picture.Image;
        picture.Image = null;
        old?.Dispose();
        metrics.Text = $"{screenCapture.Name} · OCR {(ocrEnabled.Checked ? "ready" : "off")}";
    }

    private void ResetOcr()
    {
        ocrRequest?.Cancel();
        screenText = null;
        lastText = ocrError = null;
        lastOcrRevision = -1;
        nextOcr = default;
        picture.Invalidate();
    }

    private void RefreshPerception()
    {
        if (!consent || pipeline is not { } active || Selected is not { } window) return;
        if (grant != null && grant.Until<=DateTimeOffset.UtcNow)
        {
            Stop();
            Log("Application permission expired.");
            return;
        }
        var contextToken = contextLifetime?.Token ?? session.Token;
        bool foreground = Desktop.IsCurrent(window);
        if (busy && !expectedDesktopTransition && phase == OperatorState.AwaitingApproval && !foreground &&
            Desktop.Foreground != Handle.ToInt64() && Desktop.Foreground != indicator?.Handle.ToInt64())
        {
            if (IsMultiWindow) Correct(); else Stop();
            Log("Approval cancelled because another window took focus.");
            return;
        }
        indicator?.Activity(visionRequest!=null?"Describing frame…":ocrRequest!=null?"Reading text…":reading?"Inspecting controls…":$"{observation?.Targets.Length??0} controls · {screenText?.Regions.Count??0} OCR regions");
        indicator?.UpdateStatus(foreground, SelectedMode, phase);
        var sample = active.Take();
        if (sample is not null)
        {
            if (foreground)
            {
                var old = picture.Image;
                picture.Image = sample.Frame.Image;
                old?.Dispose();
                frame = sample.Frame.Info;
                visualChange = sample.Change;
                if (revision != sample.Revision)
                {
                    revision = sample.Revision;
                    screenText = null;
                    vision = null;
                }
                else if (ocrEnabled.Checked && lastOcrRevision == revision) ocrSkips++;
                frames++;
                captureTotal += sample.Frame.ReadbackMs;
                if (sample.Frame.CompositorDelayMs is { } delay)
                {
                    compositorSamples++;
                    compositorTotal += delay;
                }
                detectionTotal += sample.DetectionMs;
                picture.Invalidate();
            }
            else sample.Dispose();
        }
        var now = DateTimeOffset.UtcNow;
        if (foreground && !busy)
        {
            if (!reading && now >= nextInspection)
                _ = InspectAccessibilityAsync(window, contextToken);
            if (ocrEnabled.Checked && ocrRequest is null && lastOcrRevision != revision &&
                now >= nextOcr && frame is { } info && picture.Image is Bitmap image)
                _ = RecognizeAsync(new Bitmap(image), info, revision, contextToken);
        }
        if (!busy)
            status.Text = IsMultiWindow ? "CAPTURE ON — " + ScopeName() : foreground ? "CAPTURE ON — " + (frame is null ? "waiting for a frame" : "selected window")
                : "CAPTURE ON — paused while target is not foreground";
        if (now - lastMetrics >= TimeSpan.FromSeconds(1))
        {
            double seconds = (now - lastMetrics).TotalSeconds;
            actualFps = (frames - metricsFrameCount) / seconds;
            process.Refresh();
            var currentCpu = process.TotalProcessorTime;
            cpu = 100 * (currentCpu - lastCpu).TotalSeconds / (seconds * Environment.ProcessorCount);
            lastMetrics = now;
            lastCpu = currentCpu;
            metricsFrameCount = frames;
            UpdateMetrics(Desktop.ForegroundContext(window, foreground));
        }
    }

    private async Task InspectAccessibilityAsync(WindowChoice window, CancellationToken token)
    {
        reading = true;
        nextInspection = DateTimeOffset.UtcNow.AddMilliseconds(650);
        var watch = Stopwatch.StartNew();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            var next = await Desktop.ObserveAsync(window, timeout.Token);
            if (token.IsCancellationRequested || busy || Selected != window) return;
            inspectionError = null;
            inspections++;
            uiaTotal += watch.Elapsed.TotalMilliseconds;
            semanticChange = ClassifyControls(observation, next);
            observation = next;
            UpdateUnified();
            var previewLabels = string.Join(", ", next.Targets.Where(t => t.Label.Length > 0).Select(t => t.Label).Distinct().Take(5));
            string scopeTag = dynamicSession is { } ds
                ? $"{ds.Profile.ProfileId} ({(ds.AllowWrite ? "Read+Write" : "Read-Only")}, {ds.RemainingActions} left)"
                : grant is { } g ? $"{g.App} ({(g.Edit ? "Edit" : "Nav")})" : SelectedMode.ToString();
            indicator?.Seen($"Scope: {scopeTag} · Sees {next.Targets.Length} controls: {previewLabels}");
            plan.Enabled = true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) when (!token.IsCancellationRequested)
        {
            inspectionError = Desktop.IsCurrent(window) ? exception.Message : null;
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        finally { reading = false; }
    }

    private static string? ClassifyControls(Observation? previous, Observation next)
    {
        if (next.Targets.Any(target => target.Kind == "ProgressBar")) return "Progress control visible";
        if (previous is null) return null;
        var oldIds = previous.Targets.Select(target => target.Id).ToHashSet();
        if (next.Targets.Any(target => !oldIds.Contains(target.Id) &&
            (target.Kind is "Menu" or "Window" or "Dialog"))) return "New menu or dialog control";
        var oldText = previous.Targets.Where(target => target.Kind == "Text").Select(target => target.Label);
        return oldText.SequenceEqual(next.Targets.Where(target => target.Kind == "Text").Select(target => target.Label))
            ? null : "Accessible text changed";
    }

    private async Task RecognizeAsync(Bitmap image, FrameInfo info, long sourceRevision, CancellationToken token)
    {
        using (image)
        using (var request = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            ocrRequest = request;
            request.CancelAfter(TimeSpan.FromSeconds(8));
            lastOcrRevision = sourceRevision;
            nextOcr = DateTimeOffset.UtcNow.AddMilliseconds(750);
            var watch = Stopwatch.StartNew();
            try
            {
                var result = await Task.Run(() => ocr.ReadAsync(image, info, request.Token), request.Token);
                if (request.IsCancellationRequested || !ocrEnabled.Checked) return;
                ocrRuns++;
                ocrTotal += watch.Elapsed.TotalMilliseconds;
                if (frame?.Session != info.Session || revision != sourceRevision) return;
                string text = string.Join(" ", result.Regions.Select(region => region.Text));
                if (lastText is not null && lastText != text) semanticChange = "OCR text changed";
                lastText = text;
                screenText = result;
                ocrError = null;
                UpdateUnified();
                picture.Invalidate();
            }
            catch (OperationCanceledException)
            {
                if (!token.IsCancellationRequested && ocrEnabled.Checked && lastOcrRevision == sourceRevision)
                    ocrError = "OCR timed out";
            }
            catch (Exception exception) when (!request.IsCancellationRequested) { ocrError = exception.Message; }
            catch (Exception) when (request.IsCancellationRequested) { }
            finally { ocrRequest = null; }
        }
    }

    private async Task DescribeFrameAsync(Observation original, CancellationToken token)
    {
        if (frame is not { } info || picture.Image is not Bitmap bitmap ||
            (DateTimeOffset.UtcNow - info.At).TotalSeconds > 30)
            throw new InvalidOperationException("Switch to the target for a fresh visual frame.");
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
        visionRequest = request;
        try
        {
            string instruction = task.Text.Trim();
            string modelName = model.Text.Trim();
            var observationForModel = new PerceptionObservation(original, info, screenText, visualChange);
            long sourceRevision = revision;
            if (vision != null && visionRevision == sourceRevision && frame?.Session == info.Session &&
                lastVisionInstruction == instruction && (DateTimeOffset.UtcNow - info.At).TotalSeconds <= 30)
            {
                Log($"Vision report reused for the unchanged frame (no new inference): {vision.Description}");
                return;
            }
            using var image = new Bitmap(bitmap);
            var watch = Stopwatch.StartNew();
            Log("Describing the selected frame with local Ollama…");
            byte[] bytes = await Task.Run(() => EncodeVisionImage(image, request.Token), request.Token);
            var result = await new OllamaPlanner(modelName).DescribeAsync(instruction, observationForModel, bytes, request.Token);
            request.Token.ThrowIfCancellationRequested();
            if(revision!=sourceRevision || frame?.Session!=info.Session)throw new InvalidOperationException("Frame changed. Refresh the description.");
            Log($"Vision report ({watch.Elapsed.TotalMilliseconds:F0} ms): {result.Description}");
            if (revision == sourceRevision && frame?.Session == info.Session)
            {
                visionRevision = sourceRevision;
                lastVisionInstruction = instruction;
                if (SelectedMode != Mode.Observe) vision = result;
                UpdateUnified();
                picture.Invalidate();
            }
        }
        catch (OperationCanceledException) when (!request.IsCancellationRequested)
        {
            throw new TimeoutException("Local vision request timed out.");
        }
        finally { visionRequest = null; }
    }

    private static byte[] EncodeVisionImage(Bitmap image, CancellationToken token)
    {
        double scale = Math.Min(1, 1024d / Math.Max(image.Width, image.Height));
        using var resized = new Bitmap(image, Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
        using var stream = new MemoryStream();
        resized.Save(stream, ImageFormat.Png);
        token.ThrowIfCancellationRequested();
        return stream.ToArray();
    }

    private void DrawAnnotations(object? sender, PaintEventArgs args)
    {
        if (frame is not { } info || picture.Image is null) return;
        double scale = Math.Min(picture.Width / (double)info.Width, picture.Height / (double)info.Height);
        int width = (int)(info.Width * scale), height = (int)(info.Height * scale);
        if (width < 1 || height < 1) return;
        int x = (picture.Width - width) / 2, y = (picture.Height - height) / 2;
        void Draw(PixelRegion region, Pen pen)
        {
            var box = region.Scale(info.Width, info.Height, width, height);
            args.Graphics.DrawRectangle(pen, x + box.X, y + box.Y, box.Width, box.Height);
        }
        using var textPen = new Pen(Color.LimeGreen, 2);
        using var visionPen = new Pen(Color.Gold, 3);
        using var guidePen = new Pen(Color.DeepSkyBlue, 4);
        if (screenText is { } recognized)
            foreach (var word in recognized.Regions) Draw(word.WindowRegion, textPen);
        if (vision?.WindowRegion is { } region) Draw(region, visionPen);
        if (guidedTarget is { } target && info.ScreenBounds is { } bounds)
        {
            var relative = new Rectangle(target.X - bounds.X, target.Y - bounds.Y, target.Width, target.Height);
            var visible = Rectangle.Intersect(relative, new Rectangle(0, 0, info.Width, info.Height));
            if (!visible.IsEmpty) Draw(new PixelRegion(visible.X, visible.Y, visible.Width, visible.Height), guidePen);
        }
    }

    private void UpdateMetrics(string? foregroundContext)
    {
        string ocrState = !ocrEnabled.Checked ? "off" : ocrError ??
            (ocrRequest is not null ? "reading" : $"{screenText?.Regions.Count ?? 0} regions");
        string capability = provider.SelectedIndex == 0 ? "Built-in text planner" :
            visionEnabled.Checked ? "Ollama vision requested" : "Ollama text planner";
        string? state = foregroundContext ?? semanticChange;
        metrics.Text = $"{screenCapture.Name} · {actualFps:F1} FPS · {capability}\n" +
            $"UIA {observation?.Targets.Length ?? 0} · OCR {ocrState} · {visualChange.Kind}" +
            (state is null ? "" : $" · {state}") + "\n" +
            $"Frame wait {Average(compositorTotal, compositorSamples)} · readback {Average(captureTotal, frames)} · change {Average(detectionTotal, frames)} · UIA {Average(uiaTotal, inspections)} · OCR {Average(ocrTotal, ocrRuns)}\n" +
            $"GroundPilot CPU {cpu:F1}% · working set {process.WorkingSet64 / 1048576} MiB" +
            (inspectionError is null ? "" : "\nUIA: " + inspectionError);
    }

    private void UpdateUnified()
    {
        if (observation is not { } obs) return;
        unifiedState = UnifiedPerception.Build(
            dynamicSession?.Profile.DisplayName ?? grant?.App.ToString() ?? Selected?.Title ?? "selected window",
            obs, frame, screenText, vision, visualChange, (int)revision, verifiedActions);
        indicator?.Understand(UnifiedPerception.Describe(unifiedState));
    }

    // Lists installed local Ollama models so the exact name never has to be typed from memory.
    // With one installed model it is selected automatically; the box still accepts a typed name.
    private async Task RefreshModelsAsync()
    {
        if (provider.SelectedIndex != 1) return;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            string[] names = await OllamaPlanner.InstalledModelsAsync(timeout.Token);
            if (provider.SelectedIndex != 1) return;
            string typed = model.Text.Trim();
            model.BeginUpdate();
            model.Items.Clear();
            foreach (string name in names) model.Items.Add(name);
            model.EndUpdate();
            if (typed.Length > 0) { if (model.Text != typed) model.Text = typed; }
            else if (names.Length == 1) { model.SelectedIndex = 0; typed = names[0]; }
            Log(names.Length == 0
                ? "No local Ollama models found. Install a model with Ollama first."
                : typed.Length > 0
                    ? $"Local Ollama models: {string.Join(", ", names)}."
                    : $"Local Ollama models: {string.Join(", ", names)}. Choose one or type its exact name.");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log("Could not list local Ollama models: " + ex.Message); }
    }

    private async Task WarmupModelAsync()
    {
        if (provider.SelectedIndex != 1 || string.IsNullOrWhiteSpace(model.Text)) return;
        string name = model.Text.Trim();
        try
        {
            double ms = await OllamaDynamicPlanner.WarmupAsync(name, session.Token);
            Log($"Model warm-up: {name} ready in {ms:F0} ms (keep_alive {OllamaDynamicPlanner.KeepAlive}).");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log("Model warm-up unavailable: " + ex.Message); }
    }

    private static string Average(double total, long count) => count > 0 ? $"{total / count:F1} ms" : "—";
}
