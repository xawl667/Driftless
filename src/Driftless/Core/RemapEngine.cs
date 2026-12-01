namespace Driftless.Core;

/// <summary>
/// Relie tout : entrées de la vraie manette -> zones mortes + remap (profil du jeu ou de la manette)
/// -> manette virtuelle, clavier/souris. Gère aussi la calibration du drift et le masquage HidHide.
/// </summary>
public sealed class RemapEngine : IDisposable
{
    readonly ControllerManager _pads;
    readonly SettingsStore _settings;
    readonly GameWatcher _games;
    readonly InputInjector _keys = new();
    readonly HashSet<string> _attached = [];
    readonly SemaphoreSlim _hideGate = new(1, 1);
    bool _lastVirtual;
    string _lastHideKey = "";

    public VirtualPads Virtual { get; } = new();
    public ActionEngine Actions { get; } = new();
    /// <summary>Dernière erreur interne des actions, affichée dans l'interface (détails dans driftless.log).</summary>
    public string? ActionError { get; private set; }
    /// <summary>Configuration HidHide lue en dernier (null si non installé).</summary>
    public HidHide.State? HideState { get; private set; }
    public bool HideBusy { get; private set; }

    /// <summary>Message à transmettre à l'interface (type, contenu).</summary>
    public event Action<string, object>? Notify;

    public RemapEngine(ControllerManager pads, SettingsStore settings, GameWatcher games)
    {
        _pads = pads;
        _settings = settings;
        _games = games;
        _lastVirtual = settings.Current.VirtualPad;
        _pads.Changed += Attach;
        _settings.Changed += OnSettingsChanged;
        Attach();
        Task.Run(() => { HideState = HidHide.Query(); SyncHiding(); });
    }

    /// <summary>Jeu au premier plan s'il est associé à un profil, sinon null.</summary>
    public string? CurrentGame
    {
        get
        {
            var fg = _games.Foreground;
            return fg != null && _settings.Current.ProfileForGame(fg) != null ? fg : null;
        }
    }

    void Attach()
    {
        bool added = false;
        foreach (var pad in _pads.Pads)
        {
            if (!_attached.Add(pad.Id)) continue;
            added = true;
            pad.InputReceived += OnInput;
            pad.Disconnected += p =>
            {
                _attached.Remove(p.Id);
                Virtual.Remove(p.Id);
                _keys.Remove(p.Id);
                Actions.Remove(p.Id);
            };
        }
        if (added) Task.Run(() => SyncHiding());
    }

    void OnInput(Controller pad, InputState s)
    {
        var set = _settings.Current;
        var profile = set.ProfileFor(pad.Key, CurrentGame);
        var output = Mapper.Process(s, profile);
        try
        {
            Actions.Process(pad, s, output, profile);
            ActionError = null;
        }
        catch (Exception ex)
        {
            ActionError = ex.Message;
            Diag.Error("actions", ex);
        }
        pad.LastOutput = output;
        FeedCalibration(pad, s);

        if (!set.VirtualPad) return;
        Virtual.Submit(pad.Id, output, set.VirtualType, pad.SetRumble);
        _keys.Update(pad.Id, output.Keys);
    }

    void OnSettingsChanged()
    {
        var set = _settings.Current;
        if (_lastVirtual && !set.VirtualPad)
        {
            Virtual.Clear();
            _keys.ReleaseAll();
        }
        _lastVirtual = set.VirtualPad;
        var key = $"{set.VirtualPad}|{set.HideController}";
        if (key != _lastHideKey) Task.Run(() => SyncHiding());
    }

    // ---------- masquage HidHide ----------

