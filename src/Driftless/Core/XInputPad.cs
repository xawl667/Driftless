using System.Runtime.InteropServices;

namespace Driftless.Core;

/// <summary>
/// Emplacements XInput (0 à 3) occupés par les manettes virtuelles Xbox 360 de Driftless :
/// elles ne doivent jamais être relues comme de vraies manettes (sinon Driftless se renverrait ses propres commandes).
/// </summary>
public static class VirtualSlots
{
    static readonly object Lock = new();
    static readonly HashSet<int> Slots = [];
    static int _unknown;          // manettes virtuelles dont l'emplacement n'est pas encore connu
    static long _lastChange;

    /// <summary>Une manette virtuelle Xbox 360 se connecte : son emplacement sera connu un peu plus tard.</summary>
    public static void Connecting() { lock (Lock) { _unknown++; _lastChange = Environment.TickCount64; } }

    /// <summary>Emplacement trouvé.</summary>
    public static void Found(int slot) { lock (Lock) { Slots.Add(slot); _unknown = Math.Max(0, _unknown - 1); } }

    /// <summary>Manette virtuelle débranchée (emplacement connu ou non).</summary>
    public static void Removed(int slot)
    {
        lock (Lock)
        {
            if (slot >= 0) Slots.Remove(slot); else _unknown = Math.Max(0, _unknown - 1);
            _lastChange = Environment.TickCount64;
        }
    }

    /// <summary>
    /// Vrai si l'emplacement est (ou pourrait être) celui d'une manette virtuelle de Driftless :
    /// emplacement réservé, emplacement d'une virtuelle pas encore identifiée, ou changement très récent.
    /// </summary>
    public static bool IsVirtualOrUnsure(int slot)
    {
        lock (Lock) return Slots.Contains(slot) || _unknown > 0 || Environment.TickCount64 - _lastChange < 1500;
    }

    public static bool Contains(int slot) { lock (Lock) return Slots.Contains(slot); }
}

/// <summary>
/// Manette lue par XInput : Xbox 360, Xbox One, Xbox Series, Elite, et toutes les manettes compatibles
/// (8BitDo en mode X, manettes tierces). Pas de lumière ; vibrations et batterie (sans fil) gérées.
/// </summary>
public sealed class XInputPad : Controller
{
    static readonly PadCaps WiredCaps = new(Light: false, PlayerLeds: false, Rumble: true, Battery: false, Touchpad: false, Motion: false);
    static readonly PadCaps WirelessCaps = WiredCaps with { Battery = true };
    static readonly IReadOnlyList<string> XboxSources =
        Mapper.Sources.Where(s => s is not ("touchpad" or "mic" or "l4" or "r4")).ToList();

    readonly int _slot;
    readonly string _name;
    readonly bool _wireless;
    readonly ushort _vid, _pid;
    IReadOnlyList<string>? _hideIds;
    uint _lastPacket = uint.MaxValue;

    XInputPad(int slot, ushort vid, ushort pid, string name, bool wireless)
        : base($"xinput:{slot}", vid != 0 ? $"xinput:{vid:X4}:{pid:X4}" : $"xinput:slot{slot}", wireless ? "wireless" : "usb")
    {
        _slot = slot;
        _vid = vid;
        _pid = pid;
        _name = name;
        _wireless = wireless;
    }

    /// <summary>
    /// XInput ne dit pas quel périphérique Windows occupe l'emplacement : on cache toutes les vraies manettes
    /// de ce modèle (jamais la Xbox 360 virtuelle de Driftless, qui a parfois la même identité).
    /// </summary>
    public override IReadOnlyList<string> HideIds => _hideIds ??= _vid != 0 ? DeviceTree.RealInstances(_vid, _pid) : [];

