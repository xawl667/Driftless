using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.DualShock4;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace Driftless.Core;

/// <summary>Manettes virtuelles (pilote ViGEmBus) : une par manette physique, que les jeux voient à la place.</summary>
public sealed class VirtualPads : IDisposable
{
    sealed class Target
    {
        public required string Type;
        public IXbox360Controller? Xbox;
        public IDualShock4Controller? Ds4;
        public Action<byte, byte>? Rumble;
        /// <summary>Emplacement XInput de la manette virtuelle Xbox 360 (-1 tant qu'inconnu).</summary>
        public int Slot = -1;
    }

    readonly object _lock = new();
    readonly Dictionary<string, Target> _targets = [];
    ViGEmClient? _client;

    /// <summary>off | ok | missing (pilote absent) | error</summary>
    public string Status { get; private set; } = "off";
    public string? Error { get; private set; }
    public int Count { get { lock (_lock) return _targets.Count; } }

    bool EnsureClient()
    {
        if (_client != null) return true;
        try
        {
            _client = new ViGEmClient();
            Status = "ok"; Error = null;
            return true;
        }
        catch (Nefarius.ViGEm.Client.Exceptions.VigemBusNotFoundException)
        {
            Status = "missing"; Error = Lang.T("Pilote ViGEmBus introuvable", "ViGEmBus driver not found");
        }
        catch (Exception ex)
        {
            Status = "error"; Error = ex.Message;
        }
        return false;
    }

    /// <summary>Envoie l'état traité à la manette virtuelle associée à <paramref name="id"/> (créée au besoin).</summary>
    /// <param name="onRumble">Appelé quand un jeu fait vibrer la manette virtuelle (fort, faible).</param>
    public void Submit(string id, OutputState o, string type, Action<byte, byte> onRumble)
    {
        lock (_lock)
        {
            if (_targets.TryGetValue(id, out var t) && t.Type != type) { Detach(t); _targets.Remove(id); t = null; }
            if (t == null)
            {
                if (!EnsureClient()) return;
                t = Create(type, onRumble);
                if (t == null) return;
                _targets[id] = t;
            }
            try
            {
                if (t.Xbox != null) SubmitXbox(t.Xbox, o);
                else if (t.Ds4 != null) SubmitDs4(t.Ds4, o);
            }
            catch (Exception ex)
            {
                Error = ex.Message;
            }
        }
    }

    Target? Create(string type, Action<byte, byte> onRumble)
    {
        var t = new Target { Type = type, Rumble = onRumble };
        try
        {
            if (type == "ds4")
            {
                t.Ds4 = _client!.CreateDualShock4Controller();
                t.Ds4.AutoSubmitReport = false;
                t.Ds4.FeedbackReceived += (_, e) => t.Rumble?.Invoke(e.LargeMotor, e.SmallMotor);
                t.Ds4.Connect();
            }
            else
            {
                t.Xbox = _client!.CreateXbox360Controller();
                t.Xbox.AutoSubmitReport = false;
                t.Xbox.FeedbackReceived += (_, e) => t.Rumble?.Invoke(e.LargeMotor, e.SmallMotor);
                VirtualSlots.Connecting();
                try { t.Xbox.Connect(); }
                catch { VirtualSlots.Removed(-1); throw; }
                RememberSlot(t);
            }
            Status = "ok"; Error = null;
            return t;
        }
        catch (Exception ex)
        {
            Status = "error"; Error = ex.Message;
            return null;
        }
    }

    static short ToXboxAxis(double v) => (short)Math.Round(Math.Clamp(v, -1, 1) * 32767);
    static byte ToDs4Axis(double v) => (byte)Math.Round((Math.Clamp(v, -1, 1) + 1) * 127.5);
    static byte ToTrigger(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);

    static void SubmitXbox(IXbox360Controller x, OutputState o)
    {
        var b = o.Buttons;
        x.SetButtonState(Xbox360Button.A, b.Contains("cross"));
        x.SetButtonState(Xbox360Button.B, b.Contains("circle"));
        x.SetButtonState(Xbox360Button.X, b.Contains("square"));
        x.SetButtonState(Xbox360Button.Y, b.Contains("triangle"));
        x.SetButtonState(Xbox360Button.LeftShoulder, b.Contains("l1"));
        x.SetButtonState(Xbox360Button.RightShoulder, b.Contains("r1"));
        x.SetButtonState(Xbox360Button.LeftThumb, b.Contains("l3"));
        x.SetButtonState(Xbox360Button.RightThumb, b.Contains("r3"));
        x.SetButtonState(Xbox360Button.Back, b.Contains("share") || b.Contains("touchpad"));
        x.SetButtonState(Xbox360Button.Start, b.Contains("options"));
        x.SetButtonState(Xbox360Button.Guide, b.Contains("ps"));
        x.SetButtonState(Xbox360Button.Up, b.Contains("up"));
        x.SetButtonState(Xbox360Button.Down, b.Contains("down"));
        x.SetButtonState(Xbox360Button.Left, b.Contains("left"));
        x.SetButtonState(Xbox360Button.Right, b.Contains("right"));
        // repère Xbox : Y positif vers le haut (inverse des manettes Sony)
        x.SetAxisValue(Xbox360Axis.LeftThumbX, ToXboxAxis(o.Lx));
        x.SetAxisValue(Xbox360Axis.LeftThumbY, ToXboxAxis(-o.Ly));
        x.SetAxisValue(Xbox360Axis.RightThumbX, ToXboxAxis(o.Rx));
        x.SetAxisValue(Xbox360Axis.RightThumbY, ToXboxAxis(-o.Ry));
        x.SetSliderValue(Xbox360Slider.LeftTrigger, ToTrigger(o.L2));
        x.SetSliderValue(Xbox360Slider.RightTrigger, ToTrigger(o.R2));
        x.SubmitReport();
    }

