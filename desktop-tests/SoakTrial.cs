using System.Diagnostics;
using System.Globalization;
using GroundPilot.Core;

namespace GroundPilot.Windows;

// Sustained resource and reliability trial against the disposable fixture.
// Uses the production capture provider, UIA worker, OCR and dynamic task engine.
internal static class SoakTrial
{
    private const string ModelName = "qwen3-vl:4b-instruct";

    public static async Task RunAsync(int minutes)
    {
        string fixtureExe = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..",
            "apps", "test-fixture", "bin", "Release", "net8.0-windows", "GroundPilot.TestFixture.exe"));
        if (!File.Exists(fixtureExe))
            throw new FileNotFoundException("Build apps/test-fixture first.", fixtureExe);

        var total = TimeSpan.FromMinutes(minutes);
        Console.WriteLine($"--- Sustained soak ({minutes} min, production WGC capture at 10 fps cap over the animated fixture, UIA every 5 s, OCR every 20 s, verified 4-step dynamic task every 60 s, model warm-up every 240 s) ---");
        var (proc, window) = await DynamicTrial.LaunchFixture(fixtureExe, "A", animate: true);
        using var cts = new CancellationTokenSource();
        using var host = Process.GetCurrentProcess();
        var clock = Stopwatch.StartNew();
        try
        {
            long frames = 0, readbackTicks = 0, compositorCount = 0;
            double readbackMax = 0, compositorSum = 0;
            string? captureError = null;
            var captureClock = new Stopwatch();
            var captureTask = Task.Run(async () =>
            {
                try
                {
                    var capture = new WindowCapture();
                    captureClock.Start();
                    await capture.RunAsync(window, Guid.NewGuid(), () => 10, f =>
                    {
                        using (f)
                        {
                            Interlocked.Increment(ref frames);
                            Interlocked.Add(ref readbackTicks, (long)(f.ReadbackMs * 1000));
                            lock (captureClock)
                            {
                                if (f.ReadbackMs > readbackMax) readbackMax = f.ReadbackMs;
                                if (f.CompositorDelayMs is { } delay) { compositorSum += delay; compositorCount++; }
                            }
                        }
                    }, cts.Token);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { captureError = ex.Message; }
            });

            var tesseract = new TesseractOcr();
            var uia = new List<double>();
            var ocr = new List<double>();
            var tasks = new List<double>();
            var dispatch = new List<double>();
            var verify = new List<double>();
            var warmup = new List<double>();
            int tasksOk = 0, tasksFailed = 0, errors = 0, ocrOk = 0, ocrReadsMarker = 0, cycle = 0;
            host.Refresh();
            double wsStart = host.WorkingSet64 / 1048576.0, peakWs = host.PeakWorkingSet64 / 1048576.0;
            var cpuStart = host.TotalProcessorTime;
            var nextObs = DateTimeOffset.UtcNow;
            var nextOcr = DateTimeOffset.UtcNow.AddSeconds(10);
            var nextTask = DateTimeOffset.UtcNow.AddSeconds(15);
            var nextWarm = DateTimeOffset.UtcNow;
            var nextReport = DateTimeOffset.UtcNow.AddSeconds(60);
            var reportClock = Stopwatch.StartNew();
            long framesAtReport = 0;

            string Avg(List<double> v) => v.Count == 0 ? "n/a" : v.Average().ToString("F1", CultureInfo.InvariantCulture);
            string Max(List<double> v) => v.Count == 0 ? "n/a" : v.Max().ToString("F1", CultureInfo.InvariantCulture);

            while (clock.Elapsed < total)
            {
                var now = DateTimeOffset.UtcNow;
                if (!proc.HasExited && !Desktop.IsCurrent(window)) DynamicTrial.ForceForeground(window);
                if (proc.HasExited) { errors++; Console.WriteLine("  [error] fixture exited during soak."); break; }

                if (now >= nextObs)
                {
                    nextObs = now.AddSeconds(5);
                    var sw = Stopwatch.StartNew();
                    try { await Desktop.ObserveAsync(window, cts.Token); sw.Stop(); uia.Add(sw.Elapsed.TotalMilliseconds); }
                    catch (Exception ex) { errors++; Console.WriteLine($"  [error] inspect failed: {ex.Message}"); }
                }

                if (now >= nextOcr)
                {
                    nextOcr = now.AddSeconds(20);
                    var sw = Stopwatch.StartNew();
                    try
                    {
                        var obs = await Desktop.ObserveAsync(window, cts.Token);
                        var b = obs.Bounds ?? throw new InvalidOperationException("Bounds unavailable.");
                        using var bmp = new Bitmap(b.Width, b.Height);
                        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.X, b.Y, 0, 0, new Size(b.Width, b.Height));
                        var info = Desktop.FrameGeometry(window, Guid.NewGuid(), 1, DateTimeOffset.UtcNow, b.Width, b.Height);
                        var text = await tesseract.ReadAsync(bmp, info, cts.Token);
                        sw.Stop();
                        ocr.Add(sw.Elapsed.TotalMilliseconds);
                        ocrOk++;
                        string joined = string.Join(" ", text.Regions.Select(r => r.Text));
                        if (joined.Contains("Profile Name", StringComparison.OrdinalIgnoreCase)) ocrReadsMarker++;
                        else Console.WriteLine($"  [warn] OCR cycle {ocrOk} did not read the Profile Name label: {joined}");
                    }
                    catch (Exception ex) { errors++; Console.WriteLine($"  [error] OCR failed: {ex.Message}"); }
                }

                if (now >= nextWarm)
                {
                    nextWarm = now.AddSeconds(240);
                    var sw = Stopwatch.StartNew();
                    try { await OllamaDynamicPlanner.WarmupAsync(ModelName, cts.Token); sw.Stop(); warmup.Add(sw.Elapsed.TotalMilliseconds); }
                    catch (Exception ex) { sw.Stop(); errors++; Console.WriteLine($"  [error] model warm-up failed: {ex.Message}"); }
                }

                if (now >= nextTask)
                {
                    nextTask = now.AddSeconds(60);
                    cycle++;
                    var sw = Stopwatch.StartNew();
                    try
                    {
                        var (exe, family, ownerPid, ownerStart) = SemanticAdapter.InspectWindowIdentity(window);
                        var profile = ProfileRegistry.SupervisedControls("fixture-soak", "Fixture Soak", exe, family, allowWrite: true);
                        var session = new AuthorizedSession(
                            Guid.NewGuid(), profile, window.Handle, window.Process, ownerStart, ownerPid, ownerStart,
                            exe, null, DateTimeOffset.UtcNow.AddMinutes(5), MaxActions: 8, MaxSeconds: 50, BatchApproval: false, AllowWrite: true);
                        bool check = cycle % 2 == 1;
                        int vol = 30 + (cycle * 7) % 60;
                        string objective = $"set Profile Name to \"Soak{cycle}\" then {(check ? "check" : "uncheck")} Auto Sync then set slider Volume Level to {vol} then click Apply Settings";
                        var result = await new DynamicTaskEngine().RunAsync(window, session, objective, null, () => null,
                            (_, _) => Task.FromResult(true),
                            () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                            (_, _) => { }, cts.Token);
                        sw.Stop();
                        string expected = $"Applied: Soak{cycle} | Sync={(check ? "On" : "Off")} | Vol={vol}";
                        var finalObs = await Desktop.ObserveAsync(window, cts.Token);
                        bool finalOk = finalObs.Targets.Any(t => t.Label.Contains(expected, StringComparison.Ordinal));
                        if (!result.Completed || !finalOk)
                            throw new InvalidOperationException($"not independently verified ({result.Status}, label '{expected}' present={finalOk}): {result.Summary}");
                        tasksOk++;
                        tasks.Add(sw.Elapsed.TotalMilliseconds);
                        foreach (var step in result.Steps)
                        {
                            if (step.Status == "verified" && step.DispatchMs > 0) dispatch.Add(step.DispatchMs);
                            if (step.Status == "verified" && step.VerificationMs > 0) verify.Add(step.VerificationMs);
                        }
                    }
                    catch (Exception ex)
                    {
                        sw.Stop();
                        tasksFailed++;
                        errors++;
                        Console.WriteLine($"  [error] task cycle {cycle} failed: {ex.Message}");
                    }
                }

                if (now >= nextReport)
                {
                    nextReport = now.AddSeconds(60);
                    host.Refresh();
                    double secs = reportClock.Elapsed.TotalSeconds;
                    double minuteFps = (frames - framesAtReport) / Math.Max(0.001, secs);
                    reportClock.Restart();
                    framesAtReport = frames;
                    peakWs = Math.Max(peakWs, host.PeakWorkingSet64 / 1048576.0);
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"{clock.Elapsed:mm\\:ss} fps={(captureClock.IsRunning ? frames / captureClock.Elapsed.TotalSeconds : 0):F1} uia={uia.Count} avg={Avg(uia)} ms ocr={ocrOk}/{ocrReadsMarker} avg={Avg(ocr)} ms tasks={tasksOk}/{tasksOk + tasksFailed} ws={host.WorkingSet64 / 1048576.0:F0} MiB errors={errors}"));
                    _ = minuteFps;
                }
                await Task.Delay(50, cts.Token);
            }

            // Cancellation latency for an in-flight inspection request.
            double cancelMs = -1;
            using (var cancel = new CancellationTokenSource())
            {
                var pending = Desktop.ObserveAsync(window, cancel.Token);
                await Task.Delay(30);
                var sw = Stopwatch.StartNew();
                cancel.Cancel();
                try { await pending; } catch (OperationCanceledException) { }
                sw.Stop();
                cancelMs = sw.Elapsed.TotalMilliseconds;
            }

            cts.Cancel();
            try { await captureTask.WaitAsync(TimeSpan.FromSeconds(10)); } catch { }
            captureClock.Stop();
            clock.Stop();
            host.Refresh();
            double cpuSeconds = (host.TotalProcessorTime - cpuStart).TotalSeconds;
            double fpsAvg = captureClock.Elapsed.TotalSeconds > 0 ? frames / captureClock.Elapsed.TotalSeconds : 0;
            double wsEnd = host.WorkingSet64 / 1048576.0;
            peakWs = Math.Max(peakWs, host.PeakWorkingSet64 / 1048576.0);
            if (captureError != null) { errors++; Console.WriteLine($"  [error] capture stopped: {captureError}"); }
            if (frames == 0) { errors++; Console.WriteLine("  [error] no capture frames were produced."); }
            if (ocrOk > 0 && ocrReadsMarker < ocrOk) { /* warned per cycle above */ }
            string summary = string.Create(CultureInfo.InvariantCulture,
                $"SOAK {(errors == 0 && tasksFailed == 0 && captureError == null ? "PASSED" : "FAILED")} minutes={minutes} frames={frames} fps_avg={fpsAvg:F1} " +
                $"readback_avg_ms={(frames > 0 ? readbackTicks / 1000.0 / frames : 0):F1} readback_max_ms={readbackMax:F1} compositor_avg_ms={(compositorCount > 0 ? compositorSum / compositorCount : 0):F1} " +
                $"uia_n={uia.Count} uia_avg_ms={Avg(uia)} uia_max_ms={Max(uia)} " +
                $"ocr_n={ocrOk} ocr_marker_ok={ocrReadsMarker} ocr_avg_ms={Avg(ocr)} ocr_max_ms={Max(ocr)} " +
                $"tasks_ok={tasksOk} tasks_failed={tasksFailed} task_avg_ms={Avg(tasks)} task_max_ms={Max(tasks)} dispatch_avg_ms={Avg(dispatch)} verify_avg_ms={Avg(verify)} " +
                $"warmup_n={warmup.Count} warmup_avg_ms={Avg(warmup)} warmup_max_ms={Max(warmup)} cancel_ms={cancelMs:F1} " +
                $"host_cpu_s={cpuSeconds:F1} ws_start_mb={wsStart:F0} ws_end_mb={wsEnd:F0} peak_ws_mb={peakWs:F0} errors={errors}");
            Console.WriteLine(summary);
            if (errors != 0 || tasksFailed != 0 || captureError != null) Environment.ExitCode = 1;
        }
        finally
        {
            cts.Cancel();
            if (!proc.HasExited) { try { proc.Kill(true); } catch { } }
        }
    }
}
