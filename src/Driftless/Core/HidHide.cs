using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Driftless.Core;

/// <summary>
/// Pilote HidHide (Nefarius) : cache la vraie manette aux jeux pour qu'ils n'utilisent que la manette virtuelle.
/// Driftless s'inscrit comme application autorisée, puis cache uniquement ses propres manettes.
/// </summary>
public static class HidHide
{
    public sealed record State(bool Cloaked, List<string> Apps, List<string> Devices);

    public static string? CliPath
    {
        get
        {
            foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"C:\Program Files" })
            {
                var p = Path.Combine(root, "Nefarius Software Solutions", "HidHide", "x64", "HidHideCLI.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }
    }

    public static bool Installed => CliPath != null;

    /// <summary>Lit la configuration actuelle (ne demande pas de droits administrateur).</summary>
    public static State? Query()
    {
        var cli = CliPath;
        if (cli == null) return null;
        var output = Run(cli, "--cloak-state --app-list --dev-list", elevated: false);
        if (output == null) return null;
        var apps = new List<string>();
        var devices = new List<string>();
        bool cloaked = false;
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line == "--cloak-on") cloaked = true;
            else if (line.StartsWith("--app-reg ")) apps.Add(Unquote(line[10..]));
            else if (line.StartsWith("--dev-hide ")) devices.Add(Unquote(line[11..]));
        }
        return new State(cloaked, apps, devices);
    }

    static string Unquote(string s) => s.Trim().Trim('"');

    /// <summary>
    /// Applique des commandes HidHide. Essaie d'abord sans droits ; si la configuration n'a pas changé,
    /// relance avec une seule demande d'autorisation Windows (UAC).
    /// </summary>
    /// <returns>true si l'état final correspond à ce qui était voulu.</returns>
    public static bool Apply(IReadOnlyList<string> commands, Func<State, bool> isDone)
    {
        var cli = CliPath;
        if (cli == null || commands.Count == 0) return false;
        var args = string.Join(" ", commands);
        Run(cli, args, elevated: false);
        if (Query() is { } s1 && isDone(s1)) return true;
        Run(cli, args, elevated: true);
        return Query() is { } s2 && isDone(s2);
    }

    static string? Run(string exe, string args, bool elevated)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args) { CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            if (elevated)
            {
                psi.UseShellExecute = true;
                psi.Verb = "runas";
            }
            else
            {
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
            }
            using var p = Process.Start(psi);
            if (p == null) return null;
            string? text = elevated ? "" : p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(20000)) { try { p.Kill(); } catch { } return null; }
            return text;
        }
        catch
        {
            return null; // UAC refusé, outil absent…
        }
    }

    public static string Quote(string s) => "\"" + s + "\"";

    /// <summary>Chemin d'interface HID (\\?\hid#...) -> identifiant d'instance (HID\VID_...\...), via le gestionnaire de périphériques.</summary>
    public static string? InstanceIdFromPath(string devicePath)
    {
        try
        {
            var key = new DEVPROPKEY { fmtid = new Guid("78c34fc8-104a-4aca-9ea4-524d52996e57"), pid = 256 };
            uint size = 0;
            int cr = CM_Get_Device_Interface_PropertyW(devicePath, ref key, out _, null, ref size, 0);
            if (size == 0) return Fallback(devicePath);
            var buf = new byte[size];
            cr = CM_Get_Device_Interface_PropertyW(devicePath, ref key, out _, buf, ref size, 0);
            if (cr != 0) return Fallback(devicePath);
            return System.Text.Encoding.Unicode.GetString(buf).TrimEnd('\0');
        }
        catch
        {
            return Fallback(devicePath);
        }
    }

    /// <summary>Repli : \\?\hid#vid_054c&amp;pid_09cc#7&amp;...#{guid} -> HID\VID_054C&amp;PID_09CC\7&amp;...</summary>
    static string? Fallback(string path)
    {
        // préfixes possibles : \\?\  \\.\  (ou mal échappés : \?\)
        var p = path.TrimStart('\\');
        if (p.StartsWith(@"?\") || p.StartsWith(@".\")) p = p[2..];
        int g = p.LastIndexOf("#{", StringComparison.Ordinal);
        if (g > 0) p = p[..g];
        var parts = p.Split('#');
        return parts.Length < 3 ? null : string.Join('\\', parts).ToUpperInvariant();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DEVPROPKEY { public Guid fmtid; public uint pid; }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_PropertyW(string pszDeviceInterface, ref DEVPROPKEY key, out uint type,
        byte[]? buffer, ref uint size, uint flags);
}