    public int XInputSlot => _slot;
    public override string Kind => "xinput";
    public override string DisplayName => _name;
    public override string Family => "xbox";
    /// <summary>Dessin : Xbox 360 (et l'identité 045E:028E des manettes tierces en mode X), sinon Xbox Series.</summary>
    public override string Visual => (_vid, _pid) is (0x045E, 0x028E or 0x0719 or 0x028F or 0x0291) ? "xbox360" : "xbox";
    public override PadCaps Caps => _wireless ? WirelessCaps : WiredCaps;
    public override IReadOnlyList<string> Sources => XboxSources;

    /// <summary>Crée la manette de l'emplacement <paramref name="slot"/> si une vraie manette y est branchée.</summary>
    public static XInputPad? TryCreate(int slot)
    {
        if (!Native.Available || Native.GetState(slot, out _) != 0) return null;
        ushort vid = 0, pid = 0;
        if (Native.GetCapabilitiesEx(slot, out var caps)) { vid = caps.VendorId; pid = caps.ProductId; }
        bool wireless = Native.GetBattery(slot, out var bat) && bat.BatteryType is 2 or 3; // piles ou batterie
        return new XInputPad(slot, vid, pid, NameOf(vid, pid), wireless);
    }

    static string NameOf(ushort vid, ushort pid) => (vid, pid) switch
    {
        (0x045E, 0x0B12 or 0x0B13 or 0x0B20 or 0x0B21) => Lang.T("Manette Xbox Series", "Xbox Series controller"),
        (0x045E, 0x02E3 or 0x0B00 or 0x0B05 or 0x0B22) => Lang.T("Manette Xbox Elite", "Xbox Elite controller"),
        (0x045E, 0x02D1 or 0x02DD or 0x02EA or 0x02FD or 0x02E0) => Lang.T("Manette Xbox One", "Xbox One controller"),
        (0x045E, 0x0719) => Lang.T("Manette Xbox 360 sans fil", "Xbox 360 wireless controller"),
        // aussi l'identité des manettes tierces en mode X (8BitDo…)
        (0x045E, 0x028E) => Lang.T("Manette Xbox 360 ou compatible", "Xbox 360 or compatible controller"),
        (0x2DC8, _) => Lang.T("8BitDo (mode X-input)", "8BitDo (X-input mode)"),
        _ => Lang.T("Manette Xbox (XInput)", "Xbox controller (XInput)"),
    };

    public override bool Open()
    {
        new Thread(PollLoop) { IsBackground = true, Name = $"xinput{_slot}-read" }.Start();
        StartHeartbeat();
        return true;
    }

    /// <summary>XInput se lit en interrogeant : 250 fois par seconde, et on ne transmet que les changements.</summary>
    void PollLoop()
    {
        long nextBattery = 0;
        while (!Closed)
        {
            // l'emplacement est devenu celui d'une manette virtuelle Driftless (la vraie a été débranchée entre-temps)
            if (VirtualSlots.Contains(_slot) || Native.GetState(_slot, out var st) != 0) { Lost(); return; }
            if (st.PacketNumber != _lastPacket)
            {
                _lastPacket = st.PacketNumber;
                var g = st.Gamepad;
                Update(s => Apply(g, s));
            }
            long now = Environment.TickCount64;
            if (_wireless && now >= nextBattery)
            {
                nextBattery = now + 5000;
                if (Native.GetBattery(_slot, out var b))
                    Update(s => s.Battery = b.BatteryLevel switch { 0 => 5, 1 => 30, 2 => 65, _ => 100 });
            }
            Thread.Sleep(4);
        }
    }

