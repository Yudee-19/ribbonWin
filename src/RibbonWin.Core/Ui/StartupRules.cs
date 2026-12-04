namespace RibbonWin.Core.Ui;

/// <summary>
/// The packaged app's startup task state. The values are Windows.ApplicationModel.StartupTaskState's, so the app
/// casts between the two.
/// </summary>
public enum StartupState
{
    Disabled = 0,
    /// <summary>The user turned it off in Task Manager or Windows Settings: only they can turn it back on.</summary>
    DisabledByUser = 1,
    Enabled = 2,
    DisabledByPolicy = 3,
    EnabledByPolicy = 4,
}

/// <summary>What changing Start with Windows takes, given the startup task's state.</summary>
public enum StartupStep
{
    /// <summary>It is already as asked.</summary>
    None,
    Enable,
    Disable,
    /// <summary>Windows won't let the app turn it on: the user does it in Task Manager › Startup apps.</summary>
    TurnOnInTaskManager,
    /// <summary>A policy decides; nobody can change it from RibbonWin.</summary>
    SetByPolicy,
}

/// <summary>Start with Windows when packaged (the MSIX startup task).</summary>
public static class StartupRules
{
    public static bool IsOn(StartupState state) => state is StartupState.Enabled or StartupState.EnabledByPolicy;

    public static StartupStep Plan(StartupState state, bool want) => (state, want) switch
    {
        (StartupState.Disabled, true) => StartupStep.Enable,
        (StartupState.DisabledByUser, true) => StartupStep.TurnOnInTaskManager,
        (StartupState.DisabledByPolicy, true) => StartupStep.SetByPolicy,
        (StartupState.Enabled, false) => StartupStep.Disable,
        (StartupState.EnabledByPolicy, false) => StartupStep.SetByPolicy,
        _ => StartupStep.None,
    };

    /// <summary>
    /// The packaged app found a Startup-folder shortcut (from a built-from-source RibbonWin) pointing at
    /// <paramref name="target"/>: true when that is another RibbonWin.exe, which would start a second copy at sign-in.
    /// </summary>
    public static bool IsOldStartupShortcut(string? target, string currentExe) =>
        !string.IsNullOrWhiteSpace(target)
        && string.Equals(Path.GetFileName(target), "RibbonWin.exe", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(Path.GetFullPath(target), Path.GetFullPath(currentExe), StringComparison.OrdinalIgnoreCase);
}
