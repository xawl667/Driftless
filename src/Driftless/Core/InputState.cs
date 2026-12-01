namespace Driftless.Core;

/// <summary>État normalisé d'une manette (DS4 ou DualSense). Les champs sont envoyés tels quels à l'interface.</summary>
public sealed class InputState
{
    // sticks -1..1 (y vers le bas positif), gâchettes 0..1
    public double Lx, Ly, Rx, Ry, L2, R2;
    public bool Up, Down, Left, Right;
    public bool Square, Cross, Circle, Triangle;
    public bool L1, R1, L2b, R2b, Share, Options, L3, R3, Ps, Touchpad, Mic;
    /// <summary>Boutons supplémentaires (8BitDo : L4 / R4, palettes arrière…).</summary>
    public bool L4, R4;
    /// <summary>Position du doigt sur le pavé tactile (0..1), null si pas de contact.</summary>
    public double[]? Touch;
    /// <summary>Accéléromètre brut (~8192 = 1 g). Repère : +X droite, +Y haut, +Z vers le joueur.</summary>
    public int[] Accel = new int[3];
    /// <summary>Gyroscope brut (~16,4 = 1 °/s), même repère, règle de la main droite.</summary>
    public int[] Gyro = new int[3];
    public int? Battery;
    public bool Charging;

    static readonly bool[][] Dpad =
    [
        [true, false, false, false], [true, false, false, true], [false, false, false, true], [false, true, false, true],
        [false, true, false, false], [false, true, true, false], [false, false, true, false], [true, false, true, false],
    ];

    internal static double Axis(byte v)
    {
        double a = (v - 128) / 127.0;
        return Math.Clamp(a, -1, 1);
    }

    internal void SetDpad(int nibble)
    {
        var d = nibble < 8 ? Dpad[nibble] : [false, false, false, false];
        Up = d[0]; Down = d[1]; Left = d[2]; Right = d[3];
    }

    internal void SetFaceButtons(byte b)
    {
        SetDpad(b & 0x0F);
        Square = (b & 0x10) != 0; Cross = (b & 0x20) != 0; Circle = (b & 0x40) != 0; Triangle = (b & 0x80) != 0;
    }

    internal void SetShoulderButtons(byte b)
    {
        L1 = (b & 0x01) != 0; R1 = (b & 0x02) != 0; L2b = (b & 0x04) != 0; R2b = (b & 0x08) != 0;
        Share = (b & 0x10) != 0; Options = (b & 0x20) != 0; L3 = (b & 0x40) != 0; R3 = (b & 0x80) != 0;
    }

    /// <summary>Bouton par son nom de commande (manettes génériques).</summary>
    internal void SetButton(string name, bool on)
    {
        switch (name)
        {
            case "cross": Cross = on; break;
            case "circle": Circle = on; break;
            case "square": Square = on; break;
            case "triangle": Triangle = on; break;
            case "l1": L1 = on; break;
            case "r1": R1 = on; break;
            case "l2b": L2b = on; break;
            case "r2b": R2b = on; break;
            case "share": Share = on; break;
            case "options": Options = on; break;
            case "l3": L3 = on; break;
            case "r3": R3 = on; break;
            case "ps": Ps = on; break;
            case "touchpad": Touchpad = on; break;
            case "mic": Mic = on; break;
            case "l4": L4 = on; break;
            case "r4": R4 = on; break;
        }
    }

    public InputState Clone()
    {
        var c = (InputState)MemberwiseClone();
        c.Accel = (int[])Accel.Clone();
        c.Gyro = (int[])Gyro.Clone();
        c.Touch = Touch == null ? null : (double[])Touch.Clone();
        return c;
    }
}
