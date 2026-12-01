using System.Runtime.InteropServices;
using HidSharp;
using Microsoft.Win32.SafeHandles;

namespace Driftless.Core;

/// <summary>
/// Base commune de toutes les manettes : état d'entrée, envoi aux abonnés (remap, actions), battement de cœur,
/// lumière et vibrations. La façon de lire et d'écrire dépend du type : HID (<see cref="HidController"/>)
/// ou XInput (<see cref="XInputPad"/>).
/// </summary>
public abstract class Controller : IDisposable, IActionTarget
{
    public string Id { get; }
    /// <summary>Identifiant stable (numéro de série / adresse MAC) pour retrouver le profil attribué.</summary>
    public string Key { get; }
    public bool Bluetooth { get; }
    /// <summary>usb | bluetooth | wireless (adaptateur sans fil) | connected (type inconnu)</summary>
    public string Connection { get; }
    public abstract string Kind { get; }
    /// <summary>Nom affiché (« DualShock 4 », « 8BitDo Ultimate 2C »…).</summary>
    public abstract string DisplayName { get; }
    /// <summary>Disposition des boutons et noms affichés : playstation | xbox | nintendo.</summary>
    public virtual string Family => "playstation";
    /// <summary>Dessin utilisé par l'interface.</summary>
    public virtual string Visual => Kind;
    public abstract PadCaps Caps { get; }
    /// <summary>Commandes physiques présentes sur cette manette (pour le remap et l'affichage).</summary>
    public abstract IReadOnlyList<string> Sources { get; }
    public int Slot { get; set; }
    public Rgb Color { get; private set; }
    /// <summary>Couleur du profil avant équilibrage (pour l'affichage).</summary>
    public Rgb DisplayColor { get; set; }
    /// <summary>Dernier état envoyé aux jeux (après remap et zones mortes), pour l'affichage.</summary>
    public OutputState? LastOutput { get; set; }
    /// <summary>Identifiant d'instance Windows (ex. HID\VID_054C&amp;PID_09CC\...) utilisé par HidHide ; null si inconnu.</summary>
    public virtual string? InstanceId => null;
    /// <summary>Périphériques Windows à cacher aux jeux (HidHide) quand la manette virtuelle les remplace.</summary>
    public virtual IReadOnlyList<string> HideIds => InstanceId is { } id ? [id] : [];

    readonly InputState _input = new();
    readonly object _writeLock = new();
    volatile bool _closed;
    // état de sortie voulu (lumière + vibrations) et dernier état réellement écrit
    Rgb _color, _lastColor;
    byte _leds, _lastLeds = 0xFF;
    byte _rumbleLarge, _rumbleSmall, _lastLarge, _lastSmall;
    // retours des actions (avec date d'expiration)
    Rgb _scriptLight; long _scriptLightUntil;
    byte _scriptLarge, _scriptSmall; long _scriptRumbleUntil;
    long _lastWriteTicks;

    public event Action<Controller>? Disconnected;
    /// <summary>Nouvel état d'entrée (à chaque rapport de la manette, et au moins toutes les 20 ms).</summary>
    public event Action<Controller, InputState>? InputReceived;

    protected Controller(string id, string key, string connection)
    {
        Id = id;
        Key = key;
        Connection = connection;
        Bluetooth = connection == "bluetooth";
    }

    protected bool Closed => _closed;

    public InputState Snapshot() { lock (_input) return _input.Clone(); }

    /// <summary>Ouvre la manette et démarre la lecture ; false si elle est inutilisable (occupée, mauvaise interface).</summary>
    public abstract bool Open();

    /// <summary>Met à jour l'état d'entrée puis le transmet.</summary>
    protected void Update(Action<InputState> change)
    {
        lock (_input) change(_input);
        Emit();
    }

    /// <summary>La manette a disparu (débranchée, éteinte).</summary>
    protected void Lost()
    {
        if (_closed) return;
        _closed = true;
        Disconnected?.Invoke(this);
    }

    // ---------- envoi aux abonnés et battement de cœur ----------
    const int HeartbeatMs = 20;
    readonly object _emitLock = new();
    long _lastEmit;

    /// <summary>
    /// Transmet l'état aux abonnés, un seul à la fois (lecture et battement de cœur ne se chevauchent pas).
    /// L'état est lu sous le verrou : un envoi ne peut jamais être plus ancien que le précédent.
    /// </summary>
    void Emit(bool onlyIfIdle = false)
    {
        lock (_emitLock)
        {
            long now = Environment.TickCount64;
            if (onlyIfIdle && now - _lastEmit < HeartbeatMs) return;
            _lastEmit = now;
            var snapshot = Snapshot();
            try { InputReceived?.Invoke(this, snapshot); }
            catch (Exception ex) { Diag.Error("lecture manette", ex); /* un abonné en erreur ne coupe pas la lecture */ }
        }
    }

