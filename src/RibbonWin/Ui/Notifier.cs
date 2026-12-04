using RibbonWin.Core.Ui;
using RibbonWin.Win32;

namespace RibbonWin.Ui;

/// <summary>Shows a notification to the user. All of RibbonWin's copy is in <see cref="Notices"/>.</summary>
internal interface INotifier
{
    void Show(Notice notice);
}

/// <summary>
/// Windows toasts (<see cref="Toasts"/>), packaged or unpackaged; if toasts fail (an older shell, a broken
/// registration) it falls back to the tray balloon for the rest of the run. When the user turned RibbonWin's
/// notifications off in Windows, nothing is shown, as they asked.
/// </summary>
internal sealed class Notifier : INotifier
{
    private readonly Action<Notice> _fallback;
    private readonly string? _aumid;
    private bool _toastsBroken;

    /// <param name="fallback">Shows a balloon (from the tray icon).</param>
    /// <param name="iconPath">A PNG for the unpackaged toast registration, or null.</param>
    public Notifier(Action<Notice> fallback, string? iconPath)
    {
        _fallback = fallback;
        try
        {
            if (Toasts.IsPackaged())
                _aumid = null;
            else
            {
                Toasts.RegisterUnpackaged("RibbonWin", iconPath);
                _aumid = Toasts.UnpackagedAumid;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException
                                       or EntryPointNotFoundException or DllNotFoundException)
        {
            Log.Error("Registering for toasts failed; using tray balloons.", ex);
            _toastsBroken = true;
        }
    }

    public void Show(Notice notice)
    {
        Log.Info($"Notify: {notice.Title}: {notice.Body}");
        if (!_toastsBroken)
        {
            try
            {
                if (!Toasts.Show(_aumid, notice.Title, notice.Body)) Log.Info("Toasts are turned off for RibbonWin; not shown.");
                return;
            }
            // Raw WinRT interop: an HRESULT surfaces as whatever exception type Marshal maps it to. Any of them means
            // toasts don't work here, so fall back for the rest of the run.
            catch (Exception ex)
            {
                Log.Error("Showing a toast failed; using tray balloons from now on.", ex);
                _toastsBroken = true;
            }
        }
        _fallback(notice);
    }
}
