using RibbonWin.Core.Ui;
using RibbonWin.Ui;
#if RIBBONWIN_MSIX
using StartupTask = Windows.ApplicationModel.StartupTask;
#endif

namespace RibbonWin.App;

/// <summary>
/// "Start with Windows", the one path the welcome tour and Settings use (through TrayApp.StartWithWindows):
/// <list type="bullet">
/// <item>Packaged (MSIX): the manifest's <c>windows.startupTask</c> "RibbonWinStartup" (off by default). Windows has
/// the last word: when the user turned it off in Task Manager, or a policy decides, the app can't change it and says
/// so (<see cref="StartupRules.Plan"/>). Only the MSIX build (RIBBONWIN_MSIX) has this code.</item>
/// <item>Unpackaged: <see cref="StartupShortcut"/>, a shortcut in the user's Startup folder.</item>
/// </list>
/// </summary>
internal static class StartupRegistration
{
    /// <summary>The TaskId in packaging/RibbonWin.Package/Package.appxmanifest.</summary>
    public const string TaskId = "RibbonWinStartup";

    /// <summary>
    /// True when RibbonWin starts with Windows. Packaged: false (logged) when Windows couldn't be asked. Blocks up to 5 s
    /// when packaged: call it off the UI thread.
    /// </summary>
    public static bool IsEnabled()
    {
#if RIBBONWIN_MSIX
        if (AppInfo.IsPackaged)
        {
            try
            {
                return StartupRules.IsOn(ReadState());
            }
            // WinRT failures surface as whatever exception type the HRESULT maps to; any of them means "can't tell".
            catch (Exception ex)
            {
                Log.Error("Reading the startup task failed.", ex);
                return false;
            }
        }
#endif
        return StartupShortcut.IsEnabled();
    }

    /// <summary>
    /// Turns starting with Windows on or off. Returns a notice when Windows decides instead of the app (Task Manager,
    /// policy), null when it is done. Throws on failure; packaged, every failure is an
    /// <see cref="InvalidOperationException"/> or a <see cref="TimeoutException"/> with a plain message.
    /// </summary>
    public static Notice? Set(bool enabled)
    {
#if RIBBONWIN_MSIX
        if (AppInfo.IsPackaged) return SetPackaged(enabled);
#endif
        StartupShortcut.Set(enabled);
        return null;
    }

#if RIBBONWIN_MSIX
    /// <summary>
    /// How long a caller waits for Windows' answer (it normally takes milliseconds). Reads run on a worker thread
    /// (TrayApp.RefreshStartWithWindows); only a change the user just made waits on the UI thread.
    /// </summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static StartupState ReadState() =>
        Wait(async () => (StartupState)(await StartupTask.GetAsync(TaskId)).State);

    private static Notice? SetPackaged(bool enabled)
    {
        try
        {
            return Wait(() => ChangeAsync(enabled));
        }
        catch (TimeoutException)
        {
            // The change may still have gone through: only report it if the state really isn't as asked.
            StartupState now;
            try
            {
                now = ReadState();
            }
            catch (Exception ex)
            {
                Log.Error("Re-reading the startup task after a timeout failed.", ex);
                throw new TimeoutException("Windows didn't answer in time.");
            }
            if (StartupRules.IsOn(now) == enabled)
            {
                Log.Info($"Start with Windows: Windows answered late; it is {now}.");
                return null;
            }
            throw;
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            // WinRT errors map to many exception types; the user only needs to know it didn't change.
            Log.Error("Changing the startup task failed.", ex);
            throw new InvalidOperationException("Windows couldn't change it.", ex);
        }
    }

    private static async Task<Notice?> ChangeAsync(bool enabled)
    {
        var task = await StartupTask.GetAsync(TaskId);
        var state = (StartupState)task.State;
        var step = StartupRules.Plan(state, enabled);
        Log.Info($"Start with Windows: {state}, asked {(enabled ? "on" : "off")}: {step}.");
        switch (step)
        {
            case StartupStep.Enable:
                // A desktop app isn't prompted: Windows enables it, unless the user or a policy turned it off.
                var result = (StartupState)await task.RequestEnableAsync();
                if (StartupRules.IsOn(result)) return null;
                Log.Info($"Start with Windows: Windows answered {result}.");
                return NoticeFor(StartupRules.Plan(result, true), wantOn: true)
                    ?? throw new InvalidOperationException("Windows didn't turn it on.");
            case StartupStep.Disable:
                task.Disable();
                return null;
            default:
                return NoticeFor(step, enabled);
        }
    }

    private static Notice? NoticeFor(StartupStep step, bool wantOn) => step switch
    {
        StartupStep.TurnOnInTaskManager => Notices.StartWithWindowsOffInTaskManager,
        StartupStep.SetByPolicy => Notices.StartWithWindowsSetByPolicy(on: !wantOn),
        _ => null,
    };

    /// <summary>
    /// Runs the WinRT calls on a thread-pool (MTA) thread, so their completion never needs the UI thread's message
    /// loop, and waits at most <see cref="Timeout"/>.
    /// </summary>
    private static T Wait<T>(Func<Task<T>> work)
    {
        var task = Task.Run(work);
        if (!((IAsyncResult)task).AsyncWaitHandle.WaitOne(Timeout))
            throw new TimeoutException("Windows didn't answer in time.");
        return task.GetAwaiter().GetResult();
    }
#endif
}
