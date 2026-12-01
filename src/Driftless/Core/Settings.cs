using System.Text.Json;
using System.Text.Json.Serialization;

namespace Driftless.Core;

/// <summary>Ancien format (scripts Lua, version 0.3) : lu une seule fois pour reprendre les réglages, plus jamais écrit.</summary>
public sealed class ScriptRef
{
    public string Id { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public Dictionary<string, string> Config { get; set; } = [];
}

public sealed class Profile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Profil";
    public double H { get; set; } = 221;
    public double S { get; set; } = 100;
    public double B { get; set; } = 100;
    /// <summary>Deuxième couleur (dégradé, gyrophare).</summary>
    public double H2 { get; set; } = 330;
    public double S2 { get; set; } = 100;
    /// <summary>fixed | breath | rainbow | pulse | battery | candle | police | gradient | music | ambilight</summary>
    public string Effect { get; set; } = "fixed";
    /// <summary>Synchro musicale : pulse (luminosité = volume) | spectrum (basses / aigus) | beat (couleur change sur le rythme)</summary>
    public string MusicMode { get; set; } = "pulse";
    public int Speed { get; set; } = 40;
    /// <summary>LED joueur DualSense : -1 auto (selon l'ordre de connexion), 0 éteint, 1-4 joueur, 5 toutes.</summary>
    public int PlayerLed { get; set; } = -1;

    // ---------- phase 2 : remap, sticks, gâchettes, jeux ----------
    /// <summary>Commande physique -> cible ("pad:cross", "key:65", "mouse:left", "none"). Absente = identique.</summary>
    public Dictionary<string, string> Mapping { get; set; } = [];
    public StickSettings LeftStick { get; set; } = new();
    public StickSettings RightStick { get; set; } = new();
    public bool SwapSticks { get; set; }
    public TriggerSettings L2Trigger { get; set; } = new();
    public TriggerSettings R2Trigger { get; set; } = new();
    /// <summary>Exécutables (ex. "eldenring.exe") qui activent ce profil quand ils sont au premier plan.</summary>
    public List<string> Games { get; set; } = [];

    // ---------- phase 3 : actions automatiques (code natif) ----------
    public AntiAfkSettings AntiAfk { get; set; } = new();
    public TurboSettings Turbo { get; set; } = new();

    /// <summary>Ancien format Lua : migré vers AntiAfk / Turbo puis effacé.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ScriptRef>? Scripts { get; set; }

    public void NormalizeInput()
    {
        Mapping ??= [];
        foreach (var k in Mapping.Where(m => !Mapper.Sources.Contains(m.Key) || !Mapper.IsValidTarget(m.Value) || m.Value == "pad:" + m.Key)
                                 .Select(m => m.Key).ToList())
            Mapping.Remove(k);
        (LeftStick ??= new()).Normalize();
        (RightStick ??= new()).Normalize();
        (L2Trigger ??= new()).Normalize();
        (R2Trigger ??= new()).Normalize();
        Games = (Games ?? [])
            .Select(g => Path.GetFileName(g.Trim()).ToLowerInvariant())
            .Where(g => g.Length is > 4 and < 100 && g.EndsWith(".exe"))
            .Distinct().ToList();
        AntiAfk ??= new();
        Turbo ??= new();
        MigrateLegacyScripts();
        AntiAfk.Normalize();
        Turbo.Normalize();
    }

    void MigrateLegacyScripts()
    {
        if (Scripts == null) return;
        static double? Num(Dictionary<string, string>? c, string k) =>
            c != null && c.TryGetValue(k, out var v) && double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
        foreach (var r in Scripts)
        {
            var c = r?.Config;
            if (r?.Id == "builtin:afk")
            {
                AntiAfk.Enabled = r.Enabled;
                if (Num(c, "attente") is { } w) AntiAfk.Wait = w;
                if (c != null && c.TryGetValue("stick", out var st)) AntiAfk.Stick = st;
                if (Num(c, "amplitude") is { } a) AntiAfk.Amplitude = a / 100;
                if (Num(c, "vitesse") is { } v) AntiAfk.Speed = v;
                if (c != null && c.TryGetValue("lumiere", out var l)) AntiAfk.Light = l == "true";
            }
            else if (r?.Id == "builtin:autoclick")
            {
                Turbo.Enabled = r.Enabled;
                if (c != null && c.TryGetValue("bouton", out var b)) Turbo.Button = b;
                if (Num(c, "intervalle") is { } i) Turbo.Interval = i;
                if (c != null && c.TryGetValue("mode", out var m)) Turbo.Mode = m;
                if (c != null && c.TryGetValue("lumiere", out var l)) Turbo.Light = l == "true";
            }
        }
        Scripts = null;
    }
}

