namespace RibbonWin.Core;

/// <summary>
/// How RibbonWin asks Windows to start it again (RegisterApplicationRestart): after a Store update closed it, but not
/// after a crash or a hang (no restart loop), nor after a reboot (Start with Windows decides that).
/// </summary>
public static class AppRestart
{
    // RESTART_NO_* flags of RegisterApplicationRestart.
    public const int NoCrash = 1;
    public const int NoHang = 2;
    public const int NoPatch = 4;
    public const int NoReboot = 8;

    public const int Flags = NoCrash | NoHang | NoReboot;

    /// <summary>The command line Windows starts the restarted copy with.</summary>
    public const string Argument = "--restarted";

    public static bool IsRestart(IEnumerable<string> args) => args.Contains(Argument, StringComparer.OrdinalIgnoreCase);
}
