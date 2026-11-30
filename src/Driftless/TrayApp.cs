using System.Reflection;
using Driftless.Core;

namespace Driftless;

/// <summary>Cœur de l'application : vit dans la zone de notification, la fenêtre est optionnelle.</summary>
public sealed class TrayApp : ApplicationContext
{
    readonly SettingsStore _settings = new();
    readonly ControllerManager _pads = new();
    readonly LightingEngine _lighting;
    readonly NotifyIcon _tray;
    readonly SynchronizationContext _ui;
    MainForm? _window;
    bool _quitting;

    public static Icon AppIcon { get; } = LoadIcon();

    public TrayApp(bool startHidden)
    {
        _ui = new WindowsFormsSynchronizationContext(); // créé sur le thread UI
        Autostart.Apply(_settings.Current.StartWithWindows);

        _pads.Start();
        _lighting = new LightingEngine(_pads, _settings);

        _tray = new NotifyIcon { Icon = AppIcon, Text = "Driftless", Visible = true };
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
        _quitting = true;
        _settings.SaveNow();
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