public sealed class AppSettings
{
    public string ActiveProfile { get; set; } = "";
    public List<Profile> Profiles { get; set; } = [];
    /// <summary>Profil attribué à une manette précise (clé = numéro de série / chemin).</summary>
    public Dictionary<string, string> Assignments { get; set; } = [];
    public bool StartWithWindows { get; set; }
    public bool CloseToTray { get; set; } = true;
    public bool LowBatteryAlert { get; set; } = true;
    public bool Motion { get; set; }
    /// <summary>Corrige l'écart de luminosité perçue entre les couleurs (le vert paraît plus fort que le bleu).</summary>
    public bool BalanceBrightness { get; set; } = true;
    /// <summary>Interface sans animations (choix de l'utilisateur, indépendant du réglage de Windows).</summary>
    public bool ReduceMotion { get; set; }
    /// <summary>Statut Discord (jeu en cours, manette, profil) visible par les amis.</summary>
    public bool DiscordPresence { get; set; } = true;
    /// <summary>Thème de l'interface : system | dark | light</summary>
    public string UiTheme { get; set; } = "system";
    /// <summary>Modèle choisi à la main pour une manette (clé = numéro de série), si la détection se trompe.</summary>
    public Dictionary<string, string> ModelOverrides { get; set; } = [];
    /// <summary>Modèle affiché quand aucune manette n'est branchée : ds4 | dualsense</summary>
    public string PreviewModel { get; set; } = "ds4";
    /// <summary>Fond de la scène : black | image | wallpaper (fond d'écran Windows)</summary>
    public string Background { get; set; } = "black";
    /// <summary>Assombrissement du fond d'écran, 0-90 %.</summary>
    public int BackgroundDim { get; set; } = 40;
    /// <summary>Change à chaque nouvelle image (évite le cache).</summary>
    public int BackgroundVersion { get; set; }
    public bool TrayHintShown { get; set; }
    /// <summary>Écran de vérification du premier lancement déjà passé.</summary>
    public bool SetupDone { get; set; }

    // ---------- phase 2 : manette virtuelle ----------
    /// <summary>Remap actif : une manette virtuelle (ViGEmBus) reçoit les commandes traitées.</summary>
    public bool VirtualPad { get; set; }
    /// <summary>xbox360 (compatible avec presque tous les jeux PC) | ds4</summary>
    public string VirtualType { get; set; } = "xbox360";
    /// <summary>Cache la vraie manette aux jeux (HidHide) pour éviter les doubles commandes.</summary>
    public bool HideController { get; set; }
    /// <summary>Instances cachées par Driftless (pour pouvoir les rendre visibles ensuite, sans toucher au reste).</summary>
    public List<string> HiddenByDriftless { get; set; } = [];
    /// <summary>État du masquage HidHide avant que Driftless l'active (restauré à la désactivation).</summary>
    public bool? CloakBefore { get; set; }

    // ---------- phase 4 ----------
    /// <summary>Langue : system (celle de Windows) | fr | en</summary>
    public string Language { get; set; } = "system";
    /// <summary>Recherche et télécharge les nouvelles versions automatiquement (l'installation reste sur un clic).</summary>
    public bool AutoUpdate { get; set; } = true;

    /// <summary>Raccourcis clavier globaux : action (« antiAfk », « turbo ») -> combinaison (« Ctrl+Alt+A »).</summary>
    public Dictionary<string, string> Hotkeys { get; set; } = [];

    public Profile Active => Profiles.FirstOrDefault(p => p.Id == ActiveProfile) ?? Profiles[0];

    /// <summary>Profil d'un jeu au premier plan, sinon profil attribué à la manette, sinon profil actif.</summary>
    public Profile ProfileFor(string padKey, string? game = null)
    {
        if (game != null && Profiles.FirstOrDefault(p => p.Games.Contains(game)) is { } byGame) return byGame;
        return Assignments.TryGetValue(padKey, out var id) && Profiles.FirstOrDefault(p => p.Id == id) is { } p ? p : Active;
    }

    public Profile? ProfileForGame(string? game) => game == null ? null : Profiles.FirstOrDefault(p => p.Games.Contains(game));

    public static AppSettings CreateDefault()
    {
        var s = new AppSettings
        {
            Profiles =
            [
                new Profile { Name = Lang.T("Bleu nuit", "Midnight blue"), H = 221, S = 100, B = 100 },
                new Profile { Name = Lang.T("Rouge", "Red"), H = 0, S = 100, B = 100, Effect = "breath", Speed = 30 },
                new Profile { Name = Lang.T("Arc-en-ciel", "Rainbow"), H = 0, S = 100, B = 100, Effect = "rainbow", Speed = 25 },
                new Profile { Name = Lang.T("Batterie", "Battery"), H = 120, S = 100, B = 100, Effect = "battery" },
            ],
        };
        s.ActiveProfile = s.Profiles[0].Id;
        return s;
    }

