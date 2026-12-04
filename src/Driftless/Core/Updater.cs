using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Driftless.Core;

/// <summary>
/// Mises à jour automatiques depuis les « releases » GitHub du projet. La dernière version publiée doit contenir
/// un fichier <c>Driftless.exe</c> (celui de <c>dist\</c>). Vérifie au démarrage puis toutes les 6 h, télécharge en
/// arrière-plan, et remplace l'exe sur demande (redémarrage de Driftless, réglages conservés).
/// </summary>
public sealed class Updater : IDisposable
{
    const string Feed = "https://api.github.com/repos/xawl667/Driftless/releases/latest";
    const string AssetName = "Driftless.exe";
    static readonly TimeSpan Period = TimeSpan.FromHours(6);

    readonly SettingsStore _settings;
    readonly HttpClient _http;
    readonly System.Threading.Timer _timer;
    readonly object _lock = new();
    UpdateState _state;
    string? _downloaded;
    bool _busy;

    /// <summary>État affiché dans l'interface (et la zone de notification).</summary>
    public sealed record UpdateState(
        string Status,              // idle | checking | uptodate | downloading | ready | error
        string Current,
        string? Latest = null,
        int Progress = 0,
        string? Notes = null,
        string? Url = null,
        string? Error = null,
        bool CanInstall = true,
        DateTime? CheckedAt = null);

    public event Action? Changed;
    /// <summary>Une nouvelle version vient d'être téléchargée (pour prévenir l'utilisateur une fois).</summary>
    public event Action<string>? Ready;

    public static Version CurrentVersion { get; } = ParseVersion(
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion) ?? new Version(0, 0, 0);
    public static string CurrentText => $"{CurrentVersion.Major}.{CurrentVersion.Minor}.{Math.Max(0, CurrentVersion.Build)}";

    /// <summary>
    /// Seul l'exe autonome publié (un seul fichier) peut se remplacer lui-même ; la version de développement
    /// (dotnet run) vérifie seulement.
    /// </summary>
#pragma warning disable IL3000 // voulu : Location est vide justement dans l'exe « fichier unique »
    static bool SelfUpdatable => string.IsNullOrEmpty(typeof(Updater).Assembly.Location) && Environment.ProcessPath != null;
#pragma warning restore IL3000

    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Driftless", "update");

    public Updater(SettingsStore settings)
    {
        _settings = settings;
        _state = new UpdateState("idle", CurrentText, CanInstall: SelfUpdatable);
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        // client générique : aucune information personnelle dans les requêtes
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Driftless-Updater", CurrentText));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        CleanUp();
        // première vérification 15 s après le lancement (le démarrage de Windows est déjà assez chargé)
        _timer = new System.Threading.Timer(_ => { if (_settings.Current.AutoUpdate) _ = CheckAsync(); }, null, TimeSpan.FromSeconds(15), Period);
    }

    public UpdateState State { get { lock (_lock) return _state; } }

    void Set(Func<UpdateState, UpdateState> change)
    {
        lock (_lock) _state = change(_state);
        Changed?.Invoke();
    }

