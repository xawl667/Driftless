using HidSharp;

namespace Driftless.Core;

/// <summary>Détecte les manettes Sony branchées / connectées et les garde ouvertes.</summary>
public sealed class ControllerManager : IDisposable
{
    const int Sony = 0x054C;
    static readonly int[] Ds4Pids = [0x05C4, 0x09CC, 0x0BA0];
    static readonly int[] DualSensePids = [0x0CE6, 0x0DF2];

    readonly Dictionary<string, Controller> _pads = [];
    readonly HashSet<string> _failed = [];
    System.Threading.Timer? _rescan;

    public event Action? Changed;

    public IReadOnlyList<Controller> Pads
    {
        get { lock (_pads) return _pads.Values.OrderBy(p => p.Slot).ToList(); }
    }

    public void Start()
    {
        DeviceList.Local.Changed += (_, _) => ScheduleScan();
        Scan();
    }

    void ScheduleScan()
    {
        // les événements arrivent en rafale : on regroupe
        _rescan?.Dispose();
        _rescan = new System.Threading.Timer(_ => Scan(), null, 150, Timeout.Infinite);
    }

    void Scan()
    {
        IEnumerable<HidDevice> devices;
        try { devices = DeviceList.Local.GetHidDevices(Sony).ToList(); }
        catch { return; }

        bool changed = false;
        lock (_pads)
        {
            var present = new HashSet<string>();
            foreach (var d in devices)
            {
                present.Add(d.DevicePath);
                if (_pads.ContainsKey(d.DevicePath) || _failed.Contains(d.DevicePath)) continue;
                if (!Ds4Pids.Contains(d.ProductID) && !DualSensePids.Contains(d.ProductID)) continue;

                // nos propres manettes virtuelles (DS4 ViGEm) ne sont jamais prises pour de vraies manettes
                if (DeviceTree.IsVirtual(d.DevicePath))
                {
                    _failed.Add(d.DevicePath);
                    continue;
                }

                Controller? pad = Ds4Pids.Contains(d.ProductID) ? new DualShock4(d)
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
        lock (_pads)
        {
            foreach (var p in _pads.Values) p.Dispose();
            _pads.Clear();
        }
    }
}
