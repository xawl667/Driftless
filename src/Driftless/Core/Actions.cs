namespace Driftless.Core;

/// <summary>Anti-inactivité : fait tourner un stick en continu dès que le joueur ne touche plus à rien.</summary>
public sealed class AntiAfkSettings
{
    public bool Enabled { get; set; }
    /// <summary>Secondes sans aucune action avant de démarrer.</summary>
    public double Wait { get; set; } = 5;
    /// <summary>left | right | both</summary>
    public string Stick { get; set; } = "left";
    /// <summary>Amplitude du cercle, 0,1 à 1.</summary>
    public double Amplitude { get; set; } = 0.4;
    /// <summary>Tours par seconde.</summary>
    public double Speed { get; set; } = 1;
    public bool Light { get; set; } = true;

    public void Normalize()
    {
        Wait = Math.Clamp(Wait, 2, 300);
        if (Stick is not ("left" or "right" or "both")) Stick = "left";
        Amplitude = Math.Clamp(Amplitude, 0.1, 1);
        Speed = Math.Clamp(Speed, 0.2, 3);
    }
}

/// <summary>Auto-clic : répète une touche de la manette virtuelle à intervalle régulier.</summary>
public sealed class TurboSettings
{
    public bool Enabled { get; set; }
    public string Button { get; set; } = "cross";
    /// <summary>Un clic toutes les N secondes.</summary>
    public double Interval { get; set; } = 0.25;
    /// <summary>hold (tant que la touche est maintenue) | toggle (un appui démarre, un autre arrête)</summary>
    public string Mode { get; set; } = "hold";
    public bool Light { get; set; } = true;

    public void Normalize()
    {
        if (!Mapper.Sources.Contains(Button) || Button == "mic") Button = "cross";
        Interval = Math.Clamp(Interval, 0.05, 2);
        if (Mode is not ("hold" or "toggle")) Mode = "hold";
    }
}

/// <summary>Ce dont le moteur d'actions a besoin d'une manette (une vraie, ou une simulée pour les tests).</summary>
public interface IActionTarget
{
    string Id { get; }
    /// <summary>playstation | xbox | nintendo : pour nommer les touches dans les messages.</summary>
    string Family { get; }
    void SetScriptLight(Rgb color, double seconds);
}

/// <summary>
/// Anti-inactivité et auto-clic, en code natif : appliqués à ce que reçoit le jeu (après remap et zones mortes),
/// à chaque rapport de la manette. Aucun langage de script, aucun état caché.
/// </summary>
public sealed class ActionEngine
{
    sealed class PadState
    {
        public double LastActive;
        public bool PrevTurboDown;
        public bool TurboOn;
        public bool AfkMoving;
        public string Afk = "", Turbo = "";
    }

    readonly Dictionary<string, PadState> _pads = [];
    readonly object _lock = new();
    readonly Func<double> _clock;

    public ActionEngine(Func<double>? clock = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        _clock = clock ?? (() => sw.Elapsed.TotalSeconds);
    }

    static readonly Dictionary<string, string> Names = new()
    {
        ["cross"] = "✕", ["circle"] = "○", ["square"] = "□", ["triangle"] = "△",
        ["up"] = "↑", ["down"] = "↓", ["left"] = "←", ["right"] = "→",
        ["l1"] = "L1", ["r1"] = "R1", ["l2"] = "L2", ["r2"] = "R2", ["l3"] = "L3", ["r3"] = "R3",
        ["share"] = "Share", ["options"] = "Options", ["ps"] = "PS", ["touchpad"] = "touchpad",
    };

    static readonly Dictionary<string, string> XboxNames = new()
    {
        ["cross"] = "A", ["circle"] = "B", ["square"] = "X", ["triangle"] = "Y",
        ["l1"] = "LB", ["r1"] = "RB", ["l2"] = "LT", ["r2"] = "RT", ["l3"] = "LS", ["r3"] = "RS",
        ["share"] = "View", ["options"] = "Menu", ["ps"] = "Home", ["l4"] = "L4", ["r4"] = "R4",
    };

    static bool Down(InputState s, string name) => name switch
    {
        "l2" => s.L2 > 0.5,
        "r2" => s.R2 > 0.5,
        _ => Mapper.IsPressed(s, name),
    };

    static string Sec(double v) => v.ToString("0.##", Lang.Culture);

