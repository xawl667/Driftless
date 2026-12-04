using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Driftless.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Driftless;

/// <summary>Fenêtre principale : héberge l'interface HTML/3D dans WebView2 et fait le pont avec le cœur.</summary>
public sealed class MainForm : Form
{
    const string Host = "https://app.driftless/";

    readonly TrayApp _app;
    readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    readonly System.Windows.Forms.Timer _stateTimer = new() { Interval = 16 };
    bool _ready;
    string? _langScript;   // script qui donne la langue à l'interface avant ses propres scripts

    public MainForm(TrayApp app)
    {
        _app = app;
        Text = "Driftless";
        Icon = TrayApp.AppIcon;
        // couleur de la scène du thème dès l'ouverture : aucun flash avant que l'interface s'affiche
        var stage = StartDark ? Color.FromArgb(5, 5, 6) : Color.FromArgb(251, 251, 252);
        BackColor = stage;
        _web.DefaultBackgroundColor = stage;
        // WebView2 affiche du noir le temps de démarrer : il reste caché jusqu'à la première page prête
        _web.Visible = false;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1000, 660);
        Size = new Size(1320, 840);
        Controls.Add(_web);

        _stateTimer.Tick += (_, _) => PushState();
        _app.Pads.Changed += () => BeginInvokeSafe(PushState);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        _app.Remap.Notify += OnRemapNotify;
    }

    void OnRemapNotify(string type, object payload) =>
        BeginInvokeSafe(() => Post(new { type, payload }));

    protected override void Dispose(bool disposing)
    {
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _app.Remap.Notify -= OnRemapNotify;
        base.Dispose(disposing);
    }

    // le fond d'écran Windows a changé (ou le diaporama est passé à l'image suivante)
    int _wallpaperVersion = 1;
    void OnUserPreferenceChanged(object? sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (Microsoft.Win32.UserPreferenceCategory.Desktop or Microsoft.Win32.UserPreferenceCategory.General)) return;
        BeginInvokeSafe(() => { _wallpaperVersion++; PushWallpaper(); });
    }

    void PushWallpaper()
    {
        if (!_ready || IsDisposed) return;
        Post(new { type = "wallpaper", version = _wallpaperVersion, hasImage = Wallpaper.ImagePath() != null, color = Wallpaper.SolidColor() });
    }

    /// <summary>Barre de titre assortie au thème de l'interface.</summary>
    void ApplyTitleBar(bool dark)
    {
        if (!IsHandleCreated) return;
        int on = dark ? 1 : 0;
        int caption = dark ? 0x00131111 : 0x00F7F6F6;   // BGR : #111113 / #f6f6f7, comme le panneau
        int text = dark ? 0x00EFECEC : 0x001B1818;
        DwmSetWindowAttribute(Handle, 20, ref on, 4);
        DwmSetWindowAttribute(Handle, 35, ref caption, 4);
        DwmSetWindowAttribute(Handle, 36, ref text, 4);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyTitleBar(StartDark);
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        try
        {
            var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Driftless", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
            await _web.EnsureCoreWebView2Async(env);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Lang.T(
                "Impossible de démarrer l'affichage (WebView2).\n\nInstalle « Microsoft Edge WebView2 Runtime » puis relance Driftless.\n\n",
                "Could not start the display (WebView2).\n\nInstall \"Microsoft Edge WebView2 Runtime\" then restart Driftless.\n\n") + ex.Message,
                "Driftless", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var core = _web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = System.Diagnostics.Debugger.IsAttached || Environment.GetEnvironmentVariable("DRIFTLESS_DEVTOOLS") == "1";
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.AddWebResourceRequestedFilter(Host + "*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += ServeEmbedded;
        core.NewWindowRequested += (_, a) => a.Handled = true;
        core.WebMessageReceived += OnMessage;
        _langScript = await core.AddScriptToExecuteOnDocumentCreatedAsync(LangScript());
        core.Navigate(Host + "index.html");
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        _stateTimer.Enabled = Visible && _ready;
        _app.Lighting.PreviewWanted = Visible; // fenêtre cachée : l'aperçu seul ne doit pas lancer la capture du son ou de l'écran
    }

    string LangScript() => $"window.__lang = '{Lang.Code}'; window.__version = '{Updater.CurrentText}'; window.__theme = '{(StartDark ? "dark" : "light")}'; window.__reduceMotion = {(_app.Settings.Current.ReduceMotion ? "true" : "false")};";

    /// <summary>Thème choisi dans les réglages, ou celui de Windows (« Système »).</summary>
    bool StartDark => _app.Settings.Current.UiTheme switch
    {
        "dark" => true,
        "light" => false,
        _ => WindowsDark(),
    };

    static bool WindowsDark()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is not int light || light == 0;
        }
        catch { return true; }
    }

    /// <summary>Langue changée : l'interface est rechargée dans la nouvelle langue (les réglages sont déjà enregistrés).</summary>
    async void ReloadInterface()
    {
        var core = _web.CoreWebView2;
        if (core == null) return;
        _ready = false;
        _stateTimer.Enabled = false;
        if (_langScript != null) core.RemoveScriptToExecuteOnDocumentCreated(_langScript);
        _langScript = await core.AddScriptToExecuteOnDocumentCreatedAsync(LangScript());
        core.Reload();
    }

    // ---------- fichiers de l'interface (embarqués dans l'exe) ----------
    // MSBuild garde les "\" des sous-dossiers dans les noms de ressources : on les normalise.
    static readonly Dictionary<string, string> Resources = Assembly.GetExecutingAssembly().GetManifestResourceNames()
        .ToDictionary(n => n.Replace('\\', '/'), n => n, StringComparer.OrdinalIgnoreCase);

    void ServeEmbedded(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var path = Uri.UnescapeDataString(new Uri(e.Request.Uri).AbsolutePath.TrimStart('/'));
        if (path.Length == 0) path = "index.html";
        if (path == "user/wallpaper")
        {
            var file = Wallpaper.ImagePath();
            if (file != null)
            {
                try
                {
                    var bytes = File.ReadAllBytes(file);
                    e.Response = _web.CoreWebView2.Environment.CreateWebResourceResponse(new MemoryStream(bytes), 200, "OK",
                        $"Content-Type: {Wallpaper.Mime(bytes)}\r\nCache-Control: no-store");
                    return;
                }
                catch { }
            }
            e.Response = _web.CoreWebView2.Environment.CreateWebResourceResponse(null, 404, "Not Found", "");
            return;
        }
        if (path == "user/background")
        {
            if (File.Exists(BackgroundPath))
            {
                var mimeType = File.Exists(BackgroundMimePath) ? File.ReadAllText(BackgroundMimePath) : "image/jpeg";
                var bg = new MemoryStream(File.ReadAllBytes(BackgroundPath));
                e.Response = _web.CoreWebView2.Environment.CreateWebResourceResponse(bg, 200, "OK", $"Content-Type: {mimeType}\r\nCache-Control: no-store");
            }
            else e.Response = _web.CoreWebView2.Environment.CreateWebResourceResponse(null, 404, "Not Found", "");
            return;
        }
        var stream = Resources.TryGetValue("wwwroot/" + path, out var name)
            ? Assembly.GetExecutingAssembly().GetManifestResourceStream(name) : null;
        if (stream == null)
        {
            e.Response = _web.CoreWebView2.Environment.CreateWebResourceResponse(null, 404, "Not Found", "");
            return;
        }
        var mime = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".html" => "text/html; charset=utf-8",
            ".js" => "text/javascript; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".glb" => "model/gltf-binary",
            ".png" => "image/png",
            ".svg" => "image/svg+xml",
            ".woff2" => "font/woff2",
            _ => "application/octet-stream",
        };
        e.Response = _web.CoreWebView2.Environment.CreateWebResourceResponse(stream, 200, "OK", $"Content-Type: {mime}");
    }

    // ---------- messages de l'interface ----------
    void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        JsonNode? msg;
        try { msg = JsonNode.Parse(e.WebMessageAsJson); } catch { return; }
        try { HandleMessage(msg); }
        catch (Exception ex) { Diag.Error("message " + (string?)msg?["type"], ex); }
    }

    void HandleMessage(JsonNode? msg)
    {
        switch ((string?)msg?["type"])
        {
            case "ready":
                _ready = true;
                _web.Visible = true;
                Post(new { type = "supported", pads = SupportedPads.All });
                PushSettings();
                PushWallpaper();
                PushUpdate();
                PushState();
                _stateTimer.Enabled = Visible;
                break;

            case "settings":
                var next = msg!["settings"].Deserialize<AppSettings>(SettingsStore.Json);
                if (next == null) return;
                bool autostartChanged = next.StartWithWindows != _app.Settings.Current.StartWithWindows;
                var current = _app.Settings.Current;
                next.TrayHintShown = current.TrayHintShown;
                // tenu à jour par le cœur uniquement : l'interface ne doit jamais l'écraser
                next.HiddenByDriftless = current.HiddenByDriftless.ToList();
                next.CloakBefore = current.CloakBefore;
                var lang = Lang.Code;
                _app.Settings.Replace(next);
                if (autostartChanged) Autostart.Apply(next.StartWithWindows);
                if (Lang.Code != lang) BeginInvokeSafe(ReloadInterface);
                break;

            case "checkUpdate":
                _ = _app.Updater.CheckAsync();
                break;

            case "installUpdate":
                _app.InstallUpdate();
                break;

            // ---------- vérification de l'installation (premier lancement, ou depuis les réglages) ----------
            case "setupCheck":
                Task.Run(() => { var items = SystemCheck.Run(); BeginInvokeSafe(() => Post(new { type = "setup", items })); });
                break;

            case "setupInstall":
                var what = (string?)msg!["id"] ?? "";
                Task.Run(async () =>
                {
                    var error = await SystemCheck.InstallAsync(what, (phase, progress) =>
                        BeginInvokeSafe(() => Post(new { type = "setupProgress", id = what, phase, progress })));
                    var items = SystemCheck.Run();
                    BeginInvokeSafe(() =>
                    {
                        Post(new { type = "setupProgress", id = what, phase = error == null ? "done" : "error", progress = 1.0, error });
                        Post(new { type = "setup", items });
                    });
                });
                break;

            case "setupPage":
                // seules les pages des pilotes connus, jamais une adresse venant de la page
                if (SystemCheck.ReleasePage((string?)msg!["id"] ?? "") is { } page)
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(page) { UseShellExecute = true });
                break;

            case "openReleasePage":
                // seule l'adresse donnée par GitHub est ouverte, jamais une adresse venant de la page
                if (_app.Updater.State.Url is { } url && url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
                break;

            case "setBackground":
                SaveBackground((string?)msg!["dataUrl"]);
                break;

            case "calibrate":
                var stick = (string?)msg!["stick"] ?? "";
                if (!_app.Remap.StartCalibration(stick))
                    Post(new { type = "calibrated", payload = new { ok = false, stick, reason = "Branche une manette d'abord." } });
                break;

            case "listApps":
                Post(new { type = "apps", apps = GameWatcher.RunningApps().Select(a => new { exe = a.Exe, title = a.Title }) });
                break;

            case "refreshHidHide":
                Task.Run(() => _app.Remap.SyncHiding());
                break;

            case "selfTest":
                Task.Run(() =>
                {
                    var lines = SelfTest.Run(text => BeginInvokeSafe(() => Post(new { type = "selfTestProgress", text })));
                    BeginInvokeSafe(() => Post(new { type = "selfTest", lines = lines.Select(l => new { ok = l.Ok, text = l.Text }) }));
                });
                break;

            case "hotkeysPause":
                // pendant la saisie d'un raccourci, les raccourcis déjà pris intercepteraient la touche
                _app.Hotkeys.Apply((bool?)msg!["on"] == true ? new Dictionary<string, string>() : _app.Settings.Current.Hotkeys);
                break;

            case "theme":
                ApplyTitleBar((bool?)msg!["dark"] ?? true);
                break;

            case "quit":
                _app.Quit();
                break;
        }
    }

    // ---------- fond d'écran personnalisé ----------
    static string BackgroundPath => Path.Combine(SettingsStore.Folder, "background.img");
    static string BackgroundMimePath => Path.Combine(SettingsStore.Folder, "background.mime");

    void SaveBackground(string? dataUrl)
    {
        // "data:image/png;base64,...."
        if (dataUrl == null || !dataUrl.StartsWith("data:image/")) return;
        int comma = dataUrl.IndexOf(',');
        int semi = dataUrl.IndexOf(';');
        if (comma < 0 || semi < 0 || semi > comma) return;
        var mime = dataUrl[5..semi];
        try
        {
            var bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]);
            Directory.CreateDirectory(SettingsStore.Folder);
            File.WriteAllBytes(BackgroundPath, bytes);
            File.WriteAllText(BackgroundMimePath, mime);
            _app.Settings.Update(s => { s.Background = "image"; s.BackgroundVersion++; });
        }
        catch { }
    }

    public void PushUpdate()
    {
        if (!_ready || IsDisposed) return;
        Post(new { type = "update", update = _app.Updater.State });
    }

    public void PushSettings()
    {
        if (!_ready || IsDisposed) return;
        Post(new { type = "settings", settings = _app.Settings.Current });
    }

    void PushState()
    {
        if (!_ready || IsDisposed) return;
        var settings = _app.Settings.Current;
        var pads = _app.Pads.Pads.Select(p =>
        {
            var input = p.Snapshot();
            return new
            {
                id = p.Id,
                key = p.Key,
                kind = p.Kind,
                // dessin : correction manuelle possible pour les manettes Sony (détection parfois trompée)
                model = p.Family == "playstation" && settings.ModelOverrides.TryGetValue(p.Key, out var m) ? m : p.Visual,
                name = p.Family == "playstation" && settings.ModelOverrides.TryGetValue(p.Key, out var m2) ? (m2 == "ds4" ? "DualShock 4" : "DualSense") : p.DisplayName,
                family = p.Family,
                caps = p.Caps,
                sources = p.Sources,
                connection = p.Connection,
                output = p.LastOutput,
                slot = p.Slot,
                profile = settings.ProfileFor(p.Key, _app.Remap.CurrentGame).Id,
                color = p.DisplayColor.ToArray(),
                input,
            };
        });
        var remap = _app.Remap;
        var hide = remap.HideState;
        var game = remap.CurrentGame;
        var cmp = StringComparer.OrdinalIgnoreCase;
        var virt = new
        {
            status = settings.VirtualPad ? remap.Virtual.Status : "off",
            error = remap.Virtual.Error,
            count = remap.Virtual.Count,
            hidhide = new
            {
                installed = HidHide.Installed,
                busy = remap.HideBusy,
                cloaked = hide?.Cloaked ?? false,
                hidden = settings.HiddenByDriftless.Count,
                // appareils cachés par d'autres logiciels : activer le masquage les cache aussi
                others = hide?.Devices.Count(d => !settings.HiddenByDriftless.Contains(d, cmp)) ?? 0,
            },
            game,
            gameProfile = game != null ? settings.ProfileForGame(game)?.Id : null,
        };
        var act = remap.Actions.Status();
        var actions = new { afk = act.Afk, turbo = act.Turbo, afkMoving = act.AfkMoving, turboOn = act.TurboOn, error = remap.ActionError,
                            hotkeyFailed = _app.Hotkeys.Failed };
        var discord = new { status = _app.Discord.Status, showing = _app.Discord.Showing, error = _app.Discord.Error };
        Post(new { type = "state", preview = _app.Lighting.Preview.ToArray(), pads, virt, actions, discord });
    }

    void Post(object message)
    {
        try { _web.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(message, SettingsStore.Json)); }
        catch { }
    }

    void BeginInvokeSafe(Action a)
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(a);
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
