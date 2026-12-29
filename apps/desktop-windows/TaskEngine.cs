using GroundPilot.Core;
using System.Diagnostics;

namespace GroundPilot.Windows;

internal sealed class TaskEngine
{
    private static string Describe(TaskStep step)=>step.Op switch {
        Operation.Calculate=>step.Argument switch {
            "clearButton"=>"Clear calculator display", "equalButton"=>"Show result",
            "plusButton"=>"Add", "minusButton"=>"Subtract", "multiplyButton"=>"Multiply",
            _=>"Enter "+step.Argument.Replace("num","").Replace("Button","") },
        Operation.SelectText=>"Select all text in the disposable note",
        Operation.Write=>"Set note to “"+step.Argument+"”",
        _=>step.Op+" "+step.Argument };
    private static bool Verified(TaskStep step,Evidence e) => step.Op switch
    {
        Operation.SelectText => e.Selected && e.State==step.Expected,
        Operation.OpenMenu => e.Menu,
        Operation.CloseMenu => !e.Menu && e.State==step.Expected,
        Operation.SaveCopy => e.Saved && e.State==step.Expected,
        Operation.SelectFile => e.State=="Examples" && e.Selected,
        Operation.Details or Operation.Sort => e.State=="Examples" && e.Extra==step.Expected,
        Operation.Calculate when step.Argument is "plusButton" or "minusButton" or "multiplyButton" =>
            e.State==step.Expected && e.Extra.Contains(step.Argument=="plusButton" ? "+" : step.Argument=="minusButton" ? "−" : "×"),
        _ => e.State==step.Expected
    };

