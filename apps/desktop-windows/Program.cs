namespace GroundPilot.Windows;
internal static class Program
{
    [STAThread] static void Main(string[] args)
    {
        if(args is ["--tiny" or "--small"]) { try { ResidentSpeech.Serve(args[0]=="--tiny"); } catch { Environment.ExitCode=1; } return; }
        ApplicationConfiguration.Initialize();
        if (args is ["--smoke-test"]) { using var form = new PilotForm(); return; }
        if(args is ["--task-reader"]) { TaskReader.Serve(); return; }
        if (args is ["--uia-worker"])
        {
            AutomationWorker.Serve();
            return;
        }
        Application.Run(new PilotForm(showSetup: true));
    }
}
