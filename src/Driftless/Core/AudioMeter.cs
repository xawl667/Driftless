using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Driftless.Core;

/// <summary>Ce que la synchro musicale lit du son : tout est normalisé 0-1 (gain automatique).</summary>
/// <param name="SinceBeat">Secondes depuis le dernier battement détecté.</param>
/// <param name="Beats">Nombre de battements détectés depuis le démarrage (change de couleur à chaque battement).</param>
public readonly record struct AudioLevels(double Level, double Bass, double Treble, double SinceBeat, long Beats)
{
    public static readonly AudioLevels Silent = new(0, 0, 0, 99, 0);
}

/// <summary>
/// Écoute ce que joue le PC (capture « loopback » WASAPI de la sortie audio par défaut) : volume, basses, aigus, battements.
/// Ne tourne que quand un profil utilisé a l'effet Musique. Suit automatiquement le changement de sortie (casque, enceintes…).
/// </summary>
public sealed class AudioMeter : IDisposable
{
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly object _lock = new();
    readonly object _captureLock = new(); // démarrage / arrêt (appelés depuis plusieurs fils)
    readonly System.Threading.Timer _watchdog;

    WasapiLoopbackCapture? _capture;
    string? _deviceId;
    bool _wanted, _disposed;

    // filtres et suivi (fil de capture uniquement)
    double _lowBass, _lowMid;              // passe-bas 150 Hz (basses) et 2 kHz (le reste = aigus)
    double _peak = 0.02, _peakBass = 0.02, _peakTreble = 0.01;
    double _bassAvg;

    // dernier état publié (protégé par _lock)
    double _level, _bass, _treble, _lastBeat = -99, _lastData = -99;
    long _beats;

    public AudioMeter()
    {
        _watchdog = new System.Threading.Timer(_ => Watch(), null, 2000, 2000);
    }

    /// <summary>Démarre ou arrête l'écoute selon qu'un effet en a besoin.</summary>
    public void SetActive(bool on)
    {
        lock (_lock)
        {
            if (_wanted == on || _disposed) return;
            _wanted = on;
        }
        if (on) Restart(); else Stop();
    }

    /// <summary>Niveaux actuels ; s'éteignent en douceur quand plus rien ne joue (WASAPI n'envoie alors plus rien).</summary>
    public AudioLevels Read()
    {
        double now = _clock.Elapsed.TotalSeconds;
        lock (_lock)
        {
            if (!_wanted) return AudioLevels.Silent;
            double age = now - _lastData;
            double fade = age < 0.12 ? 1 : Math.Exp(-(age - 0.12) / 0.25);
            return new AudioLevels(_level * fade, _bass * fade, _treble * fade, now - _lastBeat, _beats);
        }
    }

    void Watch()
    {
        bool wanted;
        lock (_lock) wanted = _wanted && !_disposed;
        if (!wanted) return;
        // sortie audio par défaut changée (casque branché…) ou capture arrêtée : on relance
        string? id = null;
        try { using var en = new MMDeviceEnumerator(); id = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID; }
        catch { /* aucune sortie audio */ }
        if (_capture == null || id != _deviceId) Restart();
    }

    void Restart()
    {
        lock (_captureLock) RestartLocked();
    }

    void RestartLocked()
    {
        Stop();
        lock (_lock) if (!_wanted || _disposed) return;
        try
        {
            using var en = new MMDeviceEnumerator();
            var device = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var capture = new WasapiLoopbackCapture(device);
            capture.DataAvailable += OnData;
            capture.RecordingStopped += (_, e) =>
            {
                if (e.Exception != null) Diag.Error("audio (arrêt)", e.Exception);
                if (ReferenceEquals(_capture, capture)) _capture = null; // le chien de garde relancera
            };
            _deviceId = device.ID;
            _capture = capture;
            capture.StartRecording();
        }
        catch (Exception ex)
        {
            _capture = null;
            _deviceId = null;
            Diag.Error("audio (démarrage)", ex);
        }
    }