    static void Apply(Native.Gamepad g, InputState s)
    {
        ushort b = g.Buttons;
        s.Up = (b & 0x0001) != 0; s.Down = (b & 0x0002) != 0; s.Left = (b & 0x0004) != 0; s.Right = (b & 0x0008) != 0;
        s.Options = (b & 0x0010) != 0; s.Share = (b & 0x0020) != 0;
        s.L3 = (b & 0x0040) != 0; s.R3 = (b & 0x0080) != 0;
        s.L1 = (b & 0x0100) != 0; s.R1 = (b & 0x0200) != 0;
        s.Ps = (b & 0x0400) != 0; // Guide (lu par l'entrée cachée XInputGetStateEx)
        s.Cross = (b & 0x1000) != 0; s.Circle = (b & 0x2000) != 0; s.Square = (b & 0x4000) != 0; s.Triangle = (b & 0x8000) != 0;
        // XInput : Y vers le haut positif ; Driftless : Y vers le bas positif
        s.Lx = Axis(g.ThumbLX); s.Ly = -Axis(g.ThumbLY);
        s.Rx = Axis(g.ThumbRX); s.Ry = -Axis(g.ThumbRY);
        s.L2 = g.LeftTrigger / 255.0; s.R2 = g.RightTrigger / 255.0;
        s.L2b = g.LeftTrigger > 30; s.R2b = g.RightTrigger > 30;
    }

    static double Axis(short v) => Math.Clamp(v / 32767.0, -1, 1);

    protected override bool SendOutput(Rgb color, byte playerLeds, byte large, byte small)
    {
        var v = new Native.Vibration { Left = (ushort)(large * 257), Right = (ushort)(small * 257) };
        return Native.SetState(_slot, ref v) == 0;
    }

    protected override void OnDispose()
    {
        var v = new Native.Vibration();
        try { Native.SetState(_slot, ref v); } catch { }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Gamepad { public ushort Buttons; public byte LeftTrigger, RightTrigger; public short ThumbLX, ThumbLY, ThumbRX, ThumbRY; }

        [StructLayout(LayoutKind.Sequential)]
        public struct State { public uint PacketNumber; public Gamepad Gamepad; }

        [StructLayout(LayoutKind.Sequential)]
        public struct Vibration { public ushort Left, Right; }

        [StructLayout(LayoutKind.Sequential)]
        public struct CapabilitiesEx
        {
            public byte Type, SubType; public ushort Flags; public Gamepad Gamepad; public Vibration Vibration;
            public ushort VendorId, ProductId, ProductVersion, Unknown1; public uint Unknown2;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Battery { public byte BatteryType, BatteryLevel; }

        // entrées cachées de xinput1_4 : 100 = état avec le bouton Guide, 108 = capacités avec VID/PID
        [DllImport("xinput1_4.dll", EntryPoint = "#100")] static extern uint XInputGetStateEx(int index, out State state);
        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern uint XInputGetState(int index, out State state);
        [DllImport("xinput1_4.dll", EntryPoint = "#108")] static extern uint XInputGetCapabilitiesEx(uint one, int index, uint flags, out CapabilitiesEx caps);
        [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")] static extern uint XInputSetState(int index, ref Vibration v);
        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation")] static extern uint XInputGetBatteryInformation(int index, byte devType, out Battery b);

        static bool _noEx;
        public static readonly bool Available = Probe();

        static bool Probe()
        {
            try { XInputGetState(0, out _); return true; }
            catch { return false; }
        }

        public static uint GetState(int index, out State s)
        {
            if (!_noEx)
            {
                try { return XInputGetStateEx(index, out s); }
                catch (EntryPointNotFoundException) { _noEx = true; }
            }
            return XInputGetState(index, out s);
        }

        public static bool GetCapabilitiesEx(int index, out CapabilitiesEx caps)
        {
            try { return XInputGetCapabilitiesEx(1, index, 0, out caps) == 0; }
            catch { caps = default; return false; }
        }

        public static bool GetBattery(int index, out Battery b)
        {
            try { return XInputGetBatteryInformation(index, 0, out b) == 0; }
            catch { b = default; return false; }
        }

        public static uint SetState(int index, ref Vibration v)
        {
            try { return XInputSetState(index, ref v); }
            catch { return 1; }
        }
    }
}
