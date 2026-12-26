using GroundPilot.Core;
namespace GroundPilot.Windows;
internal sealed partial class PilotForm
{
    private async Task PanelTrial(AppKind app)
    {
        Require(hotkey,"Hotkey unavailable.");
        OpenProfile(app);
        for(int i=0;i<160 && opening;i++)
        {
            await Task.Delay(200);
            var dialog=Application.OpenForms.Cast<Form>().SingleOrDefault(f=>f.Text=="Application permissions");
            if(dialog==null) continue;
            var controls=dialog.Controls[0].Controls.Cast<Control>();
            foreach(var option in controls.OfType<CheckBox>().Where(x=>x.Visible)) option.Checked=true;
            controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().First().PerformClick();
        }
        Console.WriteLine(history.Text);
        Require(grant?.App==app && consent,"Profile refused.");
        var panel=indicator!;
        for (int i=0;i<100 && observation==null;i++) await Task.Delay(150);
        Require(observation!=null,"No accessible target.");
        if(voiceInput is SyntheticInput audio) { await SpokenTrial(app,panel,audio); return; }
        var controls2=panel.Controls[0].Controls.OfType<Button>();
        Button Find(string text)=>controls2.Single(b=>b.Text==text);
        panel.Activate();
        Find("Run").PerformClick();
        await Task.Delay(250);
        Require(Find("Approve").Visible,"Missing approval. "+history.Text);
        Find("Pause").PerformClick();
        await Task.Delay(250);
        Require(!busy && phase==OperatorState.Paused && !Find("Approve").Visible,"Pause failed.");
        Find("Replan").PerformClick();
        for(int i=0;i<300 && busy;i++)
        {
            await Task.Delay(150);
            if(Find("Approve").Visible) Find("Approve").PerformClick();
        }
        Console.WriteLine(history.Text);
        Require(phase==OperatorState.Completed && history.Text.Contains("Verified "),"Task failed.");
        Find("Stop").PerformClick();
        Require(!consent && grant==null,"Grant survived Stop.");
        Console.WriteLine("Panel pause, replan, task completion and revocation passed.");
    }

    public async Task RealTrial(AppKind app)
    {
        await Task.Delay(300);
        if (voiceInput!=null || Environment.GetEnvironmentVariable("GP_TEST_PANEL")=="1")
        {
            await PanelTrial(app);
            return;
        }
        WindowState=FormWindowState.Minimized;
        var (window, grant) = await AppScope.Launch(app, default);
        Console.WriteLine($"{app} {grant.Exe} {grant.Folder}");
        await Task.Delay(900);
        AppScope.Validate(grant,window);
        grant=grant with {Edit=app==AppKind.Notepad,Save=app==AppKind.Notepad,Batch=true};
        string goal=app switch {
            AppKind.Notepad=>"Write a test message, correct spelling, undo, navigate menus and save",
            AppKind.Explorer=>"Find Sample.txt, sort by size and show list view",
            _=>"Calculate 12 + 7"
        };
        bool adaptive=Environment.GetEnvironmentVariable("GP_TEST_EDITS")=="1" && app==AppKind.Notepad;
        if(adaptive)
        {
            goal="Write \"blue teh kite\" then replace \"teh\" with \"the\" then replace \"blue\" with \"green\"";
            using var reader=new TaskReader();
            var command=new TaskCommand(GoalPlanner.Build(goal,grant,DateTimeOffset.UtcNow),0);
            for(int i=0;i<6;i++)
            {
                var watch=System.Diagnostics.Stopwatch.StartNew();
                await AutomationWorker.CallAsync(new(window,Command:command),default);
                double once=watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                await reader.Read(window,command,default);
                Console.WriteLine($"Read {i} one-shot {once:F1} resident {watch.Elapsed.TotalMilliseconds:F1}");
            }
        }
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var plan=GoalPlanner.Build(goal,grant,DateTimeOffset.UtcNow);
        Console.WriteLine($"Plan {timer.Elapsed.TotalMilliseconds:F1} ms");
        using var host=System.Diagnostics.Process.GetCurrentProcess();
        var cpu=host.TotalProcessorTime;
        bool interrupt=Environment.GetEnvironmentVariable("GP_TEST_INTERRUPT")=="1";
        bool injected=false, interrupted=false;
        try
        {
        var run=await new TaskEngine().Run(window,grant,plan,(_,_)=>Task.FromResult(true),
            ()=>Desktop.IsCurrent(window),(state,text)=>{
                Console.WriteLine($"{state} {text}");
                if (state==OperatorState.Interrupted) interrupted=true;
                if (interrupt && !injected && text.Contains("verified ·"))
                {
                    injected=true;
                    mouse_event(1,1,0,0,0);
                    timer.Restart();
                }
            },default);
        Require(!interrupt && run.Complete,"Incomplete or interruption missed.");
        if(adaptive && Environment.GetEnvironmentVariable("GP_TEST_MODEL")=="1")
        {
            var read=await AutomationWorker.CallAsync(new(window,Command:new(plan,0)),default);
            var source=read.Evidence!.State;
            timer.Restart();
            string proposed=await new OllamaPlanner("qwen3-vl:4b-instruct").SuggestEdits(
                "Change green to red and change kite to balloon. Keep everything else.",source,read.Snapshot!,grant,[],[run.Results.Last().Outcome],default);
            Console.WriteLine($"Proposed {proposed} in {timer.ElapsedMilliseconds} ms");
            var follow=GoalPlanner.Build(proposed,grant,DateTimeOffset.UtcNow,source);
            Require(follow.Outcome=="red the balloon","Unexpected objective");
            var revised=await new TaskEngine().Run(window,grant,follow,(_,_)=>Task.FromResult(true),
                ()=>Desktop.IsCurrent(window),(_,message)=>Console.WriteLine(message),default);
            Require(revised.Complete,"Adaptive plan failed.");
        }
        }
        catch(OperationCanceledException) when(injected && interrupted)
        {
            Console.WriteLine($"Interruption after first effect {timer.Elapsed.TotalMilliseconds:F1} ms");
        }
        host.Refresh();
        Console.WriteLine($"Host CPU {(host.TotalProcessorTime-cpu).TotalMilliseconds:F1} ms, peak RAM {host.PeakWorkingSet64/1048576} MiB");
    }
}