    /// <summary>Vérifie s'il existe une version plus récente ; si oui, la télécharge.</summary>
    public async Task CheckAsync()
    {
        lock (_lock) { if (_busy) return; _busy = true; }
        try
        {
            Set(s => s with { Status = "checking", Error = null });
            var feed = Environment.GetEnvironmentVariable("DRIFTLESS_UPDATE_FEED") ?? Feed; // tests locaux
            using var res = await _http.GetAsync(feed);
            if (res.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                // aucune version publiée pour l'instant
                Set(s => s with { Status = "uptodate", Latest = null, CheckedAt = DateTime.Now });
                return;
            }
            res.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            var latest = ParseVersion(tag);
            var notes = root.TryGetProperty("body", out var b) ? b.GetString() : null;
            var page = root.TryGetProperty("html_url", out var h) ? h.GetString() : null;
            if (latest == null || latest <= CurrentVersion)
            {
                Set(s => s with { Status = "uptodate", Latest = latest?.ToString(3), CheckedAt = DateTime.Now });
                return;
            }

            JsonElement? asset = null;
            foreach (var a in root.GetProperty("assets").EnumerateArray())
                if (string.Equals(a.GetProperty("name").GetString(), AssetName, StringComparison.OrdinalIgnoreCase)) { asset = a; break; }
            var version = latest.ToString(3);
            Set(s => s with { Latest = version, Notes = notes, Url = page, CheckedAt = DateTime.Now });
            if (asset is not { } file)
            {
                Set(s => s with { Status = "error", Error = Lang.T($"La version {version} ne contient pas {AssetName}.", $"Version {version} has no {AssetName}.") });
                return;
            }
            if (!SelfUpdatable)
            {
                // version de développement : on signale seulement
                Set(s => s with { Status = "available" });
                return;
            }

            var target = Path.Combine(Folder, $"Driftless-{version}.exe");
            if (!File.Exists(target))
                await DownloadAsync(file.GetProperty("browser_download_url").GetString()!, file.GetProperty("size").GetInt64(),
                    file.TryGetProperty("digest", out var d) ? d.GetString() : null, target);
            _downloaded = target;
            Set(s => s with { Status = "ready", Progress = 100 });
            Ready?.Invoke(version);
        }
        catch (Exception ex)
        {
            Diag.Error("mise à jour", ex);
            Set(s => s with { Status = "error", Error = ex is HttpRequestException or TaskCanceledException
                ? Lang.T("Impossible de joindre GitHub (pas de connexion ?).", "Could not reach GitHub (offline?).")
                : ex.Message, CheckedAt = DateTime.Now });
        }
        finally { lock (_lock) _busy = false; }
    }

