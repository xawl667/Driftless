using HidSharp;

namespace Driftless.Core;

/// <summary>
/// Détecte les manettes branchées / connectées et les garde ouvertes : Sony et Switch Pro (HID),
/// manettes génériques connues (table PadModels), manettes Xbox et compatibles (XInput).
/// </summary>
public sealed class ControllerManager : IDisposable
{
    const int Sony = 0x054C;
    static readonly int[] Ds4Pids = [0x05C4, 0x09CC, 0x0BA0];
    static readonly int[] DualSensePids = [0x0CE6, 0x0DF2];
    const int Nintendo = 0x057E;
    const int SwitchProPid = 0x2009;   // aussi l'identité des 8BitDo en mode Switch

    readonly Dictionary<string, Controller> _pads = [];
    readonly HashSet<string> _failed = [];
    System.Threading.Timer? _rescan;
    System.Threading.Timer? _xinput;

    public event Action? Changed;

    public IReadOnlyList<Controller> Pads
    {
        get { lock (_pads) return _pads.Values.OrderBy(p => p.Slot).ToList(); }
    }

    public void Start()
    {
        DeviceList.Local.Changed += (_, _) => ScheduleScan();
        Scan();
        // XInput ne prévient pas des branchements : on regarde les 4 emplacements chaque seconde
        _xinput = new System.Threading.Timer(_ => ScanXInput(), null, 500, 1000);
    }

    void ScanXInput()
    {
        bool changed = false;
        try
        {
            for (int slot = 0; slot < 4; slot++)
            {
                lock (_pads) if (_pads.ContainsKey($"xinput:{slot}")) continue;
                // jamais la manette virtuelle de Driftless (elle renverrait nos propres commandes en boucle)
                if (VirtualSlots.IsVirtualOrUnsure(slot)) continue;
                var pad = XInputPad.TryCreate(slot);
                if (pad == null || !pad.Open()) continue;
                lock (_pads)
                {
                    pad.Slot = Enumerable.Range(0, 8).First(i => _pads.Values.All(p => p.Slot != i));
                    pad.Disconnected += OnDisconnected;
                    _pads[pad.Id] = pad;
                }
                changed = true;
            }
        }
        catch (Exception ex) { Diag.Error("recherche XInput", ex); }
        if (changed) Changed?.Invoke();
    }

    /// <summary>Relance une recherche (après un changement de HidHide, par exemple).</summary>
    public void Rescan() => ScheduleScan();

    void ScheduleScan()
    {
        // les événements arrivent en rafale : on regroupe
        _rescan?.Dispose();
        _rescan = new System.Threading.Timer(_ => Scan(), null, 150, Timeout.Infinite);
    }

    void Scan()
    {
        IEnumerable<HidDevice> devices;
        // Sony + manettes génériques connues (table PadModels)
        try
        {
            devices = DeviceList.Local.GetHidDevices().Where(d => d.VendorID == Sony
                || (d.VendorID == Nintendo && d.ProductID == SwitchProPid)
                || PadModels.Find(d.VendorID, d.ProductID) != null).ToList();
        }
        catch { return; }

        bool changed = false;
        lock (_pads)
        {
            var present = new HashSet<string>();
            foreach (var d in devices)
            {
                present.Add(d.DevicePath);
                if (_pads.ContainsKey(d.DevicePath) || _failed.Contains(d.DevicePath)) continue;
                bool sony = d.VendorID == Sony, switchPro = d.VendorID == Nintendo && d.ProductID == SwitchProPid;
                var generic = sony || switchPro ? null : PadModels.Find(d.VendorID, d.ProductID);
                if (generic == null && !switchPro && !(sony && (Ds4Pids.Contains(d.ProductID) || DualSensePids.Contains(d.ProductID)))) continue;

                // nos propres manettes virtuelles (DS4 ViGEm) ne sont jamais prises pour de vraies manettes
                if (DeviceTree.IsVirtual(d.DevicePath))
                {
                    _failed.Add(d.DevicePath);
                    continue;
                }

                Controller? pad = generic != null ? new GenericPad(d, generic)
                    : switchPro ? new SwitchPro(d)
                    : Ds4Pids.Contains(d.ProductID) ? new DualShock4(d)
                    : DualSensePids.Contains(d.ProductID) ? new DualSense(d)
                    : null;
                if (pad == null) continue;

                if (!pad.Open())
                {
                    _failed.Add(d.DevicePath); // interface non-manette ou occupée
                    pad.Dispose();
                    continue;
                }
                pad.Slot = Enumerable.Range(0, 8).First(i => _pads.Values.All(p => p.Slot != i));
                pad.Disconnected += OnDisconnected;
                _pads[d.DevicePath] = pad;
                changed = true;
            }
            _failed.IntersectWith(present);
        }
        if (changed) Changed?.Invoke();
    }

    void OnDisconnected(Controller pad)
    {
        lock (_pads) _pads.Remove(pad.Id);
        pad.Dispose();
        Changed?.Invoke();
        ScheduleScan();
    }

    public void Dispose()
    {
        _rescan?.Dispose();
        _xinput?.Dispose();
        lock (_pads)
        {
            foreach (var p in _pads.Values) p.Dispose();
            _pads.Clear();
        }
    }
}
