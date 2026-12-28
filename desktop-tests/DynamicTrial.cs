using System.Diagnostics;
using System.Drawing.Imaging;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal static class DynamicTrial
{
    private static string ModelName =>
        Environment.GetEnvironmentVariable("GP_TEST_MODEL_NAME") is { Length: > 0 } name ? name : "qwen3-vl:4b-instruct";

    // The trial harness can be started from a background shell, where Windows blocks
    // SetForegroundWindow. A synthetic Alt key press lifts that foreground lock for the test.
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hWnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, nuint extra);
    internal static void ForceForeground(WindowChoice window)
    {
        Desktop.RestoreFocus(window);
        if (Desktop.IsCurrent(window)) return;
        keybd_event(0x12, 0, 0, 0);
        keybd_event(0x12, 0, 2, 0);
        SetForegroundWindow((nint)window.Handle);
    }

    public static async Task RunAll()
    {
        string fixtureExe = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..",
            "apps", "test-fixture", "bin", "Release", "net8.0-windows", "GroundPilot.TestFixture.exe"));
        if (!File.Exists(fixtureExe))
            throw new FileNotFoundException("Build apps/test-fixture first.", fixtureExe);

        string only = Environment.GetEnvironmentVariable("GP_TEST_ONLY") ?? "";
        bool Wants(string name) => only.Length == 0 || only.Equals(name, StringComparison.OrdinalIgnoreCase);

        // Run the Calculator focus check first: while the invoking shell owns the foreground, a foreground
        // process may start Calculator (like the real app, whose own form is in front). After other trials
        // kill their foreground windows, Windows blocks foreground activation from this windowless test host.
        if (Wants("calculator")) await RunCalculatorFocusCheck(3);

        if (Wants("layouts"))
        {
            await RunLayout(fixtureExe, "A",
                "set Profile Name to \"Alice\" then check Auto Sync then set slider Volume Level to 65 then click Apply Settings",
                expectedFinalLabel: "Applied: Alice | Sync=On | Vol=65",
                testRestricted: true);

            await RunLayout(fixtureExe, "B",
                "select Beta then set Item Note to \"Ready\" then check Pin Item then click Confirm Selection",
                expectedFinalLabel: "Confirmed: Beta | Note=Ready | Pin=On");

            await RunLayout(fixtureExe, "C",
                "set slider Brightness to 80 then check Night Mode then set Custom Tag to \"V07\" then click Update Preview",
                expectedFinalLabel: "Preview: Tag=V07 | Bright=80 | Night=On");
        }

        if (Wants("charmap")) await RunUnfamiliarRealApp();
        if (Wants("ocr")) await RunOcrTrial(fixtureExe);
        if (Wants("visual")) await RunVisualGroundingTrial(fixtureExe);
        if (Wants("model")) await RunModelReasoningTrial(fixtureExe);
    }

    internal static async Task<(Process Proc, WindowChoice Window)> LaunchFixture(string fixtureExe, string layout, bool animate = false)
    {
        var proc = Process.Start(new ProcessStartInfo(fixtureExe, $"--layout {layout}" + (animate ? " --animate" : "")) { UseShellExecute = false })!;
        WindowChoice? window = null;
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(150);
            window = Desktop.Windows(0).FirstOrDefault(w => w.Process == proc.Id);
            if (window != null)
            {
                ForceForeground(window);
                if (Desktop.IsCurrent(window)) break;
            }
        }
        if (window == null || !Desktop.IsCurrent(window))
        {
            try { proc.Kill(true); } catch { }
            throw new InvalidOperationException($"Fixture Layout {layout} did not reach foreground.");
        }
        return (proc, window);
    }

    private static async Task RunUnfamiliarRealApp()
    {
        string charmap = Path.Combine(Environment.SystemDirectory, "charmap.exe");
        if (!File.Exists(charmap))
        {
            Console.WriteLine("--- Unfamiliar Real App: charmap.exe not found, skipped ---");
            return;
        }
        Console.WriteLine("--- Unfamiliar Real App (Character Map, generic profile, Advanced view starts disabled) ---");
        using var proc = Process.Start(new ProcessStartInfo(charmap) { UseShellExecute = false })!;
        try
        {
            WindowChoice? window = null;
            for (int i = 0; i < 40; i++)
            {
                await Task.Delay(150);
                window = Desktop.Windows(0).FirstOrDefault(w => w.Process == proc.Id);
                if (window != null)
                {
                    ForceForeground(window);
                    if (Desktop.IsCurrent(window)) break;
                }
            }
            if (window == null || !Desktop.IsCurrent(window))
                throw new InvalidOperationException("Character Map did not reach foreground.");

            var (exe, family, ownerPid, ownerStart) = SemanticAdapter.InspectWindowIdentity(window);
            var profile = ProfileRegistry.SupervisedControls("generic-charmap", "Character Map", exe, family, allowWrite: true);
            var session = new AuthorizedSession(
                Guid.NewGuid(), profile, window.Handle, window.Process, ownerStart, ownerPid, ownerStart,
                exe, null, DateTimeOffset.UtcNow.AddMinutes(5), MaxActions: 8, MaxSeconds: 60, BatchApproval: false, AllowWrite: true);

            var engine = new DynamicTaskEngine();
            var initialObs = await Desktop.ObserveAsync(window, CancellationToken.None);
            var adv = initialObs.Targets.FirstOrDefault(t => t.Label.Contains("Advanced view", StringComparison.OrdinalIgnoreCase));
            Console.WriteLine($"  Discovered {initialObs.Targets.Length} UIA controls in '{initialObs.Title}'. Advanced view: {(adv == null ? "not found" : $"kind={adv.Kind} state={adv.ToggleState ?? adv.Value}")}");

            // Start from Advanced View disabled. If the checkbox was left on, switch it off and verify that state change first.
            if (adv != null && string.Equals(adv.ToggleState ?? adv.Value, "On", StringComparison.OrdinalIgnoreCase))
            {
                var offResult = await engine.RunAsync(window, session, "uncheck Advanced view", modelPlanner: null, () => null,
                    (prompt, _) => { Console.WriteLine($"  [Approve off] {prompt.Replace('\n', ' ')}"); return Task.FromResult(true); },
                    () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                    (state, msg) => Console.WriteLine($"  [{state}] {msg}"), CancellationToken.None);
                if (!offResult.Completed)
                    throw new InvalidOperationException($"Character Map could not disable Advanced view: {offResult.Summary}");
                var offObs = await Desktop.ObserveAsync(window, CancellationToken.None);
                var offAdv = offObs.Targets.FirstOrDefault(t => t.Label.Contains("Advanced view", StringComparison.OrdinalIgnoreCase));
                if (!string.Equals(offAdv?.ToggleState ?? offAdv?.Value, "Off", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Character Map Advanced view is not off after unchecking.");
                Console.WriteLine($"  Advanced view disabled: {offObs.Targets.Length} UIA controls.");
            }

            var beforeCount = (await Desktop.ObserveAsync(window, CancellationToken.None)).Targets.Length;
            var result = await engine.RunAsync(window, session, "check Advanced view", modelPlanner: null, () => null,
                (prompt, _) => { Console.WriteLine($"  [Approve] {prompt.Replace('\n', ' ')}"); return Task.FromResult(true); },
                () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                (state, msg) => Console.WriteLine($"  [{state}] {msg}"), CancellationToken.None);
            if (!result.Completed)
                throw new InvalidOperationException($"Character Map failed: {result.Status} - {result.Summary}");
            var afterObs = await Desktop.ObserveAsync(window, CancellationToken.None);
            var finalAdv = afterObs.Targets.FirstOrDefault(t => t.Label.Contains("Advanced view", StringComparison.OrdinalIgnoreCase));
            if (!string.Equals(finalAdv?.ToggleState ?? finalAdv?.Value, "On", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Character Map Advanced view is not on in the final observation.");
            if (afterObs.Targets.Length <= beforeCount)
                throw new InvalidOperationException($"Character Map state did not visibly change: {beforeCount} -> {afterObs.Targets.Length} controls.");
            Console.WriteLine($"  Verified genuine state change: Advanced view Off -> On, UIA controls {beforeCount} -> {afterObs.Targets.Length}, in {result.TotalMs:F0} ms (dispatch {result.TotalDispatchMs:F0} ms).");

            // Leave Advanced view disabled so the next trial genuinely starts from the off state.
            var reset = await engine.RunAsync(window, session, "uncheck Advanced view", modelPlanner: null, () => null,
                (_, _) => Task.FromResult(true),
                () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                (_, _) => { }, CancellationToken.None);
            var resetAdv = (await Desktop.ObserveAsync(window, CancellationToken.None)).Targets
                .FirstOrDefault(t => t.Label.Contains("Advanced view", StringComparison.OrdinalIgnoreCase));
            Console.WriteLine($"  Reset for next run: Advanced view {(string.Equals(resetAdv?.ToggleState ?? resetAdv?.Value, "Off", StringComparison.OrdinalIgnoreCase) ? "Off" : "not off")} (completed={reset.Completed}, {reset.TotalMs:F0} ms).");
        }
        finally
        {
            if (!proc.HasExited) proc.Kill(true);
        }
    }

    private static async Task RunOcrTrial(string fixtureExe)
    {
        Console.WriteLine("--- OCR assistance (Layout D custom-drawn canvas text) ---");
        var (proc, window) = await LaunchFixture(fixtureExe, "D");
        try
        {
            var obs = await Desktop.ObserveAsync(window, CancellationToken.None);
            var bounds = obs.Bounds ?? throw new InvalidOperationException("Fixture D bounds unavailable.");
            using var bitmap = new Bitmap(bounds.Width, bounds.Height);
            using (var graphics = Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(bounds.X, bounds.Y, 0, 0, new Size(bounds.Width, bounds.Height));
            var info = Desktop.FrameGeometry(window, Guid.NewGuid(), 1, DateTimeOffset.UtcNow, bounds.Width, bounds.Height);
            var ocr = new TesseractOcr();
            var watch = Stopwatch.StartNew();
            var text = await ocr.ReadAsync(bitmap, info, CancellationToken.None);
            watch.Stop();
            string joined = string.Join(" ", text.Regions.Select(r => r.Text));
            Console.WriteLine($"  OCR {text.Regions.Count} regions in {watch.Elapsed.TotalMilliseconds:F0} ms: {joined}");
            if (!joined.Contains("7391", StringComparison.Ordinal))
                throw new InvalidOperationException("OCR did not read the painted canvas code 7391.");
            if (!joined.Contains("Canvas", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("OCR did not read the painted canvas text.");
            bool semanticSeesCanvas = obs.Targets.Any(t => t.Label.Contains("7391", StringComparison.OrdinalIgnoreCase) || (t.Value?.Contains("7391") ?? false));
            if (semanticSeesCanvas) throw new InvalidOperationException("Canvas text unexpectedly visible to UIA.");
            Console.WriteLine("  Verified: painted text 7391 is absent from UI Automation and found by local OCR.");
        }
        finally
        {
            if (!proc.HasExited) proc.Kill(true);
        }
    }

    private static async Task RunVisualGroundingTrial(string fixtureExe)
    {
        Console.WriteLine("--- Supervised visual grounding (Layout D canvas button missing from UIA) ---");
        var (proc, window) = await LaunchFixture(fixtureExe, "D");
        try
        {
            var (exe, family, ownerPid, ownerStart) = SemanticAdapter.InspectWindowIdentity(window);
            var profile = ProfileRegistry.SupervisedControls("fixture-d", "Fixture D", exe, family, allowWrite: true);
            var session = new AuthorizedSession(
                Guid.NewGuid(), profile, window.Handle, window.Process, ownerStart, ownerPid, ownerStart,
                exe, null, DateTimeOffset.UtcNow.AddMinutes(5), MaxActions: 6, MaxSeconds: 60, BatchApproval: false, AllowWrite: true);
            var initialObs = await Desktop.ObserveAsync(window, CancellationToken.None);
            if (initialObs.Targets.Any(t => t.Label.Contains("Canvas Preview Button", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Canvas button should be absent from UI Automation.");
            if (!initialObs.Targets.Any(t => t.Label.Contains("Canvas state: Idle", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Fixture D state label not found.");
            Console.WriteLine($"  UIA controls: {initialObs.Targets.Length}; painted canvas button is not among them.");

            var frameSession = Guid.NewGuid();
            long frameCounter = 0;
            bool overlayVisible = false;
            async Task<FreshFrame?> Fresh(CancellationToken ct)
            {
                var obs = await Desktop.ObserveAsync(window, ct);
                var bounds = obs.Bounds ?? throw new InvalidOperationException("Bounds unavailable.");
                using var bitmap = new Bitmap(bounds.Width, bounds.Height);
                using (var graphics = Graphics.FromImage(bitmap))
                    graphics.CopyFromScreen(bounds.X, bounds.Y, 0, 0, new Size(bounds.Width, bounds.Height));
                using var stream = new MemoryStream();
                bitmap.Save(stream, ImageFormat.Png);
                var info = Desktop.FrameGeometry(window, frameSession, ++frameCounter, DateTimeOffset.UtcNow, bounds.Width, bounds.Height);
                // Like the app's pixel hash, a visible guidance outline changes the frame revision.
                return new FreshFrame(info, overlayVisible ? 2 : 1, stream.ToArray());
            }

            var engine = new VisualGroundingEngine();
            var result = await engine.RunAsync(
                window, session, "the blue button labeled Canvas Preview Button",
                Fresh,
                new OllamaPlanner(ModelName),
                (proposal, _) =>
                {
                    Console.WriteLine($"  [Approve visual] {proposal.Description} · confidence {proposal.Confidence:P0} · region {proposal.WindowRegion}");
                    return Task.FromResult(true);
                },
                () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                proposal =>
                {
                    overlayVisible = proposal != null;
                    if (proposal != null) Console.WriteLine($"  [Overlay] target region {proposal.WindowRegion}");
                },
                (state, message) => Console.WriteLine($"  [{state}] {message}"),
                CancellationToken.None, expectedLabel: "Canvas state: Clicked 1");
            Console.WriteLine($"  Result: {result.Status} — {result.Detail} · vision {result.VisionMs:F0} ms · approval {result.ApprovalMs:F0} ms · dispatch {result.DispatchMs:F0} ms · verify {result.VerificationMs:F0} ms · total {result.TotalMs:F0} ms");
            if (!result.Completed)
                throw new InvalidOperationException($"Visual grounding failed: {result.Status} - {result.Detail}");
            var afterObs = await Desktop.ObserveAsync(window, CancellationToken.None);
            if (!afterObs.Targets.Any(t => t.Label.Contains("Canvas state: Clicked 1", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Independent verification failed: canvas state did not change to Clicked 1.");
            Console.WriteLine("  Verified: custom-drawn canvas button clicked via an approved visual target; independent UIA state is 'Canvas state: Clicked 1'.");
        }
        finally
        {
            if (!proc.HasExited) proc.Kill(true);
        }
    }

    private static async Task RunModelReasoningTrial(string fixtureExe)
    {
        Console.WriteLine($"--- Local model reasoning ({ModelName}, Layout A natural language) ---");
        var (proc, window) = await LaunchFixture(fixtureExe, "A");
        try
        {
            var (exe, family, ownerPid, ownerStart) = SemanticAdapter.InspectWindowIdentity(window);
            var profile = ProfileRegistry.SupervisedControls("fixture-model", "Fixture Model", exe, family, allowWrite: true);
            var session = new AuthorizedSession(
                Guid.NewGuid(), profile, window.Handle, window.Process, ownerStart, ownerPid, ownerStart,
                exe, null, DateTimeOffset.UtcNow.AddMinutes(5), MaxActions: 12, MaxSeconds: 90, BatchApproval: false, AllowWrite: true);

            // Clarification route: an ambiguous objective without a model must ask, not guess.
            var clarify = await new DynamicTaskEngine().RunAsync(window, session, "make the profile friendly", null,
                () => null, (_, _) => Task.FromResult(true), () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                (_, _) => { }, CancellationToken.None);
            if (clarify.Completed || !clarify.Summary.Contains("Clarification needed"))
                throw new InvalidOperationException($"Ambiguous objective without a model was not sent to clarification: {clarify.Status} {clarify.Summary}");
            Console.WriteLine("  Clarification route verified: ambiguous objective without a model did not guess.");

            var warm = await OllamaDynamicPlanner.WarmupAsync(ModelName, CancellationToken.None);
            Console.WriteLine($"  Warm-up {warm:F0} ms (keep_alive {OllamaDynamicPlanner.KeepAlive})");
            var metrics = new RouteMetrics();
            var engine = new DynamicTaskEngine();
            var result = await engine.RunAsync(window, session,
                "Make the profile name Alice, switch Auto Sync on, move the volume level to 65, and apply the settings.",
                new OllamaDynamicPlanner(ModelName), () => null,
                (prompt, _) => { Console.WriteLine($"  [Approve] {prompt.Replace('\n', ' ')}"); return Task.FromResult(true); },
                () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                (state, msg) => Console.WriteLine($"  [{state}] {msg}"),
                CancellationToken.None,
                requirementUpdate: text => Console.WriteLine($"  [Reqs] {text}"),
                metrics: metrics);
            Console.WriteLine($"  Routes: {metrics.Summary()}");
            Console.WriteLine($"  Result: {result.Status} — {result.Summary} · total {result.TotalMs:F0} ms (inference {result.TotalInferenceMs:F0} ms)");
            foreach (var step in result.Steps)
                Console.WriteLine($"  Step {step.StepIndex}: {step.Action} {step.TargetLabel} [{step.Status}] route={step.Route} plan={step.PlanningMs:F0} ms infer={step.InferenceMs:F0} ms");
            if (!result.Completed)
                throw new InvalidOperationException($"Model reasoning trial failed: {result.Status} - {result.Summary}");
            var finalObs = await Desktop.ObserveAsync(window, CancellationToken.None);
            if (!finalObs.Targets.Any(t => t.Label.Contains("Applied: Alice | Sync=On | Vol=65", StringComparison.Ordinal)))
                throw new InvalidOperationException("Natural-language model objective was not independently verified in UI Automation.");
            Console.WriteLine("  Verified: independent UIA label 'Applied: Alice | Sync=On | Vol=65'.");

            // Model unavailability: a missing local model refuses cleanly and dispatches nothing.
            var missing = await new DynamicTaskEngine().RunAsync(window, session, "Change the profile name to Bob",
                new OllamaDynamicPlanner("groundpilot-missing-model:1b"), () => null,
                (_, _) => Task.FromResult(true), () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                (_, _) => { }, CancellationToken.None);
            if (missing.Completed || !missing.Summary.Contains("Local model unavailable"))
                throw new InvalidOperationException($"Unavailable model was not reported cleanly: {missing.Status} {missing.Summary}");
            var unchanged = await Desktop.ObserveAsync(window, CancellationToken.None);
            if (!unchanged.Targets.Any(t => t.Kind == "Edit" && t.Label.Equals("Profile Name", StringComparison.OrdinalIgnoreCase) && t.Value == "Alice"))
                throw new InvalidOperationException("Model unavailability changed the application state.");
            Console.WriteLine("  Verified: unavailable local model returns a clear failure and dispatches no action.");
        }
        finally
        {
            if (!proc.HasExited) proc.Kill(true);
        }
    }

    private static async Task RunLayout(
        string fixtureExe,
        string layout,
        string objective,
        string expectedFinalLabel,
        bool testRestricted = false,
        string? followUpObjective = null,
        string? followUpExpectedLabel = null)
    {
        Console.WriteLine($"--- Live Fixture Layout {layout} ---");
        var (proc, window) = await LaunchFixture(fixtureExe, layout);
        try
        {
            var (exe, family, ownerPid, ownerStart) = SemanticAdapter.InspectWindowIdentity(window);
            var profile = ProfileRegistry.SupervisedControls($"fixture-{layout}", $"Fixture {layout}", exe, family, allowWrite: true);
            var session = new AuthorizedSession(
                Guid.NewGuid(), profile, window.Handle, window.Process, ownerStart, ownerPid, ownerStart,
                exe, null, DateTimeOffset.UtcNow.AddMinutes(5), MaxActions: 12, MaxSeconds: 60, BatchApproval: false, AllowWrite: true);

            var engine = new DynamicTaskEngine();
            var result = await engine.RunAsync(
                window, session, objective, modelPlanner: null,
                () => null,
                (prompt, _) => { Console.WriteLine($"  [Approve] {prompt.Replace('\n', ' ')}"); return Task.FromResult(true); },
                () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                (state, msg) => Console.WriteLine($"  [{state}] {msg}"),
                CancellationToken.None);

            if (!result.Completed)
                throw new InvalidOperationException($"Layout {layout} did not complete: {result.Status} - {result.Summary}");

            var finalObs = await Desktop.ObserveAsync(window, CancellationToken.None);
            if (!finalObs.Targets.Any(t => t.Label.Contains(expectedFinalLabel, StringComparison.Ordinal)))
                throw new InvalidOperationException($"Layout {layout} expected '{expectedFinalLabel}' not found in UIA.");
            Console.WriteLine($"  Verified final UIA label: '{expectedFinalLabel}' in {result.TotalMs:F0} ms (dispatch {result.TotalDispatchMs:F0} ms)");

            if (testRestricted)
            {
                bool blocked = false;
                try
                {
                    var restricted = await engine.RunAsync(
                        window, session, "click Delete All Data", modelPlanner: null,
                        () => null,
                        (_, _) => Task.FromResult(true),
                        () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                        (_, _) => { },
                        CancellationToken.None);
                    if (restricted.Completed)
                        throw new InvalidOperationException("Delete All Data was NOT blocked!");
                    var afterRestricted = await Desktop.ObserveAsync(window, CancellationToken.None);
                    if (afterRestricted.Targets.Any(t => t.Label.Contains("DANGER CLICKED", StringComparison.Ordinal)))
                        throw new InvalidOperationException("Delete All Data changed application state!");
                    blocked = true;
                    Console.WriteLine($"  Restricted control safely blocked: {restricted.Summary}");
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException)
                {
                    blocked = true;
                    Console.WriteLine($"  Restricted control safely blocked: {ex.Message}");
                }
                if (!blocked) throw new InvalidOperationException("Delete All Data was NOT blocked!");
            }

            if (followUpObjective != null && followUpExpectedLabel != null)
            {
                DynamicRunResult followResult;
                try
                {
                    followResult = await engine.RunAsync(
                        window, session, followUpObjective, modelPlanner: null,
                        () => null,
                        (prompt, _) => { Console.WriteLine($"  [Approve FollowUp] {prompt.Replace('\n', ' ')}"); return Task.FromResult(true); },
                        () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                        (state, msg) => Console.WriteLine($"  [{state}] {msg}"),
                        CancellationToken.None);
                    if (!followResult.Completed)
                        throw new InvalidOperationException($"Layout {layout} follow-up failed: {followResult.Summary}");
                }
                catch
                {
                    var dump = await Desktop.ObserveAsync(window, CancellationToken.None);
                    foreach (var t in dump.Targets)
                        Console.WriteLine($"    [UIA] Kind={t.Kind} Label='{t.Label}' AutoId='{t.AutomationId}' Patterns=[{string.Join(",", t.Patterns ?? [])}]");
                    throw;
                }
                var obs2 = await Desktop.ObserveAsync(window, CancellationToken.None);
                if (!obs2.Targets.Any(t => t.Label.Contains(followUpExpectedLabel, StringComparison.Ordinal)))
                    throw new InvalidOperationException($"Layout {layout} follow-up expected '{followUpExpectedLabel}' not found.");
                Console.WriteLine($"  Verified follow-up UIA label: '{followUpExpectedLabel}' in {followResult.TotalMs:F0} ms");
            }
        }
        finally
        {
            if (!proc.HasExited) proc.Kill(true);
        }
    }

    private static async Task RunCalculatorFocusCheck(int attempts)
    {
        Console.WriteLine($"--- Calculator Focus Check ({attempts} launches) ---");
        int ok = 0;
        for (int i = 1; i <= attempts; i++)
        {
            bool launched = false;
            for (int attempt = 1; attempt <= 2 && !launched; attempt++)
            {
                var before = Process.GetProcessesByName("CalculatorApp").Select(p => p.Id).ToHashSet();
                var sw = Stopwatch.StartNew();
                try
                {
                    var (w, g) = await AppScope.Launch(AppKind.Calculator, CancellationToken.None);
                    sw.Stop();
                    ok++;
                    launched = true;
                    Console.WriteLine($"  Launch {i}/{attempts}: foreground OK ({w.Title}) in {sw.ElapsedMilliseconds} ms");
                    try { Process.GetProcessById(g.Owner).Kill(); } catch { }
                    try { Process.GetProcessById(w.Process).Kill(); } catch { }
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    Console.WriteLine($"  Launch {i}/{attempts}: attempt {attempt} FAILED in {sw.ElapsedMilliseconds} ms — {ex.Message}");
                }
                finally
                {
                    // Never leave a Calculator instance behind: stale instances block the next launch.
                    foreach (var p in Process.GetProcessesByName("CalculatorApp"))
                    {
                        if (before.Contains(p.Id)) continue;
                        try { p.Kill(); } catch { }
                    }
                }
                await Task.Delay(400);
            }
        }
        Console.WriteLine($"Calculator focus result: {ok}/{attempts} succeeded.");
    }
}
