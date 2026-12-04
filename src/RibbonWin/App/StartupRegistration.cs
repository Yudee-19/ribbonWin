using RibbonWin.Core.Ui;
using RibbonWin.Ui;
using StartupTask = Windows.ApplicationModel.StartupTask;

namespace RibbonWin.App;

/// <summary>
/// "Start with Windows", the one path the welcome tour and Settings use (through TrayApp.StartWithWindows):
/// <list type="bullet">
/// <item>Packaged (MSIX): the manifest's <c>windows.startupTask</c> "RibbonWinStartup" (off by default). Windows has
/// the last word: when the user turned it off in Task Manager, or a policy decides, the app can't change it and says
/// so (<see cref="StartupRules.Plan"/>).</item>
/// <item>Unpackaged: <see cref="StartupShortcut"/>, a shortcut in the user's Startup folder.</item>
/// </list>
/// </summary>
internal static class StartupRegistration
{
    /// <summary>The TaskId in packaging/RibbonWin.Package/Package.appxmanifest.</summary>
    public const string TaskId = "RibbonWinStartup";

    /// <summary>How long the UI thread waits for Windows' answer (it normally takes milliseconds).</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>True when RibbonWin starts with Windows. False (logged) when Windows couldn't be asked.</summary>
    public static bool IsEnabled()
    {
        if (!AppInfo.IsPackaged) return StartupShortcut.IsEnabled();
        try
        {
            return StartupRules.IsOn(Wait(async () => (StartupState)(await StartupTask.GetAsync(TaskId)).State));
        }
        // WinRT failures surface as whatever exception type the HRESULT maps to; any of them means "can't tell".
        catch (Exception ex)
        {
            Log.Error("Reading the startup task failed.", ex);
            return false;
        }
    }

    /// <summary>
    /// Turns starting with Windows on or off. Returns a notice when Windows decides instead of the app (Task Manager,
    /// policy), null when it is done. Throws on failure (COM, IO, a timeout); the caller reports it.
    /// </summary>
    public static Notice? Set(bool enabled)
    {
        if (!AppInfo.IsPackaged)
        {
            StartupShortcut.Set(enabled);
            return null;
        }
        return Wait(async () =>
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
        });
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
}
