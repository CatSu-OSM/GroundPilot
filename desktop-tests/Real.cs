using GroundPilot.Core;
namespace GroundPilot.Windows;
internal sealed partial class PilotForm
{
    public async Task RealTrial(AppKind app)
    {
        await Task.Delay(300);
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
        }
        catch(OperationCanceledException) when(injected && interrupted)
        {
            Console.WriteLine($"Interruption after first effect {timer.Elapsed.TotalMilliseconds:F1} ms");
        }
        host.Refresh();
        Console.WriteLine($"Host CPU {(host.TotalProcessorTime-cpu).TotalMilliseconds:F1} ms, peak RAM {host.PeakWorkingSet64/1048576} MiB");
    }
}
