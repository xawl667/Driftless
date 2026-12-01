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

    /// <summary>La fenêtre est visible : l'aperçu du profil actif compte (sinon seules les manettes branchées comptent).</summary>
    public bool PreviewWanted { get; set; } = true;

    readonly AudioMeter _audio = new();
    readonly ScreenSampler _screen = new();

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
                var pads = _pads.Pads;
                var game = Game?.Invoke();
                var used = pads.Select(p => (pad: p, profile: s.ProfileFor(p.Key, game))).ToList();

                // le son et l'écran ne sont lus que si un effet en a besoin
                var profiles = used.Select(u => u.profile).Append(PreviewWanted ? s.Active : null);
                _audio.SetActive(profiles.Any(p => p?.Effect == "music"));
                _screen.SetActive(profiles.Any(p => p?.Effect == "ambilight"));
                var inputs = new LightInputs(_audio.Read(), _screen.Color);

                Preview = Channel("preview").Next(s.Active, t, inputs: inputs);
                foreach (var (pad, profile) in used)
                {
                    var input = pad.Snapshot();
                    var color = Channel(pad.Id).Next(profile, t, input.Battery, input.Charging, inputs);
                    if (pad.ScriptLight is { } fromScript) color = fromScript;

                    // alerte batterie faible : clignote en rouge
                    if (s.LowBatteryAlert && input.Battery is <= 15 && !input.Charging && t % 1.2 < 0.35)
                        color = new Rgb(255, 0, 0);

                    int led = profile.PlayerLed < 0 ? Math.Min(pad.Slot + 1, 4) : profile.PlayerLed;
                    pad.DisplayColor = color;
                    pad.SetLight(s.BalanceBrightness ? color.Balanced() : color, PlayerPatterns[led]);
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { /* une manette déconnectée en plein envoi */ }
            catch (Exception ex) { Diag.Error("lumière", ex); }
            Thread.Sleep(10);
        }
    }

    public void Dispose()
    {
        _running = false;
        _audio.Dispose();
        _screen.Dispose();
    }
}
