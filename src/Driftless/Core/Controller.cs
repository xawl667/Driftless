using System.Runtime.InteropServices;
using HidSharp;
using Microsoft.Win32.SafeHandles;

namespace Driftless.Core;

/// <summary>Base commune DS4 / DualSense : ouverture HID, lecture en continu, écriture des rapports de sortie.</summary>
public abstract class Controller : IDisposable, IActionTarget
{
    protected readonly HidDevice Device;
    protected HidStream? Stream;

    public string Id { get; }
    /// <summary>Identifiant stable (numéro de série / adresse MAC) pour retrouver le profil attribué.</summary>
    public string Key { get; }
    public bool Bluetooth { get; }
    /// <summary>usb | bluetooth | wireless (adaptateur sans fil Sony) | connected (type inconnu)</summary>
    public string Connection { get; }
    public abstract string Kind { get; }
    public int Slot { get; set; }
    public Rgb Color { get; private set; }
    /// <summary>Couleur du profil avant équilibrage (pour l'affichage 3D).</summary>
    public Rgb DisplayColor { get; set; }
    /// <summary>Dernier état envoyé aux jeux (après remap et zones mortes), pour l'affichage.</summary>
    public OutputState? LastOutput { get; set; }
    /// <summary>Identifiant d'instance Windows (ex. HID\VID_054C&amp;PID_09CC\...) utilisé par HidHide.</summary>
    public string? InstanceId => _instanceId ??= HidHide.InstanceIdFromPath(Id);
    string? _instanceId;

    readonly InputState _input = new();
    readonly object _writeLock = new();
    volatile bool _closed;
    // état de sortie voulu (lumière + vibrations) et dernier état réellement écrit
    Rgb _color, _lastColor;
    byte _leds, _lastLeds = 0xFF;
    byte _rumbleLarge, _rumbleSmall, _lastLarge, _lastSmall;
    // retours des scripts (avec date d'expiration)
    Rgb _scriptLight; long _scriptLightUntil;
    byte _scriptLarge, _scriptSmall; long _scriptRumbleUntil;
    long _lastWriteTicks;
    SafeFileHandle? _controlHandle;

    public event Action<Controller>? Disconnected;
    /// <summary>Nouvel état d'entrée (sur le fil de lecture, à chaque rapport de la manette).</summary>
    public event Action<Controller, InputState>? InputReceived;

    protected Controller(HidDevice device)
    {
        Device = device;
        Id = device.DevicePath;
        int inputLength = SafeLength(device.GetMaxInputReportLength);
        Bluetooth = inputLength != 64;
        Connection = inputLength == 0 ? "connected"
            : device.ProductID == 0x0BA0 ? "wireless"
            : Bluetooth ? "bluetooth" : "usb";
        string key;
        try { key = device.GetSerialNumber(); } catch { key = ""; }
        Key = string.IsNullOrWhiteSpace(key) ? Id : key.Trim();
    }

    static int SafeLength(Func<int> f) { try { return f(); } catch { return 0; } }

    public InputState Snapshot() { lock (_input) return _input.Clone(); }

    public bool Open()
    {
        if (!Device.TryOpen(out var s)) return false;
        Stream = s;
        Stream.ReadTimeout = Timeout.Infinite;
        Stream.WriteTimeout = 500;
        try { OnOpened(); } catch { /* le mode étendu est optionnel */ }
        new Thread(ReadLoop) { IsBackground = true, Name = $"{Kind}-read" }.Start();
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
            while (!_closed)
            {
                int n = Stream!.Read(buf, 0, buf.Length);
                if (n <= 0) continue;
                InputState snapshot;
                lock (_input) { Parse(buf, n, _input); snapshot = _input.Clone(); }
                try { InputReceived?.Invoke(this, snapshot); }
                catch (Exception ex) { Diag.Error("lecture manette", ex); /* un abonné en erreur ne coupe pas la lecture */ }
            }
        }
        catch { }
        if (!_closed)
        {
            _closed = true;
            Disconnected?.Invoke(this);
        }
    }

    protected abstract void Parse(byte[] b, int n, InputState s);
    /// <param name="large">Moteur fort (gauche), 0-255.</param>
    /// <param name="small">Moteur faible (droite), 0-255.</param>
    protected abstract byte[] BuildOutput(Rgb color, byte playerLeds, byte large, byte small);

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

    /// <summary>Couleur imposée par un script, si elle est encore valable.</summary>
    public Rgb? ScriptLight => Environment.TickCount64 < Interlocked.Read(ref _scriptLightUntil) ? _scriptLight : null;

    public void SetScriptLight(Rgb color, double seconds)
    {
        _scriptLight = color;
        Interlocked.Exchange(ref _scriptLightUntil, Environment.TickCount64 + (long)(seconds * 1000));
    }

    /// <summary>Vibration demandée par un script (fort/faible de 0 à 1) ; s'ajoute à celle du jeu.</summary>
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
        if (_closed || Stream == null) return;
        lock (_writeLock)
        {
            long now = Environment.TickCount64;
            bool scriptOn = now < _scriptRumbleUntil;
            byte large = Math.Max(_rumbleLarge, scriptOn ? _scriptLarge : (byte)0);
            byte small = Math.Max(_rumbleSmall, scriptOn ? _scriptSmall : (byte)0);
            bool same = _color == _lastColor && _leds == _lastLeds && large == _lastLarge && small == _lastSmall;
            if (same && now - _lastWriteTicks < 2000) return;
            var report = BuildOutput(_color, _leds, large, small);
            if (Write(report))
            {
                _lastColor = _color; _lastLeds = _leds; _lastLarge = large; _lastSmall = small;
                _lastWriteTicks = now;
                Color = _color;
            }
        }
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

    public void Dispose()
    {
        _closed = true;
        try { Stream?.Dispose(); } catch { }
        _controlHandle?.Dispose();
        GC.SuppressFinalize(this);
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
