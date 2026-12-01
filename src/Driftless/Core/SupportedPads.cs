namespace Driftless.Core;

/// <summary>Une famille de manettes prise en charge, telle qu'affichée dans l'interface (Réglages → Manettes compatibles).</summary>
/// <param name="Family">playstation | xbox | nintendo (lettres et icônes).</param>
/// <param name="Connections">usb | bluetooth | wireless (dongle).</param>
/// <param name="Features">Ce que Driftless sait faire en plus du remap, des zones mortes, du drift et des scripts :
/// light | playerLeds | rumble | battery | touchpad | paddles.</param>
/// <param name="Experimental">Écrit d'après la documentation, pas encore validé sur une vraie manette.</param>
public sealed record SupportedPad(string Name, string? Detail, string Family, string[] Connections, string[] Features, bool Experimental = false);

public static class SupportedPads
{
    public static IReadOnlyList<SupportedPad> All =>
    [
        new("DualSense", Lang.T("PS5, et DualSense Edge", "PS5, and DualSense Edge"), "playstation",
            ["usb", "bluetooth"], ["light", "playerLeds", "rumble", "battery", "touchpad"]),
        new("DualShock 4", Lang.T("PS4, v1 et v2, adaptateur sans fil Sony", "PS4, v1 and v2, Sony wireless adapter"), "playstation",
            ["usb", "bluetooth", "wireless"], ["light", "rumble", "battery", "touchpad"]),
        new(Lang.T("Manettes Xbox", "Xbox controllers"), "Series X|S, One, Elite, 360", "xbox",
            ["usb", "bluetooth", "wireless"], ["rumble", "battery"]),
        new(Lang.T("Manettes compatibles Xbox", "Xbox-compatible controllers"),
            Lang.T("8BitDo en mode X, PowerA, Logitech, manettes tierces XInput", "8BitDo in X mode, PowerA, Logitech, third-party XInput pads"), "xbox",
            ["usb", "wireless"], ["rumble"]),
        .. PadModels.Generic.Select(m => new SupportedPad(m.Name,
            Lang.T("Filaire, mode D-input (B)", "Wired, D-input mode (B)"), m.Family, ["usb"],
            m.Buttons.Contains("l4") ? ["paddles"] : [])),
        new(Lang.T("Manette Switch Pro", "Switch Pro controller"), Lang.T("Aussi les 8BitDo en mode Switch", "Also 8BitDo in Switch mode"), "nintendo",
            ["usb", "bluetooth"], ["battery"], Experimental: true),
    ];
}
