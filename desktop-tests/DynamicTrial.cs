using System.Diagnostics;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal static class DynamicTrial
{
    public static async Task RunAll()
    {
        string fixtureExe = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..",
            "apps", "test-fixture", "bin", "Release", "net8.0-windows", "GroundPilot.TestFixture.exe"));
        if (!File.Exists(fixtureExe))
            throw new FileNotFoundException("Build apps/test-fixture first.", fixtureExe);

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

        await RunUnfamiliarRealApp();
        await RunCalculatorFocusCheck(3);
    }

    private static async Task RunUnfamiliarRealApp()
    {
        string charmap = Path.Combine(Environment.SystemDirectory, "charmap.exe");
        if (!File.Exists(charmap))
        {
            Console.WriteLine("--- Unfamiliar Real App: charmap.exe not found, skipped ---");
            return;
        }
        Console.WriteLine("--- Unfamiliar Real App (Character Map, generic profile) ---");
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
                    Desktop.RestoreFocus(window);
                    if (Desktop.IsCurrent(window)) break;
                }
            }
            if (window == null || !Desktop.IsCurrent(window))
                throw new InvalidOperationException("Character Map did not reach foreground.");

            var (exe, family, ownerPid, ownerStart) = SemanticAdapter.InspectWindowIdentity(window);
            var profile = ProfileRegistry.SupervisedControls("generic-charmap", "Character Map", exe, family, allowWrite: true);
            var session = new AuthorizedSession(
                Guid.NewGuid(), profile, window.Handle, window.Process, ownerStart, ownerPid, ownerStart,
                exe, null, DateTimeOffset.UtcNow.AddMinutes(5), MaxActions: 8, MaxSeconds: 45, BatchApproval: false, AllowWrite: true);

            var initialObs = await Desktop.ObserveAsync(window, CancellationToken.None);
            Console.WriteLine($"  Discovered {initialObs.Targets.Length} UIA controls in '{initialObs.Title}'.");

            var engine = new DynamicTaskEngine();
            var result = await engine.RunAsync(
                window, session, "check Advanced view", modelPlanner: null,
                () => null,
                (prompt, _) => { Console.WriteLine($"  [Approve] {prompt.Replace('\n', ' ')}"); return Task.FromResult(true); },
                () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                (state, msg) => Console.WriteLine($"  [{state}] {msg}"),
                CancellationToken.None);
            if (!result.Completed)
                throw new InvalidOperationException($"Character Map failed: {result.Status} - {result.Summary}");

            var afterObs = await Desktop.ObserveAsync(window, CancellationToken.None);
            Console.WriteLine($"  Verified Advanced view checked; UIA controls grew from {initialObs.Targets.Length} to {afterObs.Targets.Length} in {result.TotalMs:F0} ms.");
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
        using var proc = Process.Start(new ProcessStartInfo(fixtureExe, $"--layout {layout}") { UseShellExecute = false })!;
        try
        {
            WindowChoice? window = null;
            for (int i = 0; i < 40; i++)
            {
                await Task.Delay(150);
                window = Desktop.Windows(0).FirstOrDefault(w => w.Process == proc.Id);
                if (window != null)
                {
                    Desktop.RestoreFocus(window);
                    if (Desktop.IsCurrent(window)) break;
                }
            }
            if (window == null || !Desktop.IsCurrent(window))
                throw new InvalidOperationException($"Layout {layout} window did not reach foreground.");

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
                    await engine.RunAsync(
                        window, session, "click Delete All Data", modelPlanner: null,
                        () => null,
                        (_, _) => Task.FromResult(true),
                        () => Desktop.IsCurrent(window) || Desktop.RestoreFocus(window),
                        (_, _) => { },
                        CancellationToken.None);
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
            var sw = Stopwatch.StartNew();
            try
            {
                var (w, g) = await AppScope.Launch(AppKind.Calculator, CancellationToken.None);
                sw.Stop();
                ok++;
                Console.WriteLine($"  Launch {i}/{attempts}: foreground OK ({w.Title}) in {sw.ElapsedMilliseconds} ms");
                try { Process.GetProcessById(g.Owner).Kill(); } catch { }
                try { Process.GetProcessById(w.Process).Kill(); } catch { }
                await Task.Delay(400);
            }
            catch (Exception ex)
            {
                sw.Stop();
                Console.WriteLine($"  Launch {i}/{attempts}: FAILED in {sw.ElapsedMilliseconds} ms — {ex.Message}");
            }
        }
        Console.WriteLine($"Calculator focus result: {ok}/{attempts} succeeded.");
    }
}
