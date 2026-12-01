using System.Diagnostics;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace Driftless.Core;

/// <summary>Un élément vérifié au premier lancement.</summary>
/// <param name="Status">ok | missing | warn | error</param>
/// <param name="Detail">version, logiciel en conflit, message d'erreur…</param>
public sealed record CheckItem(string Id, string Status, string? Detail = null);

/// <summary>
/// Vérifie que le PC a tout ce qu'il faut pour Driftless : pilote ViGEmBus (manette virtuelle, indispensable au remap),
/// HidHide (recommandé), WebView2 (l'affichage), et aucun logiciel concurrent qui bloque les manettes.
/// Installe ViGEmBus et HidHide depuis leurs publications officielles (github.com/nefarius), après vérification de la signature.
/// </summary>
public static class SystemCheck
{
    // logiciels qui ouvrent les manettes en exclusif ou créent leurs propres manettes virtuelles
    static readonly (string Process, string Name)[] Conflicts =
    [
        ("DS4Windows", "DS4Windows"), ("DSX", "DSX"), ("DualSenseX", "DualSenseX"),
        ("reWASDEngine", "reWASD"), ("reWASD", "reWASD"), ("InputMapper", "InputMapper"),
    ];

    public static List<CheckItem> Run()
    {
        var items = new List<CheckItem> { WebView(), ViGEm(), HidHideCheck(), ConflictCheck() };
        return items;
    }

    static CheckItem WebView()
    {
        try
        {
            var v = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString();
            return new("webview2", "ok", v);
        }
        catch (Exception ex) { return new("webview2", "error", ex.Message); }
    }

    static CheckItem ViGEm()
    {
        try
        {
            using var c = new Nefarius.ViGEm.Client.ViGEmClient();
            return new("vigem", "ok");
        }
        catch (Nefarius.ViGEm.Client.Exceptions.VigemBusNotFoundException) { return new("vigem", "missing"); }
        catch (Nefarius.ViGEm.Client.Exceptions.VigemBusVersionMismatchException) { return new("vigem", "warn", "version"); }
        catch (Exception ex) { return new("vigem", "error", ex.Message); }
    }

    static CheckItem HidHideCheck()
    {
        if (!HidHide.Installed) return new("hidhide", "missing");
        // installé mais pilote pas encore chargé : Windows doit redémarrer
        return HidHide.Query() != null ? new("hidhide", "ok") : new("hidhide", "warn", "reboot");
    }

    static CheckItem ConflictCheck()
    {
        var running = Conflicts.Where(c => { try { return Process.GetProcessesByName(c.Process).Length > 0; } catch { return false; } })
            .Select(c => c.Name).Distinct().ToList();
        return running.Count == 0 ? new("conflicts", "ok") : new("conflicts", "warn", string.Join(", ", running));
    }

    // ---------- installation ----------

    static readonly Dictionary<string, string> Repos = new() { ["vigem"] = "nefarius/ViGEmBus", ["hidhide"] = "nefarius/HidHide" };

    /// <summary>Page des publications officielles (repli si l'installation automatique échoue).</summary>
    public static string? ReleasePage(string id) => Repos.TryGetValue(id, out var r) ? $"https://github.com/{r}/releases/latest" : null;

    static readonly HttpClient Http = CreateHttp();
    static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        // client générique : aucune information personnelle dans les requêtes
        h.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Driftless-Setup", Updater.CurrentText));
        return h;
    }

    /// <summary>
    /// Télécharge l'installateur officiel (dernière publication GitHub), vérifie sa signature Windows et son éditeur,
    /// puis le lance avec élévation (Windows demande l'autorisation) et attend la fin.
    /// </summary>
    /// <param name="progress">étape (download | verify | install) et avancement 0-1.</param>
    /// <returns>null si l'installateur s'est terminé, sinon la raison de l'échec (cancelled = autorisation refusée).</returns>
    public static async Task<string?> InstallAsync(string id, Action<string, double> progress)
    {
        if (!Repos.TryGetValue(id, out var repo)) return "unknown";
        string url; long size; string name;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repo}/releases/latest");
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var res = await Http.SendAsync(req);
            res.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var asset = doc.RootElement.GetProperty("assets").EnumerateArray()
                .FirstOrDefault(a => a.GetProperty("name").GetString()!.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
            if (asset.ValueKind == JsonValueKind.Undefined) return "noasset";
            url = asset.GetProperty("browser_download_url").GetString()!;
            size = asset.GetProperty("size").GetInt64();
            name = Path.GetFileName(asset.GetProperty("name").GetString()!);
            // uniquement les fichiers publiés sur GitHub par ce dépôt
            if (!url.StartsWith($"https://github.com/{repo}/releases/download/", StringComparison.OrdinalIgnoreCase)) return "badurl";
        }
        catch (Exception ex) { return ex.Message; }

        var folder = Path.Combine(Path.GetTempPath(), "Driftless-setup");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name);
        try
        {
            progress("download", 0);
            using (var res = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
            {
                res.EnsureSuccessStatusCode();
                await using var src = await res.Content.ReadAsStreamAsync();
                await using var dst = File.Create(file);
                var buf = new byte[81920];
                long done = 0; int n;
                while ((n = await src.ReadAsync(buf)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n));
                    done += n;
                    if (size > 0) progress("download", Math.Min(1, (double)done / size));
                }
            }

            progress("verify", 1);
            if (!Signature.IsTrusted(file)) { File.Delete(file); return "unsigned"; }
            if (!Signature.PublisherMatches(file, "Nefarius", "Höglinger", "Hoeglinger")) { File.Delete(file); return "publisher"; }

            progress("install", 1);
            using var p = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, Verb = "runas" });
            if (p != null) await p.WaitForExitAsync();
            return null;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { return "cancelled"; } // UAC refusé
        catch (Exception ex) { return ex.Message; }
        finally { try { if (File.Exists(file)) File.Delete(file); } catch { } }
    }

    /// <summary>Signature Authenticode (WinVerifyTrust) et nom de l'éditeur.</summary>
    static class Signature
    {
        public static bool IsTrusted(string path)
        {
            var fileInfo = new WinTrustFileInfo { cbStruct = (uint)Marshal.SizeOf<WinTrustFileInfo>(), pcwszFilePath = path };
            var pFile = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>());
            try
            {
                Marshal.StructureToPtr(fileInfo, pFile, false);
                var data = new WinTrustData
                {
                    cbStruct = (uint)Marshal.SizeOf<WinTrustData>(),
                    dwUIChoice = 2,          // WTD_UI_NONE
                    fdwRevocationChecks = 0, // WTD_REVOKE_NONE
                    dwUnionChoice = 1,       // WTD_CHOICE_FILE
                    pFile = pFile,
                    dwStateAction = 0,
                };
                var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
                return WinVerifyTrust(IntPtr.Zero, ref action, ref data) == 0;
            }
            finally { Marshal.FreeHGlobal(pFile); }
        }

        public static bool PublisherMatches(string path, params string[] names)
        {
            try
            {
#pragma warning disable SYSLIB0057
                var subject = X509Certificate.CreateFromSignedFile(path).Subject;
#pragma warning restore SYSLIB0057
                return names.Any(n => subject.Contains(n, StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WinTrustFileInfo
        {
            public uint cbStruct;
            [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WinTrustData
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData, pSIPClientData;
            public uint dwUIChoice, fdwRevocationChecks, dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData, pwszURLReference;
            public uint dwProvFlags, dwUIContext;
            public IntPtr pSignatureSettings;
        }

        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WinTrustData data);
    }
}
