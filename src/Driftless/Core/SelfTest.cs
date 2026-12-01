using System.Runtime.InteropServices;
using System.Text;

namespace Driftless.Core;

/// <summary>
/// Vérification réelle, lançable par l'utilisateur (bouton de l'app, ou Driftless.exe --selftest rapport.txt) :
/// une manette virtuelle temporaire reçoit l'auto-clic puis l'anti-inactivité, et on lit ce que Windows
/// transmet aux jeux (XInput). Aucune manette physique nécessaire.
/// </summary>
public static class SelfTest
{
    public sealed record Line(bool Ok, string Text);

    sealed class FakePad : IActionTarget
    {
        public string Id => "driftless-selftest";
        public string Family => "playstation";
        public void SetScriptLight(Rgb color, double seconds) { }
    }

    public static List<Line> Run(Action<string>? progress = null)
    {
        var lines = new List<Line>();
        void Add(bool ok, string text) { lines.Add(new Line(ok, text)); progress?.Invoke(text); }

        if (!VirtualPadsAvailable(out var why)) { Add(false, why); return lines; }

        using var virt = new VirtualPads();
        var engine = new ActionEngine();
        var pad = new FakePad();
        OutputState Frame(Profile p, InputState s)
        {
            var o = Mapper.Process(s, p);
            engine.Process(pad, s, o, p);
            virt.Submit(pad.Id, o, "xbox360", (_, _) => { });
            return o;
        }

        try
        {
            var before = Enumerable.Range(0, 4).Where(i => XInput.Get(i, out _)).ToHashSet();
            var idle = new Profile();
            Frame(idle, new InputState());
            int idx = -1;
            for (int w = 0; w < 40 && idx < 0; w++)
            {
                Thread.Sleep(100);
                Frame(idle, new InputState());
                idx = Enumerable.Range(0, 4).FirstOrDefault(i => !before.Contains(i) && XInput.Get(i, out _), -1);
            }
            Add(idx >= 0, idx >= 0 ? Lang.T($"Manette virtuelle créée : Windows la voit comme manette n°{idx + 1}", $"Virtual controller created: Windows sees it as controller #{idx + 1}")
                                   : Lang.T("La manette virtuelle n'apparaît pas dans Windows (4 manettes déjà branchées ?)", "The virtual controller does not show up in Windows (4 controllers already connected?)"));
            if (idx < 0) return lines;

            // auto-clic : ✕ maintenue 2 s, un clic toutes les 0,25 s
            var turbo = new Profile { Turbo = new TurboSettings { Enabled = true, Button = "cross", Interval = 0.25, Mode = "hold", Light = false } };
            int clicks = 0; bool last = false;
            var end = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < end)
            {
                Frame(turbo, new InputState { Cross = true });
                XInput.Get(idx, out var g);
                bool a = (g.wButtons & 0x1000) != 0;
                if (a && !last) clicks++;
                last = a;
                Thread.Sleep(4);
            }
            Add(clicks is >= 7 and <= 9, Lang.T($"Auto-clic : en maintenant ✕ 2 s, le jeu reçoit {clicks} clics (attendu : 8, un toutes les 0,25 s)",
                                                 $"Auto-click: holding ✕ for 2 s, the game gets {clicks} clicks (expected: 8, one every 0.25 s)"));

            // anti-inactivité : 2 s sans rien toucher, puis mouvement continu
            var afk = new Profile { AntiAfk = new AntiAfkSettings { Enabled = true, Wait = 2, Stick = "left", Amplitude = 0.4, Speed = 1, Light = false } };
            Frame(afk, new InputState { Cross = true }); // le joueur vient d'agir
            double startedAt = -1; int samples = 0, moving = 0;
            var t0 = DateTime.UtcNow;
            while ((DateTime.UtcNow - t0).TotalSeconds < 4.5)
            {
                Frame(afk, new InputState());
                XInput.Get(idx, out var g);
                double t = (DateTime.UtcNow - t0).TotalSeconds;
                bool m = Math.Max(Math.Abs(g.sThumbLX), Math.Abs(g.sThumbLY)) > 3000;
                if (m && startedAt < 0) startedAt = t;
                if (t > 2.4) { samples++; if (m) moving++; }
                Thread.Sleep(4);
            }
            Add(startedAt is > 1.7 and < 2.5, startedAt < 0
                ? Lang.T("Anti-inactivité : le stick n'a pas bougé", "Anti-AFK: the stick did not move")
                : Lang.T($"Anti-inactivité : réglé sur 2 s, le stick commence à bouger après {startedAt:0.0} s", $"Anti-AFK: set to 2 s, the stick starts moving after {startedAt.ToString("0.0", Lang.Culture)} s"));
            Add(samples > 50 && moving == samples, Lang.T($"Anti-inactivité : puis bouge sans arrêt ({moving}/{samples} lectures en mouvement)", $"Anti-AFK: then keeps moving ({moving}/{samples} readings in motion)"));
        }
        catch (Exception ex)
        {
            Add(false, Lang.T("Erreur pendant le test : ", "Error during the test: ") + ex.Message);
            Diag.Error("auto-test", ex);
        }
        finally
        {
            virt.Clear();
        }
        return lines;
    }

    static bool VirtualPadsAvailable(out string why)
    {
        try
        {
            using var c = new Nefarius.ViGEm.Client.ViGEmClient();
            why = "";
            return true;
        }
        catch (Nefarius.ViGEm.Client.Exceptions.VigemBusNotFoundException)
        {
            why = Lang.T("Le pilote ViGEmBus n'est pas installé : impossible de créer une manette virtuelle (github.com/nefarius/ViGEmBus).",
                         "The ViGEmBus driver is not installed: a virtual controller cannot be created (github.com/nefarius/ViGEmBus).");
        }
        catch (Exception ex)
        {
            why = Lang.T("Manette virtuelle indisponible : ", "Virtual controller unavailable: ") + ex.Message;
        }
        return false;
    }

    /// <summary>Version ligne de commande : écrit le rapport dans un fichier.</summary>
    public static void Run(string file)
    {
        var lines = Run(progress: null);
        int fails = lines.Count(l => !l.Ok);
        var sb = new StringBuilder();
        foreach (var l in lines) sb.AppendLine((l.Ok ? "OK   " : "FAIL ") + l.Text);
        sb.AppendLine(fails == 0 ? "TOUT EST OK" : $"{fails} ÉCHEC(S)");
        File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
    }

    static class XInput
    {
        [StructLayout(LayoutKind.Sequential)] public struct XINPUT_GAMEPAD { public ushort wButtons; public byte bLeftTrigger, bRightTrigger; public short sThumbLX, sThumbLY, sThumbRX, sThumbRY; }
        [StructLayout(LayoutKind.Sequential)] struct XINPUT_STATE { public uint dwPacketNumber; public XINPUT_GAMEPAD Gamepad; }
        [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint index, out XINPUT_STATE state);
        public static bool Get(int i, out XINPUT_GAMEPAD g) { var r = XInputGetState((uint)i, out var s); g = s.Gamepad; return r == 0; }
    }
}
