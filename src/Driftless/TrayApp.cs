using System.Reflection;
using Driftless.Core;

namespace Driftless;

/// <summary>Cœur de l'application : vit dans la zone de notification, la fenêtre est optionnelle.</summary>
public sealed class TrayApp : ApplicationContext
{
    readonly SettingsStore _settings = new();
    readonly ControllerManager _pads = new();
    readonly LightingEngine _lighting;
    readonly GameWatcher _games = new();
    readonly RemapEngine _remap;
    readonly NotifyIcon _tray;
    readonly SynchronizationContext _ui;
    readonly HotkeyManager _hotkeys;
    readonly Updater _updater;
    readonly DiscordPresence _discord;
    DateTimeOffset _padSince = DateTimeOffset.UtcNow;  // première manette branchée (durée affichée sur Discord)
    MainForm? _window;
    bool _quitting;

    public static Icon AppIcon { get; } = LoadIcon();

    public TrayApp(bool startHidden)
    {
        _ui = new WindowsFormsSynchronizationContext(); // créé sur le thread UI
        Autostart.Apply(_settings.Current.StartWithWindows);
        Task.Run(Updater.SyncInstalledVersion);

        _pads.Start();
        _lighting = new LightingEngine(_pads, _settings);
        _remap = new RemapEngine(_pads, _settings, _games);
        _lighting.Game = () => _remap.CurrentGame;
        _games.IsKnownGame = exe => _settings.Current.ProfileForGame(exe) != null;

        // statut Discord : jeu, manette, profil (rien sans manette ; désactivable dans les réglages)
        _discord = new DiscordPresence(() =>
        {
            var pad = _pads.Pads.FirstOrDefault();
            var profile = pad != null ? _settings.Current.ProfileFor(pad.Key, _remap.CurrentGame).Name : null;
            bool open = _window is { IsDisposed: false, Visible: true };
            return DiscordPresence.Describe(pad, profile, _games.Game, open, _padSince);
        }, () => _settings.Current.DiscordPresence);
        int padCount = _pads.Pads.Count;
        _pads.Changed += () =>
        {
            int n = _pads.Pads.Count;
            if (padCount == 0 && n > 0) _padSince = DateTimeOffset.UtcNow;
            padCount = n;
            _discord.Refresh();
        };
        _settings.Changed += _discord.Refresh;
        _games.Changed += _discord.Refresh;

        _tray = new NotifyIcon { Icon = AppIcon, Text = "Driftless", Visible = true };

        // raccourcis clavier globaux : activer / couper une action même en plein jeu
        _hotkeys = new HotkeyManager();
        _hotkeys.Pressed += ToggleAction;
        _hotkeys.Apply(_settings.Current.Hotkeys);
        _settings.Changed += () => _ui.Post(_ => _hotkeys.Apply(_settings.Current.Hotkeys), null);
        _tray.DoubleClick += (_, _) => ShowWindow();
        _tray.ContextMenuStrip = new ContextMenuStrip();
        _tray.ContextMenuStrip.Opening += (_, _) => BuildMenu();
        BuildMenu();

        _pads.Changed += () => _ui.Post(_ => UpdateTrayText(), null);
        _settings.Changed += () => _ui.Post(_ => { _window?.PushSettings(); UpdateTrayText(); }, null);

        // mises à jour : prévenir une fois quand une nouvelle version est prête, l'installer d'un clic
        _updater = new Updater(_settings);
        _updater.Changed += () => _ui.Post(_ => _window?.PushUpdate(), null);
        _updater.Ready += version => _ui.Post(_ =>
        {
            _tray.ShowBalloonTip(6000, Lang.T($"Driftless {version} est prêt", $"Driftless {version} is ready"),
                Lang.T("Clique ici pour redémarrer Driftless et installer la mise à jour.", "Click here to restart Driftless and install the update."), ToolTipIcon.Info);
        }, null);
        _tray.BalloonTipClicked += (_, _) => { if (_updater.State.Status == "ready") InstallUpdate(); };

        // une seconde instance demande à afficher la fenêtre
        var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
        new Thread(() => { while (showEvent.WaitOne()) _ui.Post(_ => ShowWindow(), null); }) { IsBackground = true }.Start();
        // l'installateur / le désinstallateur demande de quitter proprement (HidHide restauré, manettes virtuelles retirées)
        var quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.QuitEventName);
        new Thread(() => { if (quitEvent.WaitOne()) _ui.Post(_ => Quit(restarting: false, ask: false), null); }) { IsBackground = true }.Start();

