using GroundPilot.Core;
using System.Diagnostics;
namespace GroundPilot.Windows;

internal static class Live
{
    static async Task Inference()
    {
        using var cts=new CancellationTokenSource();
        var planner=new OllamaPlanner("qwen3-vl:4b-instruct");
        var timer=Stopwatch.StartNew();
        var pending=planner.TranslateAsync(AppKind.Calculator,"add twelve and seven",cts.Token);
        await Task.Delay(1500);
        if(pending.IsCompleted) throw new Exception("No pending inference.");
        timer.Restart();
        cts.Cancel();
        try { await pending; throw new Exception("Accepted after cancellation."); }
        catch(OperationCanceledException) { Console.WriteLine($"Translation cancelled {timer.Elapsed.TotalMilliseconds:F1} ms"); }
        timer.Restart();
        var goal=await planner.TranslateAsync(AppKind.Calculator,"add twelve and seven",default);
        Console.WriteLine($"Translation {goal} in {timer.Elapsed.TotalMilliseconds:F1} ms");
    }
    [STAThread] static void Main(string[] args)
    {
        if(args is ["--tiny" or "--small"]) { try { ResidentSpeech.Serve(args[0]=="--tiny"); } catch { Environment.ExitCode=1; } return; }
        ApplicationConfiguration.Initialize();
        if(args is ["--task-reader"]) { TaskReader.Serve(); return; }
        if (args is ["--uia-worker"])
        {
            if(Environment.GetEnvironmentVariable("GP_TEST_CRASH")=="1") Environment.Exit(42);
            AutomationWorker.Serve();
            return;
        }
        if(args is ["--compare"]) { VoiceTrial.Compare().GetAwaiter().GetResult(); return; }
        if(args is ["--voice"] or ["--mic-once"])
        {
            if(args[0]=="--mic-once") VoiceTrial.Mic();
            else VoiceTrial.Benchmark().GetAwaiter().GetResult();
            return;
        }
        if (args is ["--inference"])
        {
            Inference().GetAwaiter().GetResult();
            return;
        }
        if (args is ["--desktop-observe", var fixture])
        {
            DesktopAwarenessTrial.RunAsync(Path.GetFullPath(fixture)).GetAwaiter().GetResult();
            return;
        }
        if (args is ["--dynamic"])
        {
            DynamicTrial.RunAll().GetAwaiter().GetResult();
            return;
        }
        if (args is ["--soak"] or ["--soak", _])
        {
            int minutes = args.Length == 2 && int.TryParse(args[1], out var parsed) && parsed is >= 1 and <= 120 ? parsed : 15;
            SoakTrial.RunAsync(minutes).GetAwaiter().GetResult();
            return;
        }
        if (args is ["--apps" or "--spoken", var profile])
        {
            using var form = args[0]=="--spoken" ? new PilotForm(new SyntheticInput()) : new PilotForm();
            form.Shown += async (_,_) =>
            {
                try { await form.RealTrial(Enum.Parse<AppKind>(profile)); }
                catch(Exception e) { Console.WriteLine(e); Environment.ExitCode=1; }
                finally { form.Close(); }
            };
            Application.Run(form);
            return;
        }
        if (args is not ["--demo"])
        {
            Console.WriteLine("Use --demo only on an idle test desktop. This sends real keyboard and mouse input.");
            Environment.ExitCode = 2;
            return;
        }
        var main = new PilotForm();
        main.Shown += async (_,_) =>
        {
            try { await main.Trial(); }
            catch (Exception e) { Console.WriteLine(e); Environment.ExitCode=1; }
            finally { main.Close(); }
        };
        Application.Run(main);
    }
}
internal sealed partial class PilotForm
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void mouse_event(uint flags, int x, int y, uint data, nuint extra);
    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }
    public async Task Trial()
    {
        await Task.Delay(400);
        OpenDemo();
        var w=Selected!;
        if(SetWindowDisplayAffinity(demo!.Handle,0x11))
        {
            try { Desktop.RequireOrdinaryWindow(w); throw new Exception("Protection FAILED"); }
            catch(InvalidOperationException ex){Console.WriteLine(ex.Message);}
            finally {SetWindowDisplayAffinity(demo.Handle,0);}
        }
        mode.SelectedIndex=2;
        ocrEnabled.Checked=true;
        StartCapture();
        await Task.Delay(400);
        demo!.TopMost=true; demo.Activate();
        Desktop.RestoreFocus(w);
        var edit=demo.Controls.OfType<TextBox>().Single();
        edit.Focus();
        for (int i=0;i<100 && !Desktop.IsCurrent(w);i++) await Task.Delay(200);
        await Task.Delay(1500);
        for(int i=0;i<20 && (screenText==null || observation==null);i++) await Task.Delay(150);
        Console.WriteLine($"fg {Desktop.Foreground} expected {w.Handle} main {Handle} panel {indicator?.Handle} active {Desktop.IsCurrent(w)} frame {frame?.Id} UIA {observation?.Targets.Length} {inspectionError}");
        Console.WriteLine($"OCR {ocrError} {string.Join(" ",screenText?.Regions.Select(r=>r.Text)??[])}");
        Environment.SetEnvironmentVariable("GP_TEST_CRASH","1");
        var failed=Desktop.ObserveAsync(w,default);
        Environment.SetEnvironmentVariable("GP_TEST_CRASH",null);
        try { await failed; throw new Exception("Worker unexpectedly survived."); }
        catch(IOException) { Console.WriteLine("Worker crash rejected."); }
        var first=await Desktop.ObserveAsync(w,default);
        Console.WriteLine(string.Join("|",first.Targets.Select(t=>$"{t.Kind}:{t.Label}:{t.Focused}")));
        if (Environment.GetEnvironmentVariable("GP_TEST_VISION") == "1")
        {
            task.Text="Locate the painted Visual test code 4827. Give its normalized bounding box.";
            model.Text="qwen3-vl:4b-instruct";
            indicator!.Activate();
            await Task.Delay(300);
            await DescribeFrameAsync(first,session.Token);
            picture.Refresh();
            Console.WriteLine($"Live vision {history.Text} {vision} frame={frame?.Width}x{frame?.Height}");
            return;
        }
        if (Environment.GetEnvironmentVariable("GP_TEST_PORTABLE") is { Length: > 0 } portable)
        {
            using var worker = Process.Start(new ProcessStartInfo(portable, "--uia-worker")
            {
                UseShellExecute=false, RedirectStandardInput=true, RedirectStandardOutput=true, CreateNoWindow=true
            })!;
            try
            {
                await worker.StandardInput.WriteLineAsync(System.Text.Json.JsonSerializer.Serialize(new WorkerRequest(w)));
                worker.StandardInput.Close();
                var reply = await worker.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(4));
                var snapshot = System.Text.Json.JsonSerializer.Deserialize<WorkerReply>(reply!)!.Snapshot;
                Require(snapshot?.Targets.Any(t => t.Label == "Demo text") == true, "Published worker failed.");
                Console.WriteLine($"Portable worker read {snapshot!.Targets.Length} controls.");
            }
            finally { if (!worker.HasExited) worker.Kill(); }
        }
        mode.SelectedIndex=(int)Mode.Guide;
        task.Text="highlight Toggle status";
        demo.Activate();
        for(int i=0;i<100 && !Desktop.IsCurrent(w);i++) await Task.Delay(150);
        indicator!.Activate();
        await Task.Delay(100);
        await PlanAsync();
        Console.WriteLine($"after guide fg={Desktop.Foreground} main={Handle} panel={indicator?.Handle} demo={demo.Handle}");
        Require(history.Text.Contains("Guidance displayed."),"Guide failed. "+history.Text);
        mode.SelectedIndex=(int)Mode.Copilot;
        var panel=indicator!;
        Require(hotkey && frame != null && first.Workspace, "Missing capture, hotkey or workspace.");
        panel.Activate();
        var controls=panel.Controls[0].Controls.Cast<Control>().ToArray();
        var quick=controls.OfType<TextBox>().Single();
        await Task.Delay(150);
        quick.Text="type Discard";
        controls.OfType<Button>().Single(b=>b.Text=="Run").PerformClick();
        await Task.Delay(120);
        Require(controls.OfType<Button>().Single(b=>b.Text=="Approve").Visible,"Expected pending approval. "+history.Text);
        quick.Text="type Panel trial then click Practice check";
        await Task.Delay(120);
        Require(!busy && phase==OperatorState.Paused && edit.Text=="","Old approval survived correction.");
        Console.WriteLine("Correction cancelled pending approval.");
        controls.OfType<Button>().Single(b=>b.Text=="Replan").PerformClick();
        for(int n=0;n<80 && busy;n++){
            await Task.Delay(100);
            var ok=controls.OfType<Button>().Single(b=>b.Text=="Approve");
            if(ok.Visible) ok.PerformClick();
        }
        Console.WriteLine(history.Text);
        Require(edit.Text == "Panel trial" && demo.Controls.OfType<CheckBox>().Single().Checked, "Sequence failed.");
        if(Environment.GetEnvironmentVariable("GP_TEST_STOP_ONLY")!="1")
        foreach(string command in new[]{"type abc","press ctrl+a","press backspace","press tab","click Toggle status","slider 45 Level","move Practice pad","tap Practice pad","double Practice pad","right Practice pad","scroll down Practice pad","scroll right Practice pad","drag Practice pad","press alt+p"})
        {
            if(command.StartsWith("press"))edit.Focus();
            await Task.Delay(100);
            var current=await Desktop.ObserveAsync(w,default);
            {
                var proposal=await new LocalPlanner().PlanAsync(command,current,[],default);
                var result=await engine.RunAsync(w,current,proposal,Mode.Copilot,true,Desktop.InputStamp,_=>{},default);
                Console.WriteLine($"{command} {result} {demo.Controls.OfType<Label>().Single().Text} edit={edit.Text}");
                Require(command switch {
                    "press ctrl+a" => edit.SelectionLength == 3,
                    "press backspace" => edit.Text == "",
                    "press alt+p" => demo.MainMenuStrip!.Items.OfType<ToolStripMenuItem>().Single().DropDown.Visible,
                    _ => result.Status == "verified"
                }, command + " failed.");
            }
        }
        demo.MainMenuStrip!.Items.OfType<ToolStripMenuItem>().Single().HideDropDown();
        edit.Focus();
        await Task.Delay(400);
        var pad=demo.Controls.OfType<PracticePad>().Single();
        var interfere = true;
        var timerWatch=new Stopwatch();
        pad.MouseDown+=async (_,_)=>{await Task.Delay(85);timerWatch.Restart();
            if (interfere) mouse_event(1, 1, 0, 0, 0);
            else { var message=Message.Create(Handle,0x312,7,0); WndProc(ref message); }};
        var obs=await Desktop.ObserveAsync(w,default);
        var drag=await new LocalPlanner().PlanAsync("drag Practice pad",obs,[],default);
        var stopped=await engine.RunAsync(w,obs,drag,Mode.Copilot,true,Desktop.InputStamp,_=>{},session.Token);
        timerWatch.Stop();
        await Task.Delay(80);
        Console.WriteLine($"Stopped {stopped} {timerWatch.ElapsedMilliseconds} ms buttons={MouseButtons} modifiers={ModifierKeys}");
        Require(stopped.Status=="interrupted" && MouseButtons==MouseButtons.None && ModifierKeys==Keys.None, "Interruption failed.");
        interfere=false;
        var observed=await Desktop.ObserveAsync(w,default);
        var changed=await new LocalPlanner().PlanAsync("type stale",observed,[],default);
        edit.Text="preserved";
        var stale=await engine.RunAsync(w,observed,changed,Mode.Copilot,true,Desktop.InputStamp,_=>{},default);
        Require(stale.Status=="failed" && edit.Text=="preserved", "Stale input dispatched.");
        panel.Activate();
        await Task.Delay(100);
        Require(!Desktop.IsCurrent(w),"Panel failed to take focus.");
        var lost=await engine.RunAsync(w,observed,changed,Mode.Copilot,true,Desktop.InputStamp,_=>{},default);
        Require(lost.Status=="failed","Lost focus accepted.");
        demo.Activate();
        await Task.Delay(150);
        using var cancellation=new CancellationTokenSource();
        var readingTask=Desktop.ObserveAsync(w,cancellation.Token);
        await Task.Delay(65);
        var watch=Stopwatch.StartNew();
        cancellation.Cancel();
        try { await readingTask; throw new Exception("Late response accepted."); }
        catch(OperationCanceledException) { Console.WriteLine($"UIA cancelled in {watch.ElapsedMilliseconds} ms"); }
        watch.Restart();
        try {
            var pending=AutomationWorker.CallAsync(new(w),default,450);
            Thread.Sleep(650);
            await pending;
            throw new Exception("Worker did not time out.");
        }catch(TimeoutException e){Console.WriteLine($"Stall {e.Message} {watch.ElapsedMilliseconds} ms");}
        watch.Restart();
        Console.WriteLine($"Recovery {(await Desktop.ObserveAsync(w,default)).Targets.Length} in {watch.ElapsedMilliseconds} ms");
        obs=await Desktop.ObserveAsync(w,default);
        stopped=await engine.RunAsync(w,obs,drag,Mode.Copilot,true,Desktop.InputStamp,_=>{},session.Token);
        timerWatch.Stop();
        await Task.Delay(80);
        Console.WriteLine($"Emergency {stopped} {timerWatch.ElapsedMilliseconds} ms buttons={MouseButtons}");
        Require(!consent && frame==null && stopped.Status=="cancelled" && MouseButtons==MouseButtons.None,"Emergency stop failed.");
    }
}
