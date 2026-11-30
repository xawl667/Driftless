using System.Runtime.InteropServices;

namespace Driftless.Core;

/// <summary>
/// Raccourcis clavier globaux (fonctionnent même quand le jeu est au premier plan) pour activer / couper une action.
/// Format : "Ctrl+Alt+A", "Ctrl+Shift+F5", "F9"… (noms de touches Windows Forms).
/// </summary>
public sealed class HotkeyManager : NativeWindow, IDisposable
{
    const int WM_HOTKEY = 0x0312;
    const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

    readonly Dictionary<int, string> _ids = [];
    string _registered = "";

    /// <summary>Action dont le raccourci vient d'être pressé (« antiAfk », « turbo »).</summary>
    public event Action<string>? Pressed;
    /// <summary>Raccourcis refusés par Windows (déjà pris par une autre application) : action -> raccourci.</summary>
    public Dictionary<string, string> Failed { get; } = [];

    public HotkeyManager()
    {
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // fenêtre invisible, messages uniquement
    }

    /// <summary>"Ctrl+Alt+A" -> (modificateurs, touche). Une touche seule n'est acceptée que pour F1-F24.</summary>
    public static bool TryParse(string? text, out uint modifiers, out Keys key)
    {
        modifiers = 0; key = Keys.None;
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl": case "control": modifiers |= MOD_CONTROL; break;
                case "alt": modifiers |= MOD_ALT; break;
                case "shift": case "maj": modifiers |= MOD_SHIFT; break;
                case "win": modifiers |= MOD_WIN; break;
                default:
                    if (key != Keys.None || !Enum.TryParse(raw, true, out key) || key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin)
                        return false;
                    break;
            }
        }
        if (key == Keys.None) return false;
        bool fKey = key is >= Keys.F1 and <= Keys.F24;
        return modifiers != 0 || fKey; // sans modificateur, une lettre gênerait la saisie normale
    }

    /// <summary>Enregistre les raccourcis voulus (ne refait rien si rien n'a changé).</summary>
    public void Apply(IReadOnlyDictionary<string, string> hotkeys)
    {
        var signature = string.Join("|", hotkeys.OrderBy(h => h.Key).Select(h => h.Key + "=" + h.Value));
        if (signature == _registered) return;
        _registered = signature;

        foreach (var id in _ids.Keys) UnregisterHotKey(Handle, id);
        _ids.Clear();
        Failed.Clear();
        int next = 1;
        foreach (var (action, text) in hotkeys)
        {
            if (!TryParse(text, out var mods, out var key)) continue;
            int id = next++;
            if (RegisterHotKey(Handle, id, mods | MOD_NOREPEAT, (uint)key)) _ids[id] = action;
            else Failed[action] = text;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && _ids.TryGetValue(m.WParam.ToInt32(), out var action))
        {
            try { Pressed?.Invoke(action); } catch (Exception ex) { Diag.Error("raccourci", ex); }
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        foreach (var id in _ids.Keys) UnregisterHotKey(Handle, id);
        _ids.Clear();
        DestroyHandle();
    }

    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
