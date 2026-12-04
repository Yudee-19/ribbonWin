using System.Runtime.InteropServices;
using static GestureSpike.Native;

namespace GestureSpike;

/// <summary>
/// Precision Touchpad (HID usage page 0x0D, usage 0x05) via Raw Input. Parses each report's finger link
/// collections, assembles frames (hybrid mode: Contact Count is only non-zero in a frame's first report), and turns
/// the 3-finger centroid X into strip deltas. Call <see cref="HandleWmInput"/> from the window's WndProc.
/// </summary>
internal sealed unsafe class TouchpadInput
{
    public const double Sensitivity = 1.5; // full pad width == work-area width * Sensitivity
    public const int Fingers = 3;

    private const ushort PageDigitizer = 0x0D, PageGeneric = 0x01;
    private const ushort UsageTouchpad = 0x05, UsageTip = 0x42, UsageContactId = 0x51, UsageContactCount = 0x54;
    private const ushort UsageX = 0x30;

    private sealed class Device
    {
        public nint Preparsed; // owned buffer (Marshal.AllocHGlobal), lives for the process
        public List<ushort> FingerCollections = [];
        public ushort ContactCountCollection;
        public bool HasContactCount;
        public int XMin, XMax;
        // frame assembly
        public int Expected;
        public List<(uint Id, bool Tip, int X)> Frame = [];
    }

    private readonly Dictionary<nint, Device?> _devices = [];
    private readonly Carousel? _carousel; // null in --probe mode
    private readonly double _pxPerUnitScale;
    private bool _active;
    private double _lastCentroid;
    private string _lastIds = "";
    private int _lastDownCount = -1;
    public int FramesSeen;

    public TouchpadInput(Carousel? carousel, int workWidth)
    {
        _carousel = carousel;
        _pxPerUnitScale = workWidth * Sensitivity;
    }

    /// <summary>Lists HID devices that report as Precision Touchpads. Purely informational.</summary>
    public static List<string> FindTouchpads(List<string>? allHid = null)
    {
        var found = new List<string>();
        uint count = 0;
        uint size = (uint)sizeof(RAWINPUTDEVICELIST);
        GetRawInputDeviceList(null, ref count, size);
        if (count == 0) return found;
        var list = new RAWINPUTDEVICELIST[count];
        fixed (RAWINPUTDEVICELIST* p = list)
            if (GetRawInputDeviceList(p, ref count, size) == unchecked((uint)-1)) return found;
        foreach (var d in list.Take((int)count))
        {
            if (d.dwType != RIM_TYPEHID) continue;
            var info = new RID_DEVICE_INFO { cbSize = (uint)sizeof(RID_DEVICE_INFO) };
            uint infoSize = info.cbSize;
            if (GetRawInputDeviceInfo(d.hDevice, RIDI_DEVICEINFO, &info, ref infoSize) == unchecked((uint)-1)) continue;
            allHid?.Add($"page 0x{info.hidUsagePage:X2} usage 0x{info.hidUsage:X2} VID {info.hidVendorId:X4} PID {info.hidProductId:X4}");
            if (info.hidUsagePage != PageDigitizer || info.hidUsage != UsageTouchpad) continue;
            Device? dev = null;
            try { dev = Describe(d.hDevice); } catch { /* reported below */ }
            string desc = dev == null ? "descriptor UNREADABLE"
                : $"{dev.FingerCollections.Count} contact slot(s)/report, X {dev.XMin}..{dev.XMax}, contact count {(dev.HasContactCount ? "yes" : "NO")}";
            found.Add($"VID {info.hidVendorId:X4} PID {info.hidProductId:X4}: {desc} ({DeviceName(d.hDevice)})");
        }
        return found;
    }

    private static string DeviceName(nint h)
    {
        uint chars = 0;
        GetRawInputDeviceInfo(h, RIDI_DEVICENAME, null, ref chars);
        if (chars == 0) return "?";
        var buf = stackalloc char[(int)chars + 1];
        GetRawInputDeviceInfo(h, RIDI_DEVICENAME, buf, ref chars);
        return new string(buf);
    }

    public static bool Register(nint hwnd, bool remove = false)
    {
        var rid = new[]
        {
            new RAWINPUTDEVICE
            {
                usUsagePage = PageDigitizer, usUsage = UsageTouchpad,
                dwFlags = remove ? RIDEV_REMOVE : RIDEV_INPUTSINK, hwndTarget = remove ? 0 : hwnd,
            },
        };
        return RegisterRawInputDevices(rid, 1, (uint)sizeof(RAWINPUTDEVICE));
    }

    public void HandleWmInput(nint lParam)
    {
        uint size = 0;
        uint headerSize = (uint)sizeof(RAWINPUTHEADER);
        GetRawInputData(lParam, RID_INPUT, null, ref size, headerSize);
        if (size == 0) return;
        byte* buf = stackalloc byte[(int)size];
        if (GetRawInputData(lParam, RID_INPUT, buf, ref size, headerSize) == unchecked((uint)-1)) return;
        var header = (RAWINPUTHEADER*)buf;
        if (header->dwType != RIM_TYPEHID) return;

        var dev = GetDevice(header->hDevice);
        if (dev == null) return;

        // RAWHID: DWORD dwSizeHid; DWORD dwCount; BYTE bRawData[dwSizeHid * dwCount]
        byte* hid = buf + headerSize;
        uint sizeHid = *(uint*)hid;
        uint count = *(uint*)(hid + 4);
        byte* data = hid + 8;
        for (uint i = 0; i < count; i++)
            ParseReport(dev, data + i * sizeHid, sizeHid);
    }

