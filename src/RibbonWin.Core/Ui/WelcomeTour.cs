namespace RibbonWin.Core.Ui;

/// <summary>A row of the tour's key-shortcuts step: the keycaps, what it does, and both for a screen reader.</summary>
public sealed record TourShortcut(HotkeyAction Action, IReadOnlyList<string> Keys, string Text, string Spoken);

/// <summary>What Start tiling does to the pause state.</summary>
public enum PauseChange { None, Pause, Resume }

/// <summary>The welcome tour's wording and rules (spec Goal 1, mockup "Welcome" stage, decision 1).</summary>
public static class WelcomeTour
{
    public const int StepCount = 4;

    /// <summary>The actions step 2 shows, in the mockup's order, with what each does.</summary>
    private static readonly (HotkeyAction Action, string Text)[] Shown =
    [
        (HotkeyAction.FocusRight, "Move to the next window. The strip slides with you."),
        (HotkeyAction.CycleWidth, "Make the window narrower or wider."),
        (HotkeyAction.LayoutFour, "Put four windows in a grid."),
        (HotkeyAction.TogglePause, "Pause. Every window goes back to where it was."),
    ];

    public static string StepLabel(int step) => $"Step {step + 1} of {StepCount}";

    public static string NextLabel(int step) => step >= StepCount - 1 ? "Start tiling" : "Next";

    /// <summary>Without a touchpad the swipes step says it can be skipped, and the button says Skip.</summary>
    public static string NextLabel(int step, ReadinessState readiness) =>
        step == 2 && readiness == ReadinessState.NoTouchpad ? "Skip" : NextLabel(step);

    /// <summary>
    /// Step 2's rows from the user's current shortcuts (settings.json's hotkeys). An action without a usable shortcut
    /// (unbound, or one that can't be read) has no row. The grid row names the Back to the strip shortcut when there is one.
    /// </summary>
    public static IReadOnlyList<TourShortcut> ShortcutRows(Dictionary<string, string> hotkeys)
    {
        var keys = HotkeyParser.ParseAll(hotkeys).Ok;
        var rows = new List<TourShortcut>();
        foreach (var (action, text) in Shown)
        {
            if (!keys.TryGetValue(action, out var key)) continue;
            var line = action == HotkeyAction.LayoutFour && keys.TryGetValue(HotkeyAction.LayoutBack, out var back)
                ? $"{text} {ShortcutRules.Display(back)} brings the strip back."
                : text;
            rows.Add(new(action, ShortcutRules.Keys(key), line, $"{ShortcutRules.Spoken(key)}: {line}"));
        }
        return rows;
    }

    public static string KeysLead(int rows) => rows > 0
        ? "You can change any of these later in Settings."
        : "You have no shortcuts set for these yet. Pick your own in Settings › Shortcuts.";

    /// <summary>Step 3's status box.</summary>
    /// <param name="wasWarning">The box showed the warning earlier in this tour (so "any more" is true).</param>
    /// <param name="altWheel">The Alt + mouse wheel setting, for the no-touchpad hint.</param>
    public static (string Title, string Text) Swipes(ReadinessState state, bool wasWarning, bool altWheel) => state switch
    {
        ReadinessState.Ready => ("Three-finger swipes are ready",
            wasWarning ? "Windows isn't using them any more, so RibbonWin can." : "Windows isn't using them, so RibbonWin can."),
        ReadinessState.WindowsSwipesOn => ("Windows is using three-finger swipes",
            "Set Swipes to Nothing so RibbonWin can use them. Your four-finger gestures stay as they are."),
        _ => ("No Precision Touchpad found",
            "Three-finger swipes need one, so you can skip this step. With a mouse, "
            + (altWheel ? "Alt + mouse wheel slides the strip." : "turn on Alt + mouse wheel in Settings › Gestures.")),
    };

    /// <summary>
    /// The help line of "Tile the windows that are open now". Switched off, RibbonWin starts paused (decision 1), so it
    /// says that rather than the mockup's "only tile new windows".
    /// </summary>
    /// <param name="pauseShortcut">The pause shortcut's display text, or null when it has none.</param>
    public static string TileNowText(string? pauseShortcut) =>
        "Or leave them where they are and start paused. Resume from the tray"
        + (pauseShortcut is null ? "." : $" or with {pauseShortcut}.");

    /// <summary>
    /// A true first run: neither settings.json nor ui-state.json existed before this launch. A settings file of any
    /// version means an upgrade, not a first run. A first run starts paused and opens the tour (decision 1), and the
    /// tour's Start with Windows starts on.
    /// </summary>
    public static bool IsFirstRun(bool settingsExisted, bool uiStateExisted) => !settingsExisted && !uiStateExisted;

    /// <summary>
    /// The tour closed without Start tiling (X, Esc). A first run that started paused resumes: closing early means the
    /// defaults, which tile. Otherwise nothing changes.
    /// </summary>
    public static PauseChange CloseEarly(bool startedPaused, bool paused) =>
        startedPaused && paused ? PauseChange.Resume : PauseChange.None;

    /// <summary>On the first run the switch starts on (the mockup); reopened from Help it shows how things are.</summary>
    public static bool StartWithWindowsDefault(bool firstRun, bool current) => firstRun || current;

    /// <summary>
    /// Whether Start tiling writes Start with Windows: always on a first run, otherwise only when the switch differs
    /// from how it is now (no needless rewrite of the shortcut or startup task, which could fail or re-enable one the
    /// user turned off elsewhere).
    /// </summary>
    public static bool ShouldSetStartWithWindows(bool firstRun, bool chosen, bool current) => firstRun || chosen != current;

    /// <summary>On the first run the switch starts on; reopened from Help it is on unless tiling is paused.</summary>
    public static bool TileNowDefault(bool firstRun, bool paused) => firstRun || !paused;

    /// <summary>
    /// Start tiling: "Tile the windows that are open now" off means paused (decision 1); on means tiling, which
    /// resumes when the tour was reopened while paused. Off is always <see cref="PauseChange.Pause"/>, even when
    /// already paused (a first run starts paused; or reopened from Help while paused): it is the user's choice, so it
    /// goes through the pause that is remembered, and the next sign-in starts paused too.
    /// </summary>
    public static PauseChange Finish(bool tileNow, bool paused) =>
        !tileNow ? PauseChange.Pause : paused ? PauseChange.Resume : PauseChange.None;
}
