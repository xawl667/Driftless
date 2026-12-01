using HidSharp;

namespace Driftless.Core;

/// <summary>
/// Manette Switch Pro (et 8BitDo en mode Switch, qui prennent la même identité), en USB ou Bluetooth.
/// EXPÉRIMENTAL : écrit d'après la documentation du protocole (rétro-ingénierie de la communauté, dekuNukem),
/// pas encore validé sur une vraie manette. Ni vibrations HD ni gyroscope pour l'instant ; LED joueur fixe.
/// Noms positionnels comme partout dans Driftless : cross = bouton du bas (B chez Nintendo), circle = droite (A)…
/// </summary>
public sealed class SwitchPro(HidDevice device) : HidController(device)
{
    static readonly PadCaps ProCaps = new(Light: false, PlayerLeds: false, Rumble: false, Battery: true, Touchpad: false, Motion: false);
    // « touchpad » = bouton Capture (aucune manette Nintendo n'a de pavé tactile)
    static readonly IReadOnlyList<string> ProSources = Mapper.Sources.Where(s => s is not ("mic" or "l4" or "r4")).ToList();

    // valeurs d'usine typiques des sticks (12 bits) ; la calibration du drift de Driftless corrige le reste
    const double StickCenter = 2048, StickRange = 1450;

    byte _counter;

    public override string Kind => "switchpro";
    public override string DisplayName => Lang.T("Manette Switch Pro", "Switch Pro controller");
    public override string Family => "nintendo";
    public override string Visual => "nintendo";
    public override PadCaps Caps => ProCaps;
    public override IReadOnlyList<string> Sources => ProSources;

    /// <summary>
    /// En USB la manette attend une poignée de main avant d'envoyer quoi que ce soit ; ensuite (USB et Bluetooth)
    /// on demande le mode « complet » (rapports 0x30, 60 par seconde) et on allume la LED du joueur.
    /// </summary>
    protected override void OnOpened()
    {
        if (!Bluetooth)
        {
            Command(0x80, 0x02);   // poignée de main
            Command(0x80, 0x03);   // liaison rapide
            Command(0x80, 0x02);
            Command(0x80, 0x04);   // USB seul, sans délai d'inactivité
        }
        SubCommand(0x03, 0x30);    // mode de rapport complet
        SubCommand(0x30, (byte)(1 << Math.Clamp(Slot, 0, 3))); // LED joueur
    }

    void Command(byte a, byte b)
    {
        Write([a, b]);
        Thread.Sleep(30);
    }

    void SubCommand(byte id, byte arg)
    {
        // rapport 0x01 : compteur, vibration neutre (8 octets), sous-commande et son argument
        var r = new byte[49];
        r[0] = 0x01;
        r[1] = (byte)(_counter++ & 0x0F);
        byte[] neutral = [0x00, 0x01, 0x40, 0x40, 0x00, 0x01, 0x40, 0x40];
        neutral.CopyTo(r, 2);
        r[10] = id;
        r[11] = arg;
        Write(r);
        Thread.Sleep(30);
    }

    protected override void Parse(byte[] b, int n, InputState s)
    {
        if (b[0] != 0x30 || n < 12) return;

        // batterie : niveau 0-8 dans le quartet haut, bit 0x10 = en charge
        int level = b[2] >> 5;
        s.Charging = (b[2] & 0x10) != 0;
        s.Battery = Math.Min(100, level * 25);

        byte right = b[3], shared = b[4], left = b[5];
        s.Square = (right & 0x01) != 0;    // Y (gauche)
        s.Triangle = (right & 0x02) != 0;  // X (haut)
        s.Cross = (right & 0x04) != 0;     // B (bas)
        s.Circle = (right & 0x08) != 0;    // A (droite)
        s.R1 = (right & 0x40) != 0;        // R
        s.R2b = (right & 0x80) != 0;       // ZR (tout ou rien)
        s.Share = (shared & 0x01) != 0;    // -
        s.Options = (shared & 0x02) != 0;  // +
        s.R3 = (shared & 0x04) != 0;
        s.L3 = (shared & 0x08) != 0;
        s.Ps = (shared & 0x10) != 0;       // Home
        s.Touchpad = (shared & 0x20) != 0; // Capture
        s.Down = (left & 0x01) != 0; s.Up = (left & 0x02) != 0; s.Right = (left & 0x04) != 0; s.Left = (left & 0x08) != 0;
        s.L1 = (left & 0x40) != 0;         // L
        s.L2b = (left & 0x80) != 0;        // ZL
        // gâchettes numériques : à fond ou relâchées
        s.L2 = s.L2b ? 1 : 0;
        s.R2 = s.R2b ? 1 : 0;

        // sticks : 12 bits par axe, Y vers le haut positif chez Nintendo
        static (double x, double y) Stick(byte[] b, int o)
        {
            int x = b[o] | ((b[o + 1] & 0x0F) << 8);
            int y = (b[o + 1] >> 4) | (b[o + 2] << 4);
            return (Math.Clamp((x - StickCenter) / StickRange, -1, 1), Math.Clamp(-(y - StickCenter) / StickRange, -1, 1));
        }
        (s.Lx, s.Ly) = Stick(b, 6);
        (s.Rx, s.Ry) = Stick(b, 9);
    }

    /// <summary>Vibrations HD pas encore prises en charge : rien à écrire.</summary>
    protected override byte[]? BuildOutput(Rgb color, byte playerLeds, byte large, byte small) => null;
}