    public async Task<TaskRun> Run(WindowChoice w, AppGrant scope, TaskPlan plan,
        Func<string,CancellationToken,Task<bool>> approve, Func<bool> restore,
        Action<OperatorState,string> update, CancellationToken cancellation, Action? beforeDispatch = null,
        CalculationTaskAuthorization? calculationApproval = null)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var remaining=plan.Deadline-DateTimeOffset.UtcNow;
        if(remaining<=TimeSpan.Zero || scope!=plan.Scope) throw new UnauthorizedAccessException("Expired task.");
        if (calculationApproval != null && !calculationApproval.AllowsPlan(plan, DateTimeOffset.UtcNow))
            throw new UnauthorizedAccessException("This recipe is outside the approved calculation transfer.");
        deadline.CancelAfter(remaining);
        var run=new TaskRun(plan,deadline.Token);
        var clock=Stopwatch.StartNew();
        using var reader=new TaskReader();
        int approvals=0;
        InputGuard? guard=null;
        CancellationTokenSource? linked=null;
        try
        {
            for(int i=0;i<plan.Steps.Length;i++)
            {
                var step=plan.Steps[i];
                string progress=$"{scope.App} · {i+1}/{plan.Steps.Length} · {step.Op}";
                bool batch=scope.Batch && step.Op!=Operation.SaveCopy;
                if(i==0 || !batch)
                {
                    linked?.Token.ThrowIfCancellationRequested();
                    linked?.Dispose();
                    guard?.Dispose();
                    linked=null; guard=null;
                    string summary=batch ? string.Join(" → ",plan.Steps.Where(s=>s.Op!=Operation.SaveCopy)
                        .Select(s=>Describe(s))) :
                        step.Op==Operation.SaveCopy ? $"Create {Path.Combine(scope.Folder,"Result.txt")}\n{step.Expected}" :
                        Describe(step);
                    if (calculationApproval is null)
                    {
                        update(OperatorState.AwaitingApproval, progress);
                        if (!await approve($"{progress}\n{plan.Objective}\n{summary}\nExpected · {(batch ? plan.Outcome : step.Expected)}", deadline.Token))
                            throw new OperationCanceledException("Declined.");
                        approvals++;
                    }
                    else if (!calculationApproval.AllowsPlan(plan, DateTimeOffset.UtcNow))
                        throw new UnauthorizedAccessException("The calculation transfer approval expired or changed.");
                    deadline.Token.ThrowIfCancellationRequested();
                    if (!restore()) throw new InvalidOperationException("Unexpected foreground window.");
                    guard=new InputGuard();
                    linked=CancellationTokenSource.CreateLinkedTokenSource(deadline.Token,guard.Interrupted);
                    await Task.Delay(160,linked.Token);
                }
                var token=linked!.Token;
                token.ThrowIfCancellationRequested();
                AppScope.Validate(scope,w);
                uint stamp=Desktop.InputStamp;
                update(OperatorState.Observing,progress);
                bool blankWrite = calculationApproval != null && scope.App == AppKind.Notepad;
                var command = new TaskCommand(plan, i, RequireEmptyDocument: blankWrite);
                async Task<WorkerReply> Read()
                {
                    while(true)
                    {
                        try { return await reader.Read(w,command,token); }
                        catch(Exception error) when ((error is TimeoutException or IOException) && run.RetryRead(DateTimeOffset.UtcNow))
                        {
                            update(OperatorState.Replanning,"Retrying read only.");
                            await Task.Delay(200,token);
                        }
                    }
                }
                var before=await Read();
                var state=before.Snapshot!;
                token.ThrowIfCancellationRequested();
                if (blankWrite && before.Evidence is not { EmptyDocument: true })
                    throw new InvalidOperationException("The disposable document is not blank. Choose a fresh document and approve the task again.");
                if (step.Op is Operation.Write or Operation.SelectText && Verified(step,before.Evidence!) ||
                    step.Argument=="clearButton" && before.Evidence is { State:"0",Extra:"" } ||
                    step.Op is Operation.Navigate or Operation.Sort or Operation.Details or Operation.SelectFile &&
                    Verified(step,before.Evidence!))
                {
                    run.Results.Add(new(i,step.Expected,0,0));
                    update(OperatorState.Replanning,progress+" already satisfied. Skipped.");
                    continue;
                }
                var ticket=new StepApproval(plan.Id,scope.Session,i,step,plan.Deadline,batch);
                var permission=new PermissionBroker().TaskCheck(Mode.Supervised,scope,plan,i,ticket,state,state,DateTimeOffset.UtcNow);
                if(!permission.Allowed) throw new UnauthorizedAccessException(permission.Reason);
                update(OperatorState.Executing,progress);
                var dispatch=Stopwatch.StartNew();
                if (calculationApproval != null && !calculationApproval.ReserveStep(plan, i, DateTimeOffset.UtcNow))
                    throw new UnauthorizedAccessException("This operation is no longer authorized for the calculation transfer.");
                beforeDispatch?.Invoke();
                var reply=await AutomationWorker.CallAsync(new(w,state,Mode:Mode.Supervised,Stamp:stamp,
                    Command:command with {Approval=ticket}),token);
                token.ThrowIfCancellationRequested();
                if(reply.Physical)
                {
                    AppScope.Validate(scope,w);
                    if(Desktop.InputStamp!=stamp || !Desktop.MatchesBounds(state) ||
                        !new PermissionBroker().TaskCheck(Mode.Supervised,scope,plan,i,ticket,state,reply.Snapshot!,DateTimeOffset.UtcNow).Allowed)
                        throw new InvalidOperationException("Editor changed before dispatch.");
                    token.ThrowIfCancellationRequested();
                    PhysicalInput.Editor(step);
                }
                dispatch.Stop();
                long elapsed=clock.ElapsedMilliseconds;
                var verify=Stopwatch.StartNew();
                update(OperatorState.Verifying,progress);
                await Task.Delay(120,token);
                var after=await Read();
                while(!Verified(step,after.Evidence!))
                {
                    if(!run.RetryRead(DateTimeOffset.UtcNow))
                        throw new InvalidOperationException($"{progress} unverified. Inspect the application. {after.Evidence!.Extra}");
                    update(OperatorState.Replanning,"Waiting for the expected state. No action replay.");
                    await Task.Delay(240,token);
                    after=await Read();
                }
                token.ThrowIfCancellationRequested();
                if(after.Snapshot!.Dpi!=state.Dpi || after.Snapshot.Bounds!=state.Bounds)
                    throw new InvalidOperationException("Target moved during verification.");
                run.Results.Add(new(i,step.Expected,dispatch.ElapsedMilliseconds,verify.ElapsedMilliseconds));
                update(OperatorState.Verifying,$"{progress} verified · dispatch {dispatch.ElapsedMilliseconds} ms at {elapsed} ms · verify {verify.ElapsedMilliseconds} ms {after.Evidence!.Extra}");
            }
            linked!.Token.ThrowIfCancellationRequested();
            if(!run.Complete) throw new InvalidOperationException("Task incomplete.");
            update(OperatorState.Completed,$"Verified {plan.Outcome} · {clock.ElapsedMilliseconds} ms · {approvals} approvals · {run.Replans} read retries");
            return run;
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested && deadline.IsCancellationRequested && guard?.Interrupted.IsCancellationRequested!=true)
        {
            throw new TimeoutException("Task time budget expired. Inspect the last action.");
        }
        catch(Exception) when(guard?.Interrupted.IsCancellationRequested==true)
        {
            update(OperatorState.Interrupted,"User took control. Pending steps discarded.");
            throw new OperationCanceledException("User interrupted.");
        }
        finally { linked?.Dispose(); guard?.Dispose(); }
    }
}
