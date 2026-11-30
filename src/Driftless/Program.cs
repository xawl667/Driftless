namespace Driftless;

static class Program
{
    const string MutexName = "Driftless.SingleInstance";
    internal const string ShowEventName = "Driftless.Show";

    [STAThread]
    static void Main(string[] args)
    {
        // auto-test dans l'exe publié : Driftless.exe --selftest rapport.txt
        int i = Array.IndexOf(args, "--selftest");
        if (i >= 0)
        {
            Core.SelfTest.Run(i + 1 < args.Length ? args[i + 1] : "selftest.txt");
            return;
        }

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
