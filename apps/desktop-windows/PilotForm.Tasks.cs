using System.Diagnostics;
using GroundPilot.Core;
namespace GroundPilot.Windows;

internal sealed partial class PilotForm
{
    private AppGrant? grant;
    private AuthorizedSession? dynamicSession;
    private CancellationTokenSource? activeTask;
    private bool opening;
    private void Correct()
    {
        if(!busy || activeTask==null) return;
        phase=OperatorState.Paused;
        activeTask.Cancel();
    }

    private async void OpenProfile(AppKind app)
    {
        if(opening || busy) return;
        Stop();
        opening=true;
        session=new();
        var ct=session.Token;
        try
        {
            phase=OperatorState.Preparing;
            Log($"Opening {app} for a supervised session…");
            var (target,proposal)=await AppScope.Launch(app,ct);
            ct.ThrowIfCancellationRequested();
            windows.Items.Clear();
            windows.Items.Add(target);
            windows.SelectedIndex=0;
            mode.SelectedIndex=(int)Mode.Supervised;
            task.Text=app switch {
                AppKind.Notepad=>"Write a short test message and correct the spelling",
                AppKind.Explorer=>"Find Sample.txt in the test folder",
                _=>"Calculate 12 plus 7" };
            grant=proposal;
            ReviewProfile();
        }
        catch(OperationCanceledException) { }
        catch(Exception ex) { Log(ex.Message); }
        finally { opening=false; }
    }

