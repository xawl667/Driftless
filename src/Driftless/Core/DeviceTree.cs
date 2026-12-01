using System.Runtime.InteropServices;
using System.Text;

namespace Driftless.Core;

/// <summary>Arbre des périphériques Windows : sert à reconnaître les manettes virtuelles créées par ViGEmBus.</summary>
public static class DeviceTree
{
    /// <summary>
    /// true si ce périphérique HID est une manette virtuelle ViGEm (la DS4 virtuelle a le même identifiant Sony qu'une vraie :
    /// sans ce contrôle, Driftless la prendrait pour une nouvelle manette et en créerait une autre à l'infini).
    /// </summary>
    public static bool IsVirtual(string devicePath) => IsVirtualInstance(HidHide.InstanceIdFromPath(devicePath));

    /// <summary>Même contrôle à partir d'un identifiant d'instance (USB\VID_...\...).</summary>
    public static bool IsVirtualInstance(string? id)
    {
        if (id == null || CM_Locate_DevNodeW(out uint node, id, 0) != 0) return false;
        for (int depth = 0; depth < 6; depth++)
        {
            var service = Property(node, CM_DRP_SERVICE);
            var hwid = Property(node, CM_DRP_HARDWAREID);
            var instance = DeviceId(node);
            if (Contains(service, "vigem") || Contains(hwid, "vigem") || Contains(instance, "vigem")) return true;
            if (CM_Get_Parent(out uint parent, node, 0) != 0) break;
            node = parent;
        }
        return false;
    }

    /// <summary>
    /// Identifiants d'instance des vraies manettes branchées avec ce VID/PID (USB, ou HID pour les manettes Xbox
    /// en Bluetooth) : ce qu'il faut donner à HidHide pour cacher une manette lue par XInput. Les manettes virtuelles
    /// ViGEm (même identité 045E:028E qu'une Xbox 360) sont exclues.
    /// </summary>
    public static List<string> RealInstances(int vid, int pid)
    {
        var prefix = $"VID_{vid:X4}&PID_{pid:X4}";
        var found = new List<string>();
        const uint flags = CM_GETIDLIST_FILTER_ENUMERATOR | CM_GETIDLIST_FILTER_PRESENT;
        foreach (var enumerator in new[] { "USB", "HID" })
        {
            try
            {
                if (CM_Get_Device_ID_List_SizeW(out uint size, enumerator, flags) != 0 || size == 0) continue;
                var buf = new char[size];
                if (CM_Get_Device_ID_ListW(enumerator, buf, size, flags) != 0) continue;
                foreach (var id in new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries))
                {
                    // USB\VID_045E&PID_028E\xxx ou HID\VID_045E&PID_0B13&IG_00\xxx (pas les interfaces &MI_ d'un composite)
                    var rest = id.Length > enumerator.Length + 1 ? id[(enumerator.Length + 1)..] : "";
                    if (!rest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (enumerator == "USB" && rest.Contains("&MI_", StringComparison.OrdinalIgnoreCase)) continue;
                    if (enumerator == "HID" && !rest.Contains("&IG_", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!IsVirtualInstance(id)) found.Add(id);
                }
            }
            catch { }
        }
        return found;
    }

    static bool Contains(string? s, string what) => s != null && s.Contains(what, StringComparison.OrdinalIgnoreCase);

    static string? DeviceId(uint node)
    {
        var sb = new StringBuilder(512);
        return CM_Get_Device_IDW(node, sb, sb.Capacity, 0) == 0 ? sb.ToString() : null;
    }

    static string? Property(uint node, uint prop)
    {
        uint size = 0;
        CM_Get_DevNode_Registry_PropertyW(node, prop, out _, null, ref size, 0);
        if (size == 0) return null;
        var buf = new byte[size];
        if (CM_Get_DevNode_Registry_PropertyW(node, prop, out _, buf, ref size, 0) != 0) return null;
        return Encoding.Unicode.GetString(buf).Replace('\0', ' ').Trim();
    }

    const uint CM_DRP_HARDWAREID = 0x02, CM_DRP_SERVICE = 0x05;
    const uint CM_GETIDLIST_FILTER_ENUMERATOR = 0x1, CM_GETIDLIST_FILTER_PRESENT = 0x100;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_ID_List_SizeW(out uint length, string filter, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_ID_ListW(string filter, char[] buffer, uint length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll")]
    static extern int CM_Get_Parent(out uint parent, uint devInst, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_IDW(uint devInst, StringBuilder buffer, int length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_DevNode_Registry_PropertyW(uint devInst, uint property, out uint type, byte[]? buffer, ref uint length, uint flags);
}
