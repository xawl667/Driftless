namespace Driftless;

static class Program
{
    const string MutexName = "Driftless.SingleInstance";
    internal const string ShowEventName = "Driftless.Show";

    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, MutexName, out bool first);
        if (!first)
        {
            // déjà lancé : on demande à l'instance existante de se montrer
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp(startHidden: args.Contains("--minimized")));
    }
}
