using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Driftless.Core;

/// <summary>
/// Statut Discord (« Rich Presence ») : jeu en cours, manette, profil, et un bouton vers Driftless.
/// Parle directement à l'application Discord du PC par son canal local (\\.\pipe\discord-ipc-N) :
/// aucun compte, aucun serveur, rien ne passe par Internet depuis Driftless. Désactivable dans les réglages.
/// </summary>
public sealed class DiscordPresence : IDisposable
{
    const string ClientId = "1577456996850868493";
    const string DownloadUrl = "https://github.com/xawl667/Driftless/releases/latest";

    readonly Func<JsonObject?> _build;      // activité à afficher (null = rien)
    readonly Func<bool> _enabled;
    readonly CancellationTokenSource _stop = new();
    readonly SemaphoreSlim _wake = new(0);
    NamedPipeClientStream? _pipe;
    string? _lastSent;

    /// <summary>off (réglage coupé) | waiting (Discord pas ouvert) | connected | error</summary>
    public string Status { get; private set; } = "waiting";
    /// <summary>Dernier refus de Discord (texte de Discord), pour le diagnostic.</summary>
    public string? Error { get; private set; }
    /// <summary>Une activité est actuellement affichée sur le profil.</summary>
    public bool Showing { get; private set; }
    public event Action? Changed;

    void SetStatus(string status, string? error = null)
    {
        if (status == Status && error == Error) return;
        Status = status; Error = error;
        if (error != null) Diag.Error("statut Discord", new Exception(error));
        Changed?.Invoke();
    }

    /// <param name="build">Activité à afficher, ou null pour ne rien montrer.</param>
    /// <param name="enabled">Réglage « Afficher sur Discord ».</param>
    public DiscordPresence(Func<JsonObject?> build, Func<bool> enabled)
    {
        _build = build;
        _enabled = enabled;
        _ = Task.Run(RunAsync);
    }

    /// <summary>Quelque chose a changé (manette, profil, réglage) : mise à jour sans attendre.</summary>
    public void Refresh() { if (_wake.CurrentCount == 0) _wake.Release(); }

