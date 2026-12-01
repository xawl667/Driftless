namespace Driftless.Core;

/// <summary>Réglages d'un stick : recentrage (drift), zones mortes, courbe.</summary>
public sealed class StickSettings
{
    /// <summary>Zone morte intérieure (0-0,5) : en dessous, le stick est considéré au repos.</summary>
    public double Inner { get; set; } = 0.06;
    /// <summary>Zone morte extérieure (0,5-1) : au-delà, le stick est considéré à fond.</summary>
    public double Outer { get; set; } = 0.97;
    /// <summary>Anti-zone morte (0-0,5) : compense la zone morte intégrée à certains jeux.</summary>
    public double Anti { get; set; }
    /// <summary>Courbe de réponse : 1 = linéaire, &gt; 1 = plus précis au centre, &lt; 1 = plus nerveux.</summary>
    public double Curve { get; set; } = 1.0;
    /// <summary>radial (zone ronde, recommandée) | axial (chaque axe séparément)</summary>
    public string Shape { get; set; } = "radial";
    /// <summary>Position de repos mesurée lors de la calibration (corrige le drift).</summary>
    public double CenterX { get; set; }
    public double CenterY { get; set; }
    public bool InvertY { get; set; }

    public void Normalize()
    {
        Inner = Math.Clamp(Inner, 0, 0.5);
        Outer = Math.Clamp(Outer, Math.Max(0.5, Inner + 0.05), 1);
        Anti = Math.Clamp(Anti, 0, 0.5);
        Curve = Math.Clamp(Curve, 0.3, 3);
        if (Shape is not ("radial" or "axial")) Shape = "radial";
        CenterX = Math.Clamp(CenterX, -0.3, 0.3);
        CenterY = Math.Clamp(CenterY, -0.3, 0.3);
    }
}

public sealed class TriggerSettings
{
    public double Inner { get; set; } = 0.02;
    public double Outer { get; set; } = 0.98;

    public void Normalize()
    {
        Inner = Math.Clamp(Inner, 0, 0.5);
        Outer = Math.Clamp(Outer, Math.Max(0.5, Inner + 0.05), 1);
    }
}

/// <summary>Ce que reçoivent les jeux après traitement : manette virtuelle + touches clavier/souris.</summary>
public sealed class OutputState
{
    public double Lx, Ly, Rx, Ry, L2, R2;
    public HashSet<string> Buttons = [];
    /// <summary>Actions clavier/souris maintenues : "key:65", "mouse:left"…</summary>
    public HashSet<string> Keys = [];
}

public static class StickMath
{
    public static (double x, double y) Apply(double x, double y, StickSettings st)
    {
        x -= st.CenterX;
        y -= st.CenterY;

        if (st.Shape == "axial")
        {
            x = Axis(x, st);
            y = Axis(y, st);
        }
        else
        {
            double r = Math.Sqrt(x * x + y * y);
            if (r <= st.Inner || r < 1e-9) return (0, 0);
            double m = Magnitude(r, st);
            x = x / r * m;
            y = y / r * m;
        }

        if (st.InvertY) y = -y;
        return (Math.Clamp(x, -1, 1), Math.Clamp(y, -1, 1));
    }

    static double Axis(double v, StickSettings st)
    {
        double a = Math.Abs(v);
        return a <= st.Inner ? 0 : Math.Sign(v) * Magnitude(a, st);
    }

    static double Magnitude(double r, StickSettings st)
    {
        double scaled = Math.Clamp((r - st.Inner) / (st.Outer - st.Inner), 0, 1);
        double m = st.Anti + (1 - st.Anti) * scaled;
        return Math.Pow(m, st.Curve);
    }

    public static double Trigger(double v, TriggerSettings t) =>
        v <= t.Inner ? 0 : Math.Clamp((v - t.Inner) / (t.Outer - t.Inner), 0, 1);
}

/// <summary>Remap : chaque commande physique vers une commande de la manette virtuelle, une touche ou un clic.</summary>
public static class Mapper
{
    /// <summary>Commandes physiques, dans l'ordre d'affichage.</summary>
    public static readonly string[] Sources =
    [
        "cross", "circle", "square", "triangle",
        "up", "down", "left", "right",
        "l1", "r1", "l2", "r2", "l3", "r3",
        "share", "options", "ps", "touchpad", "mic", "l4", "r4",
    ];

    /// <summary>Commandes que la manette virtuelle sait recevoir (ni micro ni boutons supplémentaires).</summary>
    public static readonly string[] Targets = Sources.Where(s => s is not ("mic" or "l4" or "r4")).ToArray();

    public static bool IsValidTarget(string t) =>
        t == "none"
        || (t.StartsWith("pad:") && Targets.Contains(t[4..]))
        || (t.StartsWith("key:") && int.TryParse(t[4..], out var vk) && vk is > 0 and < 256)
        || t is "mouse:left" or "mouse:right" or "mouse:middle";

    public static OutputState Process(InputState s, Profile p)
    {
        var o = new OutputState();

        var (lx, ly) = StickMath.Apply(s.Lx, s.Ly, p.LeftStick);
        var (rx, ry) = StickMath.Apply(s.Rx, s.Ry, p.RightStick);
        if (p.SwapSticks) { (lx, ly, rx, ry) = (rx, ry, lx, ly); }
        o.Lx = lx; o.Ly = ly; o.Rx = rx; o.Ry = ry;

        double l2 = StickMath.Trigger(s.L2, p.L2Trigger);
        double r2 = StickMath.Trigger(s.R2, p.R2Trigger);

        foreach (var src in Sources)
        {
            bool analog = src is "l2" or "r2";
            double value = src == "l2" ? l2 : src == "r2" ? r2 : Pressed(s, src) ? 1 : 0;
            bool pressed = analog ? value > 0.5 : value > 0;
            var target = p.Mapping.TryGetValue(src, out var t) ? t : "pad:" + src;

            if (target == "pad:l2") o.L2 = Math.Max(o.L2, value);
            else if (target == "pad:r2") o.R2 = Math.Max(o.R2, value);
            else if (!pressed || target == "none") continue;
            else if (target.StartsWith("pad:")) { if (Targets.Contains(target[4..])) o.Buttons.Add(target[4..]); }
            else o.Keys.Add(target);
        }
        return o;
    }

    public static bool IsPressed(InputState s, string src) => Pressed(s, src);

    static bool Pressed(InputState s, string src) => src switch
    {
        "cross" => s.Cross, "circle" => s.Circle, "square" => s.Square, "triangle" => s.Triangle,
        "up" => s.Up, "down" => s.Down, "left" => s.Left, "right" => s.Right,
        "l1" => s.L1, "r1" => s.R1, "l3" => s.L3, "r3" => s.R3,
        "share" => s.Share, "options" => s.Options, "ps" => s.Ps, "touchpad" => s.Touchpad, "mic" => s.Mic,
        "l4" => s.L4, "r4" => s.R4,
        _ => false,
    };
}
