using System.Diagnostics;
using System.Runtime.InteropServices;
using RibbonWin.Core;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>
/// Precision Touchpad (HID usage page 0x0D, usage 0x05) via Raw Input on a hidden message-only window. Parses each
/// report's finger link collections and assembles frames (hybrid mode: Contact Count is non-zero only in a frame's
/// first report). Raises <see cref="Frame"/> once per complete frame (after the report is parsed) on the thread that created this object, which
/// must pump messages (the UI thread). Ported from spikes/GestureSpike/TouchpadInput.cs.
/// </summary>
internal sealed unsafe class TouchpadReader : NativeWindow, IDisposable
{
    private static readonly nint HWND_MESSAGE = -3;

    private const ushort PageDigitizer = 0x0D, PageGeneric = 0x01;
    private const ushort UsageTouchpad = 0x05, UsageTip = 0x42, UsageContactId = 0x51, UsageContactCount = 0x54;
    private const ushort UsageX = 0x30, UsageY = 0x31;
    private const int MaxUsages = 16;
    private const uint MaxRawInputBytes = 16 * 1024; // bound for the stackalloc

    private sealed class Device
    {
        public nint Preparsed; // owned buffer (Marshal.AllocHGlobal), freed in Dispose
        public readonly List<ushort> FingerCollections = [];
        public ushort ContactCountCollection;
        public bool HasContactCount;
        public int XMin = int.MaxValue, XMax = int.MinValue, YMin = int.MaxValue, YMax = int.MinValue;
        // Frame assembly
        public int Expected;
        public readonly List<(bool Tip, uint Id, int X, int Y)> Contacts = [];
        public double LastX = 0.5, LastY = 0.5;
        public readonly ContactIdTracker Ids = new();
    }

    private readonly Dictionary<nint, Device?> _devices = [];
    /// <summary>Frames assembled while parsing one WM_INPUT, raised after parsing finishes.</summary>
    private readonly List<TouchFrame> _ready = [];
    private readonly Stopwatch _clock = new();
    private bool _registered;

    /// <summary>
    /// One per complete frame: centroid of the tip contacts normalized to 0..1 with the device's logical ranges
    /// (the last centroid when no contact is down), and the number of contacts down.
    /// </summary>
    public event Action<TouchFrame>? Frame;

    /// <summary>Raised the first time a device's reports arrive; a human-readable description (for --diag-gestures).</summary>
    public event Action<string>? DeviceSeen;

    /// <summary>True if any HID device reports as a Precision Touchpad.</summary>
    public static bool IsPresent() => FindTouchpads().Count > 0;

    /// <summary>One line per Precision Touchpad: VID/PID, descriptor summary and device path. Informational.</summary>
    public static List<string> FindTouchpads()
    {
        var found = new List<string>();
        uint count = 0;
        uint size = (uint)sizeof(RAWINPUTDEVICELIST);
        if (GetRawInputDeviceList(null, ref count, size) == unchecked((uint)-1) || count == 0) return found;
        var list = new RAWINPUTDEVICELIST[count];
        fixed (RAWINPUTDEVICELIST* p = list)
            count = GetRawInputDeviceList(p, ref count, size);
        if (count == unchecked((uint)-1)) return found;
        foreach (var d in list.Take((int)count))
        {
            if (d.dwType != RIM_TYPEHID) continue;
            var info = new RID_DEVICE_INFO { cbSize = (uint)sizeof(RID_DEVICE_INFO) };
            uint infoSize = info.cbSize;
            if (GetRawInputDeviceInfo(d.hDevice, RIDI_DEVICEINFO, &info, ref infoSize) == unchecked((uint)-1)) continue;
            if (info.hidUsagePage != PageDigitizer || info.hidUsage != UsageTouchpad) continue;
            Device? dev = null;
            try { dev = Describe(d.hDevice); }
            catch (Exception e) { Log.Error("Reading a touchpad's HID descriptor failed.", e); }
            var desc = dev == null ? "descriptor unreadable" : Summary(dev);
            if (dev != null) Marshal.FreeHGlobal(dev.Preparsed);
            found.Add($"VID {info.hidVendorId:X4} PID {info.hidProductId:X4}: {desc} ({DeviceName(d.hDevice)})");
        }
        return found;
    }

    /// <summary>Registers for touchpad raw input (RIDEV_INPUTSINK). False if there is no touchpad or registration fails.</summary>
    public bool Start()
    {
        if (_registered) return true;
        if (!IsPresent()) return false;
        if (Handle == 0) CreateHandle(new CreateParams { Parent = HWND_MESSAGE });
        var rid = new[]
        {
            new RAWINPUTDEVICE
            {
                usUsagePage = PageDigitizer, usUsage = UsageTouchpad, dwFlags = RIDEV_INPUTSINK, hwndTarget = Handle,
            },
        };
        _registered = RegisterRawInputDevices(rid, 1, (uint)sizeof(RAWINPUTDEVICE));
        if (!_registered)
        {
            Log.Error($"Touchpad raw input registration failed (error {Marshal.GetLastWin32Error()}).");
            return false;
        }
        _clock.Start();
        return true;
    }

