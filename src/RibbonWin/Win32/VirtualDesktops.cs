using System.Runtime.InteropServices;
using Microsoft.Win32;
using static RibbonWin.Win32.Native;

namespace RibbonWin.Win32;

/// <summary>
/// Current virtual desktop (registry) and per-window desktop (IVirtualDesktopManager).
/// Raises <see cref="CurrentChanged"/> when the registry's current desktop changes.
/// </summary>
internal sealed class VirtualDesktops : IDisposable
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
    private const string CurrentValue = "CurrentVirtualDesktop";
    private static readonly Guid ManagerClsid = new("aa509086-5ca9-4c25-8f95-589d3c07b48a");

    private readonly IVirtualDesktopManager? _manager;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly ManualResetEvent _stop = new(false);
    private readonly Thread _watcher;
    private bool _disposed;

    public event Action? CurrentChanged;

    public VirtualDesktops()
    {
        try
        {
            _manager = (IVirtualDesktopManager?)Activator.CreateInstance(Type.GetTypeFromCLSID(ManagerClsid, throwOnError: true)!);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Log.Error("Could not create IVirtualDesktopManager.", ex);
        }

        _watcher = new Thread(WatchRegistry) { IsBackground = true, Name = "VirtualDesktops watcher" };
        _watcher.Start();
    }

    public Guid Current() => ReadRegistryCurrent() ?? DesktopOf(GetForegroundWindow());

    /// <summary>The window's desktop, or Guid.Empty if unknown.</summary>
    public Guid DesktopOf(nint hwnd)
    {
        if (_manager is null || hwnd == 0) return Guid.Empty;
        try
        {
            return _manager.GetWindowDesktopId(hwnd, out var id) == 0 ? id : Guid.Empty;
        }
        catch (COMException)
        {
            return Guid.Empty;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stop.Set();
        _watcher.Join();
        _stop.Dispose();
    }

    private void WatchRegistry()
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        if (key is null) return;
        using var changed = new AutoResetEvent(false);
        // Registry only: the COM fallback must stay on the thread that created it.
        var last = ReadRegistryCurrent();

        while (true)
        {
            var hr = RegNotifyChangeKeyValue(key.Handle.DangerousGetHandle(), false, REG_NOTIFY_CHANGE_LAST_SET,
                changed.SafeWaitHandle.DangerousGetHandle(), true);
            if (hr != 0)
            {
                Log.Error($"RegNotifyChangeKeyValue failed ({hr}); desktop switches will not be detected.");
                return;
            }
            if (WaitHandle.WaitAny([_stop, changed]) == 0) return;

            var now = ReadRegistryCurrent();
            if (now == last) continue;
            last = now;
            Raise();
        }
    }

    private static Guid? ReadRegistryCurrent()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            if (key?.GetValue(CurrentValue) is byte[] { Length: 16 } bytes) return new Guid(bytes);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            Log.Error("Could not read the current virtual desktop from the registry.", ex);
        }
        return null;
    }

    private void Raise()
    {
        if (_context is null) CurrentChanged?.Invoke();
        else _context.Post(_ => CurrentChanged?.Invoke(), null);
    }

    [ComImport]
    [Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, out bool onCurrentDesktop);
        [PreserveSig] int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);
        [PreserveSig] int MoveWindowToDesktop(IntPtr topLevelWindow, ref Guid desktopId);
    }
}
