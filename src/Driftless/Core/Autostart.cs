using Microsoft.Win32;

namespace Driftless.Core;

/// <summary>Lancement avec Windows (clé Run de l'utilisateur, sans droits admin).</summary>
public static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "Driftless";

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key == null) return;
            if (enabled) key.SetValue(Name, $"\"{Environment.ProcessPath}\" --minimized");
            else if (key.GetValue(Name) != null) key.DeleteValue(Name);
        }
        catch { /* pas bloquant */ }
    }
}