    async Task DownloadAsync(string url, long size, string? digest, string target)
    {
        Directory.CreateDirectory(Folder);
        foreach (var old in Directory.GetFiles(Folder, "*.part")) TryDelete(old);
        var part = target + ".part";
        Set(s => s with { Status = "downloading", Progress = 0 });
        using (var res = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
        {
            res.EnsureSuccessStatusCode();
            await using var src = await res.Content.ReadAsStreamAsync();
            await using var dst = File.Create(part);
            var buf = new byte[81920];
            long done = 0; int last = -1, n;
            while ((n = await src.ReadAsync(buf)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n));
                done += n;
                int pct = size > 0 ? (int)(done * 100 / size) : 0;
                if (pct != last) { last = pct; Set(s => s with { Progress = Math.Min(pct, 99) }); }
            }
        }

        // vérifications : taille, exécutable Windows, empreinte SHA-256 publiée par GitHub
        var info = new FileInfo(part);
        if (size > 0 && info.Length != size) { TryDelete(part); throw new IOException(Lang.T("Téléchargement incomplet.", "Incomplete download.")); }
        await using (var f = File.OpenRead(part))
        {
            if (f.ReadByte() != 'M' || f.ReadByte() != 'Z') { f.Close(); TryDelete(part); throw new IOException(Lang.T("Le fichier téléchargé n'est pas un exécutable.", "The downloaded file is not an executable.")); }
            if (digest?.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) == true)
            {
                f.Position = 0;
                var hash = Convert.ToHexString(await SHA256.HashDataAsync(f));
                if (!hash.Equals(digest[7..], StringComparison.OrdinalIgnoreCase))
                {
                    f.Close(); TryDelete(part);
                    throw new IOException(Lang.T("Empreinte du fichier incorrecte : mise à jour refusée.", "File checksum mismatch: update rejected."));
                }
            }
        }
        File.Move(part, target, true);
    }

    /// <summary>
    /// Lance l'installation : la version téléchargée est démarrée en mode « installeur » (<c>--apply-update</c>),
    /// attend que cette instance soit fermée, se copie à la place de l'exe puis relance Driftless.
    /// On ne touche jamais à l'exe pendant qu'il tourne : un exe .NET « fichier unique » relit son propre fichier
    /// pour charger certaines bibliothèques, le renommer en cours de route le casse.
    /// Renvoie false (avec l'erreur dans l'état) si l'installation est impossible ; l'appelant doit alors rester ouvert.
    /// </summary>
    public bool Install(bool startHidden)
    {
        var downloaded = _downloaded;
        var exe = Environment.ProcessPath;
        if (downloaded == null || !File.Exists(downloaded) || exe == null || !SelfUpdatable) return false;
        try
        {
            // dossier protégé (Program Files…) : on le sait avant de fermer quoi que ce soit
            var probe = Path.Combine(Path.GetDirectoryName(exe)!, ".driftless-write-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            var args = $"--apply-update \"{exe}\" {Environment.ProcessId}" + (startHidden ? " --minimized" : "");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(downloaded, args)
                { UseShellExecute = false, WorkingDirectory = Folder });
            return true;
        }
        catch (Exception ex)
        {
            Diag.Error("installation de la mise à jour", ex);
            Set(s => s with { Status = "error", Error = ex is UnauthorizedAccessException
                ? Lang.T("Driftless ne peut pas écrire dans son dossier (dossier protégé ?). Télécharge la nouvelle version depuis GitHub.",
                         "Driftless can't write to its folder (protected folder?). Download the new version from GitHub.")
                : ex.Message });
            return false;
        }
    }

    /// <summary>
    /// Mode installeur (exécuté par la nouvelle version, depuis le dossier de téléchargement) :
    /// <c>Driftless-x.y.z.exe --apply-update "chemin\Driftless.exe" pid [--minimized]</c>.
    /// </summary>
    public static void ApplyUpdate(string[] args)
    {
        int i = Array.IndexOf(args, "--apply-update");
        if (i < 0 || i + 2 >= args.Length || !int.TryParse(args[i + 2], out int pid)) return;
        var target = args[i + 1];
        bool minimized = args.Contains("--minimized");
        try { using var old = System.Diagnostics.Process.GetProcessById(pid); old.WaitForExit(30_000); }
        catch (ArgumentException) { /* déjà fermée */ }

        // l'antivirus ou Windows peuvent garder le fichier ouvert un instant après la fermeture
        Exception? error = null;
        for (int attempt = 0; attempt < 40; attempt++)
        {
            try { File.Copy(Environment.ProcessPath!, target, true); error = null; break; }
            catch (Exception ex) { error = ex; Thread.Sleep(250); }
        }
        if (error != null)
        {
            Diag.Error("application de la mise à jour", error);
            MessageBox.Show(Lang.T("La mise à jour n'a pas pu remplacer Driftless.exe : ", "The update could not replace Driftless.exe: ") + error.Message,
                "Driftless", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        // relance (nouvelle version si la copie a réussi, sinon l'ancienne, intacte)
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target, "--updated" + (minimized ? " --minimized" : ""))
            { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(target)! });
    }

    /// <summary>
    /// Installé avec Driftless-Setup puis mis à jour tout seul : Windows (Paramètres → Applications) afficherait encore
    /// la version de l'installation. On y écrit la version qui tourne, seulement si c'est bien cette installation-là.
    /// </summary>
    public static void SyncInstalledVersion()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{7D3A1C52-8E4B-4F2A-9C61-2B5D0E7F4A18}_is1", writable: true);
            if (key?.GetValue("InstallLocation") is not string dir || Environment.ProcessPath is not { } exe) return;
            if (!string.Equals(Path.GetFullPath(dir).TrimEnd('\\'), Path.GetDirectoryName(exe), StringComparison.OrdinalIgnoreCase)) return;
            if ((key.GetValue("DisplayVersion") as string) != CurrentText) key.SetValue("DisplayVersion", CurrentText);
        }
        catch { /* pas bloquant */ }
    }

    /// <summary>Supprime les téléchargements déjà installés (l'installeur peut encore tourner quelques instants).</summary>
    static void CleanUp()
    {
        if (!Directory.Exists(Folder)) return;
        Task.Run(async () =>
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                var left = Directory.GetFiles(Folder).Where(f =>
                    f.EndsWith(".part") || ParseVersion(Path.GetFileNameWithoutExtension(f).Replace("Driftless-", "")) is not { } v || v <= CurrentVersion).ToList();
                if (left.Count == 0) return;
                left.ForEach(TryDelete);
                await Task.Delay(1000);
            }
        });
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* encore verrouillé : au prochain lancement */ }
    }

    /// <summary>« v0.4.1 », « 0.4.1+abcdef » → 0.4.1</summary>
    public static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim().TrimStart('v', 'V');
        int cut = t.IndexOfAny(['+', '-', ' ']);
        if (cut >= 0) t = t[..cut];
        if (!Version.TryParse(t, out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    public void Dispose()
    {
        _timer.Dispose();
        _http.Dispose();
    }
}