    /// <summary>Unregisters raw input; no more frames arrive until <see cref="Start"/>.</summary>
    public void Stop()
    {
        if (!_registered) return;
        var rid = new[]
        {
            new RAWINPUTDEVICE { usUsagePage = PageDigitizer, usUsage = UsageTouchpad, dwFlags = RIDEV_REMOVE, hwndTarget = 0 },
        };
        RegisterRawInputDevices(rid, 1, (uint)sizeof(RAWINPUTDEVICE));
        _registered = false;
        // Drop half-assembled frames so a restart begins clean.
        foreach (var dev in _devices.Values)
            if (dev != null) { dev.Expected = 0; dev.Contacts.Clear(); dev.Ids.Reset(); }
    }

    public void Dispose()
    {
        Stop();
        foreach (var dev in _devices.Values)
            if (dev != null) Marshal.FreeHGlobal(dev.Preparsed);
        _devices.Clear();
        if (Handle != 0) DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_INPUT && _registered)
        {
            _ready.Clear();
            // A malformed report must not stop the app: drop it. Only parsing is guarded; a listener's exception is
            // not a parse error and goes to the app's handler like any other UI-thread failure.
            try { HandleWmInput(m.LParam); }
            catch (Exception e) { Log.Error("Touchpad input could not be parsed.", e); }
            base.WndProc(ref m); // DefWindowProc cleans up WM_INPUT
            foreach (var frame in _ready.ToArray()) Frame?.Invoke(frame);
            _ready.Clear();
            return;
        }
        base.WndProc(ref m);
    }

    private void HandleWmInput(nint lParam)
    {
        uint size = 0;
        uint headerSize = (uint)sizeof(RAWINPUTHEADER);
        GetRawInputData(lParam, RID_INPUT, null, ref size, headerSize);
        if (size < headerSize + 8 || size > MaxRawInputBytes) return; // touchpad reports are tens of bytes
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
        if (sizeHid == 0) return;
        if (headerSize + 8 + (ulong)sizeHid * count > size) return;
        byte* data = hid + 8;
        for (uint i = 0; i < count; i++)
            ParseReport(dev, data + i * sizeHid, sizeHid);
    }

    private Device? GetDevice(nint hDevice)
    {
        if (_devices.TryGetValue(hDevice, out var cached)) return cached;
        Device? dev = null;
        try { dev = Describe(hDevice); }
        catch (Exception e) { Log.Error("Reading a touchpad's HID descriptor failed.", e); }
        _devices[hDevice] = dev; // a failed device is cached too, so it isn't retried on every report
        var text = dev == null ? "descriptor unreadable; ignoring this device" : Summary(dev);
        Log.Info($"Touchpad device seen: {text}.");
        DeviceSeen?.Invoke(text);
        return dev;
    }

    private static string Summary(Device dev) =>
        $"{dev.FingerCollections.Count} contact slot(s)/report, X {dev.XMin}..{dev.XMax}, Y {dev.YMin}..{dev.YMax}, " +
        $"contact count {(dev.HasContactCount ? "yes" : "NO")}";

    private static string DeviceName(nint h)
    {
        uint chars = 0; // RIDI_DEVICENAME sizes are in characters, not bytes
        GetRawInputDeviceInfo(h, RIDI_DEVICENAME, null, ref chars);
        if (chars == 0 || chars > 1024) return "?";
        var buf = stackalloc char[(int)chars + 1];
        buf[chars] = '\0';
        if (GetRawInputDeviceInfo(h, RIDI_DEVICENAME, buf, ref chars) == unchecked((uint)-1)) return "?";
        return new string(buf);
    }

    /// <summary>Reads the preparsed data and finds the finger collections and X/Y ranges. Null if unusable.</summary>
    private static Device? Describe(nint hDevice)
    {
        uint size = 0;
        GetRawInputDeviceInfo(hDevice, RIDI_PREPARSEDDATA, null, ref size);
        if (size == 0) return null;
        nint pre = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputDeviceInfo(hDevice, RIDI_PREPARSEDDATA, (void*)pre, ref size) == unchecked((uint)-1)) return Fail();
            if (HidP_GetCaps(pre, out var caps) != HIDP_STATUS_SUCCESS) return Fail();
            ushort n = caps.NumberInputValueCaps;
            if (n == 0) return Fail();
            var vcaps = new HIDP_VALUE_CAPS[n];
            if (HidP_GetValueCaps(HidP_Input, vcaps, ref n, pre) != HIDP_STATUS_SUCCESS) return Fail();

            var dev = new Device { Preparsed = pre };
            foreach (var vc in vcaps.Take(n))
            {
                bool Has(ushort usage) =>
                    vc.IsRange != 0 ? usage >= vc.UsageMinOrUsage && usage <= vc.UsageMax : vc.UsageMinOrUsage == usage;
                if (vc.UsagePage == PageGeneric && Has(UsageX))
                {
                    if (!dev.FingerCollections.Contains(vc.LinkCollection)) dev.FingerCollections.Add(vc.LinkCollection);
                    if (dev.XMin == int.MaxValue) { dev.XMin = vc.LogicalMin; dev.XMax = vc.LogicalMax; }
                }
                if (vc.UsagePage == PageGeneric && Has(UsageY) && dev.YMin == int.MaxValue)
                {
                    dev.YMin = vc.LogicalMin;
                    dev.YMax = vc.LogicalMax;
                }
                if (vc.UsagePage == PageDigitizer && Has(UsageContactCount))
                {
                    dev.HasContactCount = true;
                    dev.ContactCountCollection = vc.LinkCollection;
                }
            }
            if (dev.FingerCollections.Count == 0 || dev.XMax <= dev.XMin || dev.YMax <= dev.YMin) return Fail();
            return dev;
        }
        catch
        {
            Marshal.FreeHGlobal(pre);
            throw;
        }

        Device? Fail()
        {
            Marshal.FreeHGlobal(pre);
            return null;
        }
    }

    private void ParseReport(Device dev, byte* report, uint len)
    {
        nint pre = dev.Preparsed;
        uint contactCount = 0;
        if (dev.HasContactCount)
            HidP_GetUsageValue(HidP_Input, PageDigitizer, dev.ContactCountCollection, UsageContactCount, out contactCount,
                pre, report, len);

        if (contactCount > 0)
        {
            // First report of a frame (hybrid mode puts the count only here).
            dev.Expected = (int)contactCount;
            dev.Contacts.Clear();
        }
        else if (dev.Expected == 0)
        {
            return; // continuation report without a frame start; ignore
        }

        ushort* usages = stackalloc ushort[MaxUsages];
        foreach (var lc in dev.FingerCollections)
        {
            if (dev.Contacts.Count >= dev.Expected) break;
            uint usageLen = MaxUsages;
            bool tip = false;
            if (HidP_GetUsages(HidP_Input, PageDigitizer, lc, usages, ref usageLen, pre, report, len) == HIDP_STATUS_SUCCESS)
                for (int i = 0; i < usageLen; i++)
                    if (usages[i] == UsageTip) tip = true;
            if (HidP_GetUsageValue(HidP_Input, PageGeneric, lc, UsageX, out uint x, pre, report, len) != HIDP_STATUS_SUCCESS)
                continue;
            HidP_GetUsageValue(HidP_Input, PageGeneric, lc, UsageY, out uint y, pre, report, len);
            // No Contact ID usage: every slot reads 0, so the ID set never changes and no break is raised.
            if (HidP_GetUsageValue(HidP_Input, PageDigitizer, lc, UsageContactId, out uint id, pre, report, len) != HIDP_STATUS_SUCCESS)
                id = 0;
            dev.Contacts.Add((tip, id, (int)x, (int)y));
        }

        if (dev.Contacts.Count >= dev.Expected)
        {
            dev.Expected = 0;
            RaiseFrame(dev);
        }
    }

    private void RaiseFrame(Device dev)
    {
        // Contacts reported with the tip switch off are lifting in this frame. Counting them would keep the
        // recognizer at 3 fingers for one frame while the centroid (over tips only) jumps; the spike counted tips.
        int down = 0;
        double sumX = 0, sumY = 0;
        var ids = new List<uint>(dev.Contacts.Count);
        foreach (var c in dev.Contacts)
        {
            if (!c.Tip) continue;
            down++;
            sumX += c.X;
            sumY += c.Y;
            ids.Add(c.Id);
        }
        // Same count, different fingers (one lifted and another landed between frames): report a lift first, so
        // the recognizer ends the gesture instead of reading the centroid jump as a slide.
        if (dev.Ids.IsBreak(ids))
            _ready.Add(new TouchFrame(_clock.Elapsed.TotalMilliseconds, 0, dev.LastX, dev.LastY));
        if (down > 0)
        {
            dev.LastX = Math.Clamp((sumX / down - dev.XMin) / (dev.XMax - dev.XMin), 0, 1);
            dev.LastY = Math.Clamp((sumY / down - dev.YMin) / (dev.YMax - dev.YMin), 0, 1);
        }
        _ready.Add(new TouchFrame(_clock.Elapsed.TotalMilliseconds, down, dev.LastX, dev.LastY));
    }
}
