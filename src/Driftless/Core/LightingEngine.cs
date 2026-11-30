using System.Diagnostics;

namespace Driftless.Core;

/// <summary>Calcule la couleur de chaque manette ~60 fois par seconde (effets) et l'applique.</summary>
public sealed class LightingEngine : IDisposable
{
    static readonly byte[] PlayerPatterns = [0x00, 0x04, 0x0A, 0x15, 0x1B, 0x1F];

    readonly ControllerManager _pads;
    readonly SettingsStore _settings;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    volatile bool _running = true;

    readonly Dictionary<string, LightChannel> _channels = [];
    LightChannel Channel(string key) => _channels.TryGetValue(key, out var c) ? c : _channels[key] = new LightChannel();

    /// <summary>Jeu au premier plan associé à un profil (fourni par le moteur de remap).</summary>
    public Func<string?>? Game { get; set; }

    /// <summary>Couleur du profil actif, même sans manette (pour l'aperçu dans l'interface).</summary>
    public Rgb Preview { get; private set; }

    public LightingEngine(ControllerManager pads, SettingsStore settings)
    {
        _pads = pads;
        _settings = settings;
        new Thread(Loop) { IsBackground = true, Name = "lighting" }.Start();
    }

    void Loop()
    {
        while (_running)
        {
            double t = _clock.Elapsed.TotalSeconds;
            var s = _settings.Current;
            try
            {
                Preview = Channel("preview").Next(s.Active, t);
                foreach (var pad in _pads.Pads)
                {
                    var input = pad.Snapshot();
                    var profile = s.ProfileFor(pad.Key, Game?.Invoke());
                    var color = Channel(pad.Id).Next(profile, t, input.Battery, input.Charging);
                    if (pad.ScriptLight is { } fromScript) color = fromScript;

                    // alerte batterie faible : clignote en rouge
                    if (s.LowBatteryAlert && input.Battery is <= 15 && !input.Charging && t % 1.2 < 0.35)
                        color = new Rgb(255, 0, 0);

                    int led = profile.PlayerLed < 0 ? Math.Min(pad.Slot + 1, 4) : profile.PlayerLed;
                    pad.DisplayColor = color;
                    pad.SetLight(s.BalanceBrightness ? color.Balanced() : color, PlayerPatterns[led]);
                }
            }
            catch { /* une manette déconnectée en plein envoi */ }
            Thread.Sleep(10);
        }
    }

    public void Dispose() => _running = false;
}