    void Stop()
    {
        lock (_captureLock) StopLocked();
    }

    void StopLocked()
    {
        var c = _capture;
        _capture = null;
        if (c == null) return;
        try { c.DataAvailable -= OnData; c.StopRecording(); } catch { }
        try { c.Dispose(); } catch { }
    }

    void OnData(object? sender, WaveInEventArgs e)
    {
        if (sender is not WasapiLoopbackCapture cap || e.BytesRecorded == 0) return;
        var fmt = cap.WaveFormat;
        int ch = Math.Max(1, fmt.Channels);
        int bytes = fmt.BitsPerSample / 8;
        bool isFloat = fmt.BitsPerSample == 32 && fmt.Encoding is WaveFormatEncoding.IeeeFloat or WaveFormatEncoding.Extensible;
        if (!isFloat && fmt.BitsPerSample != 16) return;
        int frames = e.BytesRecorded / (bytes * ch);
        if (frames == 0) return;

        double fs = fmt.SampleRate;
        double aBass = 1 - Math.Exp(-2 * Math.PI * 150 / fs);
        double aMid = 1 - Math.Exp(-2 * Math.PI * 2000 / fs);
        double sum = 0, sumBass = 0, sumTreble = 0;
        var span = e.Buffer.AsSpan(0, frames * bytes * ch);
        for (int f = 0; f < frames; f++)
        {
            double x = 0;
            for (int c = 0; c < ch; c++)
            {
                int o = (f * ch + c) * bytes;
                x += isFloat ? BitConverter.ToSingle(span[o..]) : BitConverter.ToInt16(span[o..]) / 32768.0;
            }
            x /= ch;
            _lowBass += aBass * (x - _lowBass);
            _lowMid += aMid * (x - _lowMid);
            double hi = x - _lowMid;
            sum += x * x; sumBass += _lowBass * _lowBass; sumTreble += hi * hi;
        }
        double rms = Math.Sqrt(sum / frames), rmsBass = Math.Sqrt(sumBass / frames), rmsTreble = Math.Sqrt(sumTreble / frames);
        double dt = frames / fs;

        // gain automatique : une musique douce allume autant la manette qu'une musique forte
        double decay = Math.Exp(-dt / 4.0);
        _peak = Math.Max(rms, Math.Max(_peak * decay, 0.02));
        _peakBass = Math.Max(rmsBass, Math.Max(_peakBass * decay, 0.015));
        _peakTreble = Math.Max(rmsTreble, Math.Max(_peakTreble * decay, 0.006));
        bool silent = rms < 0.0015;
        double level = silent ? 0 : rms / _peak;
        double bass = silent ? 0 : rmsBass / _peakBass;
        double treble = silent ? 0 : rmsTreble / _peakTreble;

        // battement : énergie des basses nettement au-dessus de sa moyenne récente
        double energy = rmsBass * rmsBass;
        bool beat = !silent && energy > _bassAvg * 1.7 && bass > 0.45;
        _bassAvg += (1 - Math.Exp(-dt / 1.0)) * (energy - _bassAvg);

        double now = _clock.Elapsed.TotalSeconds;
        lock (_lock)
        {
            // montée immédiate, retombée en douceur
            static double Env(double cur, double target, double dt) =>
                target > cur ? cur + (target - cur) * (1 - Math.Exp(-dt / 0.015)) : cur + (target - cur) * (1 - Math.Exp(-dt / 0.22));
            _level = Env(_level, Math.Clamp(level, 0, 1), dt);
            _bass = Env(_bass, Math.Clamp(bass, 0, 1), dt);
            _treble = Env(_treble, Math.Clamp(treble, 0, 1), dt);
            if (beat && now - _lastBeat > 0.22) { _lastBeat = now; _beats++; }
            _lastData = now;
        }
    }

    public void Dispose()
    {
        lock (_lock) { _disposed = true; _wanted = false; }
        _watchdog.Dispose();
        Stop();
    }
}
