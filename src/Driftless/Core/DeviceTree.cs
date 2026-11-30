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
    public static bool IsVirtual(string devicePath)
    {
        var id = HidHide.InstanceIdFromPath(devicePath);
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

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll")]
    static extern int CM_Get_Parent(out uint parent, uint devInst, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_IDW(uint devInst, StringBuilder buffer, int length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_DevNode_Registry_PropertyW(uint devInst, uint property, out uint type, byte[]? buffer, ref uint length, uint flags);
}
