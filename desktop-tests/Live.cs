using GroundPilot.Core;
using System.Diagnostics;
namespace GroundPilot.Windows;

internal static class Live
{
    [STAThread] static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args is ["--uia-worker"]) { AutomationWorker.Serve(); return; }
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
        await Task.Delay(1300);
        Console.WriteLine($"fg {Desktop.Foreground} expected {w.Handle} main {Handle} panel {indicator?.Handle} active {Desktop.IsCurrent(w)} frame {frame?.Id} UIA {observation?.Targets.Length} {inspectionError}");
        Console.WriteLine($"OCR {ocrError} {string.Join(" ",screenText?.Regions.Select(r=>r.Text)??[])}");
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
        var panel=indicator!;
        Require(hotkey && frame != null && first.Workspace, "Missing capture, hotkey or workspace.");
        panel.Activate();
        var controls=panel.Controls[0].Controls.Cast<Control>().ToArray();
        controls.OfType<TextBox>().Single().Text="type Panel trial then click Practice check";
        controls.OfType<Button>().Single(b=>b.Text=="Run").PerformClick();
        for(int n=0;n<80 && busy;n++){
            await Task.Delay(100);
            var ok=controls.OfType<Button>().Single(b=>b.Text=="Approve");
            if(ok.Visible) ok.PerformClick();
        }
        Console.WriteLine(history.Text);
        Require(edit.Text == "Panel trial" && demo.Controls.OfType<CheckBox>().Single().Checked, "Sequence failed.");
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
