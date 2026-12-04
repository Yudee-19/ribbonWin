using System.Runtime.InteropServices;
using RibbonWin.Core;

namespace RibbonWin.Win32;

/// <summary>
/// Asks Windows to start RibbonWin again when it closes it to install an update (Store updates close running packaged
/// apps). <see cref="AppRestart.Flags"/>: never after a crash or a hang, so there is no restart loop (Windows also only
/// restarts an app that ran at least 60 s), and not after a reboot, where Start with Windows decides.
/// </summary>
internal static class AppRestarter
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterApplicationRestart(string pwzCommandline, int dwFlags);

    public static void Register()
    {
        int hr = RegisterApplicationRestart(AppRestart.Argument, AppRestart.Flags);
        if (hr != 0) Log.Error($"RegisterApplicationRestart failed (0x{hr:X8}).");
    }
}
