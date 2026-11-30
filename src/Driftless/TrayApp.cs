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
    MainForm? _window;
    bool _quitting;

    public static Icon AppIcon { get; } = LoadIcon();

    public TrayApp(bool startHidden)
    {
        _ui = new WindowsFormsSynchronizationContext(); // créé sur le thread UI
        Autostart.Apply(_settings.Current.StartWithWindows);

        _pads.Start();
        _lighting = new LightingEngine(_pads, _settings);
        _remap = new RemapEngine(_pads, _settings, _games);
        _lighting.Game = () => _remap.CurrentGame;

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
        _settings.Changed += () => _ui.Post(_ => _window?.PushSettings(), null);

        // une seconde instance demande à afficher la fenêtre
        var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
        new Thread(() => { while (showEvent.WaitOne()) _ui.Post(_ => ShowWindow(), null); }) { IsBackground = true }.Start();

        if (!startHidden) ShowWindow();
    }

    public SettingsStore Settings => _settings;
    public ControllerManager Pads => _pads;
    public LightingEngine Lighting => _lighting;
    public RemapEngine Remap => _remap;
    public HotkeyManager Hotkeys => _hotkeys;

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
        var name = action == "antiAfk" ? "Anti-inactivité" : "Auto-clic";
        _tray.ShowBalloonTip(1500, "Driftless", $"{name} {(on ? "activé" : "désactivé")}", ToolTipIcon.None);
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
            _tray.ShowBalloonTip(4000, "Driftless tourne toujours",
                "Tes effets restent actifs. Double-clique sur l'icône pour rouvrir la fenêtre.", ToolTipIcon.Info);
            _settings.Update(s => s.TrayHintShown = true);
        }
    }

    void BuildMenu()
    {
        var menu = _tray.ContextMenuStrip!;
        menu.Items.Clear();
        menu.Items.Add("Ouvrir Driftless", null, (_, _) => ShowWindow()).Font = new Font(menu.Font, FontStyle.Bold);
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

        var remap = new ToolStripMenuItem("Remap (manette virtuelle)") { Checked = s.VirtualPad };
        remap.Click += (_, _) => _settings.Update(x => x.VirtualPad = !x.VirtualPad);
        menu.Items.Add(remap);

        var autostart = new ToolStripMenuItem("Lancer avec Windows") { Checked = s.StartWithWindows };
        autostart.Click += (_, _) => SetStartWithWindows(!_settings.Current.StartWithWindows);
        menu.Items.Add(autostart);
        menu.Items.Add("Quitter", null, (_, _) => Quit());
    }

    public void SetStartWithWindows(bool on)
    {
        _settings.Update(x => x.StartWithWindows = on);
        Autostart.Apply(on);
    }

    void UpdateTrayText()
    {
        var pads = _pads.Pads;
        var text = pads.Count == 0 ? "Driftless — aucune manette"
            : "Driftless — " + string.Join(", ", pads.Select(p => (p.Kind == "ds4" ? "DS4" : "DualSense") + (p.Bluetooth ? " BT" : " USB")));
        _tray.Text = text.Length > 63 ? text[..63] : text;
    }

    public void Quit()
    {
        if (_quitting) return;
        _quitting = true;

        // la manette virtuelle disparaît avec Driftless : si la vraie est cachée, les jeux ne verraient plus rien
        if (_settings.Current.HiddenByDriftless.Count > 0)
        {
            var answer = MessageBox.Show(
                "Driftless va se fermer et la manette virtuelle avec lui.\n\n" +
                "Ta vraie manette est cachée aux jeux (HidHide). La rendre visible maintenant ?\n" +
                "Elle sera de nouveau cachée au prochain lancement de Driftless.",
                "Driftless", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
            if (answer == DialogResult.Yes) _remap.SyncHiding(forceUnhide: true);
        }

        _settings.SaveNow();
        _hotkeys.Dispose();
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
