namespace Driftless.Core;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb Off = new(0, 0, 0);

    /// <summary>h: 0-360, s et v: 0-100</summary>
    public static Rgb FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        s = Math.Clamp(s, 0, 100) / 100;
        v = Math.Clamp(v, 0, 100) / 100;
        double F(int n)
        {
            double k = (n + h / 60) % 6;
            return v - v * s * Math.Max(0, Math.Min(k, Math.Min(4 - k, 1)));
        }
        return new((byte)Math.Round(F(5) * 255), (byte)Math.Round(F(3) * 255), (byte)Math.Round(F(1) * 255));
    }

    public static Rgb Lerp(Rgb a, Rgb b, double t) => new(
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    public Rgb Scale(double k) => new(
        (byte)Math.Round(Math.Clamp(R * k, 0, 255)),
        (byte)Math.Round(Math.Clamp(G * k, 0, 255)),
        (byte)Math.Round(Math.Clamp(B * k, 0, 255)));

    /// <summary>
    /// Atténue les couleurs qui paraissent plus lumineuses (vert, jaune, cyan, blanc) pour qu'à luminosité égale
    /// toutes les teintes donnent une intensité perçue proche. Le bleu et le rouge restent au maximum.
    /// </summary>
    public Rgb Balanced()
    {
        int max = Math.Max(R, Math.Max(G, B));
        if (max == 0) return this;
        double r = R / (double)max, g = G / (double)max, b = B / (double)max;
        double luma = 0.30 * r * r + 0.59 * g * g + 0.11 * b * b; // poids perçus, valeurs ~linéaires
        double k = Math.Min(1, Math.Pow(0.30 / Math.Max(luma, 1e-4), 0.6));
        return Scale(k);
    }

    public int[] ToArray() => [R, G, B];
}
