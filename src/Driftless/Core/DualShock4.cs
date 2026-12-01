using HidSharp;

namespace Driftless.Core;

public sealed class DualShock4(HidDevice device) : HidController(device)
{
    public override string Kind => "ds4";
    public override string DisplayName => "DualShock 4";
    public override PadCaps Caps { get; } = new(Light: true, PlayerLeds: false, Rumble: true, Battery: true, Touchpad: true, Motion: true);
    public override IReadOnlyList<string> Sources { get; } = Mapper.Sources.Where(s => s is not ("mic" or "l4" or "r4")).ToList();

    // En Bluetooth, lire le rapport de calibration 0x05 bascule la manette en mode étendu (rapports 0x11).
    protected override void OnOpened()
    {
        if (Bluetooth) RequestFeature(0x05);
    }

    protected override void Parse(byte[] b, int n, InputState s)
    {
        int o;
        if (b[0] == 0x01 && n >= 10) o = 1;
        else if (b[0] == 0x11 && n >= 12) o = 3;
        else return;

        s.Lx = InputState.Axis(b[o]); s.Ly = InputState.Axis(b[o + 1]);
        s.Rx = InputState.Axis(b[o + 2]); s.Ry = InputState.Axis(b[o + 3]);
        s.SetFaceButtons(b[o + 4]);
        s.SetShoulderButtons(b[o + 5]);
        s.Ps = (b[o + 6] & 0x01) != 0; s.Touchpad = (b[o + 6] & 0x02) != 0;
        s.L2 = b[o + 7] / 255.0; s.R2 = b[o + 8] / 255.0;

        if (n >= o + 38)
        {
            s.Gyro[0] = BitConverter.ToInt16(b, o + 12);
            s.Gyro[1] = BitConverter.ToInt16(b, o + 14);
            s.Gyro[2] = BitConverter.ToInt16(b, o + 16);
            s.Accel[0] = BitConverter.ToInt16(b, o + 18);
            s.Accel[1] = BitConverter.ToInt16(b, o + 20);
            s.Accel[2] = BitConverter.ToInt16(b, o + 22);
            byte st = b[o + 29];
            s.Charging = (st & 0x10) != 0;
            int lvl = st & 0x0F;
            s.Battery = Math.Min(100, (int)Math.Round(lvl / (s.Charging ? 11.0 : 10.0) * 100));
            s.Touch = ParseTouch(b, o + 34, 1920, 943);
        }
    }

    protected override byte[] BuildOutput(Rgb c, byte playerLeds, byte large, byte small)
    {
        if (Bluetooth)
        {
            var r = new byte[78];
            r[0] = 0x11; r[1] = 0xC0; r[3] = 0x07;   // vibrations + lightbar + clignotement
            r[6] = small; r[7] = large;
            r[8] = c.R; r[9] = c.G; r[10] = c.B;
            WriteBtCrc(r, 74);
            return r;
        }
        var u = new byte[32];
        u[0] = 0x05; u[1] = 0x07; u[2] = 0x04;
        u[4] = small; u[5] = large;
        u[6] = c.R; u[7] = c.G; u[8] = c.B;
        return u;
    }
}