    /// <summary>Corrige les valeurs invalides venant du disque ou de l'interface.</summary>
    public void Normalize()
    {
        if (Profiles.Count == 0) Profiles = CreateDefault().Profiles;
        foreach (var p in Profiles)
        {
            p.Name = string.IsNullOrWhiteSpace(p.Name) ? Lang.T("Profil", "Profile") : p.Name.Trim()[..Math.Min(p.Name.Trim().Length, 40)];
            p.H = ((p.H % 360) + 360) % 360; p.H2 = ((p.H2 % 360) + 360) % 360;
            p.S = Math.Clamp(p.S, 0, 100); p.S2 = Math.Clamp(p.S2, 0, 100); p.B = Math.Clamp(p.B, 0, 100);
            p.Speed = Math.Clamp(p.Speed, 1, 100);
            p.PlayerLed = Math.Clamp(p.PlayerLed, -1, 5);
            if (p.MusicMode is not ("pulse" or "spectrum" or "beat")) p.MusicMode = "pulse";
            if (string.IsNullOrEmpty(p.Id)) p.Id = Guid.NewGuid().ToString("N")[..8];
            p.NormalizeInput();
        }
        if (VirtualType is not ("xbox360" or "ds4")) VirtualType = "xbox360";
        Hotkeys = (Hotkeys ?? []).Where(h => h.Key is "antiAfk" or "turbo" && HotkeyManager.TryParse(h.Value, out _, out _))
                                 .ToDictionary(h => h.Key, h => h.Value);
        HiddenByDriftless = (HiddenByDriftless ?? []).Where(h => !string.IsNullOrWhiteSpace(h)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // un même jeu ne peut appartenir qu'à un profil
        var seen = new HashSet<string>();
        foreach (var p in Profiles) p.Games = p.Games.Where(seen.Add).ToList();
        if (Profiles.All(p => p.Id != ActiveProfile)) ActiveProfile = Profiles[0].Id;
        if (Background is not ("black" or "image" or "wallpaper")) Background = "black";
        if (UiTheme is not ("system" or "dark" or "light")) UiTheme = "system";
        if (Language is not ("system" or "fr" or "en")) Language = "system";
        if (PreviewModel is not ("ds4" or "dualsense" or "xbox" or "nintendo")) PreviewModel = "ds4";
        foreach (var k in ModelOverrides.Where(m => m.Value is not ("ds4" or "dualsense")).Select(m => m.Key).ToList())
            ModelOverrides.Remove(k);
        BackgroundDim = Math.Clamp(BackgroundDim, 0, 90);
        foreach (var k in Assignments.Where(a => Profiles.All(p => p.Id != a.Value)).Select(a => a.Key).ToList())
            Assignments.Remove(k);
    }
}

public sealed class SettingsStore
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        IncludeFields = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Driftless");
    static string FilePath => Path.Combine(Folder, "settings.json");

    readonly object _lock = new();
    AppSettings _current;

    public event Action? Changed;

    public SettingsStore()
    {
        _current = Load();
        Lang.Apply(_current.Language);
    }

    public AppSettings Current { get { lock (_lock) return _current; } }

    static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json);
                // les noms par défaut (« Profil ») dépendent de la langue choisie
                if (s != null) { Lang.Apply(s.Language); s.Normalize(); return s; }
            }
        }
        catch { /* fichier abîmé : on repart des valeurs par défaut */ }
        return AppSettings.CreateDefault();
    }

    public void Replace(AppSettings next)
    {
        Lang.Apply(next.Language);
        next.Normalize();
        lock (_lock) _current = next;
        Save();
        Changed?.Invoke();
    }

    public void Update(Action<AppSettings> change)
    {
        lock (_lock)
        {
            change(_current);
            Lang.Apply(_current.Language);
            _current.Normalize();
        }
        Save();
        Changed?.Invoke();
    }

    System.Threading.Timer? _saveTimer;

    /// <summary>Écriture différée : les curseurs envoient beaucoup de changements à la suite.</summary>
    void Save()
    {
        _saveTimer?.Dispose();
        _saveTimer = new System.Threading.Timer(_ => SaveNow(), null, 400, Timeout.Infinite);
    }

    public void SaveNow()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string json;
            lock (_lock) json = JsonSerializer.Serialize(_current, Json);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, FilePath, true);
        }
        catch { /* pas bloquant */ }
    }
}