    /// <summary>
    /// Certaines manettes (8BitDo…) n'envoient rien tant qu'on n'y touche pas : sans nouveau rapport depuis 20 ms,
    /// le même état est renvoyé pour que les actions (anti-inactivité, auto-clic) continuent de tourner.
    /// Fil séparé : la lecture elle-même n'est jamais interrompue (une lecture annulée pourrait perdre un relâchement).
    /// </summary>
    protected void StartHeartbeat() => new Thread(() =>
    {
        while (!_closed)
        {
            Thread.Sleep(HeartbeatMs);
            if (!_closed) Emit(onlyIfIdle: true);
        }
    }) { IsBackground = true, Name = $"{Kind}-heartbeat" }.Start();

    // ---------- sorties : lumière, LED joueur, vibrations ----------

    /// <summary>Écrit lumière et vibrations sur la manette.</summary>
    /// <param name="large">Moteur fort (gauche), 0-255.</param>
    /// <param name="small">Moteur faible (droite), 0-255.</param>
    /// <returns>true si l'état a été écrit ; false si rien n'est à écrire ou si l'écriture a échoué.</returns>
    protected abstract bool SendOutput(Rgb color, byte playerLeds, byte large, byte small);

    /// <summary>Couleur (et LED joueur sur DualSense).</summary>
    public void SetLight(Rgb color, byte playerLeds)
    {
        lock (_writeLock) { _color = color; _leds = playerLeds; }
        Flush();
    }

    /// <summary>Vibrations demandées par un jeu via la manette virtuelle.</summary>
    public void SetRumble(byte large, byte small)
    {
        lock (_writeLock) { _rumbleLarge = large; _rumbleSmall = small; }
        Flush();
    }

    /// <summary>Couleur imposée par une action, si elle est encore valable.</summary>
    public Rgb? ScriptLight => Environment.TickCount64 < Interlocked.Read(ref _scriptLightUntil) ? _scriptLight : null;

    public void SetScriptLight(Rgb color, double seconds)
    {
        _scriptLight = color;
        Interlocked.Exchange(ref _scriptLightUntil, Environment.TickCount64 + (long)(seconds * 1000));
    }

    /// <summary>Vibration demandée par une action (fort/faible de 0 à 1) ; s'ajoute à celle du jeu.</summary>
    public void SetScriptRumble(double large, double small, double seconds)
    {
        lock (_writeLock)
        {
            _scriptLarge = (byte)Math.Round(Math.Clamp(large, 0, 1) * 255);
            _scriptSmall = (byte)Math.Round(Math.Clamp(small, 0, 1) * 255);
            _scriptRumbleUntil = Environment.TickCount64 + (long)(seconds * 1000);
        }
        Flush();
    }

    /// <summary>Écrit l'état de sortie s'il a changé (ou toutes les 2 s pour reprendre la main si un autre logiciel l'a modifié).</summary>
    void Flush()
    {
        if (_closed) return;
        lock (_writeLock)
        {
            long now = Environment.TickCount64;
            bool scriptOn = now < _scriptRumbleUntil;
            byte large = Math.Max(_rumbleLarge, scriptOn ? _scriptLarge : (byte)0);
            byte small = Math.Max(_rumbleSmall, scriptOn ? _scriptSmall : (byte)0);
            bool same = _color == _lastColor && _leds == _lastLeds && large == _lastLarge && small == _lastSmall;
            if (same && now - _lastWriteTicks < 2000) return;
            if (SendOutput(_color, _leds, large, small))
            {
                _lastColor = _color; _lastLeds = _leds; _lastLarge = large; _lastSmall = small;
                _lastWriteTicks = now;
                Color = _color;
            }
        }
    }

    protected virtual void OnDispose() { }

    public void Dispose()
    {
        _closed = true;
        OnDispose();
        GC.SuppressFinalize(this);
    }
}

/// <summary>Manette HID (DS4, DualSense, Switch Pro, manettes génériques) : lecture continue des rapports, écriture des rapports de sortie.</summary>
public abstract class HidController : Controller
{
    protected readonly HidDevice Device;
    protected HidStream? Stream;
    SafeFileHandle? _controlHandle;
    string? _instanceId;

