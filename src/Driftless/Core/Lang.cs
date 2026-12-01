using System.Globalization;

namespace Driftless.Core;

/// <summary>
/// Langue de Driftless (interface, zone de notification, messages). Le français reste la langue source :
/// chaque texte est écrit dans les deux langues là où il est utilisé, <c>Lang.T("Bonjour", "Hello")</c>.
/// </summary>
public static class Lang
{
    /// <summary>fr | en (déjà résolu : jamais « system »).</summary>
    public static string Code { get; private set; } = Resolve("system");
    public static bool En => Code == "en";

    public static string T(string fr, string en) => En ? en : fr;

    /// <summary>Format des nombres de la langue (« 0,25 » ou « 0.25 »).</summary>
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(En ? "en-US" : "fr-FR");

    /// <summary>« system » suit la langue de Windows : français si Windows est en français, anglais sinon.</summary>
    public static string Resolve(string? setting) => setting switch
    {
        "fr" or "en" => setting,
        _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "fr" : "en",
    };

    public static void Apply(string? setting) => Code = Resolve(setting);
}
