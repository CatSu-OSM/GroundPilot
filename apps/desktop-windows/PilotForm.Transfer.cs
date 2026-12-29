using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed partial class PilotForm
{
    private async Task TransferCalculationAsync(string userObjective, CalculationTransfer transfer, DesktopWindow[] visible,
        CaptureIndicator panel, CancellationToken token)
    {
        if (!hotkey || SelectedMode != Mode.Supervised)
            throw new UnauthorizedAccessException("Enable supervised interaction and the emergency hotkey.");
        var source = FindCalculator();
        var destinations = visible.Where(w => desktopFixtures.TryGetValue(w.Window.Handle, out var fixture) &&
            fixture.App == AppKind.Notepad && fixture.Started == w.ProcessStart &&
            desktopGrants.TryGetValue(w.Window.Handle, out var authorized) && AllowsActivation(w, authorized)).ToArray();
        if (destinations.Length == 0)
            throw new UnauthorizedAccessException("Open a disposable Notepad document and grant it supervised access.");
        var destination = destinations.Length == 1 && transfer.Destination == CalculationDestination.Notepad
            ? destinations[0] : ChooseTransferDestination(destinations, panel, token);
        token.ThrowIfCancellationRequested();
        var sourceWindowGrant = desktopGrants[source.Window.Handle];
        var destinationWindowGrant = desktopGrants[destination.Window.Handle];
        var sourceGrant = FixtureGrant(source);
        var destinationGrant = FixtureGrant(destination);
        var calculation = transfer.Calculation is { } objective
            ? GoalPlanner.Build(objective, sourceGrant, DateTimeOffset.UtcNow) : null;
        var readPlan = calculation ?? GoalPlanner.Build("calculate 0 + 0", sourceGrant with { MaxActions = 16 }, DateTimeOffset.UtcNow);
        var readCommand = new TaskCommand(readPlan, readPlan.Steps.Length - 1);
        var budget = DateTimeOffset.UtcNow.AddSeconds(60);
        CalculationTaskAuthorization? taskApproval = null;
        TaskPlan? approvedWrite = null;
        if (calculation != null && reviewCalculationAsTask.Checked)
        {
            transferStage = "task authorization";
            phase = OperatorState.AwaitingApproval;
            var prompt = $"{userObjective}\nCalculator · {source.Window.Title}\nNotepad · {AppScope.Note(destinationGrant.Session)}\n" +
                $"Activate these two windows, perform the arithmetic, read the Calculator result, and write only the verified integer {calculation.Outcome} " +
                $"into the empty disposable note. Verify both displays. Limit {calculation.Steps.Length + 3} actions and up to 60 seconds after approval.";
            if (!await panel.ConfirmAsync(prompt, token))
                throw new OperationCanceledException("Calculation transfer declined.", token);
            token.ThrowIfCancellationRequested();
            RequirePinnedGrants();
            var approvedAt = DateTimeOffset.UtcNow;
            budget = new[] { approvedAt.AddSeconds(60), sourceGrant.Until, destinationGrant.Until }.Min();
            calculation = calculation with { Deadline = budget };
            approvedWrite = GoalPlanner.Build($"Write \"{calculation.Outcome}\"", destinationGrant, approvedAt) with { Deadline = budget };
            taskApproval = CalculationTaskAuthorization.Issue(calculation, approvedWrite, approvedAt);
        }

        using var execution = CancellationTokenSource.CreateLinkedTokenSource(token);
        var remaining = budget - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero) throw new UnauthorizedAccessException("Transfer permissions expired. Review the task again.");
        execution.CancelAfter(remaining);
        token = execution.Token;
        transferStage = "Calculator activation";
        await SwitchTo(source);
        if (calculation is not null)
        {
            transferStage = "calculation";
            await new TaskEngine().Run(source.Window, sourceGrant, calculation,
                (details, ct) => panel.ConfirmAsync($"{source.Window.Title}\n{details}", ct),
                () => RestoreBoundWindow(source), ReportProgress, token, () => ConsumeTransferAction(source), taskApproval);
        }
        transferStage = "Calculator readback";
        RequirePinnedGrants();
        if (!Desktop.IsCurrent(source.Window)) throw new InvalidOperationException("Calculator is unavailable.");
        AppScope.Validate(sourceGrant, source.Window);
        var result = await AutomationWorker.CallAsync(new(source.Window, Command: readCommand), token);
        string number = result.Evidence?.State ?? "";
        if (!CalculationTransfer.IsSafeNumber(number) ||
            calculation is not null && number != calculation.Outcome)
            throw new InvalidOperationException("Calculator did not expose the expected integer result.");
        if (taskApproval != null && !taskApproval.AcceptVerifiedResult(number, DateTimeOffset.UtcNow))
            throw new UnauthorizedAccessException("Calculator evidence did not satisfy the approved transfer. Review the result before continuing.");
        Log("Verified Calculator display: " + number + ".");

        transferStage = "Notepad activation";
        await SwitchTo(destination);
        var noteWindow = await VerifyDestinationTab();
        transferStage = "Notepad write";
        RequirePinnedGrants();
        var write = approvedWrite ?? GoalPlanner.Build($"Write \"{number}\"", destinationGrant, DateTimeOffset.UtcNow) with { Deadline = budget };
        await new TaskEngine().Run(noteWindow, destinationGrant, write,
            (details, ct) => panel.ConfirmAsync($"Transfer verified integer {number}\nFrom {source.Window.Title}\nTo {AppScope.Note(destinationGrant.Session)}\n{details}", ct),
            () => RestoreBoundWindow(destination), ReportProgress, token, () => ConsumeTransferAction(destination), taskApproval);
        RequirePinnedGrants();
        transferStage = "Notepad readback";
        var note = await AutomationWorker.CallAsync(new(noteWindow, Command: new TaskCommand(write, 0)), token);
        if (note.Evidence?.State != number)
            throw new InvalidOperationException("The disposable Notepad document did not independently verify the result.");
        Log($"Completed: verified Calculator result {number} and matching text in {AppScope.Note(destinationGrant.Session)}.");

        async Task<WindowChoice> VerifyDestinationTab()
        {
            RequirePinnedGrants();
            string expected = Path.GetFileNameWithoutExtension(AppScope.Note(destinationGrant.Session));
            string displayName = AppScope.Note(destinationGrant.Session);
            var current = await Desktop.ObserveAsync(destination.Window, token);
            if (current.Title.Contains(expected, StringComparison.OrdinalIgnoreCase))
                return destination.Window with { Title = current.Title };

            transferStage = "destination tab correction";
            phase = OperatorState.Verifying;
            destinationQuestions++;
            Log($"Select the authorized Notepad tab {displayName}. This task will continue when that tab is active.");
            var waitUntil = DateTimeOffset.UtcNow.AddSeconds(20);
            while (DateTimeOffset.UtcNow < waitUntil)
            {
                await Task.Delay(350, token);
                RequirePinnedGrants();
                if (!Desktop.IsCurrent(destination.Window)) continue;
                WindowChoice? active = Desktop.Windows(0).SingleOrDefault(w => w.Handle == destination.Window.Handle);
                if (active?.Title.Contains(expected, StringComparison.OrdinalIgnoreCase) != true) continue;
                current = await Desktop.ObserveAsync(active, token);
                if (!current.Title.Contains(expected, StringComparison.OrdinalIgnoreCase)) continue;
                Log("Verified the authorized disposable Notepad tab.");
                return active with { Title = current.Title };
            }
            throw new InvalidOperationException("The approved Notepad tab did not become active. Check the document and review a new transfer.");
        }

        void RequirePinnedGrants()
        {
            token.ThrowIfCancellationRequested();
            if (!consent || SelectedMode != Mode.Supervised ||
                !desktopGrants.TryGetValue(source.Window.Handle, out var liveSource) || liveSource.SessionId != sourceWindowGrant.SessionId ||
                !desktopGrants.TryGetValue(destination.Window.Handle, out var liveDestination) ||
                liveDestination.SessionId != destinationWindowGrant.SessionId ||
                !liveSource.IsActiveAt(DateTimeOffset.UtcNow) || !liveDestination.IsActiveAt(DateTimeOffset.UtcNow) ||
                !WithinObservation(source) || !WithinObservation(destination) ||
                Desktop.Describe(source.Window)?.SameWindow(source) != true ||
                Desktop.Describe(destination.Window)?.SameWindow(destination) != true ||
                !desktopFixtures.TryGetValue(destination.Window.Handle, out var document) || document.Session != destinationGrant.Session)
                throw new UnauthorizedAccessException("A selected window or grant changed. Review the task and authorize it again.");
        }

        void ConsumeTransferAction(DesktopWindow target)
        {
            RequirePinnedGrants();
            ConsumeDesktopAction(target);
        }

        DesktopWindow FindCalculator()
        {
            var candidates = visible.Where(w => w.Package == "Microsoft.WindowsCalculator_8wekyb3d8bbwe" &&
                desktopGrants.TryGetValue(w.Window.Handle, out var grant) && AllowsActivation(w, grant)).ToArray();
            return candidates.Length == 1 ? candidates[0] : throw new UnauthorizedAccessException(
                "Grant supervised access to exactly one verified Calculator window.");
        }

        AppGrant FixtureGrant(DesktopWindow w)
        {
            var fixture = w.SameWindow(source) ? CalculatorGrant(w) : desktopFixtures[w.Window.Handle];
            var authorization = desktopGrants[w.Window.Handle];
            return fixture with
            {
                Edit = fixture.App == AppKind.Notepad,
                Batch = fixture.App == AppKind.Calculator && authorization.BatchApproval,
                Until = authorization.ExpiresAt,
                MaxActions = authorization.RemainingActions - (reviewCalculationAsTask.Checked || !Desktop.IsCurrent(w.Window) ? 1 : 0),
                Seconds = authorization.MaxSeconds
            };
        }

        async Task SwitchTo(DesktopWindow target)
        {
            RequirePinnedGrants();
            if (Desktop.IsCurrent(target.Window)) return;
            long foreground = Desktop.Foreground;
            if (taskApproval is null)
            {
                phase = OperatorState.AwaitingApproval;
                if (!await panel.ConfirmAsync($"Activate {target.Application}\n{target.Window.Title}\n{target.Executable}", token))
                    throw new OperationCanceledException("Activation declined.", token);
            }
            else if (!taskApproval.ReserveActivation(target.SameWindow(source) ? sourceGrant : destinationGrant, DateTimeOffset.UtcNow))
                throw new UnauthorizedAccessException("This window activation is outside the approved transfer.");
            using var guard = new InputGuard();
            using var action = CancellationTokenSource.CreateLinkedTokenSource(token, guard.Interrupted);
            await Task.Delay(140, action.Token);
            if (Desktop.Foreground != foreground && !Desktop.ForegroundIsOwnProcess())
                throw new InvalidOperationException("Foreground changed during approval.");
            action.Token.ThrowIfCancellationRequested();
            ConsumeTransferAction(target);
            expectedDesktopTransition = true;
            phase = OperatorState.Executing;
            try
            {
                if (!Desktop.RestoreFocus(target.Window)) throw new InvalidOperationException("Windows refused activation.");
                await Task.Delay(160, action.Token);
                var observed = await Desktop.ObserveAsync(target.Window, action.Token);
                if (Desktop.Describe(target.Window)?.SameWindow(target) != true || observed.Window != target.Window.Handle ||
                    !Desktop.IsCurrent(target.Window)) throw new InvalidOperationException("Destination changed after activation.");
                lastDesktopForeground = Desktop.Foreground;
                if (followed is { } old && old.Window.Handle != target.Window.Handle) previousApplication = old;
                BindContext(followActive.Checked ? target : null, cancelOperation: false);
                Log($"Verified foreground: {target.Application} · {observed.Title}.");
            }
            finally { expectedDesktopTransition = false; }
        }

        void ReportProgress(OperatorState state, string message)
        {
            if (token.IsCancellationRequested) return;
            phase = state == OperatorState.Completed ? OperatorState.Verifying : state;
            if (state != OperatorState.Completed) Log(message);
        }
    }

    private DesktopWindow ChooseTransferDestination(DesktopWindow[] destinations, CaptureIndicator panel, CancellationToken token)
    {
        transferStage = "destination clarification";
        destinationQuestions++;
        Log("Choose which authorized disposable Notepad document should receive the original calculation result.");
        using var dialog = new Form { Text = "Choose the destination document", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(520, 190), MinimizeBox = false, MaximizeBox = false };
        Desktop.ExcludeFromCapture(dialog.Handle);
        var documents = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 475 };
        foreach (var destination in destinations) documents.Items.Add(AppScope.Note(desktopFixtures[destination.Window.Handle].Session));
        var select = new Button { Text = "Continue", AutoSize = true, Enabled = false, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        documents.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) clarificationClicks++; };
        select.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) clarificationClicks++; };
        documents.SelectedIndexChanged += (_, _) => select.Enabled = documents.SelectedIndex >= 0;
        var content = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), WrapContents = false,
            FlowDirection = FlowDirection.TopDown };
        content.Controls.AddRange([
            new Label { AutoSize = true, MaximumSize = new(475, 0),
                Text = "Which authorized disposable document should receive the calculation result?" },
            documents, select, cancel
        ]);
        dialog.Controls.Add(content);
        dialog.CancelButton = cancel;
        using var revoke = token.Register(() =>
        {
            if (!dialog.IsDisposed && dialog.IsHandleCreated) dialog.BeginInvoke(() => dialog.Close());
        });
        if (dialog.ShowDialog(panel) != DialogResult.OK || documents.SelectedIndex < 0)
            throw new OperationCanceledException("Destination selection cancelled.", token);
        token.ThrowIfCancellationRequested();
        return destinations[documents.SelectedIndex];
    }

    private static AppGrant CalculatorGrant(DesktopWindow window)
    {
        using var host = System.Diagnostics.Process.GetProcessById(window.Window.Process);
        using var owner = AppScope.Owner(AppKind.Calculator, window.Window, host);
        string executable = AppScope.Identity(AppKind.Calculator, owner);
        if (owner.Id != window.ApplicationProcess || owner.StartTime.ToFileTimeUtc() != window.ApplicationStart ||
            host.StartTime.ToFileTimeUtc() != window.ProcessStart ||
            !StringComparer.OrdinalIgnoreCase.Equals(executable, window.Executable))
            throw new UnauthorizedAccessException("Calculator identity changed.");
        var sessionId = Guid.NewGuid();
        return new(sessionId, AppKind.Calculator, executable, host.Id, window.ProcessStart, window.Window.Handle,
            AppScope.Root(sessionId), false, false, false, DateTimeOffset.UtcNow, Owner: owner.Id,
            OwnerStart: window.ApplicationStart);
    }

    private bool RestoreBoundWindow(DesktopWindow target)
    {
        if (Desktop.Describe(target.Window) is not { } fresh || !fresh.SameWindow(target) ||
            !desktopGrants.TryGetValue(target.Window.Handle, out var grant) || !AllowsActivation(fresh, grant)) return false;
        return Desktop.IsCurrent(target.Window) || Desktop.ForegroundIsOwnProcess() && Desktop.RestoreFocus(target.Window);
    }

    private void ConsumeDesktopAction(DesktopWindow target)
    {
        if (!consent || SelectedMode != Mode.Supervised || Desktop.Describe(target.Window) is not { } fresh ||
            !fresh.SameWindow(target) || !WithinObservation(fresh) ||
            !desktopGrants.TryGetValue(target.Window.Handle, out var authorization) || !AllowsActivation(fresh, authorization))
            throw new UnauthorizedAccessException("Destination identity, observation scope or action grant changed.");
        objectiveDispatchMs ??= objectiveClock?.ElapsedMilliseconds;
        var updated = authorization with { ActionsUsed = authorization.ActionsUsed + 1 };
        desktopGrants[target.Window.Handle] = updated;
        if (dynamicSession?.SessionId == authorization.SessionId) dynamicSession = updated;
    }
}
