using System.Runtime.InteropServices;

namespace Driftless.Core;

/// <summary>Touches clavier et clics souris déclenchés par le remap (appui maintenu tant que le bouton l'est).</summary>
public sealed class InputInjector : IDisposable
{
    readonly object _lock = new();
    readonly Dictionary<string, HashSet<string>> _perPad = [];
    readonly HashSet<string> _down = [];

    /// <summary>Met à jour les actions maintenues par une manette ; n'envoie que les changements.</summary>
    public void Update(string padId, HashSet<string> keys)
    {
        lock (_lock)
        {
            _perPad[padId] = keys;
            Apply();
        }
    }

    public void Remove(string padId)
    {
        lock (_lock)
        {
            if (_perPad.Remove(padId)) Apply();
        }
    }

    /// <summary>Relâche tout (remap désactivé, fermeture).</summary>
    public void ReleaseAll()
    {
        lock (_lock)
        {
            _perPad.Clear();
            Apply();
        }
    }

    void Apply()
    {
        var wanted = new HashSet<string>(_perPad.Values.SelectMany(k => k));
        foreach (var k in _down.Except(wanted).ToList()) { Send(k, false); _down.Remove(k); }
        foreach (var k in wanted.Except(_down).ToList()) { Send(k, true); _down.Add(k); }
    }

    /// <returns>true si Windows a accepté l'événement.</returns>
    static bool Send(string action, bool down)
    {
        var input = new INPUT();
        if (action.StartsWith("key:") && ushort.TryParse(action[4..], out var vk))
        {
            // code « scan » : reconnu aussi par les jeux qui lisent le clavier matériel (DirectInput / Raw Input)
            ushort scan = (ushort)MapVirtualKey(vk, 0 /* MAPVK_VK_TO_VSC */);
            uint flags = KEYEVENTF_SCANCODE | (down ? 0 : KEYEVENTF_KEYUP);
            if (IsExtended(vk)) flags |= KEYEVENTF_EXTENDEDKEY;
            input.type = INPUT_KEYBOARD;
            input.u.ki = new KEYBDINPUT { wVk = scan == 0 ? vk : (ushort)0, wScan = scan, dwFlags = scan == 0 ? flags & ~KEYEVENTF_SCANCODE : flags };
        }
        else if (action.StartsWith("mouse:"))
        {
            uint flags = action switch
            {
                "mouse:left" => down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP,
                "mouse:right" => down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP,
                "mouse:middle" => down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP,
                _ => 0,
            };
            if (flags == 0) return false;
            input.type = INPUT_MOUSE;
            input.u.mi = new MOUSEINPUT { dwFlags = flags };
        }
        else return false;
        return SendInput(1, [input], Marshal.SizeOf<INPUT>()) == 1;
    }

    // flèches, Inser/Suppr, Origine/Fin, Page préc./suiv., Ctrl/Alt droits, Verr. num, / du pavé, touches Windows, menu
    static bool IsExtended(ushort vk) => vk is >= 0x21 and <= 0x28 or 0x2D or 0x2E or 0xA3 or 0xA5 or 0x6F or 0x90 or 0x5B or 0x5C or 0x5D;

    public void Dispose() => ReleaseAll();

    // ---------- Win32 ----------
    const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    const uint KEYEVENTF_EXTENDEDKEY = 0x0001, KEYEVENTF_KEYUP = 0x0002, KEYEVENTF_SCANCODE = 0x0008;
    const uint MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004, MOUSEEVENTF_RIGHTDOWN = 0x0008,
               MOUSEEVENTF_RIGHTUP = 0x0010, MOUSEEVENTF_MIDDLEDOWN = 0x0020, MOUSEEVENTF_MIDDLEUP = 0x0040;

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }

    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public InputUnion u; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [DllImport("user32.dll")]
    static extern uint MapVirtualKey(uint code, uint mapType);
}
