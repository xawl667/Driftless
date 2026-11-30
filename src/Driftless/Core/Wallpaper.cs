using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Driftless.Core;

/// <summary>Fond d'écran du bureau Windows (image actuelle ou couleur unie).</summary>
public static class Wallpaper
{
    const uint SPI_GETDESKWALLPAPER = 0x0073;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SystemParametersInfo(uint action, uint param, StringBuilder value, uint winIni);

    public static string? ImagePath()
    {
        try
        {
            var sb = new StringBuilder(1024);
            if (SystemParametersInfo(SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0))
            {
                var p = sb.ToString();
                if (!string.IsNullOrWhiteSpace(p) && File.Exists(p)) return p;
            }
        }
        catch { }
        // copie que Windows garde de l'image en cours (diaporama, Windows à la une…)
        var transcoded = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
        return File.Exists(transcoded) ? transcoded : null;
    }

    /// <summary>Couleur unie du bureau (utilisée quand il n'y a pas d'image).</summary>
    public static string SolidColor()
    {
        try
        {
            var v = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors")?.GetValue("Background") as string;
            var parts = v?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            if (parts is { Length: 3 }) return $"#{parts[0]:X2}{parts[1]:X2}{parts[2]:X2}";
        }
        catch { }
        return "#000000";
    }

    public static string Mime(byte[] b) =>
        b.Length > 4 && b[0] == 0x89 && b[1] == 0x50 ? "image/png"
        : b.Length > 2 && b[0] == 0x42 && b[1] == 0x4D ? "image/bmp"
        : b.Length > 12 && b[0] == 0x52 && b[1] == 0x49 && b[8] == 0x57 ? "image/webp"
        : "image/jpeg";
}
