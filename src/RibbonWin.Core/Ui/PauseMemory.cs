namespace RibbonWin.Core.Ui;

/// <summary>How RibbonWin starts (<see cref="PauseMemory.Decide"/>).</summary>
public enum StartupMode
{
    /// <summary>Adopts the open windows (and the crash state file's, if there is one).</summary>
    Tile,
    /// <summary>A true first run: paused, and the welcome tour decides (Start tiling, or closing it early, resumes).</summary>
    FirstRunPaused,
    /// <summary>The user had paused before quitting or shutting down: paused, windows untouched, nothing shown.</summary>
    Paused,
    /// <summary>
    /// Paused, and a crash state file exists anyway: its windows go back to their original rects (they were restored at
    /// pause time, so this is only a safety net), the file is deleted, and RibbonWin stays paused.
    /// </summary>
    PausedRestoringCrash,
}

/// <summary>
/// Paused stays paused across quit, restart and reboot: the user's own pause / resume is remembered in ui-state.json
/// (<see cref="UiState.Paused"/>). Pauses RibbonWin makes itself (quit, logoff, a crash, the first run) are not.
/// </summary>
public static class PauseMemory
{
    public static StartupMode Decide(bool firstRun, bool savedPaused, bool stateFileExists)
    {
        if (stateFileExists) return savedPaused ? StartupMode.PausedRestoringCrash : StartupMode.Tile;
        if (firstRun) return StartupMode.FirstRunPaused;
        return savedPaused ? StartupMode.Paused : StartupMode.Tile;
    }

    public static bool StartsPaused(StartupMode mode) => mode != StartupMode.Tile;
}
