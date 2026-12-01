using HidSharp;

namespace Driftless.Core;

/// <summary>Manette PS5 (DualSense et DualSense Edge).</summary>
public sealed class DualSense(HidDevice device) : HidController(device)
{
    public override string Kind => "dualsense";
    public override string DisplayName => "DualSense";
    public override PadCaps Caps { get; } = new(Light: true, PlayerLeds: true, Rumble: true, Battery: true, Touchpad: true, Motion: true);
    public override IReadOnlyList<string> Sources { get; } = Mapper.Sources.Where(s => s is not ("l4" or "r4")).ToList();

    byte _seq;

    protected override void OnOpened()
    {
        if (Bluetooth) RequestFeature(0x05); // passe en mode rapport complet (0x31)
        // Rapport séparé : éteint l'animation bleue d'origine pour pouvoir piloter la lightbar.
        var (r, o) = NewReport();
        r[o + 38] = 0x02; // autorise le réglage de la lightbar
        r[o + 41] = 0x02; // "light out"
        Finish(r);
        Write(r);
    }

    (byte[] report, int offset) NewReport()
    {
        if (Bluetooth)
        {
            var b = new byte[78];
            b[0] = 0x31; b[1] = (byte)(_seq << 4); b[2] = 0x10;
            _seq = (byte)((_seq + 1) & 0x0F);
            return (b, 3);
        }
        var u = new byte[63];
        u[0] = 0x02;
        return (u, 1);
    }

    void Finish(byte[] r) { if (Bluetooth) WriteBtCrc(r, 74); }

    protected override void Parse(byte[] b, int n, InputState s)
    {
        int o;
        if (b[0] == 0x01 && n >= 54) o = 1;
        else if (b[0] == 0x31 && n >= 55) o = 2;
        else if (b[0] == 0x01 && n >= 10)
        {
            // rapport Bluetooth simplifié (avant le passage en mode complet)
            s.Lx = InputState.Axis(b[1]); s.Ly = InputState.Axis(b[2]);
            s.Rx = InputState.Axis(b[3]); s.Ry = InputState.Axis(b[4]);
            s.SetFaceButtons(b[5]); s.SetShoulderButtons(b[6]);
            s.Ps = (b[7] & 0x01) != 0; s.Touchpad = (b[7] & 0x02) != 0;
            s.L2 = b[8] / 255.0; s.R2 = b[9] / 255.0;
            return;
        }
        else return;

        s.Lx = InputState.Axis(b[o]); s.Ly = InputState.Axis(b[o + 1]);
        s.Rx = InputState.Axis(b[o + 2]); s.Ry = InputState.Axis(b[o + 3]);
        s.L2 = b[o + 4] / 255.0; s.R2 = b[o + 5] / 255.0;
        s.SetFaceButtons(b[o + 7]);
        s.SetShoulderButtons(b[o + 8]);
        s.Ps = (b[o + 9] & 0x01) != 0; s.Touchpad = (b[o + 9] & 0x02) != 0; s.Mic = (b[o + 9] & 0x04) != 0;
        s.Gyro[0] = BitConverter.ToInt16(b, o + 15);
        s.Gyro[1] = BitConverter.ToInt16(b, o + 17);
        s.Gyro[2] = BitConverter.ToInt16(b, o + 19);
        s.Accel[0] = BitConverter.ToInt16(b, o + 21);
        s.Accel[1] = BitConverter.ToInt16(b, o + 23);
        s.Accel[2] = BitConverter.ToInt16(b, o + 25);
        s.Touch = ParseTouch(b, o + 32, 1920, 1080);
        byte st = b[o + 52];
        int lvl = st & 0x0F, chg = (st & 0xF0) >> 4;
        s.Charging = chg is 1 or 2;
        s.Battery = chg == 2 ? 100 : Math.Min(100, lvl * 10 + 5);
    }

    protected override byte[] BuildOutput(Rgb c, byte playerLeds, byte large, byte small)
    {
        var (r, o) = NewReport();
        r[o] = 0x01 | 0x02;                     // vibrations « compatibles » (émulation des moteurs classiques)
        r[o + 1] = 0x04 | 0x10;                 // lightbar + LED joueur
        r[o + 2] = small;                       // moteur droit (faible)
        r[o + 3] = large;                       // moteur gauche (fort)
        r[o + 43] = (byte)(playerLeds | 0x20);  // 0x20 = changement instantané
        r[o + 44] = c.R; r[o + 45] = c.G; r[o + 46] = c.B;
        Finish(r);
        return r;
    }
}
