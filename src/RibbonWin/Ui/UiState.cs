using RibbonWin.Core.Ui;

namespace RibbonWin.Ui;

/// <summary>
/// ui-state.json for the running app (<see cref="UiStateStore"/>): read once at startup, written when the tour is
/// done and when the user pauses or resumes. A file that can't be read means the tour wasn't seen; a write that fails is logged and the app carries on
/// (the tour then shows again next start). Never throws. With no path (<c>--preview-ui</c>) it lives in memory only.
/// </summary>
internal sealed class UiStateFile
{
    private readonly string? _path;
    private readonly bool _firstRun;
    private UiState _state;

    /// <param name="firstRun">
    /// A true first run (<see cref="WelcomeTour.IsFirstRun"/>: neither settings.json nor ui-state.json existed before
    /// this launch). An upgrader (settings.json existed, of any version) or an unreadable ui-state.json still sees the
    /// tour, but isn't a first run.
    /// </param>
    public UiStateFile(string? path, bool firstRun)
    {
        _path = path;
        _firstRun = firstRun;
        if (path is null)
        {
            _state = new UiState();
            return;
        }
        var (state, error, _) = UiStateStore.Load(path);
        if (error is not null) Log.Error($"Reading ui-state: {error} (showing the welcome tour)");
        _state = state;
    }

    public bool TourSeen => _state.TourSeen;

    /// <summary>A true first run (a new user), and the tour hasn't been seen this run.</summary>
    public bool IsFirstRun => _firstRun && !_state.TourSeen;

    /// <summary>The AltGr clashes already notified (<see cref="ShortcutRules.AltGrId"/>).</summary>
    public IReadOnlyList<string> AltGrNoticed => _state.AltGrNoticed ?? [];

    /// <summary>Remembers the clashes there are now (written only when they changed).</summary>
    public void SetAltGrNoticed(IReadOnlyList<string> ids)
    {
        if (AltGrNoticed.SequenceEqual(ids)) return;
        _state = _state with { AltGrNoticed = [.. ids] };
        Save();
    }

    /// <summary>The user's last pause / resume (<see cref="UiState.Paused"/>): RibbonWin starts paused when true.</summary>
    public bool Paused => _state.Paused;

    /// <summary>
    /// Remembers the user's own pause or resume (written only when it changed). Never for pauses RibbonWin makes itself
    /// (quit, logoff, a crash, the first run).
    /// </summary>
    public void SetPaused(bool paused)
    {
        if (_state.Paused == paused) return;
        _state = _state with { Paused = paused };
        Save();
    }

    public void MarkTourSeen()
    {
        if (_state.TourSeen) return;
        _state = _state with { TourSeen = true };
        Save();
    }

    private void Save()
    {
        if (_path is null) return;
        try
        {
            UiStateStore.Save(_path, _state);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Saving {_path} failed.", ex);
        }
    }
}
