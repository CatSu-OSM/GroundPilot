using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed partial class PilotForm
{
    private bool expectedDesktopTransition;
    private readonly CheckBox reviewCalculationAsTask = new() { Text = "Review the calculation transfer as one task", Checked = true, AutoSize = true };
    private System.Diagnostics.Stopwatch? objectiveClock;
    private long? objectiveDispatchMs;
    private int destinationQuestions;
    private int clarificationClicks;
    private int manualWindowSelections;
    private string transferStage = "preparation";
    private readonly Dictionary<long, AppGrant> desktopFixtures = new();

    private void ChangeObservationScope()
    {
        using var dialog = new Form { Text = "Observation scope", StartPosition = FormStartPosition.CenterScreen, Width = 510, Height = 235 };
        Desktop.ExcludeFromCapture(dialog.Handle);
        var choice = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 440 };
        choice.Items.AddRange(scopePicker.Items.Cast<string>().ToArray());
        choice.SelectedIndex = (int)currentScope;
        var monitor = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 440 };
        var available = Desktop.Displays();
        monitor.Items.AddRange(available);
        monitor.SelectedItem = available.FirstOrDefault(d => d.Name == selectedDisplay) ?? available.FirstOrDefault();
        var follow = new CheckBox { Text = followActive.Text, Checked = followActive.Checked, AutoSize = true };
        var apply = new Button { Text = "Grant observation", AutoSize = true, DialogResult = DialogResult.OK };
        var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12), WrapContents = false };
        layout.Controls.AddRange([choice, monitor, follow, apply]);
        dialog.Controls.Add(layout);
        if (dialog.ShowDialog(indicator ?? (IWin32Window)this) != DialogResult.OK || !consent) return;
        var target = followed?.Window ?? windows.SelectedItem as WindowChoice;
        Stop();
        if (target != null)
        {
            if (!windows.Items.Contains(target)) windows.Items.Add(target);
            windows.SelectedItem = target;
        }
        RefreshDisplays();
        scopePicker.SelectedIndex = choice.SelectedIndex;
        if (monitor.SelectedItem is DisplayChoice chosen)
            displayPicker.SelectedItem = displays.FirstOrDefault(d => d.Handle == chosen.Handle && d.Name == chosen.Name);
        followActive.Checked = follow.Checked;
        StartCapture();
    }

    private void ReviewDesktopPermissions()
    {
        if (busy) return;
        using var dialog = new Form { Text = "Desktop window permissions", StartPosition = FormStartPosition.CenterScreen, Width = 620, Height = 365 };
        Desktop.ExcludeFromCapture(dialog.Handle);
        var candidates = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 550, DisplayMember = nameof(DesktopWindow.Window) };
        var entries = (inventory ?? Desktop.Inventory()).Windows;
        candidates.Items.AddRange(entries);
        candidates.SelectedItem = entries.FirstOrDefault(w => followed?.SameWindow(w) == true) ?? entries.FirstOrDefault();
        var identity = new Label { Width = 550, Height = 54, UseMnemonic = false };
        var write = new CheckBox { Text = "Allow supervised control interaction and activation", AutoSize = true };
        var batch = new CheckBox { Text = "Review standard Calculator steps together", AutoSize = true };
        bool IsCalculator(DesktopWindow? w) => w?.Package == "Microsoft.WindowsCalculator_8wekyb3d8bbwe";
        void Describe()
        {
            identity.Text = candidates.SelectedItem is DesktopWindow w
                ? $"{w.Executable}\nPID {w.Window.Process} · window {w.Window.Handle}" : "Choose an ordinary window within the observation scope.";
            batch.Enabled = write.Checked && IsCalculator(candidates.SelectedItem as DesktopWindow);
            if (!batch.Enabled) batch.Checked = false;
        }
        candidates.SelectedIndexChanged += (_, _) => { write.Checked = false; batch.Checked = false; Describe(); };
        write.CheckedChanged += (_, _) => Describe();
        Describe();
        var allow = new Button { Text = "Grant for 10 minutes", AutoSize = true, DialogResult = DialogResult.OK };
        var revoke = new Button { Text = "Revoke selected grant", AutoSize = true, DialogResult = DialogResult.Retry };
        var exclude = new Button { Text = "Toggle application exclusion", AutoSize = true, DialogResult = DialogResult.Yes };
        var clear = new Button { Text = "Clear exclusions", AutoSize = true, DialogResult = DialogResult.No };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12), WrapContents = false };
        flow.Controls.AddRange([candidates, identity, write, batch, allow, revoke, exclude, clear]);
        dialog.Controls.Add(flow);
        var result = dialog.ShowDialog(indicator ?? (IWin32Window)this);
        if (result == DialogResult.No)
        {
            excludedApplications.Clear();
            Log("Application exclusions cleared.");
            return;
        }
        if (candidates.SelectedItem is not DesktopWindow target) return;
        if (result == DialogResult.Yes)
        {
            if (excludedApplications.Remove(target.Executable)) Log($"Removed {target.Application} from exclusions.");
            else
            {
                excludedApplications.Add(target.Executable);
                foreach (var key in desktopGrants.Where(p => StringComparer.OrdinalIgnoreCase.Equals(
                    p.Value.VerifiedExe, target.Executable)).Select(p => p.Key).ToArray()) desktopGrants.Remove(key);
                if (consent && currentScope is ObservationScope.EntireDesktop or ObservationScope.SelectedMonitor) Stop();
                else if (followed?.SameApplication(target) == true) BindContext(null);
                Log($"Excluded {target.Application} from observation and interaction.");
            }
            return;
        }
        if (!consent) return;
        if (result == DialogResult.Retry)
        {
            desktopGrants.Remove(target.Window.Handle);
            if (dynamicSession?.Window == target.Window.Handle) dynamicSession = null;
            Log("Revoked window permission for " + target.Application + ".");
            return;
        }
        if (result != DialogResult.OK || Desktop.Describe(target.Window) is not { } fresh ||
            !target.SameWindow(fresh) || !WithinObservation(fresh)) return;
        // Mode is chosen before binding a grant so the legacy mode-change handler has no scope to revoke.
        dynamicSession = null;
        mode.SelectedIndex = (int)Mode.Supervised;
        var profile = write.Checked
            ? ProfileRegistry.SupervisedControls("desktop-controls", target.Application, target.Executable, target.Package)
            : ProfileRegistry.ReadOnlyDefault(target.Executable, target.Package, target.Application);
        var authorization = new AuthorizedSession(Guid.NewGuid(), profile, target.Window.Handle,
            target.Window.Process, target.ProcessStart, target.ApplicationProcess, target.ApplicationStart,
            target.Executable, null, DateTimeOffset.UtcNow.AddMinutes(10), 12, 60,
            write.Checked && IsCalculator(target) && batch.Checked, write.Checked);
        desktopGrants[target.Window.Handle] = authorization;
        if (followed?.SameWindow(target) == true) dynamicSession = authorization;
        Log($"Granted {(write.Checked ? "supervised interaction" : "read-only access")} to {target.Application} · {target.Window.Title}.");
    }

    private async Task<bool> TryDesktopObjectiveAsync(string input)
    {
        var command = DesktopObjective.Parse(input);
        if (indicator is not { } panel) return false;
        var transfer = CalculationTransfer.Parse(input);
        if (command is null && transfer is null) return false;
        assigning = true;
        try { panel.Objective(input); }
        finally { assigning = false; }
        using var request = CancellationTokenSource.CreateLinkedTokenSource(session.Token);
        activeTask = request;
        request.CancelAfter(TimeSpan.FromSeconds(transfer is null ? 60 : 150));
        var token = request.Token;
        int previousPrompts = panel.ApprovalPrompts;
        int previousApprovalClicks = panel.ApprovalClicks;
        int previousClarificationClicks = clarificationClicks;
        int previousWindowSelections = manualWindowSelections;
        transferStage = "preparation";
        int previousQuestions = destinationQuestions;
        bool taskReview = transfer?.Calculation != null && reviewCalculationAsTask.Checked;
        objectiveClock = System.Diagnostics.Stopwatch.StartNew();
        objectiveDispatchMs = null;
        bool transferVerified = false;
        busy = true;
        plan.Enabled = false;
        try
        {
            var snapshot = await Task.Run(Desktop.Inventory, token);
            token.ThrowIfCancellationRequested();
            var visible = snapshot.Windows.Where(WithinObservation).ToArray();
            if (transfer is not null)
            {
                await TransferCalculationAsync(input, transfer, visible, panel, token);
                transferVerified = true;
                return true;
            }
            if (command!.Operation == DesktopOperation.DiscoverApplication)
            {
                Log("Report: " + (visible.Length == 0 ? "No ordinary windows are available in this scope."
                    : string.Join(", ", visible.Select(w => w.Application).Distinct(StringComparer.OrdinalIgnoreCase).Take(20))));
                return true;
            }
            if (command.Operation == DesktopOperation.ObserveWindow)
            {
                var active = snapshot.Active ?? (Desktop.ForegroundIsOwnProcess() ? followed : null);
                Log("Report: " + (active != null && WithinObservation(active)
                    ? $"Active application is {active.Application}, window {active.Window.Title}." : "No active application in this scope."));
                return true;
            }
            if (command.Operation == DesktopOperation.LaunchAuthorizedApplication)
            {
                if (!hotkey || SelectedMode == Mode.Observe || currentScope != ObservationScope.EntireDesktop)
                    throw new UnauthorizedAccessException("Launching requires action authority, entire-desktop observation and the emergency shortcut.");
                var app = command.Application?.ToLowerInvariant() switch
                {
                    "calculator" => AppKind.Calculator,
                    "notepad" => AppKind.Notepad,
                    _ => throw new UnauthorizedAccessException("Supported launches are Calculator and a disposable Notepad document.")
                };
                phase = OperatorState.AwaitingApproval;
                if (!await panel.ConfirmAsync($"Open {app} using the built-in Windows launcher?", token)) return true;
                token.ThrowIfCancellationRequested();
                expectedDesktopTransition = true;
                phase = OperatorState.Executing;
                Task<(WindowChoice Window, AppGrant Grant)> pendingLaunch;
                using (var launchGuard = new InputGuard())
                using (var dispatch = CancellationTokenSource.CreateLinkedTokenSource(token, launchGuard.Interrupted))
                {
                    // The guard protects the one launch dispatch. The rest of the operation only observes
                    // Windows' result and never attempts to retake the foreground.
                    pendingLaunch = AppScope.Launch(app, token, restoreForeground: false,
                        beforeDispatch: () =>
                        {
                            dispatch.Token.ThrowIfCancellationRequested();
                            if (Desktop.Foreground != snapshot.Foreground && !Desktop.ForegroundIsOwnProcess())
                                throw new InvalidOperationException("Foreground changed before launch.");
                        });
                }
                var (window, fixture) = await pendingLaunch;
                var destination = Desktop.Describe(window) ?? throw new InvalidOperationException("Launched window is unavailable.");
                await Desktop.ObserveAsync(window, token);
                token.ThrowIfCancellationRequested();
                lastDesktopForeground = Desktop.Foreground;
                if (followed is { } old && old.Window.Handle != window.Handle) previousApplication = old;
                BindContext(followActive.Checked ? destination : null, cancelOperation: false);
                desktopFixtures[window.Handle] = fixture;
                Log($"Verified {destination.Application} opened in the foreground. Grant window access for further operations.");
                return true;
            }
            var matches = command.Application is null
                ? visible.Where(w => previousApplication?.SameWindow(w) == true).ToArray()
                : visible.Where(w => MatchesApplication(w, command.Application)).ToArray();
            if (matches.Length != 1)
                throw new InvalidOperationException(matches.Length == 0 ? "No matching ordinary window in this scope." :
                    "Multiple matching windows. Specify an exact window title.");
            var target = matches[0];
            if (command.Operation == DesktopOperation.LocateWindow)
            {
                Log($"Report: {target.Application} · {target.Window.Title} · {target.Bounds}.");
                return true;
            }
            if (!hotkey || SelectedMode != Mode.Supervised || !desktopGrants.TryGetValue(target.Window.Handle, out var authorization) ||
                !AllowsActivation(target, authorization))
                throw new UnauthorizedAccessException("Grant supervised interaction for the destination window first.");
            phase = OperatorState.AwaitingApproval;
            if (!await panel.ConfirmAsync($"Activate {target.Application} · {target.Window.Title}\n{target.Executable}", token)) return true;
            using var guard = new InputGuard();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, guard.Interrupted);
            var actionToken = linked.Token;
            await Task.Delay(140, actionToken);
            var live = Desktop.Describe(target.Window);
            if (live is null || !live.SameWindow(target) || !WithinObservation(live) ||
                !AllowsActivation(live, authorization) ||
                (Desktop.Foreground != snapshot.Foreground && !Desktop.ForegroundIsOwnProcess()))
                throw new UnauthorizedAccessException("Window, grant or foreground changed during approval.");
            actionToken.ThrowIfCancellationRequested();
            ConsumeDesktopAction(target);
            if (dynamicSession?.SessionId == authorization.SessionId) dynamicSession = desktopGrants[target.Window.Handle];
            expectedDesktopTransition = true;
            phase = OperatorState.Executing;
            if (!Desktop.RestoreFocus(target.Window)) throw new InvalidOperationException("Windows refused to activate the destination.");
            await Task.Delay(160, actionToken);
            var observed = await Desktop.ObserveAsync(target.Window, actionToken);
            if (!Desktop.IsCurrent(target.Window) || Desktop.Describe(target.Window)?.SameWindow(target) != true ||
                observed.Window != target.Window.Handle || observed.Process != target.Window.Process)
                throw new InvalidOperationException("Foreground activation could not be verified.");
            Log($"Verified foreground: {target.Application} · {observed.Title}.");
        }
        catch (OperationCanceledException) { if (consent) Log("Desktop operation interrupted. Inspect the destination before retrying."); }
        catch (Exception ex) when (!token.IsCancellationRequested) { Log("Stopped: " + ex.Message); }
        catch (Exception) when (token.IsCancellationRequested) { }
        finally
        {
            expectedDesktopTransition = false;
            activeTask = null;
            busy = false;
            if (transfer != null && objectiveClock is { } timing)
            {
                string firstAction = objectiveDispatchMs is { } ms ? $"{ms} ms" : "none";
                string outcome = transferVerified ? "verified" : "incomplete";
                string review = taskReview ? "task review" : "individual review";
                var measure = $"{DateTime.Now:HH:mm:ss}  Transfer benchmark · {review} · {outcome} · " +
                    $"{panel.ApprovalPrompts - previousPrompts} approval prompts · " +
                    $"{destinationQuestions - previousQuestions} destination questions · " +
                    $"{panel.ApprovalClicks - previousApprovalClicks + clarificationClicks - previousClarificationClicks} measured review clicks · " +
                    $"{manualWindowSelections - previousWindowSelections} manual window selections · " +
                    $"first action {firstAction} · total {timing.ElapsedMilliseconds} ms · last stage {transferStage}";
                history.AppendText(measure + Environment.NewLine);
                if (Environment.GetEnvironmentVariable("GROUNDPILOT_USABILITY_REPORT") is { } report &&
                    Path.IsPathFullyQualified(report) && !report.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    try { File.AppendAllText(report, measure + Environment.NewLine); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    { history.AppendText("Could not write the requested usability report." + Environment.NewLine); }
                }
            }
            objectiveClock = null;
            objectiveDispatchMs = null;
            if (consent) { phase = OperatorState.Observing; plan.Enabled = true; nextInventory = default; }
        }
        return true;
    }

    private bool AllowsActivation(DesktopWindow window, AuthorizedSession authorization) =>
        desktopGrants.TryGetValue(window.Window.Handle, out var live) && live == authorization &&
        authorization.AllowWrite && authorization.Profile.AllowsCategory(ActionRisk.Navigation) &&
        authorization.RemainingActions > 0 && authorization.Started == window.ProcessStart &&
        authorization.Owner == window.ApplicationProcess && authorization.OwnerStart == window.ApplicationStart &&
        authorization.Process == window.Window.Process && authorization.Window == window.Window.Handle &&
        authorization.IsActiveAt(DateTimeOffset.UtcNow) &&
        ProfileRegistry.VerifyIdentity(authorization.Profile, window.Executable, window.Package);

    private static bool MatchesApplication(DesktopWindow window, string name) =>
        string.Equals(window.Application, name, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(window.Window.Title, name, StringComparison.OrdinalIgnoreCase) ||
        (name.Equals("Calculator", StringComparison.OrdinalIgnoreCase) &&
            window.Package == "Microsoft.WindowsCalculator_8wekyb3d8bbwe");
}