    private Device? GetDevice(nint hDevice)
    {
        if (_devices.TryGetValue(hDevice, out var cached)) return cached;
        Device? dev = null;
        try { dev = Describe(hDevice); }
        catch (Exception e) { Console.WriteLine($"  Touchpad: could not read HID descriptor ({e.Message})."); }
        _devices[hDevice] = dev;
        if (dev != null)
            Console.WriteLine($"  Touchpad device seen: {dev.FingerCollections.Count} contact slot(s) per report, " +
                              $"X range {dev.XMin}..{dev.XMax}, contact count {(dev.HasContactCount ? "present" : "MISSING")}.");
        return dev;
    }

    private static Device? Describe(nint hDevice)
    {
        uint size = 0;
        GetRawInputDeviceInfo(hDevice, RIDI_PREPARSEDDATA, null, ref size);
        if (size == 0) return null;
        nint pre = Marshal.AllocHGlobal((int)size);
        if (GetRawInputDeviceInfo(hDevice, RIDI_PREPARSEDDATA, (void*)pre, ref size) == unchecked((uint)-1))
        {
            Marshal.FreeHGlobal(pre);
            return null;
        }
        if (HidP_GetCaps(pre, out var caps) != HIDP_STATUS_SUCCESS) { Marshal.FreeHGlobal(pre); return null; }
        ushort n = caps.NumberInputValueCaps;
        var vcaps = new HIDP_VALUE_CAPS[n];
        if (n == 0 || HidP_GetValueCaps(0, vcaps, ref n, pre) != HIDP_STATUS_SUCCESS) { Marshal.FreeHGlobal(pre); return null; }

        var dev = new Device { Preparsed = pre, XMin = int.MaxValue, XMax = int.MinValue };
        foreach (var vc in vcaps.Take(n))
        {
            bool Has(ushort usage) => vc.IsRange != 0 ? usage >= vc.UsageMinOrUsage && usage <= vc.UsageMax : vc.UsageMinOrUsage == usage;
            if (vc.UsagePage == PageGeneric && Has(UsageX))
            {
                if (!dev.FingerCollections.Contains(vc.LinkCollection)) dev.FingerCollections.Add(vc.LinkCollection);
                if (dev.XMin == int.MaxValue) { dev.XMin = vc.LogicalMin; dev.XMax = vc.LogicalMax; }
            }
            if (vc.UsagePage == PageDigitizer && Has(UsageContactCount))
            {
                dev.HasContactCount = true;
                dev.ContactCountCollection = vc.LinkCollection;
            }
        }
        if (dev.FingerCollections.Count == 0 || dev.XMax <= dev.XMin) { Marshal.FreeHGlobal(pre); return null; }
        return dev;
    }

    private void ParseReport(Device dev, byte* report, uint len)
    {
        nint pre = dev.Preparsed;
        uint contactCount = 0;
        if (dev.HasContactCount)
            HidP_GetUsageValue(0, PageDigitizer, dev.ContactCountCollection, UsageContactCount, out contactCount, pre, report, len);

        if (contactCount > 0)
        {
            // First report of a frame (hybrid mode puts the count only here).
            dev.Expected = (int)contactCount;
            dev.Frame.Clear();
        }
        else if (dev.Expected == 0)
        {
            return; // continuation report without a frame start; ignore
        }

        ushort* usages = stackalloc ushort[16];
        foreach (var lc in dev.FingerCollections)
        {
            if (dev.Frame.Count >= dev.Expected) break;
            uint usageLen = 16;
            bool tip = false;
            if (HidP_GetUsages(0, PageDigitizer, lc, usages, ref usageLen, pre, report, len) == HIDP_STATUS_SUCCESS)
                for (int i = 0; i < usageLen; i++) if (usages[i] == UsageTip) tip = true;
            HidP_GetUsageValue(0, PageDigitizer, lc, UsageContactId, out uint id, pre, report, len);
            if (HidP_GetUsageValue(0, PageGeneric, lc, UsageX, out uint x, pre, report, len) != HIDP_STATUS_SUCCESS) continue;
            dev.Frame.Add((id, tip, (int)x));
        }

        if (dev.Frame.Count >= dev.Expected)
        {
            dev.Expected = 0;
            ProcessFrame(dev);
        }
    }

    private void ProcessFrame(Device dev)
    {
        FramesSeen++;
        var down = dev.Frame.Where(c => c.Tip).ToList();
        if (down.Count != _lastDownCount)
        {
            if (_carousel == null || down.Count == Fingers || _lastDownCount == Fingers)
                Console.WriteLine($"  touchpad: {down.Count} contact(s) down");
            _lastDownCount = down.Count;
        }

        if (down.Count == Fingers)
        {
            double centroid = down.Average(c => c.X);
            string ids = string.Join(",", down.Select(c => c.Id).Order());
            if (!_active)
            {
                _active = true;
                Console.WriteLine("  3-finger gesture START");
                _carousel?.BeginGesture(GestureSource.Touchpad);
            }
            else if (ids == _lastIds)
            {
                double dxUnits = centroid - _lastCentroid;
                double px = dxUnits / (dev.XMax - dev.XMin) * _pxPerUnitScale;
                _carousel?.MoveBy(-px); // fingers left => strip moves left => offset increases
            }
            _lastCentroid = centroid;
            _lastIds = ids;
        }
        else if (_active)
        {
            _active = false;
            _lastIds = "";
            Console.WriteLine($"  3-finger gesture END ({down.Count} contact(s) now)");
            _carousel?.EndGesture();
        }
    }
}