    private void ReviewProfile()
    {
        if(grant is not { } proposal || Selected is not { } target)
        {
            Log("No session permission. Choose New Notepad, Test folder or Calculator.");
            return;
        }
        if(busy) { Correct(); return; }
        using var dialog=new Form { Text="Application permissions",Width=570,Height=495,StartPosition=FormStartPosition.CenterParent };
        var layout=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(14) };
        string permissions=proposal.App switch {
            AppKind.Notepad=>"Disposable document only · Ctrl+A, End, X, Ctrl+Z, Alt+E, Esc. Export creates Result.txt once.",
            AppKind.Explorer=>"Test folder only · navigate to Examples, List or Details, sort by name or size, select Sample.txt. No shortcuts.",
            _=>"Standard Calculator buttons only · clear current display, numbers, +, −, ×, equals. No shortcuts." };
        var edit=new CheckBox{Text="Allow text editing",Checked=proposal.Edit,AutoSize=true,Visible=proposal.App==AppKind.Notepad};
        var save=new CheckBox{Text="Allow a separately approved export",Checked=proposal.Save,AutoSize=true,Visible=proposal.App==AppKind.Notepad};
        var batch=new CheckBox{Text="Allow one approval per bounded task",Checked=proposal.Batch,AutoSize=true};
        var count=new NumericUpDown{Minimum=1,Maximum=16,Value=proposal.MaxActions};
        var seconds=new NumericUpDown{Minimum=5,Maximum=90,Value=proposal.Seconds};
        var allow=new Button{Text="Grant and capture",AutoSize=true,DialogResult=DialogResult.OK};
        var revoke=new Button{Text="Revoke and reset",AutoSize=true,DialogResult=DialogResult.Cancel};
        var buttons=new FlowLayoutPanel{AutoSize=true};
        buttons.Controls.AddRange([allow,revoke]);
        layout.Controls.AddRange([new Label{AutoSize=true,MaximumSize=new(490,0),UseMnemonic=false,
            Text=$"{proposal.App} · PID {proposal.Owner} · window {proposal.Window}\n{proposal.Exe}\n"+
                (proposal.App==AppKind.Calculator?"":proposal.Folder+"\n")+permissions+
                "\n10 minutes. All other operations denied. Stop revokes access."},
            edit,save,batch,new Label{Text="Maximum actions",AutoSize=true},count,
            new Label{Text="Seconds per task",AutoSize=true},seconds,buttons]);
        dialog.Controls.Add(layout);
        if(dialog.ShowDialog(this)!=DialogResult.OK || grant!=proposal) { Stop(); return; }
        Stop();
        grant=proposal with {Edit=edit.Checked, Save=edit.Checked && save.Checked, Batch=batch.Checked,
            MaxActions=(int)count.Value, Seconds=(int)seconds.Value,Until=DateTimeOffset.UtcNow.AddMinutes(10)};
        StartCapture();
        if (!consent) { grant=null; return; }
        indicator?.Objective(task.Text);
        Desktop.RestoreFocus(target);
    }

    private async Task RunGoal(WindowChoice window,string objective,CancellationToken token,bool spoken)
    {
        if(grant is not { } scope || scope.Until<=DateTimeOffset.UtcNow || indicator is not { } panel)
            throw new UnauthorizedAccessException("Open an application profile and grant access first.");
        var timer=Stopwatch.StartNew();
        TaskPlan plan;
        string route="Built-in";
        if(scope.App==AppKind.Notepad && (objective.TrimStart().StartsWith("replace ",StringComparison.OrdinalIgnoreCase) ||
            objective.StartsWith("adapt ",StringComparison.OrdinalIgnoreCase)))
        {
            bool modelEdit=objective.StartsWith("adapt ",StringComparison.OrdinalIgnoreCase);
            if(!scope.Edit || modelEdit && (spoken || provider.SelectedIndex!=1))
                throw new UnauthorizedAccessException("Enable editing and select local Ollama for adaptive requests.");
            if(Desktop.Foreground==panel.Handle.ToInt64() || Desktop.Foreground==Handle.ToInt64())Desktop.RestoreFocus(window);
            var probe=GoalPlanner.Build("Write a test message",scope,DateTimeOffset.UtcNow);
            Task<WorkerReply> ReadNote()=>AutomationWorker.CallAsync(new(window,Command:new(probe,0)),token);
            var initial=await ReadNote();
            string source=initial.Evidence!.State;
            if(modelEdit)
            {
                var stamp=revision;
                objective=await new OllamaPlanner(model.Text.Trim()).SuggestEdits(objective,source,initial.Snapshot!,scope,
                    screenText?.Regions.Take(12).Select(r=>r.Text).ToArray()??[],events.Where(x=>x.Contains("verified")).TakeLast(3).ToArray(),token);
                var fresh=await ReadNote();
                if(stamp!=revision || fresh.Evidence!=initial.Evidence || fresh.Snapshot!.Title!=initial.Snapshot!.Title)
                    throw new InvalidOperationException("Note changed. Review and replan.");
            }
            route=modelEdit?"Local model edits":"Observed text edits";
            plan=GoalPlanner.Build(objective,scope,DateTimeOffset.UtcNow,source) with {Deadline=probe.Deadline};
        }
        else try { plan=GoalPlanner.Build(objective,scope,DateTimeOffset.UtcNow); }
        catch(FormatException) when(!spoken && provider.SelectedIndex==1)
        {
            route="Local translation";
            string translated=await new OllamaPlanner(model.Text.Trim()).TranslateAsync(scope.App,objective,token);
            token.ThrowIfCancellationRequested();
            plan=GoalPlanner.Build(translated,scope,DateTimeOffset.UtcNow);
            if(plan.Steps.Any(s=>s.Op==Operation.SaveCopy)) throw new UnauthorizedAccessException("Request saving directly.");
        }
        token.ThrowIfCancellationRequested();
        Log($"{route} plan · {timer.Elapsed.TotalMilliseconds:F1} ms · {plan.Steps.Length} steps");
        bool Restore()
        {
            if (grant!=scope || SelectedMode!=Mode.Supervised || !consent) return false;
            if(Desktop.IsCurrent(window)) return true;
            return (Desktop.Foreground==Handle.ToInt64() || Desktop.Foreground==panel.Handle.ToInt64()) &&
                Desktop.RestoreFocus(window);
        }
        await new TaskEngine().Run(window,scope,plan,panel.ConfirmAsync,Restore,
            (next,message)=> { if(!token.IsCancellationRequested) { phase=next; Log(message); } },token);
    }

    private void AuthorizeSelectedWindow()
    {
        if (busy) { Correct(); return; }
        if (Selected is not { } target)
        {
            Log("Select a window first.");
            return;
        }
        string exe;
        string? family;
        int ownerPid;
        long ownerStart;
        try
        {
            (exe, family, ownerPid, ownerStart) = SemanticAdapter.InspectWindowIdentity(target);
        }
        catch (Exception ex)
        {
            Log("Cannot authorize window: " + ex.Message);
            return;
        }

        using var dialog = new Form { Text = "Authorize window profile", Width = 570, Height = 460, StartPosition = FormStartPosition.CenterParent };
        var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(14) };
        var allowWrite = new CheckBox { Text = "Allow bounded control interaction (non-restricted controls only)", Checked = false, AutoSize = true };
        var batch = new CheckBox { Text = "Allow batch? (Off: per-step approval required)", Checked = false, AutoSize = true, Enabled = false };
        var count = new NumericUpDown { Minimum = 1, Maximum = 16, Value = 8 };
        var seconds = new NumericUpDown { Minimum = 10, Maximum = 90, Value = 60 };
        var allow = new Button { Text = "Grant and capture", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true };
        buttons.Controls.AddRange([allow, cancel]);
        layout.Controls.AddRange([
            new Label {
                AutoSize = true, MaximumSize = new(490, 0), UseMnemonic = false,
                Text = $"Window: {target.Title}\nPID {ownerPid} · Handle {target.Handle}\nExecutable: {exe}\n" +
                       (family != null ? $"Package: {family}\n" : "") +
                       "Default is Read-Only. Enabling interaction permits semantic UIA controls (buttons, text, checkboxes, sliders, lists, tabs, menus) and separately approved single visual clicks on visible custom-drawn controls, while blocking sensitive/destructive labels and controls. 10 minutes max."
            },
            allowWrite, batch,
            new Label { Text = "Maximum actions", AutoSize = true }, count,
            new Label { Text = "Seconds per task", AutoSize = true }, seconds,
            buttons
        ]);
        dialog.Controls.Add(layout);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        Stop();
        // Change the mode before the session exists: the mode handler calls Stop() when a session is present.
        mode.SelectedIndex = (int)Mode.Supervised;
        var profile = allowWrite.Checked
            ? ProfileRegistry.SupervisedControls("user-authorized-controls", Path.GetFileNameWithoutExtension(exe), exe, family, allowWrite: true)
            : ProfileRegistry.ReadOnlyDefault(exe, family, Path.GetFileNameWithoutExtension(exe) + " (Read-Only)");
        dynamicSession = new AuthorizedSession(
            Guid.NewGuid(), profile, target.Handle, target.Process, ownerStart, ownerPid, ownerStart,
            exe, null, DateTimeOffset.UtcNow.AddMinutes(10), (int)count.Value, (int)seconds.Value,
            BatchApproval: false, AllowWrite: allowWrite.Checked);
        StartCapture();
        if (!consent) { dynamicSession = null; return; }
        indicator?.Objective(task.Text);
        Desktop.RestoreFocus(target);
    }

    private async Task RunDynamicGoal(WindowChoice window, string objective, CancellationToken token, bool spoken)
    {
        if (dynamicSession is not { } active || active.ExpiresAt <= DateTimeOffset.UtcNow || indicator is not { } panel)
            throw new UnauthorizedAccessException("Authorize a window profile first.");

        bool Restore()
        {
            if (dynamicSession != active || SelectedMode != Mode.Supervised || !consent) return false;
            if (Desktop.IsCurrent(window)) return true;
            return (Desktop.Foreground == Handle.ToInt64() || Desktop.Foreground == panel.Handle.ToInt64()) &&
                   Desktop.RestoreFocus(window);
        }

        string trimmed = objective.TrimStart();
        if (VisualGrounding.IsVisualClickObjective(trimmed))
        {
            await RunVisualGrounding(window, active, trimmed[VisualGrounding.VisualClickPrefix.Length..].Trim(), Restore, token);
            return;
        }

        OllamaDynamicPlanner? modelPlanner = provider.SelectedIndex == 1 && !string.IsNullOrWhiteSpace(model.Text)
            ? new OllamaDynamicPlanner(model.Text.Trim())
            : null;

        var result = await new DynamicTaskEngine().RunAsync(
            window, active, objective, modelPlanner,
            () => screenText?.Regions.Take(12).Select(r => r.Text).ToArray(),
            panel.ConfirmAsync, Restore,
            (next, message) => { if (!token.IsCancellationRequested) { phase = next; Log(message); } },
            token,
            requirementUpdate: text => indicator?.Requirements(text),
            onVerified: record => { verifiedActions.Add(record); UpdateUnified(); },
            metrics: routeMetrics);

        Log($"Dynamic ({result.Status}): {result.Summary} · total {result.TotalMs:F0} ms (inference {result.TotalInferenceMs:F0} ms, dispatch {result.TotalDispatchMs:F0} ms)");
        Log($"Route metrics · {routeMetrics.Summary()}");
        if (!result.Completed) phase = OperatorState.Failed;
    }

    private async Task RunVisualGrounding(WindowChoice window, AuthorizedSession active, string description, Func<bool> restore, CancellationToken token)
    {
        if (indicator is not { } panel) throw new InvalidOperationException("Floating panel unavailable.");
        if (provider.SelectedIndex != 1 || string.IsNullOrWhiteSpace(model.Text) || !visionEnabled.Checked)
            throw new UnauthorizedAccessException("Select local Ollama and enable the local vision option for visual grounding.");
        Highlight? outline = null;
        void ShowOverlay(VisualTargetProposal? proposal)
        {
            outline?.Dispose();
            outline = null;
            if (proposal?.WindowBounds is not { } bounds) return;
            try
            {
                var region = proposal.WindowRegion;
                outline = new Highlight(new Rectangle(bounds.X + region.X - 4, bounds.Y + region.Y - 4, region.Width + 8, region.Height + 8), Color.Orange);
                _ = outline.Handle;
                outline.ShowWithoutTakingFocus();
            }
            catch (Exception ex) { Log("Overlay unavailable: " + ex.Message); }
        }
        // FreshFrame contract: each call returns a new capture timestamped now; Revision changes only when pixels change.
        var frameSession = Guid.NewGuid();
        long frameId = 0, frameRevision = 0;
        byte[] lastPixels = [];
        try
        {
            var engine = new VisualGroundingEngine();
            var result = await engine.RunAsync(
                window, active, description,
                async ct =>
                {
                    // Static windows can stop producing new WGC frames, so take a fresh screen capture of the window.
                    if (!Desktop.IsCurrent(window)) return null;
                    var obs = await Desktop.ObserveAsync(window, ct);
                    if (obs.Bounds is not { } b) return null;
                    using var bmp = new Bitmap(b.Width, b.Height);
                    using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.X, b.Y, 0, 0, new Size(b.Width, b.Height));
                    // Hash only the visible frame: transparent window-frame margins and rounded corners show
                    // whatever is behind the window (such as GroundPilot's own scrolling log), not the target.
                    var insets = Desktop.VisibleFrameInsets(window.Handle);
                    var hashArea = VisualGrounding.FrameHashArea(b.Width, b.Height,
                        insets.Left, insets.Top, insets.Right, insets.Bottom, CornerMargin);
                    byte[] pixels = hashArea is { } area
                        ? PixelHash(bmp, new Rectangle(area.X, area.Y, area.Width, area.Height))
                        : PixelHash(bmp);
                    if (!pixels.AsSpan().SequenceEqual(lastPixels)) { lastPixels = pixels; frameRevision++; }
                    var info = Desktop.FrameGeometry(window, frameSession, ++frameId, DateTimeOffset.UtcNow, b.Width, b.Height);
                    byte[] png = await Task.Run(() => EncodeVisionImage(bmp, ct), ct);
                    return new FreshFrame(info, frameRevision, png);
                },
                new OllamaPlanner(model.Text.Trim()),
                (proposal, ct) =>
                {
                    string details = $"Visual target · {proposal.Confidence:P0} confidence\n{proposal.Description}\n" +
                                     $"Region: {proposal.WindowRegion.X},{proposal.WindowRegion.Y} {proposal.WindowRegion.Width}×{proposal.WindowRegion.Height}\n" +
                                     "Approve one left click at the marked target?";
                    return panel.ConfirmAsync(details, ct);
                },
                restore, ShowOverlay,
                (next, message) => { if (!token.IsCancellationRequested) { phase = next; Log(message); } },
                token);
            Log($"Visual grounding ({result.Status}): {result.Detail} · vision {result.VisionMs:F0} ms · approval {result.ApprovalMs:F0} ms · dispatch {result.DispatchMs:F0} ms · verify {result.VerificationMs:F0} ms");
            if (result.Completed && result.Proposal is { } target)
            {
                if (dynamicSession == active) dynamicSession = active with { ActionsUsed = active.ActionsUsed + 1 };
                verifiedActions.Add(new VerifiedActionRecord("visual_click", target.Description, result.Detail, DateTimeOffset.UtcNow));
                UpdateUnified();
            }
            if (!result.Completed) phase = OperatorState.Failed;
        }
        finally { outline?.Dispose(); outline = null; }
    }

    private const int CornerMargin = 8;

    private static byte[] PixelHash(Bitmap bitmap, Rectangle? area = null)
    {
        var region = area ?? new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        // Lock the full bitmap and copy only the rows of the selected region. A partial LockBits call
        // keeps the full-bitmap stride, so reading Stride * region.Height bytes from it overruns the region.
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = region.Width * 4;
            byte[] buffer = new byte[rowBytes * region.Height];
            for (int row = 0; row < region.Height; row++)
                System.Runtime.InteropServices.Marshal.Copy(
                    data.Scan0 + (region.Y + row) * data.Stride + region.X * 4, buffer, row * rowBytes, rowBytes);
            return System.Security.Cryptography.SHA256.HashData(buffer);
        }
        finally { bitmap.UnlockBits(data); }
    }
}
