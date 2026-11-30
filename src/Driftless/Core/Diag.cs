namespace Driftless.Core;

/// <summary>Journal de diagnostic (%APPDATA%\Driftless\driftless.log) : aucune erreur ne doit plus passer en silence.</summary>
public static class Diag
{
    static readonly object Lock = new();
    static readonly Dictionary<string, long> LastSeen = [];
    public static string FilePath { get; } = Path.Combine(SettingsStore.Folder, "driftless.log");

    public static void Log(string message)
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(SettingsStore.Folder);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > 512 * 1024) File.Move(FilePath, FilePath + ".old", true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}{Environment.NewLine}");
            }
        }
        catch { /* le journal ne doit jamais faire planter l'app */ }
    }

    /// <summary>Enregistre une erreur ; la même erreur au même endroit n'est écrite qu'une fois toutes les 10 s.</summary>
    public static void Error(string where, Exception ex)
    {
        var key = where + "|" + ex.GetType().Name + "|" + ex.Message;
        long now = Environment.TickCount64;
        lock (Lock)
        {
            if (LastSeen.TryGetValue(key, out var t) && now - t < 10_000) return;
            LastSeen[key] = now;
        }
        Log($"ERREUR [{where}] {ex}");
    }
}