    protected HidController(HidDevice device) : base(device.DevicePath, KeyOf(device), ConnectionOf(device))
    {
        Device = device;
    }

    static string KeyOf(HidDevice d)
    {
        string key;
        try { key = d.GetSerialNumber(); } catch { key = ""; }
        return string.IsNullOrWhiteSpace(key) ? d.DevicePath : key.Trim();
    }

    static string ConnectionOf(HidDevice d)
    {
        int inputLength = SafeLength(d.GetMaxInputReportLength);
        return inputLength == 0 ? "connected"
            : d.VendorID == 0x054C && d.ProductID == 0x0BA0 ? "wireless"
            : inputLength != 64 ? "bluetooth" : "usb";
    }

    protected static int SafeLength(Func<int> f) { try { return f(); } catch { return 0; } }

    public override string? InstanceId => _instanceId ??= HidHide.InstanceIdFromPath(Id);

    public override bool Open()
    {
        if (!Device.TryOpen(out var s)) return false;
        Stream = s;
        Stream.ReadTimeout = Timeout.Infinite;
        Stream.WriteTimeout = 500;
        try { OnOpened(); } catch { /* initialisation optionnelle (mode étendu…) */ }
        new Thread(ReadLoop) { IsBackground = true, Name = $"{Kind}-read" }.Start();
        StartHeartbeat();
        return true;
    }

    protected virtual void OnOpened() { }

    protected void RequestFeature(byte reportId)
    {
        var buf = new byte[Math.Max(SafeLength(Device.GetMaxFeatureReportLength), 64)];
        buf[0] = reportId;
        try { Stream!.GetFeature(buf); } catch { }
    }

    void ReadLoop()
    {
        var buf = new byte[Math.Max(SafeLength(Device.GetMaxInputReportLength), 64)];
        try
        {
            while (!Closed)
            {
                int n = Stream!.Read(buf, 0, buf.Length);
                if (n > 0) Update(s => Parse(buf, n, s));
            }
        }
        catch { }
        Lost();
    }

    protected abstract void Parse(byte[] b, int n, InputState s);
    /// <returns>null si la manette n'a rien à recevoir (ni lumière ni vibrations).</returns>
    protected abstract byte[]? BuildOutput(Rgb color, byte playerLeds, byte large, byte small);

    protected override bool SendOutput(Rgb color, byte playerLeds, byte large, byte small)
    {
        if (Stream == null) return false;
        var report = BuildOutput(color, playerLeds, large, small);
        return report != null && Write(report);
    }

    protected bool Write(byte[] report)
    {
        var buf = new byte[Math.Max(SafeLength(Device.GetMaxOutputReportLength), report.Length)];
        report.CopyTo(buf, 0);
        try
        {
            Stream!.Write(buf);
            return true;
        }
        catch
        {
            // Certains pilotes Bluetooth refusent l'écriture "interrupt" : on tente le canal de contrôle.
            try
            {
                _controlHandle ??= Native.CreateFile(Id, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                return !_controlHandle.IsInvalid && Native.HidD_SetOutputReport(_controlHandle, buf, buf.Length);
            }
            catch { return false; }
        }
    }

    protected override void OnDispose()
    {
        try { Stream?.Dispose(); } catch { }
        _controlHandle?.Dispose();
    }

    static class Native
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool HidD_SetOutputReport(SafeFileHandle device, byte[] buffer, int length);
    }

    // ---------- utilitaires ----------
    static readonly uint[] CrcTable = BuildCrcTable();
    static uint[] BuildCrcTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }

    /// <summary>CRC32 Bluetooth Sony : calculé sur l'octet 0xA2 suivi des <paramref name="count"/> premiers octets, écrit juste après.</summary>
    protected static void WriteBtCrc(byte[] report, int count)
    {
        uint c = 0xFFFFFFFF;
        c = CrcTable[(c ^ 0xA2) & 0xFF] ^ (c >> 8);
        for (int i = 0; i < count; i++) c = CrcTable[(c ^ report[i]) & 0xFF] ^ (c >> 8);
        c ^= 0xFFFFFFFF;
        BitConverter.TryWriteBytes(report.AsSpan(count, 4), c);
    }

    protected static double[]? ParseTouch(byte[] b, int o, double maxX, double maxY)
    {
        if ((b[o] & 0x80) != 0) return null;
        int x = b[o + 1] | ((b[o + 2] & 0x0F) << 8);
        int y = (b[o + 2] >> 4) | (b[o + 3] << 4);
        return [Math.Clamp(x / maxX, 0, 1), Math.Clamp(y / maxY, 0, 1)];
    }
}