    /// <summary>Applique les actions du profil. <paramref name="output"/> (déjà remappé) est modifié sur place.</summary>
    public void Process(IActionTarget pad, InputState input, OutputState output, Profile profile)
    {
        double t = _clock();
        PadState st;
        lock (_lock)
        {
            if (!_pads.TryGetValue(pad.Id, out st!)) _pads[pad.Id] = st = new PadState { LastActive = t };
        }

        // le joueur est-il là ? touches, gâchettes, sticks sortis de leur zone morte
        bool active = Mapper.Sources.Any(n => Mapper.IsPressed(input, n)) || input.L2 > 0.15 || input.R2 > 0.15
            || Math.Abs(output.Lx) > 0.2 || Math.Abs(output.Ly) > 0.2 || Math.Abs(output.Rx) > 0.2 || Math.Abs(output.Ry) > 0.2;
        if (active) st.LastActive = t;
        double idle = t - st.LastActive;

        // ---------- auto-clic ----------
        var tb = profile.Turbo;
        if (tb.Enabled)
        {
            bool down = Down(input, tb.Button);
            if (tb.Mode == "toggle") { if (down && !st.PrevTurboDown) st.TurboOn = !st.TurboOn; }
            else st.TurboOn = down;
            st.PrevTurboDown = down;

            var name = (pad.Family == "xbox" ? XboxNames.GetValueOrDefault(tb.Button) : null) ?? Names.GetValueOrDefault(tb.Button, tb.Button);
            if (name == "touchpad") name = Lang.T("Pavé tactile", "Touchpad");
            if (st.TurboOn)
            {
                // moitié de l'intervalle enfoncée, moitié relâchée : le jeu voit des clics bien distincts
                bool press = (t % tb.Interval) < tb.Interval / 2;
                if (tb.Button == "l2") output.L2 = press ? 1 : 0;
                else if (tb.Button == "r2") output.R2 = press ? 1 : 0;
                else if (press) output.Buttons.Add(tb.Button);
                else output.Buttons.Remove(tb.Button);
                if (tb.Light) pad.SetScriptLight(new Rgb(255, 110, 0), 0.1);
                st.Turbo = Lang.T($"Actif sur {name} · un clic toutes les {Sec(tb.Interval)} s", $"Running on {name} · one click every {Sec(tb.Interval)} s");
            }
            else
            {
                st.Turbo = tb.Mode == "toggle"
                    ? Lang.T($"Prêt · appuie sur {name} pour démarrer", $"Ready · press {name} to start")
                    : Lang.T($"Prêt · maintiens {name} pour cliquer en continu", $"Ready · hold {name} to click repeatedly");
            }
        }
        else { st.TurboOn = false; st.Turbo = ""; }

        // ---------- anti-inactivité ----------
        var afk = profile.AntiAfk;
        if (afk.Enabled)
        {
            if (idle < afk.Wait)
            {
                st.AfkMoving = false;
                st.Afk = Lang.T($"En veille · démarre après {Sec(afk.Wait)} s sans action (encore {Math.Ceiling(afk.Wait - idle)} s)",
                                 $"Standing by · starts after {Sec(afk.Wait)} s idle ({Math.Ceiling(afk.Wait - idle)} s left)");
            }
            else
            {
                // cercle continu, sans pause, tant que le joueur ne touche à rien
                double angle = (idle - afk.Wait) * afk.Speed * 2 * Math.PI;
                double x = Math.Cos(angle) * afk.Amplitude, y = Math.Sin(angle) * afk.Amplitude;
                if (afk.Stick is "left" or "both") { output.Lx = x; output.Ly = y; }
                if (afk.Stick is "right" or "both") { output.Rx = -x; output.Ry = -y; }
                if (afk.Light) pad.SetScriptLight(new Rgb(150, 60, 255), 0.1);
                st.AfkMoving = true;
                st.Afk = afk.Stick switch
                {
                    "both" => Lang.T("Mouvement continu des deux sticks", "Moving both sticks continuously"),
                    "right" => Lang.T("Mouvement continu du stick droit", "Moving the right stick continuously"),
                    _ => Lang.T("Mouvement continu du stick gauche", "Moving the left stick continuously"),
                };
            }
        }
        else { st.AfkMoving = false; st.Afk = ""; }
    }

    public void Remove(string padId) { lock (_lock) _pads.Remove(padId); }

    /// <summary>État lisible des actions de la première manette (pour l'interface).</summary>
    public (string Afk, string Turbo, bool AfkMoving, bool TurboOn) Status()
    {
        lock (_lock)
        {
            var s = _pads.Values.FirstOrDefault();
            return s == null ? ("", "", false, false) : (s.Afk, s.Turbo, s.AfkMoving, s.TurboOn);
        }
    }
}
