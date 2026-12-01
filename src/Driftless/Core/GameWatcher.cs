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

    /// <summary>Jeu lié à un profil (pour la détection des jeux, en plus du plein écran).</summary>
    public Func<string, bool>? IsKnownGame { get; set; }

    /// <summary>Jeu en cours (Discord) : nom affiché, et depuis quand. Reste connu tant que le jeu tourne, même en arrière-plan.</summary>
    public (string Title, DateTimeOffset Since)? Game { get { lock (_gameLock) return _gamePid != 0 ? (_gameTitle, _gameSince) : null; } }
    readonly object _gameLock = new();
    int _gamePid;
    string _gameTitle = "";
    DateTimeOffset _gameSince;

    // jamais pris pour des jeux, même en plein écran (navigateurs, vidéo, lanceurs, Windows)
    static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe", "applicationframehost.exe", "searchhost.exe", "shellexperiencehost.exe", "startmenuexperiencehost.exe",
        "textinputhost.exe", "lockapp.exe", "chrome.exe", "msedge.exe", "firefox.exe", "opera.exe", "brave.exe", "vivaldi.exe",
        "vlc.exe", "mpc-hc64.exe", "mpc-be64.exe", "potplayermini64.exe", "spotify.exe", "discord.exe", "steam.exe",
        "steamwebhelper.exe", "epicgameslauncher.exe", "battle.net.exe", "obs64.exe", "powerpnt.exe", "code.exe",
    };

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
                TrackGame(hwnd, (int)pid, exe);
            }
            ForgetEndedGame();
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

    /// <summary>Fenêtre au premier plan : un jeu si elle est liée à un profil, ou en plein écran (hors navigateurs, vidéo…).</summary>
    void TrackGame(IntPtr hwnd, int pid, string exe)
    {
        if (NotGames.Contains(exe)) return;
        bool known = IsKnownGame?.Invoke(exe) == true;
        if (!known && !IsFullscreen(hwnd)) return;
        lock (_gameLock)
        {
            if (pid == _gamePid) return;
            _gamePid = pid;
            _gameTitle = CleanTitle(WindowTitle(hwnd), exe);
            _gameSince = DateTimeOffset.UtcNow;
        }
    }

    void ForgetEndedGame()
    {
        int pid;
        lock (_gameLock) pid = _gamePid;
        if (pid == 0) return;
        bool alive;
        try { using var p = Process.GetProcessById(pid); alive = !p.HasExited; }
        catch { alive = false; }
        if (!alive) lock (_gameLock) if (_gamePid == pid) _gamePid = 0;
    }

    static string CleanTitle(string title, string exe)
    {
        title = title.Replace("™", "").Replace("®", "").Trim();
        if (title.Length >= 2) return title.Length > 60 ? title[..60] : title;
        // pas de titre : nom de l'exe, joliment (« eldenring.exe » -> « Eldenring »)
        var name = Path.GetFileNameWithoutExtension(exe);
        return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name[1..] : exe;
    }

    static string WindowTitle(IntPtr hwnd)
    {
        var sb = new System.Text.StringBuilder(256);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    /// <summary>La fenêtre couvre tout son écran (plein écran ou fenêtré sans bordure).</summary>
    static bool IsFullscreen(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out var r)) return false;
        var mon = MonitorFromWindow(hwnd, 2);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(mon, ref info)) return false;
        return r.Left <= info.rcMonitor.Left && r.Top <= info.rcMonitor.Top && r.Right >= info.rcMonitor.Right && r.Bottom >= info.rcMonitor.Bottom;
    }

    public void Dispose() => _timer.Dispose();

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int max);

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
