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

        // installeur de mise à jour : remplace l'exe puis relance Driftless (voir Updater.Install)
        if (args.Contains("--apply-update"))
        {
            Core.Updater.ApplyUpdate(args);
            return;
        }

        using var mutex = new Mutex(true, MutexName, out bool first);
        // relancé par une mise à jour : on attend que l'ancienne version ait fini de se fermer
        if (!first && args.Contains("--updated"))
        {
            try { first = mutex.WaitOne(TimeSpan.FromSeconds(20)); }
            catch (AbandonedMutexException) { first = true; }
        }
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
