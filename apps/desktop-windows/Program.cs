namespace GroundPilot.Windows;
internal static class Program
{
    [STAThread] static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args is ["--uia-worker"])
        {
            AutomationWorker.Serve();
            return;
        }
        Application.Run(new PilotForm());
    }
}
