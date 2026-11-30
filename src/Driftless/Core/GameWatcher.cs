using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Driftless.Core;

/// <summary>Repère l'application au premier plan (pour activer le profil d'un jeu).</summary>
public sealed class GameWatcher : IDisposable
{
    readonly System.Threading.Timer _timer;
    readonly int _self = Environment.ProcessId;
    volatile string? _foreground;

    /// <summary>Exécutable au premier plan, en minuscules (ex. "eldenring.exe"), ou null.</summary>
    public string? Foreground => _foreground;
    public event Action? Changed;

    public GameWatcher()
    {
        _timer = new System.Threading.Timer(_ => Poll(), null, 0, 1000);
    }

    void Poll()
    {
        string? exe = null;
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd != IntPtr.Zero && GetWindowThreadProcessId(hwnd, out var pid) != 0 && pid != _self && pid != 0)
            {
                using var p = Process.GetProcessById((int)pid);
                exe = p.ProcessName.ToLowerInvariant() + ".exe";
            }
        }
        catch { /* processus protégé ou déjà fermé */ }

        // Driftless lui-même au premier plan : on garde le jeu précédent (pour régler son profil sans le perdre)
        if (exe == null) return;
        if (exe != _foreground)
        {
            _foreground = exe;
            Changed?.Invoke();
        }
    }

    /// <summary>Applications avec une fenêtre visible (pour choisir un jeu dans une liste).</summary>
    public static List<(string Exe, string Title)> RunningApps()
    {
        var list = new List<(string, string)>();
        int self = Environment.ProcessId;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id == self || p.MainWindowHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(p.MainWindowTitle)) continue;
                list.Add((p.ProcessName.ToLowerInvariant() + ".exe", p.MainWindowTitle));
            }
            catch { }
            finally { p.Dispose(); }
        }
        return list.DistinctBy(x => x.Item1).OrderBy(x => x.Item1).ToList();
    }

    public void Dispose() => _timer.Dispose();

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
