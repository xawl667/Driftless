using System.Runtime.InteropServices;

namespace Driftless.Core;

/// <summary>
/// Mode Ambilight : lit l'écran principal ~25 fois par seconde en très basse définition (GDI) et en tire la couleur dominante.
/// Ne tourne que quand un profil utilisé a l'effet Ambilight. Les jeux en plein écran exclusif peuvent apparaître noirs :
/// le mode « plein écran fenêtré » (borderless) fonctionne.
/// </summary>
public sealed class ScreenSampler : IDisposable
{
    const int W = 96, H = 54;           // 5 184 points de mesure suffisent pour une couleur moyenne
    const int Interval = 40;            // ms

    readonly AutoResetEvent _wake = new(false);
    readonly object _lock = new();
    volatile bool _active, _running = true;
    Rgb _color;

    IntPtr _memDc, _dib, _bits;
    readonly int[] _pixels = new int[W * H];

    public ScreenSampler()
    {
        new Thread(Loop) { IsBackground = true, Name = "ambilight" }.Start();
    }

    public Rgb Color { get { lock (_lock) return _color; } }

    public void SetActive(bool on)
    {
        if (_active == on) return;
        _active = on;
        if (on) _wake.Set();
    }

    void Loop()
    {
        while (_running)
        {
            if (!_active) { _wake.WaitOne(1000); continue; }
            try
            {
                var c = Sample();
                lock (_lock) _color = c;
            }
            catch (Exception ex) { Diag.Error("ambilight", ex); Thread.Sleep(1000); }
            Thread.Sleep(Interval);
        }
        Release();
    }

    Rgb Sample()
    {
        var b = System.Windows.Forms.Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(0, 0, GetSystemMetrics(0), GetSystemMetrics(1));
        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return _color;
        try
        {
            if (_memDc == IntPtr.Zero)
            {
                _memDc = CreateCompatibleDC(screen);
                var bmi = new BITMAPINFO { biSize = 40, biWidth = W, biHeight = -H, biPlanes = 1, biBitCount = 32 };
                _dib = CreateDIBSection(screen, ref bmi, 0, out _bits, IntPtr.Zero, 0);
                SelectObject(_memDc, _dib);
                SetStretchBltMode(_memDc, 3); // COLORONCOLOR : échantillonnage simple, très rapide
            }
            if (!StretchBlt(_memDc, 0, 0, W, H, screen, b.X, b.Y, b.Width, b.Height, 0x00CC0020)) return _color;
            GdiFlush();
            Marshal.Copy(_bits, _pixels, 0, _pixels.Length);
        }
        finally { ReleaseDC(IntPtr.Zero, screen); }
        return Dominant(_pixels);
    }

    /// <summary>
    /// Moyenne pondérée : les zones colorées et lumineuses comptent beaucoup plus que le gris et le noir
    /// (bandes noires, interface), sinon tout tirerait vers un gris terne. Testable sans écran.
    /// </summary>
    public static Rgb Dominant(ReadOnlySpan<int> bgra)
    {
        double sr = 0, sg = 0, sb = 0, sw = 0, sumV = 0;
        foreach (int px in bgra)
        {
            int r = (px >> 16) & 0xFF, g = (px >> 8) & 0xFF, bl = px & 0xFF;
            int max = Math.Max(r, Math.Max(g, bl)), min = Math.Min(r, Math.Min(g, bl));
            double v = max / 255.0, s = max == 0 ? 0 : (max - min) / (double)max;
            sumV += v;
            double w = v < 0.05 ? 0.002 : 0.04 + s * s * v;
            sr += r * w; sg += g * w; sb += bl * w; sw += w;
        }
        if (bgra.Length == 0 || sw <= 0) return Rgb.Off;
        double R = sr / sw, G = sg / sw, B = sb / sw;
        double peak = Math.Max(R, Math.Max(G, B));
        if (peak < 1) return Rgb.Off;
        // teinte de la moyenne pondérée, intensité de l'image entière (scène sombre = lumière faible)
        double brightness = Math.Clamp(sumV / bgra.Length * 1.8, 0.06, 1);
        double k = 255 / peak * brightness;
        return new Rgb((byte)Math.Round(Math.Min(255, R * k)), (byte)Math.Round(Math.Min(255, G * k)), (byte)Math.Round(Math.Min(255, B * k)));
    }

    void Release()
    {
        if (_memDc != IntPtr.Zero) { DeleteDC(_memDc); _memDc = IntPtr.Zero; }
        if (_dib != IntPtr.Zero) { DeleteObject(_dib); _dib = IntPtr.Zero; }
    }

    public void Dispose()
    {
        _running = false;
        _wake.Set();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFO
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        public int bmiColors;
    }

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, uint rop);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
}
