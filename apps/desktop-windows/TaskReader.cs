using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace GroundPilot.Windows;

// Serialized by TaskEngine. Only reads for this plan travel over this pipe.
internal sealed class TaskReader : IDisposable
{
    private Process? process;
    private int sequence;
    public async Task<WorkerReply> Read(WindowChoice window,TaskCommand command,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(3000);
        try
        {
            process??=Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"GroundPilot.exe"),"--task-reader"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
                StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8})!;
            int id=++sequence;
            string message=JsonSerializer.Serialize(new WorkerRequest(window,Command:command));
            if(message.Length>65536)throw new InvalidOperationException("Read request too large.");
            await process.StandardInput.WriteLineAsync($"{id}|{message}".AsMemory(),deadline.Token).WaitAsync(deadline.Token);
            var line=await process.StandardOutput.ReadLineAsync(deadline.Token).AsTask().WaitAsync(deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            if(line==null || !line.StartsWith(id+"|",StringComparison.Ordinal))throw new IOException("Invalid observation sequence.");
            var reply=JsonSerializer.Deserialize<WorkerReply>(line[(line.IndexOf('|')+1)..]);
            if(reply?.Snapshot is not {} state || reply.Evidence==null || state.Window!=window.Handle ||
                state.Process!=window.Process || !Desktop.IsCurrent(window))throw new InvalidOperationException(reply?.Error??"Observation lost.");
            return reply;
        }
        catch
        {
            Dispose();
            token.ThrowIfCancellationRequested();
            if(deadline.IsCancellationRequested)throw new TimeoutException();
            throw;
        }
    }
    public void Dispose()
    {
        if(process==null)return;
        try { if(!process.HasExited)process.Kill(); }
        catch(InvalidOperationException){}
        finally {process.Dispose();process=null;}
    }
    public static void Serve()
    {
        using var input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8);
        using var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true};
        Guid? plan=null;
        for(int count=0;count<40 && input.ReadLine() is {} line;count++)
        {
            int split=line.IndexOf('|');
            if(split<1 || line.Length>65600)return;
            var request=JsonSerializer.Deserialize<WorkerRequest>(line[(split+1)..]);
            if(request is not {Action:null,Approved:false,Before:null,Command:{Approval:null} cmd})return;
            plan??=cmd.Plan.Id;
            if(plan!=cmd.Plan.Id)return;
            WorkerReply reply;
            try { reply=Desktop.HandleRequest(request); }
            catch(Exception ex){reply=new(null,ex.Message);}
            string data=JsonSerializer.Serialize(reply);
            if(data.Length>1048576)return;
            output.WriteLine(line[..(split+1)]+data);
        }
    }
}
