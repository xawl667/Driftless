namespace Driftless.Core;

/// <summary>Sources extérieures des effets : son du PC (Musique) et couleur de l'écran (Ambilight).</summary>
public readonly record struct LightInputs(AudioLevels Audio, Rgb Screen)
{
    public static readonly LightInputs None = new(AudioLevels.Silent, Rgb.Off);
}

/// <summary>Calcul des effets lumineux (sans dépendance matérielle, donc testable).</summary>
public static class Effects
{
    /// <summary>Cycles par seconde selon le curseur de vitesse.</summary>
    public static double Speed(Profile p) => 0.15 + p.Speed / 100.0 * 2.2;

    /// <param name="phase">Nombre de cycles écoulés (accumulé : changer la vitesse ne fait pas sauter l'effet).</param>
    /// <param name="t">Temps réel en secondes (pour la pulsation de charge).</param>
    public static Rgb Compute(Profile p, double phase, double t, int? battery, bool charging, LightInputs inputs = default)
    {
        var c1 = Rgb.FromHsv(p.H, p.S, p.B);
        var c2 = Rgb.FromHsv(p.H2, p.S2, p.B);

        switch (p.Effect)
        {
            case "breath":
                // la luminosité choisie est le maximum atteint à chaque cycle
                return Rgb.FromHsv(p.H, p.S, p.B * (0.06 + 0.94 * (0.5 - 0.5 * Math.Cos(phase * Math.PI))));

            case "rainbow":
                return Rgb.FromHsv(p.H + phase * 60, p.S, p.B);

            case "pulse":
            {
                double ph = (phase * 0.8) % 1;
                double beat = Math.Max(Math.Exp(-ph * 18), 0.85 * Math.Exp(-Math.Abs(ph - 0.22) * 18));
                return Rgb.FromHsv(p.H, p.S, p.B * (0.08 + 0.92 * beat));
            }

            case "battery":
            {
                if (battery is not int lvl) return c1;
                double hue = Math.Clamp(lvl, 0, 100) * 1.2; // 0 = rouge, 100 = vert
                double v = charging ? p.B * (0.55 + 0.45 * (0.5 - 0.5 * Math.Cos(t * 2.2))) : p.B;
                return Rgb.FromHsv(hue, 100, v);
            }

            case "candle":
            {
                double n = 0.5 + 0.22 * Math.Sin(phase * 7.3) + 0.15 * Math.Sin(phase * 13.1 + 1.3)
                               + 0.1 * Math.Sin(phase * 23.7 + 2.1) + 0.05 * Math.Sin(phase * 41.9);
                return Rgb.FromHsv(p.H + (n - 0.5) * 10, p.S, p.B * Math.Clamp(0.45 + 0.55 * n, 0, 1));
            }

            case "police":
            {
                double ph = (phase * 0.7) % 1;
                bool on = (ph % 0.5) is < 0.08 or (> 0.14 and < 0.22);
                return !on ? Rgb.Off : ph < 0.5 ? c1 : c2;
            }

            case "gradient":
                return Rgb.Lerp(c1, c2, 0.5 - 0.5 * Math.Cos(phase * Math.PI * 0.5));

            case "music":
                return Music(p, inputs.Audio);

            case "ambilight":
                // la couleur suit l'écran ; le curseur de luminosité reste un maximum
                return inputs.Screen.Scale(p.B / 100);

            default:
                return c1;
        }
    }

    /// <summary>Synchro musicale. Le curseur « vitesse » sert de sensibilité.</summary>
    static Rgb Music(Profile p, AudioLevels a)
    {
        double gain = 0.6 + p.Speed / 100.0 * 1.4;
        double Lit(double x) => Math.Pow(Math.Clamp(x * gain, 0, 1), 1.3);
        const double Floor = 0.04; // jamais complètement éteinte : on voit que l'effet est actif

        switch (p.MusicMode)
        {
            case "spectrum":
            {
                // basses = première couleur, aigus = deuxième couleur
                double mix = Math.Clamp(a.Treble / (a.Bass + a.Treble + 1e-6), 0, 1);
                var c = Rgb.Lerp(Rgb.FromHsv(p.H, p.S, 100), Rgb.FromHsv(p.H2, p.S2, 100), mix);
                return c.Scale(p.B / 100 * (Floor + (1 - Floor) * Lit(Math.Max(a.Bass, a.Treble))));
            }
            case "beat":
            {
                // nouvelle teinte à chaque battement (angle d'or : jamais deux fois la même), flash qui retombe
                double hue = p.H + a.Beats * 137.5;
                double flash = Math.Exp(-a.SinceBeat * 5);
                double v = Math.Max(flash, 0.5 * Lit(a.Level));
                return Rgb.FromHsv(hue, p.S, p.B * (0.12 + 0.88 * v));
            }
            default: // "pulse" : la luminosité suit le volume
                return Rgb.FromHsv(p.H, p.S, p.B * (Floor + (1 - Floor) * Lit(a.Level)));
        }
    }
}

/// <summary>
/// Une sortie lumineuse (une manette, ou l'aperçu). Teinte, saturation et intensité s'appliquent immédiatement,
/// sans toucher au cycle en cours. Seul un changement d'effet ou de profil déclenche un court fondu,
/// interrompu par le changement suivant.
/// </summary>
public sealed class LightChannel
{
    const double FadeTime = 0.12;
    string _sig = "";
    Rgb _from, _last;
    double _fadeStart = -1, _phase, _lastT = -1;
    double _ar, _ag, _ab; // couleur Ambilight lissée (en réel : pas d'escalier sur les transitions lentes)

    public Rgb Next(Profile p, double t, int? battery = null, bool charging = false, LightInputs inputs = default)
    {
        double dt = _lastT < 0 ? 0 : Math.Clamp(t - _lastT, 0, 0.25);
        _lastT = t;
        _phase += Effects.Speed(p) * dt;

        var target = Effects.Compute(p, _phase, t, battery, charging, inputs);
        if (p.Effect == "ambilight")
        {
            // le curseur « vitesse » règle la réactivité : lent = ambiance douce, rapide = suit chaque coupure
            double k = 1 - Math.Exp(-dt * (1.5 + p.Speed / 100.0 * 20));
            _ar += (target.R - _ar) * k; _ag += (target.G - _ag) * k; _ab += (target.B - _ab) * k;
            target = new Rgb((byte)Math.Round(_ar), (byte)Math.Round(_ag), (byte)Math.Round(_ab));
        }
        var sig = p.Id + "|" + p.Effect;
        if (sig != _sig)
        {
            if (_sig.Length > 0) { _from = _last; _fadeStart = t; }
            _sig = sig;
        }

        var result = target;
        if (_fadeStart >= 0)
        {
            double k = (t - _fadeStart) / FadeTime;
            if (k >= 1) _fadeStart = -1;
            else result = Rgb.Lerp(_from, target, k * k * (3 - 2 * k));
        }
        _last = result;
        return result;
    }
}
