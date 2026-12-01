using HidSharp;

namespace Driftless.Core;

/// <summary>Ce qu'une manette sait faire : l'interface masque le reste (onglet Lumière, LED joueur, pavé tactile…).</summary>
public sealed record PadCaps(bool Light, bool PlayerLeds, bool Rumble, bool Battery, bool Touchpad, bool Motion);

/// <summary>
/// Manette HID générique décrite par une table de correspondance mesurée sur la vraie manette :
/// quel bit pour quel bouton, quel octet pour quel axe. Les noms de commandes sont « positionnels »
/// (cross = bouton du bas, A sur une manette Xbox), comme partout dans Driftless.
/// </summary>
/// <param name="Family">Disposition et noms affichés : playstation | xbox | nintendo.</param>
/// <param name="Visual">Dessin utilisé dans l'interface (ui/public/pads).</param>
/// <param name="Buttons">Commande pour chaque bit à partir de <paramref name="ButtonsOffset"/> (null = bit inutilisé).</param>
public sealed record GenericModel(
    int Vid, int Pid, string Kind, string Name, string Family, string Visual, byte ReportId,
    string?[] Buttons, int ButtonsOffset, int HatOffset, int Lx, int Ly, int Rx, int Ry, int L2, int R2);

public static class PadModels
{
    public static readonly GenericModel[] Generic =
    [
        // 8BitDo Ultimate 2C filaire en mode D-input (« B »), mesuré bouton par bouton sur une vraie manette.
        // Ordre 8BitDo habituel : A B C X Y Z L1 R1 L2 R2 Select Start Home L3 R3 (C et Z = L4 et R4).
        // RT (bit 9 + octet 8) déduit par symétrie avec LT : la gâchette de la manette de test était cassée.
        new(0x2DC8, 0x301D, "8bitdo-u2c", "8BitDo Ultimate 2C", "xbox", "generic", ReportId: 1,
            Buttons: ["cross", "circle", "l4", "square", "triangle", "r4", "l1", "r1", "l2b", "r2b", "share", "options", "ps", "l3", "r3"],
            ButtonsOffset: 1, HatOffset: 3, Lx: 4, Ly: 5, Rx: 6, Ry: 7, L2: 9, R2: 8),
    ];

    public static GenericModel? Find(int vid, int pid) => Generic.FirstOrDefault(m => m.Vid == vid && m.Pid == pid);
}

public sealed class GenericPad(HidDevice device, GenericModel model) : HidController(device)
{
    static readonly PadCaps NoExtras = new(Light: false, PlayerLeds: false, Rumble: false, Battery: false, Touchpad: false, Motion: false);
    readonly int _minLength = new[]
    {
        model.ButtonsOffset + (model.Buttons.Length + 7) / 8, model.HatOffset + 1,
        model.Lx + 1, model.Ly + 1, model.Rx + 1, model.Ry + 1, model.L2 + 1, model.R2 + 1,
    }.Max();

    public GenericModel Model => model;
    public override string Kind => model.Kind;
    public override string DisplayName => model.Name;
    public override string Family => model.Family;
    public override string Visual => model.Visual;
    public override PadCaps Caps => NoExtras;

    /// <summary>Croix, sticks, gâchettes analogiques et les boutons de la table.</summary>
    public override IReadOnlyList<string> Sources { get; } =
        Mapper.Sources.Where(s => s is "up" or "down" or "left" or "right" or "l2" or "r2" || model.Buttons.Contains(s)).ToList();

    protected override void Parse(byte[] b, int n, InputState s)
    {
        if (b[0] != model.ReportId || n < _minLength) return;
        for (int i = 0; i < model.Buttons.Length; i++)
        {
            if (model.Buttons[i] is not { } name) continue;
            s.SetButton(name, ((b[model.ButtonsOffset + i / 8] >> (i % 8)) & 1) != 0);
        }
        s.SetDpad(b[model.HatOffset] & 0x0F);
        s.Lx = InputState.Axis(b[model.Lx]); s.Ly = InputState.Axis(b[model.Ly]);
        s.Rx = InputState.Axis(b[model.Rx]); s.Ry = InputState.Axis(b[model.Ry]);
        s.L2 = b[model.L2] / 255.0; s.R2 = b[model.R2] / 255.0;
    }

    /// <summary>Ni lumière ni vibrations connues pour l'instant : rien à écrire.</summary>
    protected override byte[]? BuildOutput(Rgb color, byte playerLeds, byte large, byte small) => null;
}