    static void SubmitDs4(IDualShock4Controller d, OutputState o)
    {
        var b = o.Buttons;
        d.SetButtonState(DualShock4Button.Cross, b.Contains("cross"));
        d.SetButtonState(DualShock4Button.Circle, b.Contains("circle"));
        d.SetButtonState(DualShock4Button.Square, b.Contains("square"));
        d.SetButtonState(DualShock4Button.Triangle, b.Contains("triangle"));
        d.SetButtonState(DualShock4Button.ShoulderLeft, b.Contains("l1"));
        d.SetButtonState(DualShock4Button.ShoulderRight, b.Contains("r1"));
        d.SetButtonState(DualShock4Button.TriggerLeft, o.L2 > 0.1);
        d.SetButtonState(DualShock4Button.TriggerRight, o.R2 > 0.1);
        d.SetButtonState(DualShock4Button.ThumbLeft, b.Contains("l3"));
        d.SetButtonState(DualShock4Button.ThumbRight, b.Contains("r3"));
        d.SetButtonState(DualShock4Button.Share, b.Contains("share"));
        d.SetButtonState(DualShock4Button.Options, b.Contains("options"));
        d.SetButtonState(DualShock4SpecialButton.Ps, b.Contains("ps"));
        d.SetButtonState(DualShock4SpecialButton.Touchpad, b.Contains("touchpad"));
        d.SetDPadDirection(DPad(b.Contains("up"), b.Contains("down"), b.Contains("left"), b.Contains("right")));
        d.SetAxisValue(DualShock4Axis.LeftThumbX, ToDs4Axis(o.Lx));
        d.SetAxisValue(DualShock4Axis.LeftThumbY, ToDs4Axis(o.Ly));
        d.SetAxisValue(DualShock4Axis.RightThumbX, ToDs4Axis(o.Rx));
        d.SetAxisValue(DualShock4Axis.RightThumbY, ToDs4Axis(o.Ry));
        d.SetSliderValue(DualShock4Slider.LeftTrigger, ToTrigger(o.L2));
        d.SetSliderValue(DualShock4Slider.RightTrigger, ToTrigger(o.R2));
        d.SubmitReport();
    }

    static DualShock4DPadDirection DPad(bool up, bool down, bool left, bool right)
    {
        if (up && down) { up = down = false; }
        if (left && right) { left = right = false; }
        return (up, down, left, right) switch
        {
            (true, _, true, _) => DualShock4DPadDirection.Northwest,
            (true, _, _, true) => DualShock4DPadDirection.Northeast,
            (_, true, true, _) => DualShock4DPadDirection.Southwest,
            (_, true, _, true) => DualShock4DPadDirection.Southeast,
            (true, _, _, _) => DualShock4DPadDirection.North,
            (_, true, _, _) => DualShock4DPadDirection.South,
            (_, _, true, _) => DualShock4DPadDirection.West,
            (_, _, _, true) => DualShock4DPadDirection.East,
            _ => DualShock4DPadDirection.None,
        };
    }

    /// <summary>
    /// Note l'emplacement XInput de la manette virtuelle : Driftless ne doit jamais la relire comme une vraie manette Xbox.
    /// Windows ne l'attribue qu'après quelques instants.
    /// </summary>
    static void RememberSlot(Target t) => Task.Run(async () =>
    {
        // tant que l'emplacement reste inconnu, aucune nouvelle manette XInput n'est adoptée (voir VirtualSlots)
        while (t.Xbox != null && t.Rumble != null)
        {
            try { t.Slot = t.Xbox.UserIndex; VirtualSlots.Found(t.Slot); return; }
            catch { await Task.Delay(100); }
        }
    });

    static void Detach(Target t)
    {
        if (t.Xbox != null) VirtualSlots.Removed(t.Slot);
        t.Rumble?.Invoke(0, 0); // jamais de vibration qui reste bloquée
        t.Rumble = null;
        try { t.Xbox?.Disconnect(); } catch { }
        try { t.Ds4?.Disconnect(); } catch { }
    }

    public void Remove(string id)
    {
        lock (_lock)
        {
            if (_targets.Remove(id, out var t)) Detach(t);
        }
    }

    /// <summary>Débranche toutes les manettes virtuelles (remap désactivé ou fermeture).</summary>
    public void Clear()
    {
        lock (_lock)
        {
            foreach (var t in _targets.Values) Detach(t);
            _targets.Clear();
            if (Status == "ok") Status = "off";
        }
    }

    public void Dispose()
    {
        Clear();
        lock (_lock)
        {
            try { _client?.Dispose(); } catch { }
            _client = null;
        }
    }
}