    async Task RunAsync()
    {
        var token = _stop.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                if (!_enabled())
                {
                    if (_pipe != null) { await SendActivityAsync(null, token); Close(); }
                    SetStatus("off");
                    await WaitAsync(TimeSpan.FromSeconds(3), token);
                    continue;
                }
                if (_pipe == null && !await ConnectAsync(token))
                {
                    SetStatus("waiting");
                    await WaitAsync(TimeSpan.FromSeconds(15), token); // Discord fermé : on réessaie de temps en temps
                    continue;
                }
                var activity = _build();
                var json = activity?.ToJsonString();
                // Discord limite les mises à jour (5 par 20 s) : seulement quand ça change
                if (json != _lastSent)
                {
                    var refused = await SendActivityAsync(activity, token);
                    _lastSent = json;
                    Showing = activity != null && refused == null;
                    SetStatus(refused == null ? "connected" : "error", refused);
                }
                await WaitAsync(TimeSpan.FromSeconds(5), token);
            }
            catch (OperationCanceledException) { break; }
            catch
            {
                // Discord fermé ou redémarré : on se reconnectera
                Close();
                SetStatus("waiting");
                try { await WaitAsync(TimeSpan.FromSeconds(10), token); } catch { break; }
            }
        }
        Close();
    }

    async Task WaitAsync(TimeSpan delay, CancellationToken token)
    {
        try { await _wake.WaitAsync(delay, token); } catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        await Task.Delay(1200, token); // plusieurs changements d'affilée : un seul envoi
    }

    async Task<bool> ConnectAsync(CancellationToken token)
    {
        for (int i = 0; i < 10; i++)
        {
            var pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(250, token);
                _pipe = pipe;
                await WriteAsync(0, new JsonObject { ["v"] = 1, ["client_id"] = ClientId }, token); // poignée de main
                var (op, _) = await ReadAsync(token);
                if (op != 1) { Close(); return false; } // refusé (identifiant d'application inconnu…)
                _lastSent = "";                          // nouvelle connexion : l'activité doit être renvoyée
                return true;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { pipe.Dispose(); throw; }
            catch { pipe.Dispose(); _pipe = null; }
        }
        return false;
    }

    /// <returns>null si Discord a accepté, sinon son message d'erreur.</returns>
    async Task<string?> SendActivityAsync(JsonObject? activity, CancellationToken token)
    {
        await WriteAsync(1, new JsonObject
        {
            ["cmd"] = "SET_ACTIVITY",
            ["args"] = new JsonObject { ["pid"] = Environment.ProcessId, ["activity"] = activity },
            ["nonce"] = Guid.NewGuid().ToString(),
        }, token);
        var (_, reply) = await ReadAsync(token);
        return (string?)reply?["evt"] == "ERROR" ? (string?)reply?["data"]?["message"] ?? "refusé par Discord" : null;
    }

    async Task WriteAsync(int op, JsonObject payload, CancellationToken token)
    {
        var body = Encoding.UTF8.GetBytes(payload.ToJsonString());
        var frame = new byte[8 + body.Length];
        BitConverter.GetBytes(op).CopyTo(frame, 0);
        BitConverter.GetBytes(body.Length).CopyTo(frame, 4);
        body.CopyTo(frame, 8);
        await _pipe!.WriteAsync(frame, token);
        await _pipe.FlushAsync(token);
    }

    async Task<(int Op, JsonNode? Body)> ReadAsync(CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var header = new byte[8];
        await _pipe!.ReadExactlyAsync(header, timeout.Token);
        int op = BitConverter.ToInt32(header, 0), len = BitConverter.ToInt32(header, 4);
        if (len < 0 || len > 1 << 20) throw new IOException("trame Discord invalide");
        var body = new byte[len];
        await _pipe.ReadExactlyAsync(body, timeout.Token);
        try { return (op, JsonNode.Parse(body)); } catch (JsonException) { return (op, null); }
    }

    void Close()
    {
        try { _pipe?.Dispose(); } catch { }
        _pipe = null;
        _lastSent = null;
        Showing = false;
    }

    public void Dispose()
    {
        _stop.Cancel();
        Close();
    }

    // ---------- contenu affiché ----------

    /// <summary>
    /// Ce que voient tes amis : « Joue à Elden Ring » / « DualSense · Bluetooth · 72 % », profil en info-bulle,
    /// logo Driftless et icône du type de manette (images envoyées sur le portail Discord : driftless, playstation, xbox, nintendo, generic).
    /// Sans manette : seulement quand la fenêtre de Driftless est ouverte.
    /// </summary>
    public static JsonObject? Describe(Controller? pad, string? profile, (string Title, DateTimeOffset Since)? game, bool windowOpen, DateTimeOffset padSince)
    {
        if (pad == null)
        {
            if (!windowOpen) return null;
            return new JsonObject
            {
                ["details"] = Lang.T("Prépare sa manette", "Setting up their controller"),
                ["timestamps"] = new JsonObject { ["start"] = padSince.ToUnixTimeSeconds() },
                ["assets"] = new JsonObject { ["large_image"] = "driftless", ["large_text"] = $"Driftless {Updater.CurrentText}" },
                ["buttons"] = new JsonArray(new JsonObject { ["label"] = Lang.T("Télécharger Driftless", "Get Driftless"), ["url"] = DownloadUrl }),
            };
        }
        var input = pad.Snapshot();
        string conn = pad.Connection switch
        {
            "bluetooth" => "Bluetooth",
            "wireless" => Lang.T("Sans fil", "Wireless"),
            _ => "USB",
        };
        var state = $"{pad.DisplayName} · {conn}" + (input.Battery is { } b ? $" · {b} %" : "");
        string details = game is { } g ? Lang.T($"Joue à {g.Title}", $"Playing {g.Title}")
            : windowOpen ? Lang.T("Règle sa manette", "Tuning their controller")
            : Lang.T("Manette prête", "Controller ready");
        var since = game?.Since ?? padSince;

        return new JsonObject
        {
            ["details"] = Fit(details),
            ["state"] = Fit(state),
            ["timestamps"] = new JsonObject { ["start"] = since.ToUnixTimeSeconds() },
            ["assets"] = new JsonObject
            {
                ["large_image"] = "driftless",
                ["large_text"] = $"Driftless {Updater.CurrentText}",
                ["small_image"] = pad.Family switch { "playstation" => "playstation", "xbox" => "xbox", "nintendo" => "nintendo", _ => "generic" },
                ["small_text"] = Fit(profile != null ? Lang.T($"Profil « {profile} »", $"Profile \"{profile}\"") : pad.DisplayName),
            },
            ["buttons"] = new JsonArray(new JsonObject { ["label"] = Lang.T("Télécharger Driftless", "Get Driftless"), ["url"] = DownloadUrl }),
        };
    }

    // Discord : 2 à 128 caractères
    static string Fit(string s) => s.Length < 2 ? s.PadRight(2) : s.Length > 128 ? s[..127] + "…" : s;
}