        if (!startHidden) ShowWindow();
    }

    public SettingsStore Settings => _settings;
    public DiscordPresence Discord => _discord;
    public ControllerManager Pads => _pads;
    public LightingEngine Lighting => _lighting;
    public RemapEngine Remap => _remap;
    public HotkeyManager Hotkeys => _hotkeys;
    public Updater Updater => _updater;

    /// <summary>Remplace l'exe par la version téléchargée, puis redémarre Driftless.</summary>
    public void InstallUpdate()
    {
        bool hidden = _window == null || _window.IsDisposed || !_window.Visible;
        if (_updater.Install(startHidden: hidden)) Quit(restarting: true);
    }

    /// <summary>Raccourci pressé : bascule l'action dans le profil réellement utilisé (jeu, manette ou profil actif).</summary>
    void ToggleAction(string action)
    {
        var s = _settings.Current;
        var pad = _pads.Pads.FirstOrDefault();
        var profileId = (pad != null ? s.ProfileFor(pad.Key, _remap.CurrentGame) : s.Active).Id;
        bool on = false;
        _settings.Update(st =>
        {
            var p = st.Profiles.First(x => x.Id == profileId);
            if (action == "antiAfk") on = p.AntiAfk.Enabled = !p.AntiAfk.Enabled;
            else if (action == "turbo") on = p.Turbo.Enabled = !p.Turbo.Enabled;
            if (on) st.VirtualPad = true; // sans remap, l'action n'atteindrait pas le jeu
        });
        var name = action == "antiAfk" ? Lang.T("Anti-inactivité", "Anti-AFK") : Lang.T("Auto-clic", "Auto-click");
        _tray.ShowBalloonTip(1500, "Driftless", $"{name} {(on ? Lang.T("activé", "on") : Lang.T("désactivé", "off"))}", ToolTipIcon.None);
    }
    public GameWatcher Games => _games;

    void ShowWindow()
    {
        if (_window == null || _window.IsDisposed)
        {
            _window = new MainForm(this);
            _window.FormClosing += OnWindowClosing;
        }
        _window.Show();
        if (_window.WindowState == FormWindowState.Minimized) _window.WindowState = FormWindowState.Normal;
        _window.Activate();
    }

    void OnWindowClosing(object? sender, FormClosingEventArgs e)
    {
        if (_quitting || !_settings.Current.CloseToTray) { Quit(); return; }
        e.Cancel = true;
        _window!.Hide();
        if (!_settings.Current.TrayHintShown)
        {
            _tray.ShowBalloonTip(4000, Lang.T("Driftless tourne toujours", "Driftless is still running"),
                Lang.T("Tes effets restent actifs. Double-clique sur l'icône pour rouvrir la fenêtre.",
                       "Your effects stay on. Double-click the icon to reopen the window."), ToolTipIcon.Info);
            _settings.Update(s => s.TrayHintShown = true);
        }
    }

    void BuildMenu()
    {
        var menu = _tray.ContextMenuStrip!;
        menu.Items.Clear();
        menu.Items.Add(Lang.T("Ouvrir Driftless", "Open Driftless"), null, (_, _) => ShowWindow()).Font = new Font(menu.Font, FontStyle.Bold);
        if (_updater?.State is { Status: "ready" } up)
            menu.Items.Add(Lang.T($"Installer la version {up.Latest}", $"Install version {up.Latest}"), null, (_, _) => InstallUpdate());
        menu.Items.Add(new ToolStripSeparator());

        var s = _settings.Current;
        foreach (var p in s.Profiles)
        {
            var id = p.Id;
            var item = new ToolStripMenuItem(p.Name) { Checked = p.Id == s.ActiveProfile };
            item.Click += (_, _) => _settings.Update(x => x.ActiveProfile = id);
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripSeparator());

        var remap = new ToolStripMenuItem(Lang.T("Remap (manette virtuelle)", "Remap (virtual controller)")) { Checked = s.VirtualPad };
        remap.Click += (_, _) => _settings.Update(x => x.VirtualPad = !x.VirtualPad);
        menu.Items.Add(remap);

        var autostart = new ToolStripMenuItem(Lang.T("Lancer avec Windows", "Start with Windows")) { Checked = s.StartWithWindows };
        autostart.Click += (_, _) => SetStartWithWindows(!_settings.Current.StartWithWindows);
        menu.Items.Add(autostart);
        menu.Items.Add(Lang.T("Quitter", "Quit"), null, (_, _) => Quit());
    }

    public void SetStartWithWindows(bool on)
    {
        _settings.Update(x => x.StartWithWindows = on);
        Autostart.Apply(on);
    }

    void UpdateTrayText()
    {
        var pads = _pads.Pads;
        var text = pads.Count == 0 ? Lang.T("Driftless — aucune manette", "Driftless — no controller")
            : "Driftless — " + string.Join(", ", pads.Select(p => (p.Kind == "ds4" ? "DS4" : p.DisplayName) + (p.Bluetooth ? " BT" : " USB")));
        _tray.Text = text.Length > 63 ? text[..63] : text;
    }

    public void Quit() => Quit(restarting: false);

    /// <param name="ask">false quand l'installateur ferme Driftless : aucune question (elle le bloquerait),
    /// la vraie manette cachée redevient visible d'office.</param>
    void Quit(bool restarting, bool ask = true)
    {
        if (_quitting) return;
        _quitting = true;

        // la manette virtuelle disparaît avec Driftless : si la vraie est cachée, les jeux ne verraient plus rien
        // (inutile pour une mise à jour : la nouvelle version recrée la manette virtuelle aussitôt)
        if (!restarting && !ask && _settings.Current.HiddenByDriftless.Count > 0) _remap.SyncHiding(forceUnhide: true);
        else if (!restarting && _settings.Current.HiddenByDriftless.Count > 0)
        {
            var answer = MessageBox.Show(Lang.T(
                "Driftless va se fermer et la manette virtuelle avec lui.\n\n" +
                "Ta vraie manette est cachée aux jeux (HidHide). La rendre visible maintenant ?\n" +
                "Elle sera de nouveau cachée au prochain lancement de Driftless.",
                "Driftless is closing, and the virtual controller with it.\n\n" +
                "Your real controller is hidden from games (HidHide). Make it visible now?\n" +
                "It will be hidden again the next time Driftless starts."),
                "Driftless", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
            if (answer == DialogResult.Yes) _remap.SyncHiding(forceUnhide: true);
        }

        _settings.SaveNow();
        _hotkeys.Dispose();
        _discord.Dispose();
        _updater.Dispose();
        _remap.Dispose();
        _games.Dispose();
        _lighting.Dispose();
        _pads.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _window?.Dispose();
        ExitThread();
    }

    static Icon LoadIcon()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico");
        return s != null ? new Icon(s) : SystemIcons.Application;
    }
}