    /// <summary>
    /// Fait correspondre HidHide au réglage : manettes Driftless cachées (et Driftless autorisé) quand le remap
    /// et le masquage sont actifs ; sinon on rend visibles uniquement les manettes que Driftless avait cachées.
    /// </summary>
    public void SyncHiding(bool forceUnhide = false)
    {
        if (!HidHide.Installed) return;
        _hideGate.Wait();
        HideBusy = true;
        try
        {
            var set = _settings.Current;
            _lastHideKey = $"{set.VirtualPad}|{set.HideController}";
            var state = HidHide.Query();
            HideState = state;
            if (state == null) return;
            var exe = Environment.ProcessPath ?? "";
            var cmp = StringComparer.OrdinalIgnoreCase;

            if (set.VirtualPad && set.HideController && !forceUnhide)
            {
                var ids = _pads.Pads.SelectMany(p => p.HideIds).Distinct(cmp).ToList();
                var cmds = new List<string>();
                if (!state.Apps.Contains(exe, cmp)) cmds.Add("--app-reg " + HidHide.Quote(exe));
                var toHide = ids.Where(id => !state.Devices.Contains(id, cmp)).ToList();
                cmds.AddRange(toHide.Select(id => "--dev-hide " + HidHide.Quote(id)));
                if (!state.Cloaked) cmds.Add("--cloak-on");
                if (cmds.Count == 0) return;

                bool ok = HidHide.Apply(cmds, s => s.Apps.Contains(exe, cmp) && ids.All(id => s.Devices.Contains(id, cmp)) && s.Cloaked);
                if (ok)
                {
                    bool cloakBefore = state.Cloaked;
                    _settings.Update(st =>
                    {
                        st.CloakBefore ??= cloakBefore;
                        foreach (var id in toHide) if (!st.HiddenByDriftless.Contains(id, cmp)) st.HiddenByDriftless.Add(id);
                    });
                    // Driftless vient d'être autorisé (nouvel emplacement après une installation) : les manettes déjà
                    // cachées deviennent visibles pour lui, mais Windows ne le signale pas -> on recherche à nouveau
                    if (!state.Apps.Contains(exe, cmp)) _pads.Rescan();
                }
                Notify?.Invoke("hidhide", new { ok, action = "hide" });
            }
            else if (set.HiddenByDriftless.Count > 0)
            {
                var mine = set.HiddenByDriftless.Where(id => state.Devices.Contains(id, cmp)).ToList();
                var cmds = mine.Select(id => "--dev-unhide " + HidHide.Quote(id)).ToList();
                bool restoreCloak = set.CloakBefore == false && state.Cloaked;
                if (restoreCloak) cmds.Add("--cloak-off");
                bool ok = cmds.Count == 0 || HidHide.Apply(cmds, s => mine.All(id => !s.Devices.Contains(id, cmp)) && (!restoreCloak || !s.Cloaked));
                if (ok) _settings.Update(st => { st.HiddenByDriftless.Clear(); st.CloakBefore = null; });
                Notify?.Invoke("hidhide", new { ok, action = "unhide" });
            }
        }
        finally
        {
            HideState = HidHide.Query();
            HideBusy = false;
            _hideGate.Release();
        }
    }

    // ---------- calibration du drift ----------
    sealed class Calibration
    {
        public required string PadId, Stick;
        public required long Until;
        public readonly List<(double X, double Y)> Samples = [];
    }
    Calibration? _cal;

    /// <summary>Mesure le stick au repos pendant 2,5 s : recentrage + zone morte juste suffisante.</summary>
    public bool StartCalibration(string stick)
    {
        var pad = _pads.Pads.FirstOrDefault();
        if (pad == null || stick is not ("left" or "right")) return false;
        _cal = new Calibration { PadId = pad.Id, Stick = stick, Until = Environment.TickCount64 + 2500 };
        return true;
    }

    void FeedCalibration(Controller pad, InputState s)
    {
        var cal = _cal;
        if (cal == null || cal.PadId != pad.Id) return;
        cal.Samples.Add(cal.Stick == "left" ? (s.Lx, s.Ly) : (s.Rx, s.Ry));
        if (Environment.TickCount64 < cal.Until) return;
        _cal = null;

        if (cal.Samples.Count < 20)
        {
            Notify?.Invoke("calibrated", new { ok = false, stick = cal.Stick, reason = Lang.T("Pas assez de mesures, réessaie.", "Not enough readings, try again.") });
            return;
        }
        double cx = cal.Samples.Average(p => p.X), cy = cal.Samples.Average(p => p.Y);
        double spread = cal.Samples.Max(p => Math.Sqrt((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy)));
        if (spread > 0.25 || Math.Sqrt(cx * cx + cy * cy) > 0.3)
        {
            Notify?.Invoke("calibrated", new { ok = false, stick = cal.Stick, reason = Lang.T("Le stick a bougé : lâche-le complètement et recommence.", "The stick moved: let go of it completely and try again.") });
            return;
        }
        double inner = Math.Clamp(spread * 1.3 + 0.03, 0.03, 0.35);
        double drift = Math.Sqrt(cx * cx + cy * cy);
        _settings.Update(st =>
        {
            var target = cal.Stick == "left" ? st.Active.LeftStick : st.Active.RightStick;
            target.CenterX = cx; target.CenterY = cy; target.Inner = inner;
        });
        Notify?.Invoke("calibrated", new { ok = true, stick = cal.Stick, drift = Math.Round(drift * 100, 1), inner = Math.Round(inner * 100) });
    }

    public void Dispose()
    {
        _pads.Changed -= Attach;
        _settings.Changed -= OnSettingsChanged;
        _keys.Dispose();
        Virtual.Dispose();
    }
}
